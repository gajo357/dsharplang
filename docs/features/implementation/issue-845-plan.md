# Issue #845 — Select missed cron occurrences in bounded recovery steps

[Issue #845](https://github.com/gajo357/dsharplang/issues/845) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70).
Base commit on verified origin/main is `88aba6402787ae5a65752ac67348c7a3a7f78b81`.

## Scope and steps

1. Use the [reviewed recovery contract](issue-841-schedule-calendar-policy.md),
   [numeric cron predicate](issue-839-plan.md), and
   [immutable rule binding and point matcher](issue-843-plan.md). In
   `ScheduleCalendar.cs` and `ScheduleRuleSnapshot.cs`, expose internal
   coverage validation and constant-offset segments for scanning UTC ticks.
   Reuse the existing point matcher to suppress every later mapping of a
   folded wall minute, including when the earlier mapping lies before progress.
2. Add `ScheduleRecoveryScan.cs` as an internal, serially driven computation
   bound to one calendar, policy, persisted progress and cutoff. Enumerate
   candidates in UTC order at minute boundaries of each segment's local clock.
   Charge one budget unit for entering each segment and one for checking
   each candidate. Validate the complete nonempty interval upfront. Return
   a complete selection only after scanning all candidates. Treat cancellation
   as abandonment. Recompute with a new scan after cancellation, restart or
   a change in the committed base.
3. Accumulate exact discard accounting and at most the policy's retained count.
   Return the input progress and the proposed progress with the completed
   selection. Keep every input fixed across calls. The caller supplies the
   policy and bounds explicitly.
4. Add `tests/runtime-features/ScheduleRecoveryScanTests.cs` and document the
   tested internal boundary in implementation status.

| Acceptance | Test evidence |
| --- | --- |
| Progress and fixed cutoff | Whole minutes in a fractional-start interval, inclusive exact cutoff, equal and backwards cutoff, and empty complete interval |
| Exact selection | Skip, RunOnce, bounded CatchUp, inclusive maximum age, eviction by count and chronological order |
| Pinned civil rules | Berlin spring gap and autumn fold, fold whose first mapping lies before progress, coverage refusal before scanning, and a second-precision synthetic UTC mapping |
| Bounded recovery | Single-unit and large-budget results agree across a transition, sparse nonmatches consume budget, cancellation exposes no partial batch, and a fresh scan from the same base recomputes the selection |
| Invalid requests | Refuse non-UTC progress and cutoff, nonpositive limits and nonpositive step budgets |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release runtime tests,
`bash scripts/verify-runtime.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual outcomes and hosted evidence on the draft.

## Decisions left to later slices

The caller chooses work budgets, when to use missed-occurrence policies, and the
durable revision and progress guards. Production rule loading, same-store SQLite
writes, revision activation and host integration remain separate.

## Initial results

Pinned bootstrap, documentation validation (287 files and 791 links), whitespace
and locked solution restore passed. All 65 focused Release runtime cases passed,
including nine recovery tests and the existing calendar and numeric cron suites.
