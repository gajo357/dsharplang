# Implementation plan for #865

[Issue #865](https://github.com/gajo357/dsharplang/issues/865) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`de43627d8a8f2e082e62db42e15c0485f3275299` with the
[SQLite removal operation](issue-853-plan.md), [checked binding contract](issue-855-schedule-binding.md)
and [checked revision handoff](issue-863-plan.md) merged.

## Scope and steps

1. Add internal explicit deactivation to the owning SQLite intake. Resolve
   the ready host's frozen definition and fixed retry settings through the
   same path as initialization and recovery.
2. In the existing removal transaction, require the expected active revision
   and, for the checked path, compare the exact frozen calendar and persisted
   queue binding. Refuse an incompatible, stale or unbound revision and a
   boundary before committed progress. Preserve the existing calendar-only
   entry point and UTC validation.
3. Retire and remove the checked definition and binding atomically through
   the existing SQLite removal and cascading foreign key. Preserve the
   committed discard count and already queued work. Use the existing
   retirement rules for reuse of the name.
4. Change only the internal SQLite schedule store and intake, add real SQLite
   feature cases under the existing provider harness, and record tested scope
   in implementation status.

| Acceptance | SQLite verification |
| --- | --- |
| Ready host, exact stored binding and UTC boundary | Reject wrong intake, stopped host, changed definition, input and retry settings, unbound rows, and invalid or backwards boundaries. |
| Retire and abandon unmaterialized work | Reopen, inspect the final boundary, discard count and retained invocation, reopen ownership for the same retry, and fence stale recovery and replacement. Require a fresh revision for name reuse. |
| Atomicity | Race removal with replacement, inject failure and cancellation, and stop a separate writer before and after commit. Compare active definition, binding, retirement and queued work. |

No public API, generated integration, legacy adoption, rule loading, due
classification, background scheduling or dependencies are in scope. There
are no unresolved public decisions for this internal slice.

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite feature cases,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual local and hosted results.

Pinned bootstrap, locked SQLite restore, documentation validation (298 files
and 841 local links), and whitespace validation passed. The focused Release
run passed all six checked removal cases, including both separate-process
commit boundaries. The draft records the broader verification for its head.
