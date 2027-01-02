# Implementation plan for #861

[Issue #861](https://github.com/gajo357/dsharplang/issues/861) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). Verified main is
`0b469640eab78009c5986f63c1f9da1d65c7089f`. The
[occurrence transaction](issue-849-plan.md), [deactivation](issue-853-plan.md),
[checked host binding](issue-857-plan.md) and [initial SQLite binding](issue-859-plan.md)
are merged.

## Scope and steps

1. Add an internal intake operation that begins a bounded recovery scan for a
   named schedule in a ready host using that same intake. Read the calendar
   state and queue binding in one SQLite snapshot. Compare them with the
   checked host inputs and configured fixed retry settings. Use the identical
   pinned calendar and the committed recovery bounds.
2. Carry the stored binding with the scan. Validate completed selection,
   cancellation, revision, calendar, progress, discards and queue binding
   before writing. Reuse the ordinary targeted acceptance and occurrence
   writers using the stored route IDs, exact encoded bytes and retry policy.
   Commit occurrences, progress and discard counts together.
3. Keep the existing calendar-only path available for existing unbound
   definitions. It must still refuse writes to checked revisions. Preserve
   committed queue rows on deactivation and reject any stale scan.
4. Change the SQLite target intake, schedule binding and occurrence files
   under `src/DSharp.Runtime.Sqlite/`. Add real SQLite cases in
   `tests/sqlite-features/` and record the tested behavior in implementation
   status.

The cutoff uses the existing missed-occurrence recovery contract. Checked
replacement, generated registrations, ordinary due versus missed
classification, public hosting, IANA loading and background driving remain
independently scoped. There are no unresolved choices for this internal slice.

| Acceptance | Verification |
| --- | --- |
| Exact ready host, store and frozen definition | Refuse missing, legacy or changed bindings. Reopen using an identical host and verify the exact persisted bytes and target identities in queued work. |
| Progress and occurrence identity | Drive Skip, RunOnce and CatchUp through a fixed cutoff, check the committed boundary, discards, UTC identities, and use ordinary queue ownership to retry the same invocation. |
| Stale or changed snapshots | Race completed scans, change a stored binding and remove an active revision. Verify that the stale scan leaves queue and progress untouched. |
| Transaction boundaries | Cancel just before commit, fail the second occurrence insert, and kill a separate writer before and after commit. Reopen and verify the complete pre-commit or post-commit state. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite cases,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual outcomes and hosted evidence on
the draft.

Pinned bootstrap and locked SQLite restore passed. All nine focused Release
SQLite cases passed against the bound entry, including both separate-process
commit boundaries. Broader checks are recorded on the draft.
