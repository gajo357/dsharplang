# Implementation plan for issue #889

[Issue #889](https://github.com/gajo357/dsharplang/issues/889) continues
[#70](https://github.com/gajo357/dsharplang/issues/70) from verified
`origin/main` at `b05345f16f3b257c0252e4cd6f1043cb4488eb28`. It depends on
the merged [wake contract](issue-883-schedule-wake-delivery.md),
[observed replacement](issue-879-plan.md), [wake adapter](issue-885-plan.md)
and [wake deactivation](issue-887-plan.md).

## Scope and steps

1. Add internal replacement request and activation operations to
   `ActorSqliteScheduleWake`. Admit them against the current observation
   under the existing lock order. Request a bounded drain for the driver's
   fixed cutoff. Keep a queued signal usable when activation is premature.
2. Resolve the checked replacement through `ActorSqliteTargetedIntake`. Use
   the existing driver and store transaction. On successful activation
   finish the old observation and release its registration. On failure
   pause turns until rearm, and make `ActorSqliteScheduleDriver` revalidate
   readiness after a possibly committed activation.
3. Add a SQLite feature file with controlled clocks and wakes and update
   implementation status. Preserve existing tests, schema and public APIs.
   Host shutdown orchestration and production timers remain separate.
   No new contract decision is required.

| Acceptance | SQLite evidence |
| --- | --- |
| Bounded drain and checked activation | Request replacement with an admitted turn still committing, then drain in bounded turns to the sampled cutoff. Defer early activation and verify old and new work in real SQLite. |
| Lifetime fencing | Queue an old wake before activation and raise retained callbacks afterward. Verify release, stale lifecycle rejection, and a fresh observation for the new revision. |
| Failure and ambiguous response | Force a replacement write to roll back and then lose a successful commit acknowledgement. Check rearm and durable reconciliation, including unchanged queue identities after reopening. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release SQLite cases,
`bash scripts/verify-sqlite.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record local and hosted results.

Pinned bootstrap, documentation validation and locked SQLite restore passed.
All 14 focused Release cases passed, covering wake delivery, deactivation
and revision handoff. The two new cases cover an admitted old batch during
handoff, deferred activation, retained callbacks, rollback and lost acknowledgement.
