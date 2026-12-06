# LibreMetaverse Phase 0 API Audit

Audit date: 2026-12-06

## Upstream identity and license

- Upstream: https://github.com/cinderblocks/libremetaverse
- License reported by GitHub repository metadata: BSD-3-Clause.
- Audited release: v3.5.0 (published 2026-11-25).
- The upstream README identifies `LibreMetaverse` as the umbrella client package for bots and clients. The package family is split into client, transport, protocol, assets, structured data, and shared types.
- The upstream README states .NET SDK 8, 9, and 10 are supported, with .NET 10 recommended.

## Verified APIs from upstream source

The upstream `Programs/examples/SimpleBot/SimpleBot.cs` sample demonstrates:

- `new GridClient()`
- `Network.DefaultLoginParams(firstName, lastName, password, channel, version)`
- `await Network.LoginAsync(loginParams, cancellationToken)`
- `Self.IM` for incoming instant-message events
- `Self.InstantMessage(UUID, string)` for sending IMs
- `Network.Logout()` for logout

The upstream source additionally confirms:

- `InstantMessageEventArgs.IM` contains `FromAgentID`, `Dialog`, `IMSessionID`, and `Message`.
- `InstantMessageDialog.RequestTeleport` and `RequestLure` are teleport-lure request dialog values.
- `Self.TeleportLureRespond(requesterID, sessionID, accept)` is the response API.
- `GridClient` implements `IAsyncDisposable` on .NET 8+.

## Implementation decision

- Pin `LibreMetaverse` package to 3.5.0 rather than floating to latest.
- Keep all upstream API usage inside `CloudSLBot.Protocol.LibreMetaverse`.
- Implement one `GridClient` per `IGridSession` / account.
- Map IM sender/session UUIDs to System.Guid at the adapter boundary.
- Expose incoming teleport-lure offers to the Core layer. Authorization/allowlisting must be enforced by the supervisor/policy layer before calling `RespondToTeleportOfferAsync`.
- Only the two lure dialog types are surfaced as teleport offers. Other IM dialogs are ignored by this adapter.
- Credentials are passed directly to LibreMetaverse and are not logged or persisted by this adapter.

## Not yet verified

- NuGet restore/build against the pinned package in this repository CI.
- Successful login against a live Second Life grid.
- Whether all current grid invitation variants are represented by the two surfaced dialog values.
- Real-world logout timing, reconnect behavior, ARM64 runtime behavior, and per-account memory/CPU use.
- 10+ concurrent account soak behavior.

A passing CI build validates compile-time API compatibility only. It does not replace a live-grid test.
