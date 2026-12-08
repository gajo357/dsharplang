# Conservative retry proof for the #494 relay

**Status: proposal for review, not adopted or implemented.** This refines the
[OPS-05 design](OPS-05.md)'s unknown-acknowledgement and finite-retention
handoff for [#494](https://github.com/gajo357/dsharplang/issues/494). It
explains proof obligations, not an implementation, clock model, duration,
schema, public API, fencing or retry algorithm. The
[plan](issue-494-retry-proof-plan.md) records scope. Merging this proposal
does not approve those choices, implement the relay or any provider, satisfy
#494's prerequisites, or close the issue.

## Facts that must be established

Before sending again after an unknown acknowledgement, the relay must establish
all applicable facts, rather than treating a timeout as a rejection:

1. The business transaction settled and an authoritative read established the
   committed intent. A still-running uncertain commit or a stale/unauthorized
   read cannot establish either the presence or absence of that intent.
2. The original application-scoped submission identity and complete immutable
   semantic request are preserved. The selected codec and contract can reproduce
   and compare the same request; a hash alone is insufficient. A conflicting
   reuse or unrepresentable request is a visible reconciliation case, not a new
   request under the old identity. Publication retries cannot recompute a new
   subscriber set after acceptance.
3. Either authoritative, authorized status establishes the retained matching
   acceptance, or the actual runtime contract and the evidence available for
   this intent prove a matching retry is protected by deduplication. An absent,
   expired, unavailable, stale or unauthorized status is not a receipt and is
   not automatically proof of non-acceptance.
4. The relevant retention guarantee, all possible in-flight sends and the
   proposed retry's processing window fit the proven bound. A send beginning
   before a deadline is insufficient if it can be accepted after protection
   expires. Lease expiry or cancellation of a waiter does not prove a previous
   sender stopped; stale owners must not write relay progress. The store and
   transport owners must supply the facts needed to reason about late effects.

If any necessary fact cannot be established, keep the intent and its original
identity visible for authorized reconciliation. A permanent rejection is also
visible for repair; it is not reported as delivered. No new identity, retry or
deletion follows merely from an unavailable lookup or an elapsed timer.

## One illustrative lower-bound argument

Suppose a future reviewed runtime guarantees that a matching acceptance is
deduplicated for **at least** a known positive interval `H` measured from that
acceptance, including the relevant request kind and deployment/retention epoch.
Suppose further that durable evidence and a reviewed clock model establish a
conservative earliest instant `E` at which *any* relevant send could have been
accepted. If the first acceptance occurred at or after `E`, `E + H` is no later
than that acceptance's guaranteed expiry. It can be used as a conservative
lower bound only if the evidence covers clock uncertainty and every possible
acceptance, including sends already in flight and the retry. The owning
implementation must also prove that all relevant acceptance processing is
finished strictly before that lower bound, or use a separately reviewed runtime
mechanism that provides an equivalent guarantee. Equality at the boundary does
not establish safety. This argument does not establish that such a bound or
processing guarantee exists in the current runtime.

For illustration only, if `H` is ten minutes and the earliest possible
acceptance is 12:00, the conservative lower bound is 12:10. A proven completion
of all possible matching sends by 12:09 may satisfy the time part; starting a
send at 12:09 with no bounded completion does not. If an old sender might still
accept at 12:11, the proof fails even if another send began earlier. A later
retry must not replace 12:00 with its own start time and thereby extend the
unknown first acceptance's protection. These sample times are not configured
defaults or a promise of wall-clock precision.

After restart, a process-local monotonic timestamp by itself may no longer be
comparable. Persisted timestamps, clock offsets, rollback, skew, horizon
configuration changes and the point at which the store measures `H` need an
explicit reviewed model. If a conservative earliest acceptance or latest
processing instant cannot be proved, the calculation is unavailable. Never
infer the first acceptance time from a lost acknowledgement or a later retry.
An authoritative retained matching receipt may avoid a resend, but its status,
authorization, request comparison and retention still belong to the runtime.

## Evidence and ownership

The future #494 implementation must use the actual #244 business provider,
#58 host binding, #61 targeted admission, #69 frozen publication and #78
codec/schema contracts, plus separately scoped setup as required. The selected
runtime must state and verify the finite retention guarantee and status API;
the relay cannot invent them. Operator authorization, clocks, retention and
relay fencing remain open decisions for their owners. The current volatile
models and test doubles are not proof of cross-process durability.

With the real selected providers and controlled barriers, future tests should
cover lost acknowledgements with committed and uncommitted outcomes, matching
and conflicting identities, request/codec changes, publication deliveries,
concurrent and stale relays, late in-flight acceptance, a retry at and beyond
the conservative boundary, unavailable or expired status, retention changes,
restart with incomparable clocks, and operator reconciliation. Assert that
unproven cases remain pending without automatic resend or fresh identity, and
that an established retained acceptance is recorded idempotently. Verify real
failure/clean and crash/restart behavior under the owning trusted harnesses.
Those are future acceptance tests, not evidence that the relay exists today.
