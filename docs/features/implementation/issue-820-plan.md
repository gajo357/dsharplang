# Issue #820 · Claim detached SQLite publication deliveries under fenced ownership

[Issue #820](https://github.com/gajo357/dsharplang/issues/820) is a child of
[#69](https://github.com/gajo357/dsharplang/issues/69). The verified base is
`178c0aab55dd8f1d46e421f3faa2d1cccd3c583b` on `origin/main`.

The [DEC-04 publication contract](DEC-04.md#publication-and-detached-delivery)
makes each frozen publication/subscription pair an independent logical
delivery. #812 creates its invocation and lifecycle atomically, and #818 can
resume materialization after interruption. The merged #62 SQLite transitions
provide the atomic lease and token/deadline checks that this slice reuses.

## Implementation

1. Add a separate internal publication ownership entry on
   `ActorSqliteTargetedIntake` for already materialized invocations.
2. Scope the existing immediate-transaction claim and running-owner reads to
   the invocation's source. Keep the existing targeted path as the default.
   Return the same durable work snapshot, with the original publication,
   subscription and selected implementation.
3. Expose only claim, observation, acknowledgement reconciliation, renewal and
   explicit expiry/recovery through the publication ownership entry. Keep
   result contracts, fault routing, executor wiring, configured retry policy
   and the scheduler outside this slice.
4. Add real SQLite feature tests and update the tested implementation status.

| Acceptance | Evidence |
| --- | --- |
| Competing workers get one lease for each delivery | Race two connections on one invocation and claim its peer while the winner is running. Check frozen payload, route and detached ancestry. |
| Only the appropriate ownership entry accepts each invocation source | Verify the targeted path rejects publication work and the publication path rejects targeted work. Neither can renew a lease from the other path. |
| Recover an uncertain committed claim | Inject a lost reply after commit, reopen, and verify only the retained lease is reconciled. |
| Resume after process death and fence stale ownership | Stop a writer after claim commit, reopen, renew or recover against a controlled clock, and verify a replacement lease retains the same invocation. Reject stale lease/token operations and leave peer state unchanged. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
`node .github/ai/check-docs.mjs .` and `git diff --check`. Record actual
local and hosted evidence in the draft.

No new public API, schema or decision is required for the explicit store
ownership path. Background claims and subscriber execution remain follow-ups.

## Results

- Pinned bootstrap, documentation, locked SQLite restore and whitespace
  validation passed. The managed shell needed a writable `XDG_RUNTIME_DIR`
  for the pinned SDK's shared memory.
- Thirteen focused SQLite cases passed. They include the four new publication
  ownership tests, existing targeted ownership tests and publication recovery
  tests. The result guard verified nonzero discovery and zero skips.
- The draft records broader verifier results as they complete.
