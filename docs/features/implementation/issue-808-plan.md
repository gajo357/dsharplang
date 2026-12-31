# Issue #808 · Commit fenced SQLite completion with targeted follow-ups

Base `388452de6a464e0c78f572df78c08c46035e0fe3` on `origin/main`. This
[#68](https://github.com/gajo357/dsharplang/issues/68) child follows the
[DEC-04 atomicity contract](DEC-04.md#atomicity-and-provider-capabilities).
The [reference operation](issue-68-plan.md) supplies exact reuse, rollback and
owner rules. [#776](https://github.com/gajo357/dsharplang/pull/776) introduced
bound SQLite intake, [#778](https://github.com/gajo357/dsharplang/pull/778) the
outcome fence, and [#780](https://github.com/gajo357/dsharplang/pull/780) accepted
retry policy snapshots. The reviewed #10 SQLite setup already enables provider
tests. #69 needs the durable store slice and keeps its own publication scope.

## Implementation

1. Accept a snapshot of the existing internal targeted follow-up records. The
   caller supplies prevalidated canonical requests, pinned implementation IDs
   and stable invocation IDs. Reject unsupported shapes and applications before
   starting the write.
2. In `ActorSqliteTargetedOwnership.Outcomes.cs`, reuse the normal exit and
   ownership transaction. For a live noncancelled owner, stage every follow-up
   before committing the original completion. Cancellation follows the existing
   terminal outcome rule without enqueueing any follow-ups.
3. Reuse SQLite targeted request comparison and admission writes, including the
   configured retry policy for each new target. Exact retained request reuse
   requires the same invocation and selected implementation IDs. Reject identity
   collisions (including the completing invocation) and roll back the whole
   transaction. Reopen and read the winning exit after an uncertain reply.
4. Add real database and subprocess cases under `tests/sqlite-features`. Update
   implementation status and record completed verification here.

| Acceptance | Planned evidence |
| --- | --- |
| Commit eligible work and typed completion together | Reopen, verify exact retained reuse, detached eligible follow-ups and typed completion. |
| Roll back on conflict | Reject a later payload/pin/identity conflict; verify first staged request is absent and its IDs remain reusable. |
| Fence attempts | Reject stale tokens, expiry and self-follow-up; a cancelled owner cannot enqueue. |
| Recover around commit | Kill a separate writer at each commit boundary and reopen. Before commit neither effect is durable; after commit both are present, and replay creates no second work. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh` and
`git diff --check`. Record guard results and hosted status separately.

## Boundaries

This child adds an internal single-file SQLite primitive. Public follow-up
collection, publication fan-out, cross-store effects and broader provider
capability claims remain outside scope. No change to the pinned dependencies,
schema, public contracts or verification rules is needed.

## Results

- Pinned bootstrap, documentation validation and `git diff --check` passed.
- The focused SQLite run passed 11 cases. The standalone SQLite verifier
  passed its locked build, one baseline test and all 114 feature cases.
  Both complete reports passed the existing size and result checks with
  zero skips.
- Real SQLite tests confirmed that the before-commit subprocess death
  left the parent running and the child absent. The after-commit death
  left both records durable, and replay could not create a second child.
- The draft PR records compiler, automation and hosted verification results.
