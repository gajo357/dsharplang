# OPS-05: business changes and actor submission

**Status: scoped design decision for review; effective when reviewed and merged.**
This design addresses [#95](https://github.com/gajo357/dsharplang/issues/95)
using the reviewed shared resource boundaries in [#77](issue-77-decision.md),
[DEC-04](DEC-04.md), [DEC-06](DEC-06.md), [DEC-07](DEC-07.md) and the
[actor handoff](../DSharp_Actor_Runtime_Instructions.md). The
[issue plan](issue-95-plan.md) records the base, prerequisites and checks.
The first business-database driver was selected separately in the
[#244 decision](issue-244-provider-decision.md); public D# API, relay
implementation, encoding and retention values remain separate. No example below
is working D# syntax.

## Scoped decision

Subject to review and merge, use the boundaries below for separately scoped
business-store outbox and relay work: atomically record the business change and
intent in the business store, finish and release that transaction before
dispatch, preserve the original semantic submission identity across retries,
and reconcile unknown commit or acceptance outcomes. Respect the runtime's
frozen publication deliveries and its explicitly bounded deduplication guarantee;
when a safe retry cannot be established, retain the intent for reconciliation.
These requirements do not assert that the current runtime provides any of those
operations. The provider implementation, concrete schema, relay implementation,
public APIs, encoding and retention values remain separate work. #95 stays open
until this selected-driver and relay handoff is reviewed and merged.

## Boundary and responsibilities

The application owns its business schema and migration, command idempotency,
outbox records and relay progress in the business database. RuntimeStore owns
actor admission, submission deduplication, the accepted receipt/status and, for
publication, the frozen subscriber deliveries. A relay is independently started
and recoverable; it is not part of the business actor's open transaction. The
business database and RuntimeStore cannot atomically commit together under this
design. An acknowledgement means RuntimeStore accepted responsibility under its
configured durability contract, not that a handler finished or an external
side effect happened exactly once.

A transaction's connection, readers and handles remain inside its bounded scope.
Commit or resolve the business transaction and release that scope before the
relay calls the dispatcher. A rollback does not undo HTTP, filesystem, another
database or RuntimeStore effects. A cleanup failure after a known successful
commit does not turn that commit into a rollback. Actor attempts and relays can
repeat: application effects require stable operation identities and uniqueness,
another proven repeat-safe mechanism, or explicit reconciliation.

## Example: record an invoice and its notification

An invoice actor receives a command carrying a stable application operation ID.
Conceptually, within **one business database transaction**, that actor:

1. Inserts the invoice change under that ID, enforcing a unique business key.
   Reuse with conflicting semantic input is an error, not a second update.
2. Inserts an outbox intent with a stable submission ID, operation kind
   (targeted Dispatch or publication), immutable target/contract and message
   data, relevant submission options, and the schema/version information needed
   to reproduce the **same semantic request**. A unique constraint prevents a
   second intent for the same logical submission. This is application-owned
   state, not a RuntimeStore receipt or an actor handle.
3. Requests commit, observes its outcome and releases all transaction resources.
   It does not call an actor while the transaction is live. If the transaction
   is known rolled back, neither the invoice update nor intent is committed. If
   commit is unknown, do not claim either rollback or success: reconcile the
   stable business operation and intent with an authoritative business-store
   read after the uncertain operation has actually settled. Absence is not proof
   of rollback while a commit may still complete.

After a known commit, an independent relay reads committed pending intents. It
submits the frozen logical request with the same application-scoped submission
identity on every attempt. Before the first submission, the selected contract
and codec must be able to reproduce and compare the request without silently
changing its meaning across deployments. If that cannot be established, retain
and block the intent for repair rather than inventing a wire representation or
submitting a different request under the old identity. #78 owns the encoding
contract; #61 and #69 own durable targeted and publication acceptance.

The relay can use a business-store claim or lease to coordinate workers, but a
claim expiry does not prove a previous worker stopped. Its progress writes must
reject stale ownership, and overlapping sends must still use the identical
submission ID and request. The selected driver/relay issue must specify atomic
claim, fencing, recovery, database isolation and the behavior of an in-flight
worker. The design does not choose a lock primitive or assume an external call
can be cancelled by expiring a lease.

## Acceptance, uncertainty and retention

A pre-acceptance validation or commit rejection is not an acceptance receipt. A
lost response or timeout after a send can instead mean the RuntimeStore committed
acceptance; it is **unknown**, not rejection. Retain the pending intent and its
exact identity/request. A known permanent rejection stays visible for repair or
explicit reconciliation rather than being reported as delivered. Use an
authorized status lookup where available, or
retry the same semantic request with the same identity only while the runtime's
documented deduplication guarantee applies. The runtime must resolve a matching
retained submission before re-evaluating a changed registry, selection,
subscription set or capacity; conflicting reuse is rejected. A hash alone is
not sufficient proof that requests match. A known receipt/status can be recorded
in the business outbox progress after acceptance; recording it cannot atomically
commit with RuntimeStore acceptance.

DEC-04 requires an explicitly configured finite positive deduplication horizon,
measured from acceptance, and preserves active or retained actionable work for
its documented lifetime. The relay must use an implementation-proven conservative
retry deadline and an authoritative status/retention contract. It must not infer
an acceptance timestamp from a lost response or assume a universal duration. If
it cannot prove the retry is within the supported horizon, or status is expired,
unavailable or ambiguous, stop automatic resubmission and require explicit
reconciliation. The selected implementation must specify clocks, bounds,
authorization, retention configuration and operational handling before enabling
this path. This design makes no assertion that the current dispatcher exposes
stable-ID submission or status lookup.

Targeted Dispatch records the accepted logical invocation/receipt and pinned
selection. Untargeted Dispatch records the accepted publication receipt and its
frozen explicit subscriber set; zero subscribers is a valid accepted publication.
The relay must not turn publication into a targeted call or reconstruct a new
subscriber set on retry. A publication receipt says nothing about individual
subscriber completion. Multiple instances of one subscription compete for its
logical delivery, while its execution remains at least once.

## Crash and recovery matrix

| Interruption | Durable facts and required recovery |
| --- | --- |
| Before the business transaction commits | No committed invoice/outbox pair is assumed. On known rollback, a retry uses the same business operation ID; on uncertain commit, first reconcile authoritative business state after the original operation settles. Do not submit an unproven intent. |
| After business commit and before dispatcher submission | The committed outbox intent is discovered after restart and sent with its original identity and semantic request. Business work is not repeated merely because the relay restarts. |
| After submission is sent but acknowledgement is unknown | Keep the intent pending. Look up the original identity or perform a safe matching retry within the established deduplication horizon. A timeout is not proof of non-acceptance. |
| After RuntimeStore acceptance but before relay progress commits | Retry or query the same identity; a matching retained request returns the original receipt/status and, for publication, the frozen delivery set. A conflicting request fails. Persist progress idempotently once observed. |
| After the deduplication guarantee can no longer be established | Do not silently assign a new identity or automatically resend. Block for application/operator reconciliation against durable business and runtime evidence. |
| After relay progress commits | Restart observes recorded acceptance and does not create another logical submission. Retention/cleanup of business outbox records follows an explicit application policy compatible with audit and reconciliation needs. |

The separately defined **same-RuntimeStore** operation can atomically commit a
fenced actor completion with validated follow-up acceptances (#68); that narrower
transaction does not include an external business database. An outbox coordinates
separate stores through recovery, not a cross-store atomic commit.

## Evidence and implementation handoff

The first selected business provider is PostgreSQL/Npgsql under
[#244](https://github.com/gajo357/dsharplang/issues/244), with isolated setup
in [#484](https://github.com/gajo357/dsharplang/issues/484). The independently
scoped relay handoff is [#494](https://github.com/gajo357/dsharplang/issues/494).
Both implementations remain open.
They must supply schema migrations, a unique operation/submission identity and
conflict checks, claim/fencing and restart behavior, safe retention and an
operator reconciliation path. Driver and dependency choices belong to their
separate reviewed decisions, not this design.

Use a real selected business provider and a trusted RuntimeStore test harness with
controlled barriers and fault injection. Demonstrate: atomic business update plus
intent and known rollback; commit-unknown reconciliation; crash at each matrix
boundary; duplicate and concurrent relay attempts with one logical acceptance;
conflicting reuse rejection; a changed registry after lost acknowledgement; a
publication with zero and multiple frozen subscriptions; and an expired or
unverifiable deduplication horizon that blocks automatic retry. Verify stale relay
owners cannot commit progress, and separately demonstrate how duplicate external
effects are prevented or reconciled. Check scope release before dispatch, no
secret/handle leakage, and preserve primary versus cleanup faults.

These are future tests, not current runtime evidence. #61/#69 must implement and
verify acceptance and publication, #78 must supply approved encoding and semantic
comparison, #77's provider children own real resource behavior, and their setup
issues must provide pinned dependencies and trusted failure/clean checks. Record
actual provider, durability, retention and authorization limitations in the later
implementation. No test double alone establishes crash durability or exactly-once
external side effects.
