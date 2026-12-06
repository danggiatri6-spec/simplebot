# Cloud SLBot

Headless, protocol-based Second Life bot runtime. The project is independent of all other repositories.

## Selected scope
- Headless protocol mode; no Viewer or graphical rendering.
- 10+ account target, with one isolated worker/session per account.
- First release: multi-account management, web administration, and automation.
- Hybrid AI provider abstraction is planned but optional and disabled by default.
- Host teleport: allowlisted teleport-offer acceptance is the first supported workflow; autonomous avatar tracking is not assumed.

## Phase 0 status
This repository starts with architecture, contracts, CI-safe tests, and a technical validation plan. **No live Grid login or teleport test has been performed yet.**

## Build
Requires .NET 10 SDK.

```bash
dotnet restore CloudSLBot.sln
dotnet build CloudSLBot.sln --configuration Release
dotnet test CloudSLBot.sln --configuration Release
```

See [Phase 0 validation](docs/PHASE0_VALIDATION.md), [architecture](docs/ARCHITECTURE.md), and [test standards](docs/TEST_STANDARDS.md).

Never commit credentials, session tokens, API keys, or personal data.
