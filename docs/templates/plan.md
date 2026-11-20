# Implementation plan — <ID and slug>

## Grounding
Spec link; SRS IDs; relevant ADRs; current implementation references inspected.

## Design choice
Minimal approach, alternatives rejected and reasons, project layers and files impacted.

## Contract + security
API/OpenAPI/error model; claims, roles, tenant ownership, auth negative paths.

## Data migration
Schema change? Generated migration review, backward compatibility, safe deployment/rollback. Inspect the live startup migration path and ADR-003's unresolved policy before any runtime or data change.

## Test design
Unit, HTTP integration, database integration, contract, failure/security tests; required infrastructure and isolated data. Define commands.

## Execution order and risks
Key dependencies, rollout order, unknowns/blockers, evidence that completes the change. No unrelated features.
