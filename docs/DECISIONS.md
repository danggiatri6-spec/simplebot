# Architecture Decision Records

## ADR-001: Headless protocol runtime
Status: Accepted
Decision: No Viewer or graphical desktop. All Grid interaction is isolated behind IGridSession.
Rationale: Lowest practical resource footprint and cloud portability.

## ADR-002: One worker per account
Status: Accepted
Decision: Each account has an isolated worker/session supervised by one runtime process.
Rationale: Fault containment and independent reconnect/policy enforcement.

## ADR-003: LibreMetaverse adapter
Status: Provisional
Decision: Evaluate LibreMetaverse in Phase 0; do not assume every current Grid feature is supported.
Rationale: Existing C# virtual-world protocol implementation; verify compatibility, maintenance and ARM64 support before pinning.

## ADR-004: Host teleport offer first
Status: Accepted
Decision: Start with allowlisted teleport-offer acceptance. Autonomous avatar tracking is not a v1 guarantee.
Rationale: Explicit offers are a user-authorized, testable flow.
