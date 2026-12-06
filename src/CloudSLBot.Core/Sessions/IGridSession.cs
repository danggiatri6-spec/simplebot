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

public sealed class InstantMessageReceivedEventArgs(Guid senderId, string message) : EventArgs
{
    public Guid SenderId { get; } = senderId;
    public string Message { get; } = message;
}

public sealed class TeleportOfferReceivedEventArgs(Guid offerId, Guid senderId) : EventArgs
{
    public Guid OfferId { get; } = offerId;
    public Guid SenderId { get; } = senderId;
}
