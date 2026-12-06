# Architecture

## Product decisions
- Headless protocol bot; no Viewer, browser automation, desktop session, or rendering stack.
- Independent repository with no runtime dependency on other projects.
- .NET 10 / C# runtime.
- LibreMetaverse is the protocol adapter candidate; production compatibility is a Phase 0 gate, not an assumption.
- One isolated worker/session per account, supervised by a host process.
- First release scope: multi-account management, web administration, and automation.
- Hybrid AI is an optional provider abstraction for a later phase; no model is required for core operation.

## Logical architecture

```text
Web UI (Phase 2) -> ASP.NET Core API -> Account/Policy Store
                                          |
                                    Runtime Supervisor
                                          |
                             isolated BotWorker per account
                                          |
                                   IGridSession
                                          |
                              LibreMetaverse adapter
                                          |
                                       SL Grid
```

## Runtime boundaries
- CloudSLBot.Core: domain contracts and session abstractions.
- CloudSLBot.Runtime: worker lifecycle, supervision, retry/backoff, concurrency.
- CloudSLBot.Protocol.LibreMetaverse: all third-party protocol calls isolated behind IGridSession.
- CloudSLBot.Tests: deterministic unit/contract tests using fakes. Live Grid tests are opt-in only.

## Session isolation
Each worker owns one account session, event subscriptions, cancellation token and reconnect state. A worker fault must not terminate sibling workers. The supervisor enforces per-account and global concurrency limits.

## Host teleport
First implementation target is accepting teleport offers only from explicitly allowlisted host Avatar UUIDs. Unknown senders are never auto-accepted. Autonomous avatar location tracking or teleporting is a separate feasibility item and must not be represented as guaranteed protocol capability.

## Security and policy
- Never store plaintext credentials in source control or logs.
- Inject secrets at runtime; encrypted persistence is required before production account storage.
- Redact credentials, session tokens and private message bodies from logs by default.
- Protect admin APIs with authentication and TLS before public exposure.
- Respect current Linden Lab scripted-agent, privacy, messaging and account policies.
