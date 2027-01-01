# Issue #812 · Expand frozen SQLite publication intents

[Issue #812](https://github.com/gajo357/dsharplang/issues/812) is the SQLite
expansion slice of [#69](https://github.com/gajo357/dsharplang/issues/69).
Base `61909e5773acae2f54471095fbf1dc89bd7e2f24` on verified `origin/main`.

Use the reviewed [DEC-04 publication contract](DEC-04.md#publication-and-detached-delivery),
the #60 schema and #810 atomic acceptance. The pair stored in `actor_deliveries`
owns all routing choices. The existing unique source key in `actor_invocations`
records that a pair was expanded. Reuse the pinned-work reader to observe the
original publication bytes and identities. No schema or dependency change is needed.

## Implementation

1. Add an internal SQLite expansion class. Read a bounded batch of pending
   subscription IDs for an accepted publication. Discover pending intents from
   the absence of a matching materialized invocation. The discovery read
   reserves nothing.
2. Start an immediate write transaction to resolve one pair. Return the existing
   invocation identity before trying to create a new one. Insert an invocation
   from the stored intent and an eligible lifecycle record in one transaction.
   The invocation has detached dispatch ancestry and keeps its frozen pins.
3. Test pending recovery after reopening, writer competition, transactional
   rollback, and an interrupted writer on both sides of commit. Read back
   the immutable source and confirm that empty publications create no work.
4. Record the implementation boundary in the status document. Keep public
   Dispatch wiring, publication claims, execution and retry-policy activation
   in later work. The existing targeted-only claim gate remains.

| Acceptance criterion | Evidence |
| --- | --- |
| Partial expansion preserves remaining recipients and pins | Reopen a real SQLite file between expansions and compare retained pins, payload and identities. |
| One logical invocation per frozen pair | Race independent connections for the same pair and verify equal invocation IDs and one lifecycle row. |
| Detached invocation with atomic progress | Verify dispatch and null awaited ancestry. Fail the lifecycle insert and verify the pair is still pending with no invocation. |
| Old and absent work remain distinguishable | Compare expanded, missing and empty publications without creating extra records. |
| Recover after process interruption | Kill a writer before and after commit, reopen, and confirm retry creates or recovers the same logical invocation. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
`node .github/ai/check-docs.mjs .` and `git diff --check`. Record completed
evidence and any limitations.

No unresolved public contract decisions are needed for this internal slice.

### Results

- The pinned bootstrap, documentation validation and locked SQLite test restore
  passed.
- All six focused expansion cases passed on real application-bound files,
  including a separate writer killed before commit and after commit.
