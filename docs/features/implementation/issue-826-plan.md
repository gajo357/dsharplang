# Issue 826 — Fixed-delay retries for SQLite publication deliveries

[Issue #826](https://github.com/gajo357/dsharplang/issues/826) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Base
`2ccdbc366b57c2a9adf1a10b1eded5d45ac7e817` includes the pinned executor from
#824 and the acceptance, expansion, ownership and outcome transactions from
#810, #812, #820 and #822. DEC-04 and the implemented #65 fixed-delay slice
supply the policy, classification and fence.

## Scope and steps

1. Use the existing validated embedding settings keyed by public target. Persist
   each configured snapshot in the publication acceptance transaction. Keep it
   outside request equality, so a duplicate reads the original unchanged receipt.
2. Reuse the existing per-invocation retry table at expansion. Add an internal
   SQLite extension for the pre-expansion snapshot and enable it only in a
   policy-bearing admission. Existing rows without a snapshot remain unconfigured.
   Recognize the extension in application binding and ownership clock checks.
3. Use the existing fenced fault and expiry transactions and normalized
   classification. Preserve source gates, explicit expiry recovery, cancellation
   behavior and distinct peer and publisher outcomes.

The changes are limited to SQLite application binding, retry storage, publication
intake/expansion and outcome handling, SQLite features and these status notes.
No additional public policy, jitter, ordering, background processing or effect
guarantee is introduced. #69 remains open for its wider scope.

## Acceptance evidence

| Criterion | SQLite feature evidence |
| --- | --- |
| Freeze settings at commit and apply them on expansion | SQLite intake uses a generated fixture's input codec and a configured target policy. Reopening with different settings before expansion preserves the original policy and receipt, including through the checked host's duplicate publication entry. A formerly unconfigured publication keeps a terminal fault. |
| Reuse independent fixed-delay fenced retries | Generated selected actor experiences transient faults, an early claim is refused, and the accepted delivery exhausts its original budget. The peer retains a normal business outcome. Selection is never repeated and the receipt stays unchanged. |
| Count lease expiry in the same budget | A controlled clock expires a claim, the publication ownership transition retains the old exit, and the next attempt observes the stored deadline and stale fence. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
documentation validation and `git diff --check`. Record focused and guarded
results and actual local limitations.

## Verification so far

- Pinned bootstrap, locked SQLite restore, documentation and whitespace
  validation passed.
- Focused SQLite run passed all 10 publication retry, generated publication
  execution and targeted retry cases, including the three new cases.
- Broader checks will be recorded on the draft with the exact tested commit.
