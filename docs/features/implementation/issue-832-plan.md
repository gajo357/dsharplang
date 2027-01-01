# Issue 832 — Recover expired SQLite publication leases in bounded batches

[Issue #832](https://github.com/gajo357/dsharplang/issues/832) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Base
`7359568bbd10ac11431f8594b7b84fa83f84489d` includes the publication ownership
(#820), frozen retry (#826), eligible-discovery (#828) and processing-pass
(#830) slices. [DEC-04](DEC-04.md) defines the observed-owner expiry fence.

## Scope and steps

1. Query a bounded set of expired running publication leases for the bound
   application using the existing persisted clock. Capture each complete owner
   observation and use expiry and invocation ID to make the snapshot stable.
2. Expose an explicit batch on the existing SQLite publication ownership
   adapter. Reuse the single-observation recovery transaction and the frozen
   policy for each lease. Check cancellation before each transition. Count
   only confirmed recovery transitions, including a retained exit when a
   commit acknowledgement was lost.
3. Exercise real SQLite with reopened adapters, two racing callers, a
   controlled clock, and a lost commit acknowledgement.

The existing targeted and publication operations, schema, processing pass
and scheduling stay as defined. This slice needs no new public decision.

## Acceptance evidence

| Criterion | Verification |
| --- | --- |
| Discover bounded expired publication leases after reopen | Claim several publication deliveries and one targeted invocation; keep one renewed delivery live and verify only expired publication leases are recovered. |
| Preserve the accepted execution policy and fence | A configured lease expiry retains its exit and stored retry delay. A stale owner cannot finish the recovered attempt. |
| Handle contention and interruption | Competing batches recover each observed lease at most once. Cancel after a retained commit and resume the untouched lease on reopen, including a simulated lost acknowledgement. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
documentation validation and `git diff --check`. Record actual results and
environment limitations in the draft.

## Verification

- Pinned bootstrap, documentation validation, locked SQLite restore and
  `git diff --check` passed.
- All ten focused SQLite expiry-batch, ownership and retry cases passed, with
  zero failures or skips in the parsed Release TRX report.
- The draft PR records the broader local and exact-commit hosted results.
