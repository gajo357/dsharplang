# Proposed database and filesystem resource contract for #77

**Status: shared boundaries are subject to the separate [scoped decision](issue-77-decision.md); not implemented.** This document
addresses the shared design requested by [#77](https://github.com/gajo357/dsharplang/issues/77).
The [plan](issue-77-plan.md) records scope and checks. The database child
[#244](https://github.com/gajo357/dsharplang/issues/244) and filesystem child
[#245](https://github.com/gajo357/dsharplang/issues/245) own their own setup,
implementation and provider-specific evidence; #77 remains open through them.
No D# spelling, driver, dependency, public error type or runtime binding is
adopted by this document.

## Boundaries already selected

The [actor handoff](../DSharp_Actor_Runtime_Instructions.md#5-replace-services-with-resources)
requires explicit actor resource dependencies, shared concurrency-safe adapters,
bounded connection/transaction/file ownership and cleanup on completed exits.
A transaction must end before a durable actor wait, cross-actor invocation or
restart; live handles cannot be messages, persisted results or diagnostic data.
The adopted [DEC-07](DEC-07.md#proposed-scoped-operations-and-resources)
distinguishes shared pools from scoped borrows, requires a distinct unknown
commit outcome, and requires operation-time filesystem confinement rather than
only checking a string prefix. [DEC-06](DEC-06.md#proposed-tasks-cancellation-disposal-and-callbacks)
requires tracking foreign tasks through actual completion, cancellation
provenance and scoped disposal. These are not claims that current host binding
or any selected provider already implements those rules.

For review, this proposal describes typed, explicitly bound capabilities. Host
registry #58 owns actual binding and startup validation; #45 owns compiler
resource-lifetime enforcement; #10 owns optional dependency and verifier setup;
and #75 owns secret initialization. Provider integration must respect each
boundary once implemented. #95 owns the separate-store outbox design, not this
resource contract. Exact public types and application registration are left to
their owners; illustrative names here do not define D# syntax.

## Shared ownership and outcomes

A host can share a configured concurrency-safe data source or filesystem adapter
across invocations. Each operation obtains only the bounded capability it needs;
connections, readers, transactions, files and streams are owned by a scope, not
by messages or global mutable invocation state. Scope exit waits for tracked
foreign work to finish, then releases acquired objects exactly once, including
on failure and cooperative cancellation. Cleanup is not cancelled merely
because the operation token is signalled. If a foreign operation has not stopped,
requesting cancellation is not proof it has stopped or that its borrowed handle
can be safely reused. Shutdown escalation remains host policy.

The runtime must retain both a primary fault and any cleanup fault as required
by DEC-06/07; no cleanup fault is silently ignored. This does not rewrite the
existing D# `using` language semantics in #45, where a cleanup exception can
supersede an in-flight outcome. The integration tests must distinguish these
layers and verify the behavior of each rather than silently selecting one.
Diagnostics must not include secrets, live handles or unrestricted file or
query contents. Exact fault representation and redaction fields remain for a
reviewed implementation contract.

## Proposed database boundary

- A configured provider owns a shared pool/data source; each bounded operation
  borrows a connection. A transaction exclusively owns its borrowed connection
  until it finishes and all associated readers are closed. Multiple ordinary
  awaited operations may run within that transaction; the provider must not
  return the connection to the pool while any reader or operation is active.
- Commit is explicit. A successful commit means only the selected database's
  transaction committed. Scope exit without known successful commit attempts
  rollback when the selected driver can establish it is active and uncommitted.
  Known rollback is distinct from a failure to roll back. A commit error, lost
  connection or cancellation during commit can leave the outcome unknown; do
  not report rollback or automatically replay in that state. A known successful
  commit is not undone by later cleanup failure. Expose these distinctions
  without choosing a public D# type here.
- The selected driver's contract must determine when a connection can safely
  return to the pool and when it must be quarantined or disposed after fault,
  cancellation, uncertain commit or failed cleanup. If safety cannot be
  established, do not return it as healthy. The driver, pool implementation,
  isolation levels and timeout values are deliberately not chosen here.
- Retried actor attempts can repeat a write. A supported write example must use
  stable operation identity and uniqueness, another demonstrably repeat-safe
  mechanism, or explicit reconciliation. A transaction on the business store
  does not atomically commit RuntimeStore, HTTP or filesystem effects. #95 owns
  a reviewed cross-store outbox/equivalent design; no exactly-once or distributed
  transaction guarantee is inferred from this proposal.

## Proposed filesystem boundary

A host supplies a finite capability consisting of an allowed root and permitted
operations. The adapter enforces that capability at the actual open, read,
write, rename or replacement operation, including traversal, symlink and rename
races. A normalized string prefix check alone is insufficient. Use appropriate
handle-relative operations or an equivalent platform mechanism; fail closed
when confinement cannot be established. This proposal does not choose a specific
OS primitive, grant symlink following, or promise cross-process synchronization.

Each opened file and stream belongs to its bounded operation and is closed on
all completed exits. Ordinary writes may leave a partial result after a fault or
cancellation; no implicit rollback is claimed. Atomic replacement is a separate
explicit operation, with its supported same-filesystem, visibility and durability
conditions documented by the selected implementation. A successful API return
must not be presented as crash-durable beyond what that implementation proves.
Repeated file effects under actor retry need an explicit repeat-safe strategy or
reconciliation; a path name alone is not proof of idempotency.

## Acceptance-to-evidence handoff

| #77 criterion | Evidence required before the owning child claims it |
| --- | --- |
| Shared pool and scoped transaction | #244 uses the selected real driver and pool. Run concurrent generated D# invocations with different scopes, exercise multiple awaited operations on one transaction, and verify a live transaction cannot cross the actor boundary. Check independent hosts, tracked readers and pool return. |
| Commit, rollback, uncertainty and release | Inject success, known rollback, commit ambiguity, failed rollback/cleanup, cancellation and a late-completing operation. Observe resource ownership, safe return or quarantine, and distinct primary/cleanup faults. Test repeated business writes using the selected idempotency/reconciliation mechanism. |
| Restricted files and retry | #245 uses a real isolated filesystem and concurrent actors. Attempt traversal, symlink substitution and rename races at operation time, including unsupported-platform failure. Inject partial write, cancellation and cleanup failures; separately test the implementation's documented atomic replacement and repeat-safe/reconciliation behavior. |
| No live handle escape | Compile negative message/result/diagnostic-chain and closure/task escape cases; execute generated D# with real provider resources and controlled suspension/failure/cancellation. Verify no other invocation observes a borrowed handle and cleanup finishes before scope exit. |
| Trusted setup and ownership | Each child uses a separately reviewed #10 setup with exact paths, pinned dependencies and nonzero discovered tests, demonstrates deliberate failure rejection and clean verification, and runs compiler regressions. #58 supplies binding; #75 supplies secrets; #95 supplies cross-store coordination. |

No driver, platform guarantee, outbox mechanism, registration syntax, public API
or error encoding is adopted here. The tests above are requirements for later
work, not evidence that the current runtime provides the behavior. This proposal
can be reviewed independently; implementing either child still requires its
applicable setup, binding and provider prerequisites.
