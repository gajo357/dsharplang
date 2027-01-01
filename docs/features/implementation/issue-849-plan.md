# Issue #849 — Commit SQLite schedule occurrence batches with progress

[Issue #849](https://github.com/gajo357/dsharplang/issues/849) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified main base
is `74d37e020f664b2b46ccb93e257277fa708e551f`. The
[bounded recovery selector](issue-845-plan.md) and
[initial state store](issue-847-plan.md) are merged. The existing
[SQLite targeted follow-up transaction](issue-808-plan.md) provides the
ordinary invocation writer and crash-test pattern.

## Scope and steps

1. Extend the internal SQLite schedule store with an operation that accepts a
   complete bounded recovery selection from the pinned calendar of the stored
   definition and a checked typed route and message supplied by the embedding.
   Use the existing pure scanner for interval and policy validation. Encode
   before entering the transaction when work is selected.
2. In one immediate transaction compare stored definition, revision, progress
   and discard count against the captured state. Return a conflict when they
   differ. For an advancing window, retain the unique occurrence key
   (application, schedule name, revision, exact scheduled UTC ticks), linked
   to one ordinary parentless targeted invocation enqueued per selected item.
   Reuse the existing acceptance writer, pinned input, lifecycle and optional
   fixed retry settings. Advance the stored boundary and discard total in the
   same commit, including when no work was retained.
3. Locate the implementation in `src/DSharp.Runtime.Sqlite/` and test in
   `tests/sqlite-features/`. Install the occurrence extension over preserved
   version 8 state only with a successful advancing write. Verify both commit
   boundaries with a separate process and an unchanged real SQLite file.
4. Update implementation status with the tested internal boundary. Leave
   revision activation/removal, checked startup registration, persisted
   target binding, external IANA loading and live/background scheduling
   with their separate owners.

| Acceptance | SQLite feature evidence |
| --- | --- |
| Exact persisted occurrence identity and missed policies | Run Skip, RunOnce and bounded CatchUp from the pure scan, verify progress and discard count, and verify the retained invocations and pinned request metadata after reopening |
| Coordinated progress | Test concurrent batches from one base, a stale revision, and a backwards cutoff; verify that only one batch changes the store |
| Atomicity | Fail the second occurrence insert and reopen, then kill a separate writer before and after commit and check progress, discards, submissions and occurrence keys together |
| Existing queue semantics | Claim a materialized invocation using normal targeted ownership, execute an ordinary retry transition and verify it is the same occurrence |

## Verification

Run `bash .github/ai/bootstrap.sh`, documentation validation,
`git diff --check`, the focused Release SQLite feature suite,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual outcomes and exact-commit hosted
evidence on the draft.

## Initial results

Pinned bootstrap, locked SQLite restore, documentation validation (289 files,
799 local links) and whitespace checks passed. Fourteen focused Release SQLite
tests passed, including nine occurrence cases and five initial-state cases.
