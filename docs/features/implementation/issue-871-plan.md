# Implementation plan for #871

[Issue #871](https://github.com/gajo357/dsharplang/issues/871) is a child of
[#70](https://github.com/gajo357/dsharplang/issues/70). The verified base is
`c44ced368369653f70bd7bbbd11054243b2470e5` with the
[recovery-to-live handoff](issue-869-schedule-due-and-missed.md),
[bounded recovery selector](issue-845-plan.md) and
[pinned calendar matching](issue-843-plan.md) merged.

## Scope and steps

1. Share candidate scanning between the recovery and live selectors in
   `src/DSharp.Runtime/`. Preserve recovery policy accumulation, coverage,
   chronological matching and step accounting.
2. Add an internal serial live scan for a bound calendar, UTC lower boundary
   and cutoff, and an explicit positive batch limit. Complete at the last
   included occurrence when full or advance through the cutoff on exhaustion.
   Expose a selection only on completion. Invalidate an abandoned scan.
3. Add feature cases in `tests/runtime-features/ScheduleLiveScanTests.cs`.
   Record tested scope in the implementation status.

| Acceptance | Runtime tests |
| --- | --- |
| Preserve ordinary live occurrences under every recovery policy | Complete Skip, RunOnce and CatchUp at a fixed cutoff, then independently select the same later live minutes for each policy. |
| Bound scan and output | Partition a fixed interval into chronological batches, vary step budget, and return an empty completed interval through its cutoff. Verify sparse candidates and short rule segments consume budget. |
| Calendar and interval semantics | Test exact UTC endpoints, rollback, an interval inside a fold after the first mapping, a spring gap and a second-precision mapping. |
| Abandon or reject invalid work | Cancel after retaining matches and restart from the original progress. Reject invalid UTC bounds, limits, budgets and uncovered intervals. |

Same-store commits, the driver's observation and clock rules, lifecycle
integration and public registration remain separate. There are no unresolved
public choices for this internal selector.

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`git diff --check`, focused Release runtime cases,
`bash scripts/verify-runtime.sh`, `bash scripts/verify-compiler.sh` and
`bash .github/ai/verify.sh`. Record actual results and hosted checks.

## Initial results

Pinned bootstrap, locked solution restore, documentation validation (302
files and 860 local links) and the diff check passed. All 74 focused Release
cases passed, including nine live selection cases and the existing recovery,
calendar and numeric parser cases. The draft records broader verification.
