namespace CloudSLBot.Core.Sessions;

/// <summary>
/// Fail-closed policy for incoming teleport offers.
/// An empty allowlist rejects every offer.
/// </summary>
public sealed class TeleportOfferPolicy(IEnumerable<Guid> allowedHostIds)
{
    private readonly HashSet<Guid> _allowedHostIds = allowedHostIds
        .Where(id => id != Guid.Empty)
        .ToHashSet();

    public bool ShouldAccept(Guid senderId) =>
        senderId != Guid.Empty && _allowedHostIds.Contains(senderId);
}
