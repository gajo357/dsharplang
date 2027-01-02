# Implementation plan for issue #881

[Issue #881](https://github.com/gajo357/dsharplang/issues/881) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`912bbb9c23484d5bca67fcc80081d5ffef7ed994`. It includes the
[checked removal transaction](issue-865-plan.md),
[observation contract](issue-875-schedule-driver.md) and
[observed replacement handoff](issue-879-plan.md).

## Scope and steps

1. Add an internal deactivation request to the owning SQLite schedule driver.
   Require explicit observation and a ready host. Use one UTC reading from
   the injected clock as the abandonment boundary.
2. Use the existing checked removal transaction on the driver's frozen
   schedule and retry binding. End observation and drop pending work on
   success. A reading before committed progress defers removal. On write
   failure, reread on the next step before continuing the pending interval.
3. Add feature cases against a real checked host and SQLite store. Record
   precisely the verified behavior in implementation status.

Changes are limited to `ActorSqliteScheduleDriver.cs`, new SQLite feature
tests and implementation status. There are no unresolved public decisions
in this slice. Standalone removal, production continuity, wakes, schema and
public registration remain outside scope.

| Acceptance | SQLite verification |
| --- | --- |
| Committed progress and retirement | Try a backward clock reading before retiring at a valid precise UTC instant while a live scan is pending. Reopen to verify the stored cutoff, discarded count, retained queue identity and stale-scan fence. |
| Cancellation and rollback | Cancel a request and fail a retirement write while a replacement is ready. Verify the old binding and progress remain and the same bounded interval can continue. |
| Acknowledgement loss | Lose the response after removal while a replacement is ready. Verify the next step detects the missing binding and ends observation without committing an occurrence. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite driver cases,
`bash scripts/verify-sqlite.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record actual local and hosted results.

Pinned bootstrap, locked SQLite restore and documentation validation passed.
The focused Release run passed all 13 cases across driver, observed handoff
and observed deactivation, including three new deactivation cases. The draft
records full local and hosted results for its head.
