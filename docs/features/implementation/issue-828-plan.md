# Issue 828 — Discover eligible SQLite publication deliveries

[Issue #828](https://github.com/gajo357/dsharplang/issues/828) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). Base
`b605c63225537103ddfef39520a61fc889aeff5e` includes pending expansion (#818),
fenced ownership (#820), generated execution (#824) and fixed-delay retries
(#826). DEC-04 defines the detached delivery and ownership boundary.

## Scope and steps

1. Extract the existing SQLite claim predicate so the query for candidate IDs
   and the authoritative claim agree on source, lifecycle and eligibility.
2. Expose bounded discovery through the bound publication ownership entry.
   Observe the provider clock under the existing transaction. Order candidates
   by current eligibility time and break ties by invocation ID so a bounded
   query is repeatable. Discovery grants no lease and reserves no work.
3. Use new SQLite feature tests to drive reopening, fenced contention and
   generated execution from discovery. Record the tested scope in the
   implementation status.

Only SQLite ownership and its publication facade, new SQLite feature tests and
status documentation are in scope. Public scheduling, automatic expiry
recovery, schema, handler selection and policy semantics remain separate.
The observation order is a query detail and creates no scheduling guarantee.

## Acceptance evidence

| Criterion | Verification |
| --- | --- |
| Reopen and discover bounded materialized work | Real SQLite and a generated handler find delivery IDs without a receipt, skip targeted and pending intents, and make bounded progress. A second observer sees the same candidate before the claim. |
| Preserve fencing and source gates | A blocked generated handler holds one lease while a peer executes. Running, compatibility-blocked and terminal deliveries stay out of discovery. |
| Honor retry and cancellation eligibility | Controlled time places a recovered delivery in the future, verifies absence just before and presence at the persisted deadline, and leaves explicit expiry recovery separate. A stored cancellation request prevents discovery and claim. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
documentation validation and `git diff --check`. Record focused and broader
results and any local environment limitation.

## Verification so far

- Pinned bootstrap, locked SQLite restore, `node .github/ai/check-docs.mjs .`
  and `git diff --check` passed.
- A filtered Release SQLite feature run passed all 11 cases covering delivery
  discovery, publication retry and targeted ownership. Broader results and exact
  commit evidence are recorded on the draft as the checks finish.
