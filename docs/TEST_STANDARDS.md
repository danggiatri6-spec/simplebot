# Test Standards

## CI-safe tests
- Unit tests use fake IGridSession implementations.
- No credentials, live Grid login, external network, or real message sending in CI.
- Inject clocks, retry delays and session factories for deterministic tests.
- Test all worker lifecycle transitions and cancellation paths.

## Required test cases
1. Account IDs reject null/empty/whitespace values and normalize valid input.
2. A worker fault does not terminate sibling workers.
3. Cancellation stops a worker and releases event subscriptions/resources.
4. Reconnect uses bounded exponential backoff with jitter.
5. Reconnect never registers duplicate event handlers.
6. Teleport offers are accepted only from allowlisted Avatar UUIDs.
7. Non-allowlisted offers are never auto-accepted.
8. Global and per-account message limits are enforced.
9. Logs redact credentials, tokens and private message bodies.
10. Worker concurrency respects configured global and per-account limits.

## Performance tests (Phase 1)
- Simulate 10, 20 and 50 fake sessions.
- Measure idle RSS, CPU, thread count, event queue depth and reconnect-storm behavior.
- Do not claim account capacity until measured on the actual target instance.

## Live Grid test safety
- Opt-in only; never run in pull-request CI.
- Dedicated test accounts only.
- Confirm current Scripted Agent policy before testing.
- Human operator present for initial live protocol validation.
- No unsolicited bulk messaging, privacy bypass, or platform-policy circumvention.
