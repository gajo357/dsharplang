# Claim ownership boundary for #62

**Status: implementation planning only.** [#62](https://github.com/gajo357/dsharplang/issues/62)
claims an already accepted invocation or delivery, without reselecting an
implementation. The [plan](issue-62-plan.md) records dependencies and evidence.

## What exists

[`IRuntimeStore`](../../../src/DSharp.Runtime/RuntimeStoreContract.cs) is
provisional internal vocabulary, not an approved public or provider protocol.
Its volatile implementation serializes claim, renewal and recovery under an
in-process lock and simulated clock. Its `Claim` requires eligibility and
fresh caller-supplied identities; `Renew` checks the running attempt and token,
rejects expiry at the deadline and requires a later deadline. The expiry
recovery path compares the observed attempt, token and lease before deciding
whether the observation remains current. These behaviors are reference-model
evidence, not durable, multi-process, real-time or restart guarantees.

The SQLite schema stores invocation identity, attempt rows and a lifecycle row
with state, eligibility, token and lease fields. A schema and a pinned-work
reader are not claim, renewal or recovery transactions. In particular,
test-owned inserted rows do not establish #61 durable admission or a production
claimable queue. The owner-closed #61 delivered a plan; a real accepted record
and the required integration are still gates for an end-to-end claim.

## Atomic ownership and time

A claim must examine eligibility and establish one current attempt/token/lease
as a single bounded provider operation. A concurrent loser must not act on a
candidate snapshot as though it acquired ownership. Attempts link to the same
logical invocation and retain the previously committed requested target,
selected implementation and ordering key. Selection predicates and handlers
must run outside the claim transaction; claim must never reroute old work.

Renewal and expiry recovery must serialize with claims and each other. A stale
attempt or token, or an outdated observed lease, must not renew, recover or
replace a newer owner. The provider's approved clock and deadline comparison
must be consistent inside the atomic boundary; test before, at and after expiry,
including a renewal racing a recovery. The volatile model uses `now >= lease`
for expiry, but this note does not independently adopt a durable clock API,
clock source, skew policy, lease length or cross-host guarantee. Single-host
SQLite limitations must remain explicit.

Expiry is loss of store ownership, not proof that the old handler stopped or
that its external effects were rolled back. A new attempt may overlap stale
external work; later #63 must fence completion and #64 must run actual actors.
Retention, identity generation/collision handling, exact retry/terminal
recovery choice, cancellation coordination and unknown commit outcomes must be
resolved under the owning contracts; this plan invents no retry policy. A
failed or uncertain claim transaction is not itself evidence that work is
unclaimed. Reconcile through the approved store boundary before allowing a
worker to act as owner.

## Real-store evidence handoff

- Seed only via the eventual approved durable acceptance path when testing the
  integrated claim; mark any earlier fixture-inserted records as store-level
  tests rather than end-to-end acceptance evidence.
- Use separate store connections and barriers to race two claimers for one
  eligible invocation. Reopen the store and inspect the committed current
  owner and fresh attempt identity, plus a separate eligible invocation to
  show the test did not serialize all work permanently.
- Hold execution after a successful claim while another bounded store
  operation completes; no transaction may remain open while the handler runs.
- Drive a controlled provider clock around the deadline. Race renewal with an
  expiry observation and recovery, then attempt a stale renewal using the old
  token and old deadline. Assert the winning persisted state and that no stale
  observation can replace the newer owner.
- Crash or close at claim-commit boundaries, reopen, and reconcile the actual
  state before retrying. Expiry/reclaim establishes a distinct attempt while
  preserving logical identity, stored selection and ordering key even if the
  registry changes. Verify that no routing predicate runs during reclaim.
- Cover cancellation, terminal/ineligible work and invalid identity inputs at
  their actual ownership boundaries without broadening #62 into policy,
  completion, publication or provider-specific external-effect guarantees.

The scope is a single-host store. #63 owns fenced outcomes, #65 retry policy and
#66 public-target/key ordering. Test results for this planning PR do not claim
any of them or complete #62.
