using System.Runtime.InteropServices;
using CloudSLBot.Protocol.LibreMetaverse;
using CloudSLBot.Runtime.Configuration;
using CloudSLBot.Runtime.ControlPlane;
using CloudSLBot.Runtime.Diagnostics;
using CloudSLBot.Runtime.Workers;

if (args.Length > 0 && (args[0] == "--dashboard" || args[0] == "--agent"))
{
    var isDashboard = args[0] == "--dashboard";
    return await ControlPlaneServer.RunFromArgsAsync(isDashboard, args[1..]);
}

if (args.Length == 0
    && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SLBOT_CONFIG_PATH"))
    && !File.Exists("config/accounts.json"))
{
    return await ControlPlaneServer.RunFromArgsAsync(true, ["--open"]);
}

var validateConfigurationOnly = args.Length > 0 && args[0] == "--validate-config";
var configPath = validateConfigurationOnly
    ? args.Length > 1 ? args[1] : Environment.GetEnvironmentVariable("SLBOT_CONFIG_PATH") ?? "config/accounts.json"
    : args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("SLBOT_CONFIG_PATH") ?? "config/accounts.json";

if (!File.Exists(configPath))
{
    Console.Error.WriteLine($"Configuration file not found: {configPath}");
    Console.Error.WriteLine("Copy config/accounts.example.json to config/accounts.json and set each password environment variable.");
    return 2;
}

if (!int.TryParse(Environment.GetEnvironmentVariable("SLBOT_SHARD_COUNT") ?? "1", out var shardCount)
    || shardCount < 1)
{
    Console.Error.WriteLine("SLBOT_SHARD_COUNT must be a positive integer.");
    return 2;
}

if (!int.TryParse(Environment.GetEnvironmentVariable("SLBOT_SHARD_INDEX") ?? "0", out var shardIndex)
    || shardIndex < 0
    || shardIndex >= shardCount)
{
    Console.Error.WriteLine("SLBOT_SHARD_INDEX must be an integer between zero and SLBOT_SHARD_COUNT - 1.");
    return 2;
}

var runnerRole = Environment.GetEnvironmentVariable("SLBOT_RUNNER_ROLE");
if (!string.IsNullOrWhiteSpace(runnerRole)
    && !string.Equals(runnerRole, "local", StringComparison.OrdinalIgnoreCase)
    && !string.Equals(runnerRole, "cloud", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("SLBOT_RUNNER_ROLE must be 'local' or 'cloud' when set.");
    return 2;
}

runnerRole = string.IsNullOrWhiteSpace(runnerRole) ? null : runnerRole.Trim().ToLowerInvariant();

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

// Docker sends SIGTERM on stop. Convert it into the same cancellation path as Ctrl+C.
using var sigtermRegistration = OperatingSystem.IsWindows()
    ? null
    : PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        cancellation.Cancel();
    });

RuntimeConfiguration configuration;
try
{
    configuration = await RuntimeConfiguration.LoadAsync(configPath, cancellation.Token);
}
catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException or InvalidDataException)
{
    Console.Error.WriteLine($"Configuration error: {exception.Message}");
    return 2;
}

if (validateConfigurationOnly)
{
    var missingVariables = configuration.GetMissingPasswordEnvironmentVariables(runnerRole: runnerRole);
    if (missingVariables.Count > 0)
    {
        Console.Error.WriteLine("Missing or empty password environment variable(s): " + string.Join(", ", missingVariables));
        return 2;
    }

    var roleLabel = runnerRole ?? "all";
    Console.WriteLine($"Configuration valid: {configuration.Accounts.Count} account(s) (role={roleLabel}). No grid sessions were started.");
    return 0;
}

var assignedAccounts = configuration.SelectAccounts(runnerRole, shardCount, shardIndex);

Console.WriteLine(
    $"Starting {assignedAccounts.Count} of {configuration.Accounts.Count} account worker(s) " +
    $"on shard {shardIndex + 1}/{shardCount}" +
    (runnerRole is null ? "." : $" (role={runnerRole}).") +
    " Press Ctrl+C to stop.");

using var diagnosticsCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
var diagnosticsTask = RuntimeDiagnostics.RunAsync(
    TimeSpan.FromMinutes(1),
    Console.WriteLine,
    diagnosticsCancellation.Token);

var workers = assignedAccounts.Select(account => RunAccountSafelyAsync(account, cancellation.Token));
await Task.WhenAll(workers);
diagnosticsCancellation.Cancel();

try
{
    await diagnosticsTask;
}
catch (OperationCanceledException) when (diagnosticsCancellation.IsCancellationRequested)
{
    // Expected during graceful shutdown.
}

Console.WriteLine("All account workers stopped.");
return 0;

static async Task RunAccountSafelyAsync(AccountConfiguration account, CancellationToken cancellationToken)
{
    var worker = new AccountWorker(
        account,
        () => new LibreMetaverseGridSession(account.EnableInstantMessageNotifications),
        Console.WriteLine);

    try
    {
        await worker.RunAsync(cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        // Expected during graceful shutdown.
    }
    catch (Exception exception)
    {
        // Configuration/secret errors are isolated to this account and never expose credentials.
        Console.Error.WriteLine($"[{account.AccountId}] worker stopped: {exception.GetType().Name}.");
    }
}
