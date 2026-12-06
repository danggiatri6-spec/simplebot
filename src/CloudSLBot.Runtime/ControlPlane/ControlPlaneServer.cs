using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using CloudSLBot.Protocol.LibreMetaverse;
using CloudSLBot.Runtime.Configuration;
using CloudSLBot.Runtime.Workers;

namespace CloudSLBot.Runtime.ControlPlane;

public sealed class ControlPlaneServer : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly bool _isDashboard;
    private readonly string _role;
    private readonly string _configPath;
    private readonly string _cloudLinkPath;
    private readonly string _envSecretsPath;
    private HttpListener _listener = new();
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly ConcurrentDictionary<string, string> _secrets = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _accountStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ActiveAccountWorker> _activeWorkers = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _workerLock = new(1, 1);
    private readonly object _logLock = new();
    private readonly Queue<string> _logLines = new();
    private readonly string _bindHost;
    private readonly int _port;
    private readonly bool _openBrowser;

    private TimeSpan _lastCpuTime;
    private long _lastCpuTimestamp;
    private string _cloudUrl = string.Empty;
    private string _prefix;

    private ControlPlaneServer(bool isDashboard, string role, string configPath, string bindHost, int port, bool openBrowser)
    {
        _isDashboard = isDashboard;
        _role = role;
        _configPath = Path.GetFullPath(configPath);
        _cloudLinkPath = Path.Combine(Path.GetDirectoryName(_configPath) ?? ".", "cloud-link.json");
        _envSecretsPath = Path.Combine(Path.GetDirectoryName(_configPath) ?? ".", ".env");
        _bindHost = bindHost;
        _port = port;
        _openBrowser = openBrowser;
        _prefix = $"http://{bindHost}:{port}/";
        LoadCloudUrl();
        LoadEnvSecrets();
    }

    public static async Task<int> RunFromArgsAsync(bool isDashboard, string[] args)
    {
        var port = 18080;
        var role = isDashboard ? "local" : "cloud";
        var bindHost = isDashboard ? "127.0.0.1" : "+";
        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rootDir = Path.GetFileName(baseDir).Equals("bin", StringComparison.OrdinalIgnoreCase)
            ? Directory.GetParent(baseDir)?.FullName ?? baseDir
            : baseDir;
        var configPath = Environment.GetEnvironmentVariable("SLBOT_CONFIG_PATH")
            ?? Path.Combine(rootDir, "secrets", "accounts.json");
        var openBrowser = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port" when i + 1 < args.Length && int.TryParse(args[++i], out var parsedPort):
                    port = parsedPort;
                    break;
                case "--role" when i + 1 < args.Length:
                    role = args[++i].Trim().ToLowerInvariant();
                    break;
                case "--bind" when i + 1 < args.Length:
                    bindHost = args[++i].Trim();
                    break;
                case "--config" when i + 1 < args.Length:
                    configPath = args[++i];
                    break;
                case "--open":
                    openBrowser = true;
                    break;
            }
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        using var sigterm = OperatingSystem.IsWindows()
            ? null
            : PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; cts.Cancel(); });

        try
        {
            await using var server = new ControlPlaneServer(isDashboard, role, configPath, bindHost, port, openBrowser);
            await server.RunAsync(cts.Token).ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Control plane error: {ex.Message}");
            if (OperatingSystem.IsWindows() && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press Enter to exit...");
                Console.ReadLine();
            }
            return 1;
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath) ?? ".");
        var bound = false;
        HttpListenerException? lastError = null;
        for (var candidatePort = _port; candidatePort < _port + 20; candidatePort++)
        {
            var candidatePrefix = $"http://{_bindHost}:{candidatePort}/";
            var listener = new HttpListener();
            listener.Prefixes.Add(candidatePrefix);
            try
            {
                listener.Start();
                _listener.Close();
                _listener = listener;
                _prefix = candidatePrefix;
                bound = true;
                break;
            }
            catch (HttpListenerException ex)
            {
                lastError = ex;
                listener.Close();
            }
        }

        if (!bound)
        {
            throw (Exception?)lastError ?? new InvalidOperationException($"Unable to bind HTTP port starting at {_port}.");
        }

        Console.WriteLine($"Control plane ({(_isDashboard ? "dashboard" : "agent")}, role={_role}) listening on {_prefix}");
        if (_isDashboard && _openBrowser)
        {
            try
            {
                Process.Start(new ProcessStartInfo(_prefix) { UseShellExecute = true });
            }
            catch { /* ignore browser launch failures */ }
        }

        using var reg = cancellationToken.Register(() =>
        {
            try { _listener.Stop(); } catch { /* ignore during shutdown */ }
        });

        while (!cancellationToken.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(() => HandleRequestAsync(context, cancellationToken), cancellationToken);
        }

        await StopWorkerAsync().ConfigureAwait(false);
    }

    private async Task HandleRequestAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        var req = context.Request;
        var res = context.Response;
        try
        {
            var path = req.Url?.AbsolutePath ?? "/";
            if (_isDashboard && req.HttpMethod == "GET" && path == "/")
            {
                await WriteResponseAsync(res, 200, "text/html; charset=utf-8", ControlPlaneHtml.DashboardPage, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod == "GET" && path == "/api/status")
            {
                var status = GetWorkerStatus();
                await WriteJsonAsync(res, 200, status, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/sync")
            {
                var syncReq = await JsonSerializer.DeserializeAsync<SyncRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                if (syncReq is null)
                {
                    await WriteJsonAsync(res, 400, new { ok = false, message = "Invalid sync payload." }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                var result = await ApplySyncAsync(syncReq, cancellationToken).ConfigureAwait(false);
                await WriteJsonAsync(res, result.Ok ? 200 : 400, result, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/stop")
            {
                await StopWorkerAsync().ConfigureAwait(false);
                await WriteJsonAsync(res, 200, new { ok = true, message = $"已停止 {_role} 节点。" }, cancellationToken).ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/start-one")
            {
                var oneReq = await JsonSerializer.DeserializeAsync<SingleAccountRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                if (oneReq is null || oneReq.Account is null)
                {
                    await WriteJsonAsync(res, 400, new { ok = false, message = "请求体无效。" }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (_isDashboard)
                {
                    var result = await StartOneDashboardAsync(oneReq, cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, result.Ok ? 200 : 400, result, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    var result = await StartOneLocalAsync(oneReq.Account, oneReq.Secret, cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, result.Ok ? 200 : 400, result, cancellationToken).ConfigureAwait(false);
                }
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/stop-one")
            {
                var oneReq = await JsonSerializer.DeserializeAsync<SingleAccountStopRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                if (oneReq is null || string.IsNullOrWhiteSpace(oneReq.AccountId))
                {
                    await WriteJsonAsync(res, 400, new { ok = false, message = "请求体无效。" }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (_isDashboard)
                {
                    var result = await StopOneDashboardAsync(oneReq, cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, result.Ok ? 200 : 400, result, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await StopOneLocalAsync(oneReq.AccountId, cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, 200, new { ok = true, message = $"已停止 {oneReq.AccountId}。" }, cancellationToken).ConfigureAwait(false);
                }
                return;
            }

            if (_isDashboard)
            {
                if (req.HttpMethod == "GET" && path == "/api/state")
                {
                    var accounts = await LoadAccountsSafeAsync(cancellationToken).ConfigureAwait(false);
                    var savedSecretVars = accounts
                        .Select(a => a.PasswordEnvironmentVariable)
                        .Distinct(StringComparer.Ordinal)
                        .Where(v => _secrets.ContainsKey(v) || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v)))
                        .ToArray();
                    var localStatus = GetWorkerStatus();
                    var cloudStatus = await FetchCloudStatusAsync(cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, 200, new { cloudUrl = _cloudUrl, accounts, savedSecretVars, localStatus, cloudStatus }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/account-secret")
                {
                    var secretReq = await JsonSerializer.DeserializeAsync<SecretRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                    if (secretReq is null || string.IsNullOrWhiteSpace(secretReq.EnvName) || string.IsNullOrEmpty(secretReq.Password))
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "环境变量名或密码为空。" }, cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    _secrets[secretReq.EnvName.Trim()] = secretReq.Password;
                    SaveEnvSecrets();
                    await WriteJsonAsync(res, 200, new { ok = true, envName = secretReq.EnvName.Trim() }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/save-accounts")
                {
                    var applyReq = await JsonSerializer.DeserializeAsync<ApplyRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                    if (applyReq is null)
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "请求体无效。" }, cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    var config = new RuntimeConfiguration(applyReq.Accounts);
                    await File.WriteAllTextAsync(_configPath, JsonSerializer.Serialize(config, JsonOptions), Encoding.UTF8, cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, 200, new { ok = true }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/cloud-url")
                {
                    var urlReq = await JsonSerializer.DeserializeAsync<CloudUrlRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                    _cloudUrl = (urlReq?.CloudUrl ?? string.Empty).Trim().TrimEnd('/');
                    SaveCloudUrl();
                    var cloudStatus = await FetchCloudStatusAsync(cancellationToken).ConfigureAwait(false);
                    var msg = string.IsNullOrEmpty(_cloudUrl)
                        ? "已清除云端地址，仅本地运行。"
                        : cloudStatus.Reachable
                            ? $"已成功连接到云端 Agent ({_cloudUrl})。"
                            : $"已保存云端地址，但暂未连上：{cloudStatus.Error}";
                    await WriteJsonAsync(res, 200, new { ok = string.IsNullOrEmpty(_cloudUrl) || cloudStatus.Reachable, message = msg }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/apply")
                {
                    var applyReq = await JsonSerializer.DeserializeAsync<ApplyRequest>(req.InputStream, JsonOptions, cancellationToken).ConfigureAwait(false);
                    if (applyReq is null)
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "请求体无效。" }, cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    // 1. Stop only local accounts that are no longer assigned to local (moved to cloud/disabled),
                    //    leaving unaffected local accounts online.
                    var desiredLocalIds = applyReq.Accounts
                        .Where(a => string.Equals(a.Target, _role, StringComparison.OrdinalIgnoreCase))
                        .Select(a => a.AccountId)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    await _workerLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        foreach (var runningId in _activeWorkers.Keys.Where(id => !desiredLocalIds.Contains(id)).ToArray())
                        {
                            await StopSingleAccountUnsafeAsync(runningId).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        _workerLock.Release();
                    }

                    // 2. Push to cloud if configured.
                    var cloudNote = string.Empty;
                    if (!string.IsNullOrWhiteSpace(_cloudUrl))
                    {
                        var cloudSecrets = new Dictionary<string, string>(StringComparer.Ordinal);
                        foreach (var acc in applyReq.Accounts.Where(a => string.Equals(a.Target, "cloud", StringComparison.OrdinalIgnoreCase)))
                        {
                            if (_secrets.TryGetValue(acc.PasswordEnvironmentVariable, out var val))
                            {
                                cloudSecrets[acc.PasswordEnvironmentVariable] = val;
                            }
                        }

                        try
                        {
                            using var response = await _httpClient.PostAsJsonAsync(
                                $"{_cloudUrl}/api/sync",
                                new SyncRequest(applyReq.Accounts, cloudSecrets),
                                JsonOptions,
                                cancellationToken).ConfigureAwait(false);
                            var cloudResult = await response.Content.ReadFromJsonAsync<OperationResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
                            cloudNote = $"；云端: {cloudResult?.Message ?? response.StatusCode.ToString()}";
                        }
                        catch (Exception ex)
                        {
                            cloudNote = $"；云端同步失败: {ex.Message}";
                        }
                    }

                    // 3. Apply locally.
                    var localResult = await ApplySyncAsync(new SyncRequest(applyReq.Accounts, null), cancellationToken).ConfigureAwait(false);
                    await WriteJsonAsync(res, localResult.Ok ? 200 : 400, new { ok = localResult.Ok, message = $"本地: {localResult.Message}{cloudNote}" }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/stop-local")
                {
                    await StopWorkerAsync().ConfigureAwait(false);
                    await WriteJsonAsync(res, 200, new { ok = true, message = "已停止本地 Worker。" }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/stop-all")
                {
                    await StopWorkerAsync().ConfigureAwait(false);
                    var cloudNote = string.Empty;
                    if (!string.IsNullOrWhiteSpace(_cloudUrl))
                    {
                        try
                        {
                            using var response = await _httpClient.PostAsync($"{_cloudUrl}/api/stop", null, cancellationToken).ConfigureAwait(false);
                            var result = await response.Content.ReadFromJsonAsync<OperationResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
                            cloudNote = $"；云端: {result?.Message ?? "已停止"}";
                        }
                        catch (Exception ex)
                        {
                            cloudNote = $"；云端停止失败: {ex.Message}";
                        }
                    }
                    await WriteJsonAsync(res, 200, new { ok = true, message = $"已全部停止本地账号{cloudNote}" }, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (req.HttpMethod == "POST" && path == "/api/stop-cloud")
                {
                    if (string.IsNullOrWhiteSpace(_cloudUrl))
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "未配置云端地址。" }, cancellationToken).ConfigureAwait(false);
                        return;
                    }
                    try
                    {
                        using var response = await _httpClient.PostAsync($"{_cloudUrl}/api/stop", null, cancellationToken).ConfigureAwait(false);
                        var result = await response.Content.ReadFromJsonAsync<OperationResult>(JsonOptions, cancellationToken).ConfigureAwait(false);
                        await WriteJsonAsync(res, 200, new { ok = true, message = result?.Message ?? "已发送停止指令到云端。" }, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        await WriteJsonAsync(res, 502, new { ok = false, message = $"停止云端失败: {ex.Message}" }, cancellationToken).ConfigureAwait(false);
                    }
                    return;
                }
            }

            res.StatusCode = 404;
        }
        catch (Exception ex)
        {
            try
            {
                await WriteJsonAsync(res, 500, new { ok = false, message = ex.Message }, cancellationToken).ConfigureAwait(false);
            }
            catch { /* ignore response write failure */ }
        }
        finally
        {
            try { res.Close(); } catch { /* ignore */ }
        }
    }

    private string? ReadSecret(string name)
        => _secrets.TryGetValue(name, out var val) ? val : Environment.GetEnvironmentVariable(name);

    private async Task<OperationResult> StartOneDashboardAsync(SingleAccountRequest req, CancellationToken cancellationToken)
    {
        var acc = req.Account;
        if (req.Accounts is not null)
        {
            var config = new RuntimeConfiguration(req.Accounts);
            await File.WriteAllTextAsync(_configPath, JsonSerializer.Serialize(config, JsonOptions), Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(acc.Target, "cloud", StringComparison.OrdinalIgnoreCase))
        {
            await StopOneLocalAsync(acc.AccountId, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(_cloudUrl))
            {
                return new OperationResult(false, "未配置云端地址。");
            }
            _secrets.TryGetValue(acc.PasswordEnvironmentVariable, out var secret);
            using var response = await _httpClient.PostAsJsonAsync(
                $"{_cloudUrl}/api/start-one",
                new SingleAccountRequest(acc, null, secret),
                JsonOptions,
                cancellationToken).ConfigureAwait(false);
            return await response.Content.ReadFromJsonAsync<OperationResult>(JsonOptions, cancellationToken).ConfigureAwait(false)
                ?? new OperationResult(response.IsSuccessStatusCode, response.StatusCode.ToString());
        }

        if (!string.IsNullOrWhiteSpace(_cloudUrl))
        {
            try
            {
                await _httpClient.PostAsJsonAsync(
                    $"{_cloudUrl}/api/stop-one",
                    new SingleAccountStopRequest(acc.AccountId, null),
                    JsonOptions,
                    cancellationToken).ConfigureAwait(false);
            }
            catch { /* ignore if cloud unreachable */ }
        }

        return await StartOneLocalAsync(acc, req.Secret, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OperationResult> StopOneDashboardAsync(SingleAccountStopRequest req, CancellationToken cancellationToken)
    {
        if (req.Accounts is not null)
        {
            var config = new RuntimeConfiguration(req.Accounts);
            await File.WriteAllTextAsync(_configPath, JsonSerializer.Serialize(config, JsonOptions), Encoding.UTF8, cancellationToken).ConfigureAwait(false);
        }

        await StopOneLocalAsync(req.AccountId, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(_cloudUrl))
        {
            try
            {
                await _httpClient.PostAsJsonAsync(
                    $"{_cloudUrl}/api/stop-one",
                    new SingleAccountStopRequest(req.AccountId, null),
                    JsonOptions,
                    cancellationToken).ConfigureAwait(false);
            }
            catch { /* ignore if cloud unreachable */ }
        }
        return new OperationResult(true, $"已停止账号 {req.AccountId}（不影响其他在线账号）。");
    }

    private async Task<OperationResult> StartOneLocalAsync(AccountConfiguration account, string? secret, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(secret))
        {
            _secrets[account.PasswordEnvironmentVariable] = secret;
            SaveEnvSecrets();
        }

        await _workerLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (string.IsNullOrWhiteSpace(ReadSecret(account.PasswordEnvironmentVariable)))
            {
                var msg = $"缺少密码环境变量: {account.PasswordEnvironmentVariable}";
                AppendLog($"[{account.AccountId}] {msg}");
                return new OperationResult(false, msg);
            }

            if (_activeWorkers.TryGetValue(account.AccountId, out var existing))
            {
                if (existing.Account == account)
                {
                    return new OperationResult(true, $"账号 {account.AccountId} 已在运行中。");
                }
                await StopSingleAccountUnsafeAsync(account.AccountId).ConfigureAwait(false);
            }

            StartSingleAccountUnsafe(account);
            return new OperationResult(true, $"已独立启动账号 {account.AccountId}（不影响其他在线账号）。");
        }
        finally
        {
            _workerLock.Release();
        }
    }

    private async Task StopOneLocalAsync(string accountId, CancellationToken cancellationToken)
    {
        await _workerLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopSingleAccountUnsafeAsync(accountId).ConfigureAwait(false);
        }
        finally
        {
            _workerLock.Release();
        }
    }

    private async Task<OperationResult> ApplySyncAsync(SyncRequest syncReq, CancellationToken cancellationToken)
    {
        if (syncReq.Secrets is not null)
        {
            var changed = false;
            foreach (var kv in syncReq.Secrets)
            {
                if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                {
                    _secrets[kv.Key] = kv.Value;
                    changed = true;
                }
            }

            if (changed)
            {
                SaveEnvSecrets();
            }
        }

        await _workerLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var config = new RuntimeConfiguration(syncReq.Accounts);
            var json = JsonSerializer.Serialize(config, JsonOptions);
            await File.WriteAllTextAsync(_configPath, json, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

            var assigned = config.Accounts.Count == 0
                ? []
                : config.SelectAccounts(_role, 1, 0);

            var desiredById = assigned.ToDictionary(a => a.AccountId, StringComparer.OrdinalIgnoreCase);

            // Stop workers that were removed or moved away from this role.
            foreach (var runningId in _activeWorkers.Keys.ToArray())
            {
                if (!desiredById.TryGetValue(runningId, out var nextAcc) || _activeWorkers[runningId].Account != nextAcc)
                {
                    await StopSingleAccountUnsafeAsync(runningId).ConfigureAwait(false);
                }
            }

            if (assigned.Count == 0)
            {
                AppendLog($"[{_role}] 0 accounts assigned; worker remains stopped.");
                return new OperationResult(true, "当前节点分配 0 个账号，保持停止。");
            }

            var skippedMissing = new List<string>();
            var started = 0;
            foreach (var account in assigned)
            {
                if (string.IsNullOrWhiteSpace(ReadSecret(account.PasswordEnvironmentVariable)))
                {
                    skippedMissing.Add(account.AccountId);
                    continue;
                }

                if (!_activeWorkers.ContainsKey(account.AccountId))
                {
                    StartSingleAccountUnsafe(account);
                    started++;
                }
            }

            if (skippedMissing.Count > 0)
            {
                var skipMsg = $"已启动 {_activeWorkers.Count} 个账号；以下账号因缺少密码被跳过: {string.Join(", ", skippedMissing)}";
                AppendLog($"[{_role}] {skipMsg}");
                return new OperationResult(_activeWorkers.Count > 0, skipMsg);
            }

            return new OperationResult(true, $"当前共 {_activeWorkers.Count} 个账号运行中（本次新启动 {started} 个）。");
        }
        finally
        {
            _workerLock.Release();
        }
    }

    private void StartSingleAccountUnsafe(AccountConfiguration account)
    {
        _accountStates[account.AccountId] = "connecting";
        var cts = new CancellationTokenSource();
        var worker = new AccountWorker(
            account,
            () => new LibreMetaverseGridSession(account.EnableInstantMessageNotifications),
            AppendLog,
            ReadSecret);

        var task = Task.Run(async () =>
        {
            try
            {
                await worker.RunAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                // Graceful stop.
            }
            catch (Exception ex)
            {
                AppendLog($"[{account.AccountId}] worker stopped: {ex.GetType().Name}.");
            }
        });

        _activeWorkers[account.AccountId] = new ActiveAccountWorker(account, cts, task);
        AppendLog($"[{account.AccountId}] worker started.");
    }

    private async Task StopWorkerAsync()
    {
        await _workerLock.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var accountId in _activeWorkers.Keys.ToArray())
            {
                await StopSingleAccountUnsafeAsync(accountId).ConfigureAwait(false);
            }
        }
        finally
        {
            _workerLock.Release();
        }
    }

    private async Task StopSingleAccountUnsafeAsync(string accountId)
    {
        if (!_activeWorkers.TryRemove(accountId, out var active))
        {
            return;
        }

        try
        {
            active.Cts.Cancel();
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await active.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch
        {
            // Ignore timeout/cancellation during shutdown.
        }
        finally
        {
            active.Cts.Dispose();
            _accountStates[accountId] = "offline";
            AppendLog($"[{accountId}] stopped.");
        }
    }

    private async Task<IReadOnlyList<AccountConfiguration>> LoadAccountsSafeAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_configPath))
        {
            return [];
        }

        try
        {
            await using var stream = File.OpenRead(_configPath);
            var cfg = await JsonSerializer.DeserializeAsync<RuntimeConfiguration>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return cfg?.Accounts ?? [];
        }
        catch
        {
            return [];
        }
    }

    private WorkerStatus GetWorkerStatus()
    {
        var running = !_activeWorkers.IsEmpty;
        ResourceMetrics? resources = null;

        if (!running)
        {
            _lastCpuTimestamp = 0;
        }
        else
        {
            try
            {
                using var proc = Process.GetCurrentProcess();
                proc.Refresh();
                var currentCpu = proc.TotalProcessorTime;
                var now = Stopwatch.GetTimestamp();
                var cpuPercent = 0d;
                if (_lastCpuTimestamp > 0)
                {
                    var elapsed = Stopwatch.GetElapsedTime(_lastCpuTimestamp, now);
                    if (elapsed > TimeSpan.Zero)
                    {
                        cpuPercent = Math.Clamp(
                            (currentCpu - _lastCpuTime).TotalMilliseconds / elapsed.TotalMilliseconds / Math.Max(1, Environment.ProcessorCount) * 100d,
                            0d,
                            100d);
                    }
                }

                _lastCpuTime = currentCpu;
                _lastCpuTimestamp = now;
                resources = new ResourceMetrics(
                    Math.Round(cpuPercent, 1),
                    Math.Round(proc.WorkingSet64 / 1024d / 1024d, 1),
                    Math.Round(proc.PrivateMemorySize64 / 1024d / 1024d, 1),
                    proc.Threads.Count);
            }
            catch
            {
                // Ignore transient sampling errors.
            }
        }

        int? pid = running ? Environment.ProcessId : null;
        string logs;
        lock (_logLock)
        {
            logs = string.Join(Environment.NewLine, _logLines);
        }
        var states = new Dictionary<string, string>(_accountStates, StringComparer.OrdinalIgnoreCase);
        return new WorkerStatus(true, running, pid, logs, null, states, resources);
    }

    private async Task<WorkerStatus> FetchCloudStatusAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_cloudUrl))
        {
            return new WorkerStatus(false, false, null, string.Empty, "未配置云端地址", null, null);
        }

        try
        {
            var status = await _httpClient.GetFromJsonAsync<WorkerStatus>($"{_cloudUrl}/api/status", JsonOptions, cancellationToken).ConfigureAwait(false);
            return status is null
                ? new WorkerStatus(false, false, null, string.Empty, "云端返回空状态", null, null)
                : status with { Reachable = true };
        }
        catch (Exception ex)
        {
            return new WorkerStatus(false, false, null, string.Empty, ex.Message, null, null);
        }
    }

    private void AppendLog(string line)
    {
        if (line.StartsWith('[') && line.IndexOf(']') is var closeIdx and > 1)
        {
            var id = line[1..closeIdx];
            var rest = line[(closeIdx + 1)..].TrimStart();
            if (rest.StartsWith("connected.", StringComparison.OrdinalIgnoreCase))
            {
                _accountStates[id] = "online";
            }
            else if (rest.StartsWith("session ended", StringComparison.OrdinalIgnoreCase))
            {
                _accountStates[id] = "reconnecting";
            }
            else if (rest.StartsWith("worker stopped", StringComparison.OrdinalIgnoreCase))
            {
                _accountStates[id] = "offline";
            }
        }

        lock (_logLock)
        {
            _logLines.Enqueue(line);
            while (_logLines.Count > 200)
            {
                _logLines.Dequeue();
            }
        }
    }

    private void LoadCloudUrl()
    {
        try
        {
            if (File.Exists(_cloudLinkPath))
            {
                var doc = JsonSerializer.Deserialize<CloudUrlRequest>(File.ReadAllText(_cloudLinkPath), JsonOptions);
                _cloudUrl = (doc?.CloudUrl ?? string.Empty).Trim().TrimEnd('/');
            }
        }
        catch { /* ignore */ }
    }

    private void SaveCloudUrl()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cloudLinkPath) ?? ".");
            File.WriteAllText(_cloudLinkPath, JsonSerializer.Serialize(new CloudUrlRequest(_cloudUrl), JsonOptions));
        }
        catch { /* ignore */ }
    }

    private void LoadEnvSecrets()
    {
        try
        {
            if (!File.Exists(_envSecretsPath))
            {
                return;
            }

            foreach (var rawLine in File.ReadAllLines(_envSecretsPath, Encoding.UTF8))
            {
                var line = rawLine.TrimStart();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                var separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var key = line[..separator].Trim();
                var value = line[(separator + 1)..];
                if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrEmpty(value))
                {
                    _secrets[key] = value;
                }
            }
        }
        catch { /* ignore */ }
    }

    private void SaveEnvSecrets()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_envSecretsPath) ?? ".");
        var lines = _secrets
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal)}");
        File.WriteAllLines(_envSecretsPath, lines, Encoding.UTF8);
    }

    private static async Task WriteJsonAsync<T>(HttpListenerResponse res, int statusCode, T payload, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        await WriteResponseAsync(res, statusCode, "application/json; charset=utf-8", json, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteResponseAsync(HttpListenerResponse res, int statusCode, string contentType, string body, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        res.StatusCode = statusCode;
        res.ContentType = contentType;
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopWorkerAsync().ConfigureAwait(false);
        _httpClient.Dispose();
        _listener.Close();
        _workerLock.Dispose();
    }

    private sealed record ActiveAccountWorker(AccountConfiguration Account, CancellationTokenSource Cts, Task Task);
    private sealed record SingleAccountRequest(AccountConfiguration Account, IReadOnlyList<AccountConfiguration>? Accounts, string? Secret);
    private sealed record SingleAccountStopRequest(string AccountId, IReadOnlyList<AccountConfiguration>? Accounts);
    private sealed record SyncRequest(IReadOnlyList<AccountConfiguration> Accounts, Dictionary<string, string>? Secrets);
    private sealed record ApplyRequest(IReadOnlyList<AccountConfiguration> Accounts);
    private sealed record SecretRequest(string EnvName, string Password);
    private sealed record CloudUrlRequest(string CloudUrl);
    private sealed record OperationResult(bool Ok, string Message);
    private sealed record ResourceMetrics(double CpuPercent, double WorkingSetMiB, double PrivateMiB, int Threads);
    private sealed record WorkerStatus(bool Reachable, bool Running, int? Pid, string Logs, string? Error, Dictionary<string, string>? AccountStates, ResourceMetrics? Resources);
}
