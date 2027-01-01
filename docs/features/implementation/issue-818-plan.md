# Issue #818 · Recover pending SQLite publication deliveries in bounded passes

[Issue #818](https://github.com/gajo357/dsharplang/issues/818) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Verified base
`1078567f07b305348fb9fc16e39d6c1420b13644` on `origin/main`.

The [DEC-04 publication contract](DEC-04.md#publication-and-detached-delivery)
requires recovery of the complete frozen set without additional routing or
duplicate logical deliveries. #810 accepts the whole set in one transaction.
#812 already materializes one known pair. #814 and #816 admit a publication
through the bound SQLite intake. This slice lets the embedding recover retained
work through that same store without holding a receipt or publication ID.

## Implementation

1. Extend `ActorSqlitePublicationExpansion` with a bounded pending-pair snapshot
   across all retained publications in the application. Share the pending
   predicate with the existing per-publication lookup. Order the snapshot by
   stored publication and subscription IDs.
2. Resolve the snapshot one pair at a time using the existing atomic,
   idempotent `Expand` operation. Check cancellation before accessing the
   file and between pairs. Calls may race and return the same invocation ID.
3. Expose the pass internally on `ActorSqliteTargetedIntake`, reusing the bound
   application, file and injected clock. The embedding explicitly invokes it.
4. Exercise real SQLite and update the implementation status.

| Acceptance | Evidence |
| --- | --- |
| Find pending work after reopening without a publication ID | Recover a partly expanded set across two retained publications and skip an empty publication. Check the batch bound, the original pins and payload, and detached ancestry. |
| Reuse an invocation when passes compete | Synchronize two passes at the per-pair commit boundary, then verify one invocation and lifecycle. |
| Retain progress when a pass stops | Cancel after the first commit and verify that the next pass processes only the remaining pair. Check cancellation before file access and reject a nonpositive batch size. |
| Leave execution unchanged | Verify zero attempt rows and keep the targeted claim gate intact. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
`node .github/ai/check-docs.mjs .` and `git diff --check`. Record final
results and any local limitations on the draft.

The pass changes no public syntax, APIs, schema or dependencies. Automatic
startup and timer integration, delivery claims, retry policy and subscriber
execution remain separate. This slice requires no new public contract decision.

## Results

- Pinned bootstrap, locked SQLite restore, documentation and whitespace checks
  passed.
- All nine focused SQLite recovery and expansion tests passed and the result
  guard accepted their report. The bound-store test recovered deliveries without
  a publication ID, the competing passes retained one invocation per frozen
  pair, and the cancelled pass resumed at the unfinished pair.
- The draft PR records evidence from the broader local and hosted verifiers.
