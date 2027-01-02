# Issue #869 — Specify recovery and live due work for SQLite schedules

[Issue #869](https://github.com/gajo357/dsharplang/issues/869) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`7005ddd341d43cf9965b4b26a0b9ff8ea09fb122` on `origin/main`.

## Scope and steps

1. Compare the [calendar and recovery policy](issue-841-schedule-calendar-policy.md)
   with the [bound occurrence commit](issue-861-plan.md) and
   [generated handler after reopening](issue-867-plan.md). Identify where
   the driver must switch from recovery to ordinary due processing.
2. Propose what the trusted embedding must know about a live interval and how
   the two modes share progress without suppressing or duplicating due work.
3. Specify bounded evaluation and exact commit behavior. Compare with the
   existing [replacement](issue-863-plan.md) and [removal](issue-865-plan.md)
   transactions. Map the proposal to the next runtime and SQLite tests.

Only this plan and the [proposed contract](issue-869-schedule-due-and-missed.md)
are in scope. This slice defines review criteria for the internal runtime
boundary. Implementation, timer and polling behavior, scheduler coordination,
startup wiring, public registration, and rule data loading are deferred.
Do not close #70 based on this design.

## Acceptance map

| Acceptance | Evidence in the proposal |
| --- | --- |
| Separate missed work from live due work | Startup at a minute boundary with Skip, RunOnce and CatchUp gives different recovery batches and identical subsequent live work. |
| Keep progress exact and evaluation bounded | Catch up from a fixed cutoff, cap live batches, and test replay, an empty interval, clock rollback and an unobserved interval. |
| Preserve atomicity and queue semantics | Verify failure on each side of commit, stale and incompatible bindings, revision handoff and removal, and ordinary retry from the same invocation. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh`. Record actual results in the draft.
This documentation change provides no executable evidence for the proposed
live processing behavior. The contract lists the tests for later slices.
