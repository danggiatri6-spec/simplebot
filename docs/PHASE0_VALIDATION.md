# Phase 0: Technical Validation Plan

## Objective

Prove that the selected headless protocol stack builds on Linux x64 and ARM64, can connect one authorized test account to Second Life, exchange basic IM, handle allowlisted teleport offers, and recover cleanly from transient disconnects.

## Current status (2026-12-06)

| Work package | Status | Evidence / remaining work |
|---|---|---|
| P0-01 Dependency/API/license audit | In progress | BSD-3-Clause and LibreMetaverse v3.5.0 audited; login, IM and teleport-lure APIs mapped; exact package pinned. ARM64/native dependency compatibility remains unverified. |
| P0-02 Build matrix | Partially passed | GitHub Actions Linux x64 restore, Release build and tests pass. linux-arm64 publish/run remains. |
| P0-03 Single-account login | Not run | Requires a newly rotated dedicated test-account password supplied through deployment secrets. |
| P0-04 Instant messages | Adapter implemented; live test pending | Receive/send API mapped and adapter compiles. Controlled live-grid IM exchange and rate-limit verification remain. |
| P0-05 Host teleport offer | Policy implemented; live test pending | Fail-closed host UUID allowlist and offer response adapter compile. Real host offer/accept and unauthorized-offer test remain. |
| P0-06 Recovery and soak | Not run | Reconnect behavior, duplicate-handler checks and 24-hour soak remain. |

## Non-goals

- Production multi-account rollout.
- Web dashboard or public API.
- AI provider integration.
- Autonomous avatar tracking/teleporting without a verified supported mechanism.
- Guarantee of 24/7 availability on free hosting.

## Work packages

### P0-01: Dependency and license audit

- Verify the upstream LibreMetaverse repository, license, maintenance activity, target frameworks and package/distribution method.
- Inspect current login, logout, IM, teleport-offer and region event APIs.
- Confirm Linux ARM64 compatibility and native dependency requirements.
- Pin an exact version/commit only after the audit.
- Exit: documented API mapping and no unresolved license/architecture blocker.

### P0-02: Build matrix

- Restore/build/test on Linux x64.
- Publish for linux-arm64.
- Run CI tests without Grid credentials or external network access.
- Exit: clean build with warnings treated as errors.

### P0-03: Single-account login

- Use a dedicated test account and confirm current Scripted Agent requirements.
- Inject credentials via local secret/environment mechanism only.
- Connect to the production Grid only with explicit account-owner authorization.
- Record sanitized success/failure categories.
- Exit: successful login and graceful logout.

### P0-04: Instant messages

- Receive an IM from an authorized test partner.
- Send a bounded test reply.
- Verify sender UUID, message type and event ordering.
- Apply per-account and global rate limits and do-not-contact policy.
- Exit: controlled receive/send test succeeds.

### P0-05: Host teleport offer

- Configure an explicit host Avatar UUID allowlist.
- Receive an offer from that host and accept only when policy allows.
- Verify teleport completion and resulting region/session state.
- Confirm offers from non-allowlisted senders are not accepted.
- Exit: allowlisted acceptance succeeds; unauthorized acceptance is impossible by default.

### P0-06: Recovery and soak

- Test graceful stop, transient network loss, disconnect and reconnect.
- Ensure reconnect does not accumulate duplicate event handlers.
- Run a 24-hour single-account soak where permitted.
- Exit: documented result, no crash loop, credential leakage or unbounded memory growth.

## Acceptance gate

Phase 0 is complete only after P0-01 through P0-05 pass and P0-06 has a documented result. Live Grid tests must be manually enabled and excluded from normal CI.
