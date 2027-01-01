# Issue 830 — Process SQLite publication deliveries in a bounded pass

[Issue #830](https://github.com/gajo357/dsharplang/issues/830) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Base
`9258bf8bb701d53ec3495e8642c1bf4b7ea88325` includes restartable expansion
(#818), publication execution (#824), fixed-delay retries (#826), and bounded
eligibility discovery (#828). DEC-04 defines the existing delivery fence.

## Scope and steps

1. Reuse the executor's bound-host admission for an internal publication pass.
   Reject invalid bounds before doing work. An unavailable host leaves the
   expansion and ownership state untouched.
2. Expand up to the supplied number of frozen pairs, then snapshot up to the
   supplied number of already-materialized eligible IDs. Run those candidates
   through the existing publication claim and generated executor. Report each
   attempted candidate separately. Check cancellation before expansion and
   before each candidate. Keep the separate store and one-invocation APIs.
3. Verify on real SQLite with generated handlers and controlled barriers.
   Describe only the explicit pass in the implementation status.

The pass adds no background loop, public scheduler, automatic lease recovery,
schema, routing or retry policy. Its execution order is not a priority guarantee.
An admitted pass participates in the existing host shutdown drain.

## Acceptance evidence

| Criterion | Verification |
| --- | --- |
| Bounded progress after reopen | Resume a partially expanded publication without its receipt, finish a failed and a successful peer separately, preserve the accepted receipt, skip targeted work and leave an accepted empty publication with no work. |
| Competing passes use the same fence | Hold one generated handler on a barrier while a separately opened host progresses an independent delivery. Verify one retained exit per subscription. |
| Cancellation and binding | Cancel after one attempt, reopen and finish the untouched candidate. Reject invalid bounds and prove a stopped host does not consume pending materialization. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
documentation validation, and `git diff --check`. Record the focused cases,
broader checks and any local environment limitations.

## Verification

- Pinned bootstrap, documentation validation, locked SQLite restore and
  `git diff --check` passed.
- The focused Release SQLite run passed all nine cases across the new
  publication pass and the existing discovery and execution fixtures.
- Broader checks and exact-commit results are recorded in the draft PR.
