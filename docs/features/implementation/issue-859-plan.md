# Implementation plan for #859

[Issue #859](https://github.com/gajo357/dsharplang/issues/859) is the initial
SQLite definition binding slice of [#70](https://github.com/gajo357/dsharplang/issues/70).
Base is verified main `04ef7793e5c4c2af2eae20002895853a1efcb3a5`.

## Scope and dependencies

Use the [binding agreement](issue-855-schedule-binding.md),
[checked ready host binding](issue-857-plan.md), [occurrence transaction](issue-849-plan.md),
[revision handoff](issue-851-plan.md) and [removal](issue-853-plan.md).
Persist a schedule from the ready host only through its own SQLite intake store.
Take queue retry settings from the same store. An identical definition can be
reopened without writing or resetting progress. A different payload with the
same revision refuses explicitly. Unbound legacy rows must not be adopted
implicitly. Persisting the definition does not enqueue.

1. Have the bound intake resolve the named host schedule and select its
   configured retry policy. Store the checked calendar and owned queue inputs
   together with initial progress in one immediate SQLite transaction.
2. Preserve existing schema support and validate the new extension on reopen.
   Compare the exact calendar, target, implementation, contract, payload and
   retry settings on an existing revision. Report the name, revision and field.
3. Fence calendar-only recovery and activation before they can write to a bound
   definition. Keep the explicitly scoped removal path and prior queued rows.
4. Add SQLite feature coverage and update the tested implementation status.

Changes affect the SQLite intake, schedule store, extension validation and
SQLite feature tests. This is the only open scope branch. Bound occurrence
processing, checked revision replacement, explicit legacy migration, startup
orchestration, IANA loading and public source/API decisions remain separate.

| Acceptance criterion | Planned verification |
|---|---|
| Ready exact store and idempotent initial binding | SQLite tests with two newly composed hosts, refusal before readiness or on a different store, exact bytes on reopen, no invocation writes, no changes to progress on rebind. |
| Immutable queue and calendar agreement | Parameterized mismatches for calendar, target, implementation, contract, payload and retry policy without payload disclosure. Competing registrations converge on one complete snapshot. |
| Existing boundaries remain safe | Legacy rows cannot be implicitly adopted. Calendar-only occurrence and revision writes refuse bound rows. Explicit removal fences reuse and leaves prior queue history available. |
| Atomic cancellation and restart | Controlled cancellation and a separate writer process killed immediately before or after binding commit, with the previous schema or complete binding visible on reopen. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite tests,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual outcomes in the draft.

Pinned bootstrap and locked SQLite restore passed. Documentation validation
passed for 295 files and 828 links. All 41 focused Release schedule feature
cases passed, including the 14 new binding, refusal, concurrency, cancellation
and process-death cases. The draft records broader verification on its commit.
