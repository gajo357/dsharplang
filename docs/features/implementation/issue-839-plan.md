# Issue #839 — Parse numeric cron and match UTC calendar minutes

[Issue #839](https://github.com/gajo357/dsharplang/issues/839) is the first
runtime child of [#70](https://github.com/gajo357/dsharplang/issues/70).
Base: `994a02884ee52a2ed5b8c6c08b848d6586c38b26` on verified `origin/main`.

## Scope and steps

1. Follow the [merged numeric grammar and UTC boundary](issue-70-scheduling-boundary.md)
   approved in [PR #838](https://github.com/gajo357/dsharplang/pull/838). The
   [checked compiler descriptor](issue-260-plan.md) stays unchanged and retains
   the raw cron expression for future consumers.
2. Add an internal `NumericCronSchedule` in `src/DSharp.Runtime`. Parse each
   field to a bounded set. Validate day field tokens before expansion. Match
   Gregorian fields from a supplied `DateTimeOffset` at offset zero and with
   whole-minute precision. Reject other values at the predicate boundary.
3. Add behavior tests to `tests/runtime-features/NumericCronScheduleTests.cs`
   using the enabled runtime harness. Update implementation status with the
   tested behavior.

The parser and predicate read no clock or store. IANA rule-data agreement,
DST, missed-occurrence selection, persisted progress, checked registration,
enqueue and execution stay with their owning slices. Keep #70 open.

| Acceptance | Evidence |
| --- | --- |
| Five fields and valid numeric bounds | Boundary, whitespace, leading-zero and invalid-input cases |
| Exact list, range, wildcard and step semantics | Match range-relative and wildcard-relative steps, duplicate set entries and extreme steps |
| Invalid syntax and literal day wildcard | Reject overflow, weekday 7, unsupported tokens, separators, empty list items, wrapped ranges and equivalent but nonliteral day masks |
| Gregorian UTC minute matching | Check Mondays and Sunday zero, both day-field choices, leap years and impossible dates, nonzero offsets and sub-minute instants |

## Verification

Run `bash .github/ai/bootstrap.sh`, `node .github/ai/check-docs.mjs .`,
`bash scripts/verify-runtime.sh`, `bash scripts/verify-compiler.sh`,
`bash .github/ai/verify.sh` and `git diff --check`. Confirm new tests run in
the existing guarded runtime partition and keep prior coverage intact.

The pinned bootstrap and documentation checks passed. The runtime project
restored in locked mode and all 49 focused Release cases passed with no
skips. The draft PR records the full verifier results.
