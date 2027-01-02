# Implementation plan for #873

[Issue #873](https://github.com/gajo357/dsharplang/issues/873) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). Verified base is
`61caede40ead3f84e3af91a1f471c23ae8138fa6`, with the
[checked occurrence transaction](issue-861-plan.md),
[recovery-to-live contract](issue-869-schedule-due-and-missed.md) and
[bounded live selector](issue-871-plan.md) merged.

## Scope and steps

1. Add an internal ready-host intake entry for a fixed UTC live cutoff and
   explicit positive batch limit. Reuse the recovery snapshot read for the
   active definition, progress, discards and exact frozen queue binding.
2. Advance the existing pure selector a bounded number of steps at a time.
   A completed prefix carries no caller-supplied invocation data. Commit it
   through the same conditional SQLite transaction as bound recovery, preserving
   the existing discard total and using ordinary targeted acceptance.
3. Add real SQLite tests for the checked boundary, stale and failed writes,
   restart and normal queue retry. Update the implementation status with
   the behavior tested.

Implementation touches `ActorSqliteTargetedIntake` and the schedule binding,
occurrence and revision partials under `src/DSharp.Runtime.Sqlite/`, plus the
new `tests/sqlite-features/ActorSqliteBoundScheduleLiveTests.cs`. The ready host
must already own the binding for that intake. There are no unresolved public
choices for this slice. Establishing observation, clock/lifecycle ownership,
activating or replacing definitions, drivers, schema, public APIs, and closing
#70 remain separate.

| Acceptance | SQLite evidence |
| --- | --- |
| Bounded live handoff with unchanged discards | Commit recovery, reopen, drain the fixed live cutoff in prefixes, and verify UTC ticks, binding and ordinary queue retry. Empty and repeated cutoffs leave no additional invocations. |
| Snapshot fences | Race scans based on the same state, change frozen data or retire the revision, and verify stale commits do not insert or advance. Reject a foreign intake and incomplete/cancelled selection. |
| All-or-nothing commit and reopen | Cancel before commit, reject a later insertion, and kill a writer before and after commit. Reopen and verify progress and all queue rows agree with the occurrence identities. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, a focused Release SQLite run, `bash scripts/verify-sqlite.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`. Record actual
results, limitations and hosted evidence on the draft.

Pinned bootstrap, locked SQLite restore, documentation validation and the
diff check passed. All five focused Release SQLite cases passed, including
both process-death boundaries. The draft records broader verification.
