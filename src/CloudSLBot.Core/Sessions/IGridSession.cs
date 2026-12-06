namespace CloudSLBot.Core.Sessions;

public interface IGridSession : IAsyncDisposable
{
    bool IsConnected { get; }

    event EventHandler<InstantMessageReceivedEventArgs>? InstantMessageReceived;
    event EventHandler<TeleportOfferReceivedEventArgs>? TeleportOfferReceived;

    Task ConnectAsync(GridLoginCredentials credentials, CancellationToken cancellationToken);
    Task DisconnectAsync(CancellationToken cancellationToken);
    Task SendInstantMessageAsync(Guid recipientId, string message, CancellationToken cancellationToken);
    Task RespondToTeleportOfferAsync(Guid offerId, bool accept, CancellationToken cancellationToken);
}

public sealed record GridLoginCredentials(string FirstName, string LastName, string Password);
public sealed record InstantMessageReceivedEventArgs(Guid SenderId, string Message);
public sealed record TeleportOfferReceivedEventArgs(Guid OfferId, Guid SenderId);
