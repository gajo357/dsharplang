# Issue #867 — Verify generated Cron execution through SQLite restart

[Issue #867](https://github.com/gajo357/dsharplang/issues/867) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). Verified main is
`3efca2d065142e184a9eeb8f8b1f1492c6e1f10d`. The
[checked Cron descriptor](issue-260-plan.md), [checked host binding](issue-857-plan.md),
[bound SQLite recovery](issue-861-plan.md), [revision handoff](issue-863-plan.md)
and [deactivation](issue-865-plan.md) are merged. Use the
[reviewed checked binding boundary](issue-855-schedule-binding.md).

## Scope and steps

1. Compile an actor with a typed Cron declaration and the existing generated
   startup recipe. Verify the compiler's checked descriptor and keep the
   emitted fixture in the SQLite feature suite.
2. Project the checked descriptor and its exact generated types in the SQLite
   test embedding. Show that the descriptor alone creates no schedule or
   invocation. Explicitly bind it in a separate host, commit a bounded RunOnce
   recovery and close the host before executing the handler.
3. Reopen the store, repeat recovery to the same cutoff, and execute the same
   queued invocation through the normal targeted worker. Under a controlled
   clock, observe an expired lease, wait for the ordinary retry delay and
   verify the generated handler's typed completion. Verify that the schedule
   retains its original occurrence identity and committed progress.

Affected files are the compiler and SQLite feature tests, generated fixture,
this plan, and the implementation status. No production interface, schema,
dependency, public source syntax, due classification, rule loading, polling
or parent closure is in scope. No new runtime decision is needed for this
explicit test embedding.

| Acceptance | Verification |
| --- | --- |
| A checked Cron descriptor is inert by itself | Verify the compiler metadata and emitted recipe. Start with the descriptor and without a schedule registration, then observe the empty SQLite schedule and queue. |
| A bound scan commits exactly one stable occurrence | Select the last missed instant, verify its revision and progress, reopen and verify that replay to the same cutoff creates no new invocation. |
| Ordinary execution and retry survive reopening | Expire the first lease under the controlled clock, verify no early retry, execute the generated handler on the same invocation, and check its typed result and retained occurrence. |

## Verification

Save the `Source` constant from `tests/features/GeneratedCronFixtureTests.cs`
as `cron-restart.ds` and compile it using that relative filename with the
pinned Release CLI. Copy
`Generated.cs` to `CronRestartGeneratedFixture.cs` with its namespace changed
from `DSharp.Generated` to `DSharp.GeneratedCronFixture` to coexist with the
other generated fixtures. The compiler test checks the descriptor and the
emitted factory and handler bindings independently of the SQLite suite.

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release compiler and SQLite tests,
`bash scripts/verify-sqlite.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual local and hosted results.

## Verification results

Pinned bootstrap and locked focused restores passed. The pinned CLI compiled
the fixture successfully, and the emitted file matched the checked-in copy
after the documented namespace change. Both focused Release tests passed.
The draft records full local and hosted verification.
