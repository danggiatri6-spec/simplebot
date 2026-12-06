using System.Collections.Concurrent;
using CloudSLBot.Core.Sessions;
using LibreMetaverse;

namespace CloudSLBot.Protocol.LibreMetaverse;

/// <summary>
/// Headless Second Life/OpenSimulator session backed by LibreMetaverse.
/// One instance must be created per account; credentials are never logged.
/// </summary>
public sealed class LibreMetaverseGridSession : IGridSession
{
    private readonly GridClient _client = new();
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly ConcurrentDictionary<Guid, Guid> _teleportOffers = new();
    private readonly bool _enableInstantMessageNotifications;
    private volatile bool _disposed;

    public LibreMetaverseGridSession(bool enableInstantMessageNotifications = false)
    {
        _enableInstantMessageNotifications = enableInstantMessageNotifications;
        _client.Self.IM += OnInstantMessage;
    }

    public bool IsConnected => _client.Network.LoginResponseData is not null
        && _client.Network.CurrentSim is not null;

    public event EventHandler<InstantMessageReceivedEventArgs>? InstantMessageReceived;
    public event EventHandler<TeleportOfferReceivedEventArgs>? TeleportOfferReceived;

    public async Task ConnectAsync(GridLoginCredentials credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (string.IsNullOrWhiteSpace(credentials.FirstName)
            || string.IsNullOrWhiteSpace(credentials.LastName)
            || string.IsNullOrEmpty(credentials.Password))
        {
            throw new ArgumentException("A first name, last name, and password are required.", nameof(credentials));
        }

        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsConnected)
            {
                throw new InvalidOperationException("This grid session is already connected.");
            }

            var login = _client.Network.DefaultLoginParams(
                credentials.FirstName,
                credentials.LastName,
                credentials.Password,
                "CloudSLBot",
                "0.1.0");
            login.AgreeToTos = true;
            login.ReadCritical = true;

            var succeeded = await _client.Network.LoginAsync(login, cancellationToken).ConfigureAwait(false);
            if (!succeeded)
            {
                var reason = string.IsNullOrWhiteSpace(_client.Network.LoginErrorKey)
                    ? _client.Network.LoginMessage
                    : $"{_client.Network.LoginErrorKey}: {_client.Network.LoginMessage}";
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(reason)
                        ? "Second Life grid login failed. Check the account and grid status."
                        : $"Second Life grid login failed ({reason.Trim()}).");
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsConnected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _client.Network.Logout();
            }

            _teleportOffers.Clear();
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public Task SendInstantMessageAsync(Guid recipientId, string message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsConnected)
        {
            throw new InvalidOperationException("Cannot send an instant message while disconnected.");
        }

        if (recipientId == Guid.Empty)
        {
            throw new ArgumentException("Recipient UUID cannot be empty.", nameof(recipientId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        _client.Self.InstantMessage(new UUID(recipientId.ToString()), message);
        return Task.CompletedTask;
    }

    public Task RespondToTeleportOfferAsync(Guid offerId, bool accept, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsConnected)
        {
            throw new InvalidOperationException("Cannot respond to a teleport offer while disconnected.");
        }

        if (!_teleportOffers.TryRemove(offerId, out var senderId))
        {
            throw new KeyNotFoundException("The teleport offer is unknown or has already been handled.");
        }

        _client.Self.TeleportLureRespond(
            new UUID(senderId.ToString()),
            new UUID(offerId.ToString()),
            accept);
        return Task.CompletedTask;
    }

    private void OnInstantMessage(object? sender, InstantMessageEventArgs args)
    {
        var message = args.IM;
        if (message.FromAgentID == _client.Self.AgentID)
        {
            return;
        }

        if (message.Dialog is InstantMessageDialog.RequestTeleport or InstantMessageDialog.RequestLure)
        {
            var offerId = Guid.Parse(message.IMSessionID.ToString());
            var senderId = Guid.Parse(message.FromAgentID.ToString());
            _teleportOffers[offerId] = senderId;
            TeleportOfferReceived?.Invoke(
                this,
                new TeleportOfferReceivedEventArgs(offerId, senderId));
            return;
        }

        if (_enableInstantMessageNotifications
            && message.Dialog == InstantMessageDialog.MessageFromAgent)
        {
            InstantMessageReceived?.Invoke(
                this,
                new InstantMessageReceivedEventArgs(
                    Guid.Parse(message.FromAgentID.ToString()),
                    message.Message ?? string.Empty));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            if (IsConnected)
            {
                _client.Network.Logout();
            }

            _client.Self.IM -= OnInstantMessage;
            await _client.DisposeAsync().ConfigureAwait(false);
            _teleportOffers.Clear();
            _disposed = true;
        }
        finally
        {
            // Keep the small semaphore alive: concurrent idempotent DisposeAsync calls may
            // already be waiting on it, and disposing it here can race their Release().
            _lifecycle.Release();
        }
    }
}
