# Issue #847 — Persist initial SQLite schedule calendars and progress

[Issue #847](https://github.com/gajo357/dsharplang/issues/847) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified main base is
`4337451d747e5b683faaa473cbb718fe874d003d`, with the
[calendar and recovery contract](issue-841-schedule-calendar-policy.md), its
[point matcher](issue-843-plan.md) and its [selector](issue-845-plan.md) merged.
Use the existing application-bound SQLite provider and trusted provider tests.

## Scope and steps

1. Add internal SQLite schedule state keyed by application and explicit schedule
   name. Persist the initial revision, checked cron text, resolved calendar
   identity, explicit recovery policy and exact UTC activation. In the same write,
   start progress at activation and initialize the discard total to zero.
2. Implement initial state creation and readback in `ActorSqliteScheduleState.cs`.
   Use existing cron and binding validation. Serialize creation with the existing
   immediate SQLite transaction. Equivalent initialization preserves the committed
   state. A different revision or definition for the same name cannot replace it.
3. Open existing supported bound files through the existing provider. Install a
   schedule schema version on first valid initialization, preserving all earlier
   ownership and retry extensions. Fail the migration and initialization together
   if any statement fails. Extend the existing version recognition where needed.
4. Add `tests/sqlite-features/ActorSqliteScheduleStateTests.cs` and update the
   implementation status. Keep occurrence insertion, progress advancement,
   revision replacement and removal, typed queue/payload binding, production rule
   loading and host registration for separate work.

| Acceptance | SQLite feature tests |
| --- | --- |
| Durable initial definition and exact progress | Reopen, read explicit named rules and recovery-policy bounds, verify intrinsic UTC separately, confirm progress and zero discards |
| Version and request fencing | No upgrade on wrong application or invalid calendar; aliases resolving to the same pinned identity replay, mismatched artifact or revision refuses replacement; competing first writes serialize |
| Atomic installation | An injected failure after the first state insert leaves the original file version and no schedule rows; a subsequent valid request installs once |
| Preserve existing behavior | Open old bound versions and verify the existing publication retry extension, advance no queue or schedule work; run the full SQLite suite |

## Verification

Run `bash .github/ai/bootstrap.sh`, documentation validation,
`git diff --check`, focused SQLite tests, `bash scripts/verify-sqlite.sh`,
`bash scripts/verify-compiler.sh` and `bash .github/ai/verify.sh`.
Record observed results and hosted evidence on the draft.

Pinned bootstrap, locked SQLite restore and eight focused Release tests passed.
The focused run includes the new initial-state suite and the existing
publication retry suite.
