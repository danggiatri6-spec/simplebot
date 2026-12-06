# P0-01: LibreMetaverse Preliminary Audit

Audit date: 2026-12-06
Status: Preliminary; live protocol and ARM64 validation remain open.

## Upstream
- Repository: https://github.com/cinderblocks/libremetaverse
- Description: C# fork of libOpenMetaverse focused on current Second Life/OpenSimulator compatibility, performance, multithreading, memory management and dependency injection.
- Repository reports BSD-3-Clause license.
- Upstream README lists .NET SDK 8.0, 9.0 and 10.0, with .NET 10 recommended.
- Upstream README identifies the `LibreMetaverse` NuGet package as the client package for login, movement, chat, building, inventory, groups and land.
- Upstream includes a SimpleBot example. Its source demonstrates `GridClient`, `Network.LoginAsync`, login progress/disconnect events, `Self.IM`, simulator chat events and InstantMessage sending.

## Preliminary implications
- Keep the adapter in its own project and isolate all upstream types there.
- Use .NET 10 for this repository.
- The upstream sample is useful API evidence, but it is not proof that every operation or current Grid behavior is reliable.
- Do not pin a package version until the NuGet release and matching source tag/commit are verified.
- The example project currently targets net8.0/net9.0 in its project file while the README also recommends net10.0; this discrepancy should be checked against the actual package/release before integration.

## Still unverified
- Successful login to the current Second Life production Grid.
- Exact current API flow for teleport-offer event handling and acceptance.
- Linux ARM64 restore/build/runtime behavior for the selected package and its transitive dependencies.
- Memory/CPU footprint per idle connected account.
- 10+ simultaneous sessions and reconnect-storm behavior.

## Sources
- https://github.com/cinderblocks/libremetaverse
- https://raw.githubusercontent.com/cinderblocks/libremetaverse/master/README.md
- https://raw.githubusercontent.com/cinderblocks/libremetaverse/master/Programs/examples/SimpleBot/SimpleBot.cs
- https://raw.githubusercontent.com/cinderblocks/libremetaverse/master/Programs/examples/SimpleBot/SimpleBot.csproj
