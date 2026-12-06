# Cloud SLBot

Headless, protocol-based Second Life bot runtime. The project is independent of all other repositories.

## Selected scope

- Headless protocol mode; no Viewer or graphical rendering.
- 20+ concurrent account target, with one isolated protocol session per account.
- First release: multi-account management, web administration, and automation.
- Hybrid AI provider abstraction is planned but optional and disabled by default.
- Host teleport: only explicitly allowlisted host Avatar UUIDs are accepted; all other teleport offers are declined.

## Current implementation

- LibreMetaverse 3.5.0 is pinned in the protocol adapter.
- Each account worker owns an independent `GridClient` session.
- Runtime loads multi-account configuration from JSON; passwords are referenced by environment-variable name and are never stored in the config file.
- Incoming IM bodies are not written to logs.
- Teleport offer handling is fail-closed: an empty host allowlist rejects every offer.
- Graceful Ctrl+C shutdown is supported.
- Stable SHA-256 account sharding allows multiple runtime nodes to divide a shared account manifest without intentionally running every account on every node.
- Docker deployment hardening and Linux x64/ARM64 publish validation are included.

## Configure

Copy `config/accounts.example.json` to `config/accounts.json`. Set each account's `passwordEnvironmentVariable` to a unique environment variable name and fill in account names and trusted host Avatar UUIDs.

Example environment setup (Linux/macOS):

```bash
export SLBOT_PRIMARY_PASSWORD='use-a-new-secret-here'
export SLBOT_SECONDARY_PASSWORD='use-another-secret-here'
dotnet run --project src/CloudSLBot.Runtime -- config/accounts.json
```

Do not place passwords in JSON, command-line arguments, source control, or chat. Use your deployment platform's secret manager for hosted deployments.

The host UUID list is account-specific. Until a trusted host Avatar UUID is configured, teleport offers are declined.

## Zero-cost deployment and sharding

See [deployment guide](deployment/README.md) and [Docker Compose](deployment/docker-compose.yml). No public free tier is guaranteed to provide 20+ sessions with 24/7 availability. Strict zero-cost deployments must disable paid overage and should use existing user-controlled hardware or genuinely free compute resources. Measure capacity before increasing account count.

Set `SLBOT_SHARD_COUNT` to the total number of nodes and `SLBOT_SHARD_INDEX` to the unique zero-based index for each node. Keep both values consistent across the deployment.

## Build and test

Requires .NET 10 SDK.

```bash
dotnet restore CloudSLBot.sln
dotnet build CloudSLBot.sln --configuration Release
dotnet test CloudSLBot.sln --configuration Release
```

## Phase 0 limitations

CI verifies NuGet restore, compilation, deterministic tests, and runtime-specific publishing for Linux x64 and ARM64. No live Second Life login, IM exchange, teleport invitation, reconnect soak, or 20+ account capacity test has been performed yet. A successful build or publish is not evidence of live-grid connectivity or production readiness.

See [Phase 0 validation](docs/PHASE0_VALIDATION.md), [architecture](docs/ARCHITECTURE.md), [LibreMetaverse API audit](docs/LIBREMETAVERSE_AUDIT.md), [test standards](docs/TEST_STANDARDS.md), and the [deployment guide](deployment/README.md).

Never commit credentials, session tokens, API keys, or personal data.
