using CloudSLBot.Core.Sessions;
using CloudSLBot.Runtime.Configuration;

namespace CloudSLBot.Runtime.Workers;

public sealed class AccountWorker(
    AccountConfiguration configuration,
    IGridSession session,
    Action<string> log)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var password = Environment.GetEnvironmentVariable(configuration.PasswordEnvironmentVariable);
        if (string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException(
                $"Required secret environment variable '{configuration.PasswordEnvironmentVariable}' is not set.");
        }

        var allowedHosts = configuration.AllowedHostAvatarIds
            .Select(Guid.Parse)
            .ToArray();
        var teleportPolicy = new TeleportOfferPolicy(allowedHosts);

        if (configuration.EnableInstantMessageNotifications)
        {
            session.InstantMessageReceived += OnInstantMessageReceived;
        }
        session.TeleportOfferReceived += OnTeleportOfferReceived;

        try
        {
            await session.ConnectAsync(
                new GridLoginCredentials(configuration.FirstName, configuration.LastName, password),
                cancellationToken).ConfigureAwait(false);

            log($"[{configuration.AccountId}] connected.");

            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (configuration.EnableInstantMessageNotifications)
            {
                session.InstantMessageReceived -= OnInstantMessageReceived;
            }
            session.TeleportOfferReceived -= OnTeleportOfferReceived;

            try
            {
                await session.DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }

        void OnInstantMessageReceived(object? sender, InstantMessageReceivedEventArgs args)
        {
            // Message bodies and sender identities are intentionally not written to logs.
            log($"[{configuration.AccountId}] received an instant message.");
        }

        async void OnTeleportOfferReceived(object? sender, TeleportOfferReceivedEventArgs args)
        {
            var accept = teleportPolicy.ShouldAccept(args.SenderId);
            try
            {
                await session.RespondToTeleportOfferAsync(args.OfferId, accept, cancellationToken)
                    .ConfigureAwait(false);
                log(accept
                    ? $"[{configuration.AccountId}] accepted an allowlisted host teleport offer."
                    : $"[{configuration.AccountId}] declined a non-allowlisted teleport offer.");
            }
            catch (Exception exception)
            {
                // Event callbacks are async-void by contract; contain every exception here.
                log($"[{configuration.AccountId}] teleport offer response failed: {exception.GetType().Name}.");
            }
        }
    }
}
