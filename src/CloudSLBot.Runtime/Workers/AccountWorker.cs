using System.Diagnostics;
using System.Threading.Channels;
using CloudSLBot.Core.Sessions;
using CloudSLBot.Runtime.Configuration;

namespace CloudSLBot.Runtime.Workers;

/// <summary>
/// Runs one account with isolated sessions. A failed connection is recreated with
/// bounded exponential backoff; event callbacks only enqueue work and never use async-void.
/// </summary>
public sealed class AccountWorker(
    AccountConfiguration configuration,
    Func<IGridSession> sessionFactory,
    Action<string> log,
    Func<string, string?>? getEnvironmentVariable = null)
{
    private static readonly TimeSpan HealthCheckInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StableConnectionWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan InitialRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessionFactory);
        ArgumentNullException.ThrowIfNull(log);

        var readEnv = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        var password = readEnv(configuration.PasswordEnvironmentVariable);
        if (string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException(
                $"Required secret environment variable '{configuration.PasswordEnvironmentVariable}' is not set.");
        }

        var allowedHosts = configuration.AllowedHostAvatarIds.Select(Guid.Parse).ToArray();
        var teleportPolicy = new TeleportOfferPolicy(allowedHosts);
        var retryAttempt = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var connectedAt = Stopwatch.GetTimestamp();
            try
            {
                await RunSessionAsync(password, teleportPolicy, cancellationToken).ConfigureAwait(false);
                if (!cancellationToken.IsCancellationRequested)
                {
                    throw new IOException("Grid session ended unexpectedly.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                if (Stopwatch.GetElapsedTime(connectedAt) >= StableConnectionWindow)
                {
                    retryAttempt = 0;
                }

                retryAttempt++;
                var delay = CalculateRetryDelay(retryAttempt, InitialRetryDelay, MaximumRetryDelay);
                var detail = exception is InvalidOperationException or IOException
                    ? $"{exception.GetType().Name}: {exception.Message}"
                    : exception.GetType().Name;
                log($"[{configuration.AccountId}] session ended ({detail}); retry {retryAttempt} in {delay.TotalSeconds:F0}s.");

                try
                {
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    public static TimeSpan CalculateRetryDelay(
        int attempt,
        TimeSpan initialDelay,
        TimeSpan maximumDelay,
        double jitter = 0.2)
    {
        if (attempt < 1) throw new ArgumentOutOfRangeException(nameof(attempt));
        if (initialDelay <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(initialDelay));
        if (maximumDelay < initialDelay) throw new ArgumentOutOfRangeException(nameof(maximumDelay));
        if (jitter is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(jitter));

        var exponent = Math.Min(attempt - 1, 30);
        var baseMilliseconds = Math.Min(
            maximumDelay.TotalMilliseconds,
            initialDelay.TotalMilliseconds * Math.Pow(2, exponent));
        var factor = jitter == 0 ? 1 : 1 - jitter + (Random.Shared.NextDouble() * jitter * 2);
        return TimeSpan.FromMilliseconds(Math.Min(maximumDelay.TotalMilliseconds, baseMilliseconds * factor));
    }

    private async Task RunSessionAsync(
        string password,
        TeleportOfferPolicy teleportPolicy,
        CancellationToken cancellationToken)
    {
        var session = sessionFactory();
        var teleportQueue = Channel.CreateBounded<TeleportOfferReceivedEventArgs>(
            new BoundedChannelOptions(64)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });

        EventHandler<TeleportOfferReceivedEventArgs> teleportHandler = (_, args) =>
        {
            if (!teleportQueue.Writer.TryWrite(args))
            {
                // Fail closed: never accept an offer that could not be queued for policy evaluation.
                log($"[{configuration.AccountId}] teleport queue full; offer was not accepted.");
            }
        };
        EventHandler<InstantMessageReceivedEventArgs>? instantMessageHandler = null;

        session.TeleportOfferReceived += teleportHandler;
        if (configuration.EnableInstantMessageNotifications)
        {
            instantMessageHandler = (_, _) =>
                log($"[{configuration.AccountId}] received an instant message.");
            session.InstantMessageReceived += instantMessageHandler;
        }

        var teleportConsumer = ProcessTeleportOffersAsync(
            session, teleportQueue.Reader, teleportPolicy, cancellationToken);

        try
        {
            await session.ConnectAsync(
                new GridLoginCredentials(configuration.FirstName, configuration.LastName, password),
                cancellationToken).ConfigureAwait(false);

            if (!session.IsConnected)
            {
                throw new IOException("Grid login completed but the session is not connected.");
            }

            log($"[{configuration.AccountId}] connected.");
            using var timer = new PeriodicTimer(HealthCheckInterval);
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                if (!session.IsConnected)
                {
                    throw new IOException("Grid session disconnected.");
                }
            }
        }
        finally
        {
            session.TeleportOfferReceived -= teleportHandler;
            if (instantMessageHandler is not null)
            {
                session.InstantMessageReceived -= instantMessageHandler;
            }

            teleportQueue.Writer.TryComplete();
            try
            {
                await teleportConsumer.ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    await session.DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    log($"[{configuration.AccountId}] disconnect cleanup failed: {exception.GetType().Name}.");
                }

                try
                {
                    await session.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    log($"[{configuration.AccountId}] session disposal failed: {exception.GetType().Name}.");
                }
            }
        }

        async Task ProcessTeleportOffersAsync(
            IGridSession activeSession,
            ChannelReader<TeleportOfferReceivedEventArgs> reader,
            TeleportOfferPolicy policy,
            CancellationToken token)
        {
            await foreach (var offer in reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                var accept = policy.ShouldAccept(offer.SenderId);
                try
                {
                    await activeSession.RespondToTeleportOfferAsync(offer.OfferId, accept, token)
                        .ConfigureAwait(false);
                    log(accept
                        ? $"[{configuration.AccountId}] accepted an allowlisted host teleport offer."
                        : $"[{configuration.AccountId}] declined a non-allowlisted teleport offer.");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    log($"[{configuration.AccountId}] teleport offer response failed: {exception.GetType().Name}.");
                }
            }
        }
    }
}
