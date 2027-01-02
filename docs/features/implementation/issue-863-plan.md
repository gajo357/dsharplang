# Implementation plan for #863

[Issue #863](https://github.com/gajo357/dsharplang/issues/863) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified main is
`7627e30be96b86dc5460fca942e63ff99ed3cff9`. The
[calendar-only handoff](issue-851-plan.md), [checked binding contract](issue-855-plan.md)
and [bound occurrence transaction](issue-861-plan.md) are merged.

## Scope and steps

1. Accept a completed bound recovery and a replacement resolved from a ready
   host through its owning SQLite intake. Require identical application, store
   and schedule name, a fresh revision and activation exactly at the old scan's
   UTC cutoff. Validate replacement rule coverage and fixed retry settings.
2. Under one write transaction, compare the old active definition, progress,
   discards and exact binding with the scan and refuse reuse of retired IDs.
   Enqueue the old selection via the persisted old queue binding. Record the
   final progress and discard total, and install the replacement definition
   and binding with progress at the cutoff and zero discards.
3. Change only bound storage and intake code in `src/DSharp.Runtime.Sqlite/`.
   Reuse the existing transaction and occurrence helpers. Preserve calendar-only
   operations and schema compatibility. Add real SQLite feature cases and
   record the tested behavior in implementation status.

| Acceptance | SQLite evidence |
| --- | --- |
| Checked replacement and exact boundary | Drive separate old and replacement hosts with different encoded inputs, route implementations and retry settings. Close and reopen, inspect persisted work through the boundary, and verify the new binding only owns later slots. |
| Reject stale or incompatible requests | Reject wrong name, scope, activation or old binding, a backwards cutoff and reused retired IDs. Race replacements from one old snapshot. |
| Atomicity | Fail the replacement binding insert and cancel before commit. Kill a separate writer before and after commit and verify history, queue, active definition and exact binding on reopen. |

Generated registration, legacy adoption, production rule loading, public APIs,
ordinary due versus missed classification and scheduling drivers stay separate.
There are no unresolved choices for this internal slice.

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite cases,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record the actual results and hosted checks.

Pinned bootstrap and locked SQLite restore passed. Documentation validation
passed for 297 files and 837 local links, and the diff passed the whitespace
check. All six focused Release SQLite cases passed, including both
separate-process commit boundaries and ordinary retry after replacement.
The draft records the broader verification and hosted results.
