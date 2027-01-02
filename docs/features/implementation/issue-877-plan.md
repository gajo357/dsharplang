# Implementation plan for #877

[Issue #877](https://github.com/gajo357/dsharplang/issues/877) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). Verified base
`ec2dc3dbe718375b47c29b50c8bc2b35c885f45e` contains the
[observation contract](issue-875-schedule-driver.md) and its prerequisites,
including the [checked live commit](issue-873-plan.md).

## Scope and steps

1. Add an internal factory to the owning SQLite intake for an already
   registered schedule in a ready host. Give the driver the intake clock
   and the fixed checked binding. An explicitly serialized embedding owns
   begin, end and step calls.
2. Keep one pending recovery or live cutoff and at most one incomplete scan.
   Use the existing bound scans and conditional commits. Resume on a
   subsequent step, reread after an unsuccessful attempt, and discard
   in-memory work on loss of observation or binding.
3. Prove the behavior through a checked host and real SQLite tests. Update
   implementation status with tested behavior.

Files include the driver and intake under `src/DSharp.Runtime.Sqlite/`,
the bound scan metadata in `ActorSqliteScheduleStore.Bindings.cs`, and a
new suite under `tests/sqlite-features/`. No public decision is necessary.
Continuous replacement orchestration, production continuity signals, automatic
wakes, schema, compiler emission and closure of #70 remain separate.

| Acceptance | Evidence |
| --- | --- |
| Fixed recovery and live cutoffs with bounded continuation | Move a fake clock between single-unit steps for each missed policy, then drain two-occurrence live prefixes with an intervening clock change. |
| Observation loss and clock rollback | Compare delayed wakes against loss and restart, including the first live instant after a backward reading. |
| Retry, cancellation and binding fences | Advance persisted progress from a competing scan, cancel an incomplete scan, fail an insertion, and throw after commit. Reopen SQLite and check occurrence and queue identities, progress and discards. End observation on binding or readiness loss. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite tests, `bash scripts/verify-sqlite.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`.
Record actual results and hosted evidence in the draft.

Pinned bootstrap, locked SQLite restore and all seven focused Release SQLite
cases passed. The pending interval survived cancellation, a stale snapshot
and an unacknowledged write in the focused suite. The draft records the
complete verification results.
