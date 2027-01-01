# Issue 834 — Run a bound SQLite publication recovery and processing pass

[Issue #834](https://github.com/gajo357/dsharplang/issues/834) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). The base is
`5c3fde62ea42072dbbb9c2cd246bc7126e5382d0`, where the processing pass
(#830) and bounded lease recovery (#832) are both merged. [DEC-04](DEC-04.md)
defines the publication and lease boundaries.

## Scope

1. Add an internal entry on the existing SQLite publication executor to
   accept three positive limits for recovery, expansion and execution.
2. Run recovery and the existing processing steps under one host admission.
   Return the confirmed recovery IDs and the usual processing result.
   Reuse the SQLite source gates, cancellation and frozen retry eligibility.
3. Exercise the operation against a reopened SQLite file and the generated
   subscriber fixture. Document the verified behavior in implementation status.

The processing-only operation remains available with its existing behavior.
Public API, schema, targeted work and background scheduling are outside
this issue. There are no new contract decisions.

## Acceptance evidence

| Criterion | Verification |
| --- | --- |
| Resume after restart without retained delivery IDs | Leave a configured publication with one expired materialized delivery and one pending peer. Reopen, recover the expired lease and complete the peer in one pass. |
| Retain the pinned delivery and retry deadline | Verify the retained exit, attempts and immutable delivery identity. Check the retry stays unavailable until the original stored delay has elapsed and succeeds under its original implementation. |
| Validate and gate before modifying the store | Refuse nonpositive limits, pre-cancellation and a stopped or mismatched host with the expired lease and pending peer still in place. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
documentation validation and `git diff --check`. Record exact results.

## Verification

- Pinned bootstrap, documentation validation, locked SQLite restore and
  `git diff --check` passed.
- All nine focused Release SQLite cases for the recovery, expiry-batch and
  processing passes passed with no failures or skips. Both new cases use the
  existing generated subscriber fixture and a real SQLite file.
- Broader verification results are recorded in the draft PR.
