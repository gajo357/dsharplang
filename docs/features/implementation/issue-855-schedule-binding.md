# Proposed checked host binding for durable schedules

[Issue #855](https://github.com/gajo357/dsharplang/issues/855) scopes this
review for [#70](https://github.com/gajo357/dsharplang/issues/70). The existing
[checked Cron descriptor](issue-260-plan.md) carries the actor-local name,
message type and raw expression. The
[SQLite occurrence transaction](issue-849-plan.md) currently receives a typed
route and message from its internal caller. A host integration needs to prove
those inputs belong to the persisted revision before it can drive the store.

## Prepare an explicit binding before readiness

- Identify the resolved actor, its checked Cron descriptor and the already
  registered public target explicitly. A descriptor, import, actor registration
  or saved store row alone supplies no registration. Compare resolved type
  identities and stable target IDs. Verify that the descriptor's declaring
  actor is the registered default actor. Require the same nominal input as the
  descriptor and a route that can enter the existing durable targeted queue.
- Supply the application-scoped schedule name, revision, immutable typed message
  (or Unit), resolved calendar and recovery policy through startup wiring.
  Validate the complete declaration set for duplicate names, invalid calendar or
  recovery policy, missing or mismatched rule data, incompatible target and codec,
  and scope of the bound RuntimeStore. A schedule and its destination must use
  the same transactional store for the same application. Validate the whole set
  before activating a schedule so an invalid entry cannot leave work behind.
- For an initial integration, accept one default-only target registration with
  an executable, compatible typed input/result codec. Resolve the target from
  the host's frozen registrations. This establishes a concrete implementation
  identity without running a selection predicate during restart. A route with
  specializations is outside this first integration and must fail explicitly.
  A later slice can define when to select a specialization and which identity
  it must preserve. The existing selector and executor continue to serve their
  current callers.
- Encode the supplied message once against the checked nominal input before
  installing the definition. Freeze the encoded bytes and the exact input and
  result contract identity. No callback, resource, live actor or service is
  part of the durable definition. Opening a host or reconciling a definition
  does not run a handler.

## Bind the definition to one revision

Persist the existing calendar, activation and recovery fields with the stable
public target ID, concrete implementation ID, exact input and result contract
metadata, and immutable encoded payload. Include any queue admission settings
used at occurrence creation, such as the supported fixed retry policy, in the
comparison for that revision. Compare the values that the queue will actually
use. Equal names, CLR types, human-readable contract IDs or calendar text alone
cannot establish compatibility. Copy mutable buffers before storing them.

An identical registration after reopening is idempotent and retains progress
and discard accounting. If a configured route, codec, encoded payload, enqueue
settings or rule snapshot differs, reject binding to that revision before
creating an occurrence. Report the schedule, revision and incompatible field
without exposing the stored message. A legacy calendar-only row stays inert
until an explicit lifecycle operation verifies its history and binds or retires
it. Existing queued work remains available to the normal executor.

Collect only against an immutable binding read from the same bound store.
A completed scan does not authorize a caller to supply replacement target or
payload data. Compare the revision, binding and progress again in the transaction
that enqueues selected work. The invocation receives the ordinary targeted
request, a pinned implementation, its frozen retry settings, and the original
scheduled UTC instant. Existing occurrence uniqueness and normal queue retries
continue to own logical deduplication and execution.

## Activate or remove a revision

On replacement, validate the new definition independently. The old definition's
binding and calendar supply work at or before the chosen UTC boundary. Write the
new definition and binding with starting progress at that boundary as part of the
same transaction that commits the old batch and retires the old revision.
The new binding owns only later instants. Missing old rule data or ambiguous
binding prevents the handoff and leaves committed progress intact. Removing a
schedule retains previously queued work and retires the revision without
materializing the abandoned interval. A missing declaration at startup is not a
removal request.

## Implementation handoff

| Slice | Verification evidence |
| --- | --- |
| Internal startup validation and immutable binding | Explicit opt-in and exact nominal compatibility. Reject duplicate names, cross-application/store targets, unsupported route kinds, missing codec and changed input before schedule work. A checked descriptor and a registered actor by themselves produce no schedule. |
| Bound SQLite definition and enqueue | An identical second host keeps original progress. Changes to route, contract, bytes, rules or retry settings refuse the same revision. A calendar-only row stays inert. Two hosts and process death on each side of commit preserve pinning and uniqueness. |
| Revision lifecycle and generated-host proof | Use old payload through a due activation boundary and new payload strictly after it. Test rollback with an incompatible replacement, stale recovery after removal and ordinary retry after reopening. Run the checked generated handler against a real bound store. |

This proposal requests review for the internal binding boundary. Source
registration spelling belongs to [#54](https://github.com/gajo357/dsharplang/issues/54).
Public hosting APIs, production IANA loading, automatic polling, and the
ordinary due versus missed-occurrence transition require their own scoped reviews.
