# Minimal Bot Deployment Profile

Cloud SLBot's default profile is intentionally protocol-only and headless.

## Enabled by default

- One lightweight asynchronous worker and one LibreMetaverse GridClient per account.
- Login and keep the protocol session alive.
- Handle teleport offers using the configured host UUID allowlist. An empty allowlist rejects all offers.
- Log connection state and sanitized operational errors only.

## Disabled by default

- Ordinary instant-message notifications and message-body processing.
- Viewer, GUI, browser, Chromium, rendering, media, and desktop automation.
- Per-account operating-system processes. Accounts share one .NET runtime process; each still has an independent GridClient/session.

Set `enableInstantMessageNotifications` to `true` for an account only when that feature is needed. The default is `false`.

## Sharding

The runtime supports deterministic account sharding:

- `SLBOT_SHARD_COUNT`: number of worker processes/containers.
- `SLBOT_SHARD_INDEX`: zero-based shard index.

For example, two containers can use count=2 and indices 0 and 1, each loading the same account configuration and secret set. Do not run duplicate shards with the same index, or accounts will log in twice.

## Resource validation gate

A small VM's nominal CPU/RAM figures do not establish how many sessions it can sustain. LibreMetaverse and the grid protocol maintain per-session networking and state. The 20+ account target is accepted only after a staged soak test (1, 5, 10, 20, then 25 accounts) records:

- Resident memory and memory growth over at least 24 hours.
- CPU average and peak.
- Network throughput and reconnect frequency.
- Successful login rate, session stability, and graceful shutdown.
- Grid-side throttling or policy responses.

Do not disable protocol keepalives or lower protocol timing intervals to chase density. Keep normal grid-compliant behavior. Never share one GridClient across different avatars.

## Strict zero-cost deployment

Google Cloud's Always Free e2-micro is useful for CI/control-plane experiments, but its shared CPU and approximately 1 GB RAM are not a credible, validated capacity claim for 20+ concurrent grid sessions. Do not deploy 20 accounts there until the soak test passes. Configure billing budgets/alerts and ensure no paid resources are provisioned; a budget alert alone is not a hard spending cap.

No hosting provider can be described as guaranteed free and uninterrupted without validating its current quota, availability, and reclaim policy. If no free host passes the 20+ soak test, use an always-on device already owned by the operator as the worker host and keep cloud services limited to optional management.

## Runtime resource diagnostics

The runtime emits one process-level snapshot every 60 seconds:

- CPU percentage normalized to the runtime's available processor count.
- Working-set, private, and managed-heap memory.
- Process thread count and ThreadPool worker/I/O utilization.
- Gen 0/1/2 collection counters.

Sampling does not force garbage collection and does not inspect or log credentials, chat contents, or per-avatar protocol payloads. Keep the default one-minute interval for low-resource hosts. Use these snapshots together with host/container metrics during the staged soak test; a single memory sample is not a capacity result. `scripts/analyze-container-samples.py` summarizes collected Docker CSV data with average/P95/maximum CPU, maximum memory, PID count, cumulative network counters, and optional rough memory-per-configured-account context. It explicitly does not infer grid-side session health from resource metrics. The deployment compose profile sends SIGTERM and allows 45 seconds for workers to stop cleanly. The runtime maps SIGTERM and Ctrl+C to the same cancellation path.

The chiseled production image intentionally has no shell, curl, or wget, and the bot exposes no HTTP port. A shell-based Docker `HEALTHCHECK` would therefore be invalid; process restart policy is configured, but it cannot detect a stalled protocol session. Use the runtime diagnostics, reconnect logs, and the container sampling script for operational monitoring.
