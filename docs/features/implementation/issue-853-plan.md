# Issue #853 — Deactivate durable SQLite schedules without losing queued work

[Issue #853](https://github.com/gajo357/dsharplang/issues/853) is part of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`1fe9625fabf56dd8a1e522180d044f8718a928bd` with the
[revision handoff](issue-851-plan.md) merged. Follow
[DEC-08's removal contract](DEC-08.md#1-proposed-scheduling-contract) and reuse
the [initial definition](issue-847-plan.md) and
[ordinary occurrence commit](issue-849-plan.md).

## Scope and steps

1. Add an internal deactivation operation on the bound SQLite schedule store.
   Take the schedule name, expected active revision and explicit UTC boundary.
   Use the existing immediate transaction to verify the active revision and
   refuse a boundary before committed progress. Retire that identity through
   the supplied boundary using the committed discard total. Delete its active
   row in the same commit. Do not evaluate the abandoned interval, insert work,
   or count it as recovered discards. Existing occurrence and queue rows remain.
2. Reuse the existing occurrence and retirement schema, including the existing
   transactional upgrades for versions 8 and 9. When initializing an inactive
   name in a version 10 file, reject any retired revision for that name and any
   activation before its recorded finalized boundary. A fresh activation starts
   a new interval with zero discards.
3. Change only the internal SQLite schedule store, its feature harness, this
   plan and the implementation status. No public registration, timezone data
   loader, persisted target binding or polling contract is selected here.

| Acceptance | SQLite evidence |
| --- | --- |
| Preserve queued work and abandon unmaterialized work | Reopen after removal, compare prior occurrence keys and invocations, and reject stale recovery and handoff. The old queued task remains claimable normally. |
| Fence name reuse and lifecycle races | Refuse a retired identity, a backwards cutoff and a stale removal against a fresh revision. Race removal with replacement and verify one winner. Check the new activation and its first eligible occurrence without reinterpreting old history. |
| Atomic removal | Verify cancellation and failed delete rollback, including a first schema upgrade. Kill a separate writer before and after commit and reopen to verify active state, retirement, and retained queue work. |

## Verification

Run `bash .github/ai/bootstrap.sh`, documentation and whitespace checks,
the focused Release SQLite feature cases, `bash scripts/verify-sqlite.sh`,
`bash scripts/verify-compiler.sh`, and `bash .github/ai/verify.sh`.
Record the outcomes, including hosted checks on the draft head.

## Initial results

Pinned bootstrap, documentation validation (291 files and 809 local links),
whitespace validation and locked SQLite restore passed. The focused Release
run passed all 13 deactivation and revision handoff tests, including both
separate-process deactivation commit boundaries. The draft PR records
the full local and hosted verification results for the published commit.
