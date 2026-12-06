# Single-account live acceptance runbook

This is the first live-grid gate for Cloud SLBot. Run it with **one test avatar only**.
It is an operator-executed procedure: the project maintainers do not need, and must
never receive, the avatar password or cloud credentials.

A successful offline preflight proves only that the manifest is structurally valid
and referenced password environment variables are non-empty. It does not prove
that credentials are correct, that the grid accepts the login, or that a session
will remain connected.

## 0. Safety and prerequisites

- Use a test account you control and are permitted to automate.
- Keep `deployment/.env` and `config/accounts.json` local to the host; never commit
  or paste them into issues, chat, CI logs, or support requests.
- Put the password only in the environment variable named by the account manifest.
  Do not put a password in JSON, shell command arguments, or source control.
- Ensure `deployment/.env` has mode `0600` and the Compose service is configured
  for exactly one account and shard `1/1`.
- Confirm that no other host or container is running the same account.
- Do not enable paid cloud resources or paid overage for a zero-cost trial.

From the repository root:

```bash
chmod 600 deployment/.env
```

## 1. Offline configuration gate

```bash
docker compose --env-file deployment/.env -f deployment/docker-compose.yml \
  run --rm --no-deps slbot --validate-config /app/config/accounts.json
```

Expected result: exit code `0` and a message stating that the configuration is
valid and no grid sessions were started. If it exits non-zero, fix the manifest
or missing environment variable before proceeding. The validator prints missing
variable **names**, never their values.

Check that the selected shard contains exactly one account. The normal startup
log reports the assigned worker count and shard. If it reports zero or more than
one, stop and correct the manifest/shard settings before login.

## 2. Start and observe the single worker

```bash
docker compose --env-file deployment/.env -f deployment/docker-compose.yml up -d --build
docker compose --env-file deployment/.env -f deployment/docker-compose.yml ps
docker compose --env-file deployment/.env -f deployment/docker-compose.yml logs -f --tail=100 slbot
```

Observe the process from startup through a confirmed successful grid login.
Use the actual runtime connection-state messages; do not treat container
`Up`, a successful image build, or the configuration preflight as proof of
grid login. Check for repeated login failures, immediate disconnects, throttling,
or repeated reconnect cycles.

After confirming a stable session, leave it running for an initial 30-minute
smoke period. Confirm that the worker remains active and that runtime diagnostic
snapshots continue to appear at their configured one-minute cadence.

When sharing diagnostics, inspect and redact them locally first. Never share
passwords, environment dumps, full account manifests, private avatar data, or
unredacted logs.

## 3. Reconnect observation

Observe normal worker behavior over the smoke period. If the grid disconnects
the session, verify that the worker attempts a bounded-backoff reconnect and
eventually either reconnects or reports a clear operational failure. Do not
intentionally disrupt a production avatar or manipulate protocol keepalives
to force a test. A controlled network interruption is optional and should be
performed only on an isolated test host/account.

Record timestamps and sanitized outcomes: login success/failure, disconnect
reason category if available, reconnect attempts, time to recover, and whether
the session stayed stable. Do not record credentials or message contents.

## 4. Graceful stop gate

In another terminal, run:

```bash
docker compose --env-file deployment/.env -f deployment/docker-compose.yml stop --timeout 45
docker compose --env-file deployment/.env -f deployment/docker-compose.yml ps -a
```

Confirm the container exits cleanly within the 45-second grace period and that
the runtime reports workers stopped. A forced kill, timeout, or repeated shutdown
exception is a failed gate to investigate before adding accounts.

To start the test worker again after a successful stop:

```bash
docker compose --env-file deployment/.env -f deployment/docker-compose.yml up -d
```

## 5. Capture a short resource baseline

Start the worker, then collect a short sample (five minutes, one-minute interval):

```bash
CONTAINER_ID=$(docker compose --env-file deployment/.env -f deployment/docker-compose.yml ps -q slbot)
bash scripts/collect-container-samples.sh "$CONTAINER_ID" 5 60 single-account-smoke.csv
python3 scripts/analyze-container-samples.py single-account-smoke.csv --accounts 1 --output single-account-smoke-report.md
```

Keep the CSV, Markdown report, sanitized logs, image tag/commit, host architecture,
and shard settings together. The memory-per-account number is a rough division,
not an isolated measurement of the avatar session. Network I/O values are
cumulative Docker counters, not throughput rates.

## 6. Acceptance decision

The one-account gate passes only when all of these are true:

- Offline configuration validation exits successfully.
- Exactly one intended worker is assigned to this shard.
- A real grid login is observed and the session remains stable for the 30-minute
  smoke period, with no unexplained reconnect loop or grid throttling.
- Runtime diagnostics continue to be emitted.
- SIGTERM shutdown completes within 45 seconds without forced termination.
- Resource samples and a sanitized operator note are saved.

If any item fails, keep the rollout at one account and fix the cause first.
After passing this gate, run a longer one-account soak (at least 24 hours) before
moving to 5 accounts. Repeat the same evidence-based gate at 5, 10, 20, and 25
accounts. No capacity level is accepted from CI results or theoretical estimates
alone.

## Operator record

Record only non-secret operational facts:

- Date/time window (UTC):
- Repository commit and image architecture:
- Host CPU/RAM and OS:
- Shard count/index:
- Login observed (yes/no):
- Stable smoke duration:
- Reconnect events and recovery outcome:
- SIGTERM shutdown duration/result:
- Resource report filename:
- Pass/fail and follow-up:
