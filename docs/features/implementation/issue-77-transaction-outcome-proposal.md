# Database transaction-outcome proposal for #77

**Status: proposal, not adopted or implemented.** This bounded proposal for
[#77](https://github.com/gajo357/dsharplang/issues/77) addresses the transaction
outcome representation left open by its accepted
[shared-resource decision](issue-77-decision.md). It is effective only if
reviewed and merged. It does not select a public D# spelling, implement a
provider or host binding, or complete #77 or #244. The
[plan](issue-77-transaction-outcome-plan.md) records scope and verification.

## Proposed outcome boundary

For an operation that has started a database transaction, represent the
transaction's completion separately from the actor's business result and from
resource cleanup. The completion observation has three distinct states:

- **Committed:** the selected driver's contract establishes that this business
  database transaction committed. This says nothing about a separate runtime
  store, message delivery or another external effect.
- **Rolled back:** the selected driver's contract establishes that this
  transaction did not commit and was rolled back. A requested rollback, a
  cancellation signal, a caught exception or closing a connection alone is not
  that evidence.
- **Unknown:** the available evidence does not establish either committed or
  rolled back. In particular, an interrupted or failed commit acknowledgement
  can leave this state even if the client has stopped waiting. Do not translate
  it into rollback, success or permission to replay a write.

An operation that failed before starting a transaction is a setup/operation
failure, not a fabricated rollback observation. These labels describe semantic
states for review; case names, public types and D# spelling remain separately
owned. A successfully committed transaction is not undone by a later cleanup
fault. A failed cleanup must not turn an unknown outcome into a known one.

A business success or declared business error is not, by itself, evidence of a
commit or rollback. A provider may report a business result only under its
separately specified transaction contract, and the application chooses any
translation to its own error. Thrown faults and owning-invocation cancellation
remain distinct from business error values. If cancellation or another fault
prevents returning a normal operation value, preserve any known or unknown
transaction observation in the appropriate protected runtime observation; do
not swallow cancellation or fabricate a normal result to carry it. This
proposal does not define that observation's public API or persistence format.

## Cleanup, ownership and recovery

Track started work through actual completion before claiming that transaction
resources were released. Attempt rollback on scope exit only where the selected
driver establishes that the transaction is active and uncommitted; the result
is known rollback only when the driver's contract establishes it. Surface a
primary operation fault and any separate cleanup fault according to the adopted
lifecycle contract. Return a borrowed connection to a shared pool only when the
selected driver's documented contract establishes it is safe; otherwise
quarantine or dispose it. These rules do not guarantee cancellation can stop an
uncooperative operation or establish a universal driver-specific pool rule.

An unknown commit requires explicit reconciliation or a reviewed repeat-safe
mechanism, such as a stable business-operation identity and a uniqueness check;
it does not authorize an automatic replay. Retention and lookup limitations
must be reflected in whatever reconciliation contract is selected. The
adopted [outbox design](OPS-05.md) separately distinguishes uncertain business
commit from uncertain runtime acknowledgement. This proposal does not invent a
cross-store transaction, relay, exactly-once delivery or external-effect
rollback. Diagnostics and actor data must not include live connections,
transactions, readers, credentials or raw exception details.

## Acceptance and evidence handoff

| #77 requirement | Evidence required in the owning work |
| --- | --- |
| Explicit transaction completion | If adopted, #244 needs real selected-driver tests for a confirmed commit, confirmed rollback and an outcome that remains unknown when the driver cannot establish the result. A request to cancel or roll back is not itself that proof. |
| Release and cancellation | Controlled tests must await actual work and cleanup, retain separate primary and cleanup failures, and demonstrate safe pool return or quarantine under the selected driver contract. A pre-acquisition failure must not claim a rollback. |
| Repeated or uncertain write | Exercise the selected stable-identity or reconciliation mechanism, including conflict and unresolved cases, without claiming cross-store atomicity. #95 and #494 retain the outbox and relay boundary. |
| Actor and filesystem boundaries | #45 and #58 own actor lifetime and host binding; #245 owns filesystem operations and evidence. This document does not choose a filesystem primitive or claim confinement or generated-actor integration. |

The existing real PostgreSQL setup and narrow transaction tests do not prove a
production adapter, general unknown-commit classification, all cancellation
paths or pool quarantine. Exact public representation, driver mappings, secret
initialization and host setup remain with their owners. #77 remains open through
its children and their required evidence.
