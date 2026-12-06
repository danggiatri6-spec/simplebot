# Cloud SLBot deployment

## Important capacity and cost boundary

This repository does not claim that any public-cloud free tier can guarantee 20+
Second Life protocol sessions at 24/7 availability. Free-tier quotas, reclamation,
network limits, and account/session resource use vary. Do not enable paid overage
or attach a payment method if the deployment must remain strictly zero-cost.

The runtime supports deterministic account sharding so several independently
managed Linux hosts can share one account manifest without intentionally starting
the same account on every host. Sharding is not a distributed scheduler: keep
the shard count and index stable while a deployment is running, and do not run
two copies of the same shard at once.

## Prepare a host

Requirements: Docker Engine with the Compose plugin, Linux x64 or ARM64, outbound
connectivity to the Second Life grid, and enough memory/CPU for the measured
number of sessions.

From the repository root:

```bash
cp config/accounts.example.json config/accounts.json
cp deployment/.env.example deployment/.env
```

Edit `config/accounts.json` with the intended account names, unique account IDs,
password environment-variable names, and trusted host Avatar UUIDs. Keep real
passwords out of this file.

Edit `deployment/.env` and add each password as an environment entry, for example:

```dotenv
SLBOT_PRIMARY_PASSWORD=replace-with-a-new-secret
SLBOT_SECONDARY_PASSWORD=replace-with-another-secret
SLBOT_SHARD_COUNT=1
SLBOT_SHARD_INDEX=0
```

Protect the env file:

```bash
chmod 600 deployment/.env
```

Never commit either `deployment/.env` or `config/accounts.json`.

Before starting any grid sessions, run an offline preflight that validates the manifest and confirms every referenced password environment variable is populated. It does not log in or open a network session:

```bash
docker compose --env-file deployment/.env -f deployment/docker-compose.yml run --rm --no-deps slbot --validate-config /app/config/accounts.json
```

The preflight reports missing variable names only, never secret values.

## Single-account acceptance gate

Before scaling beyond one avatar, follow [`docs/SINGLE_ACCOUNT_ACCEPTANCE.md`](../docs/SINGLE_ACCOUNT_ACCEPTANCE.md). It covers offline validation, real-login observation, reconnect behavior, SIGTERM shutdown, and a short resource baseline. A successful config preflight or CI run is not evidence of a successful grid login.

## Start one node

```bash
docker compose --env-file deployment/.env -f deployment/docker-compose.yml up -d --build
docker compose --env-file deployment/.env -f deployment/docker-compose.yml logs -f
```

The compose file sets `restart: unless-stopped`, sends SIGTERM on stop, and
allows 45 seconds for graceful shutdown. It also uses a read-only root filesystem,
non-root runtime image, dropped Linux capabilities, PID limit, and bounded log
rotation. It exposes no inbound ports. The chiseled runtime image has no shell or
curl/wget, and the bot intentionally exposes no HTTP listener, so this profile
does not install a misleading shell-based Docker healthcheck. Docker restart
policy handles process exits; it does not detect a logically stalled grid session.
Optional CPU/memory limits are shown commented in the compose file: set them only
after measuring the host and account workload.

## Add nodes with account sharding

For N hosts, set the same `SLBOT_SHARD_COUNT=N` on every host and assign each
host a unique `SLBOT_SHARD_INDEX` from `0` through `N-1`. Each host receives
the same account manifest but should receive only the secrets needed by the
accounts assigned to that shard. All nodes must use the same account IDs and
the same shard count.

Example for two hosts:
- host A: `SLBOT_SHARD_COUNT=2`, `SLBOT_SHARD_INDEX=0`
- host B: `SLBOT_SHARD_COUNT=2`, `SLBOT_SHARD_INDEX=1`

The assignment uses a stable SHA-256-based hash. Changing the shard count can
move accounts between hosts; stop the old shard owners before starting the new
assignment to avoid duplicate logins.

## Resource sampling

From the repository root, start the desired shard and then sample its container:

```bash
CONTAINER_ID=$(docker compose --env-file deployment/.env -f deployment/docker-compose.yml ps -q slbot)
bash scripts/collect-container-samples.sh "$CONTAINER_ID" 1440 60
```

Arguments are container ID/name, duration in minutes (default 1440), and interval
seconds (default 60). The script writes a timestamped CSV in the current directory
and records Docker CPU, memory, network, block I/O, and PID metrics. Summarize a
completed run with `python3 scripts/analyze-container-samples.py samples.csv
--accounts 5 --output report.md`. Keep both files with the matching shard
count/index and runtime logs. Run separate staged trials
for 1, 5, 10, 20, and 25 unique accounts; never duplicate an account across shards.

## 20+ account rollout

Do not assume that 20 sessions fit on a free VM. Start with one test account,
then increase to 5, 10, and 20+ while recording:
- resident memory per process and per session
- CPU utilization and event-loop responsiveness
- network traffic and reconnect frequency
- login failures, throttling, and grid-side disconnects
- stability over at least a 24-hour soak at each meaningful capacity step

Keep the deployment at the last successfully measured capacity. The current
project has not yet passed a live-grid or 20+ account soak test.

## Multi-architecture image

The Dockerfile builds for the architecture selected by Docker BuildKit
(`linux/amd64` or `linux/arm64`). Use a multi-platform builder when publishing
an image manifest for a registry. CI validates both runtime identifiers by
publishing the .NET application for `linux-x64` and `linux-arm64`.

## Graceful shutdown and resource limits

`docker compose stop` sends SIGTERM and waits up to 45 seconds before forced termination. The runtime maps SIGTERM and Ctrl+C to the same cancellation token so account workers can disconnect and dispose their sessions. Increase `stop_grace_period` only if measured shutdowns need longer. CPU and memory limits are deliberately not hard-coded: uncomment and tune `mem_limit`/`cpus` in the compose file only after collecting baseline samples, otherwise an arbitrary cap can cause reconnect loops or OOM kills.

For CPU and memory summaries, use the analyzer's average, P95, and maximum values. Docker network counters are cumulative, not interval rates. The reported memory-per-account figure is only a rough container-memory division, not a direct measurement of an individual session.
