# Test observation model proposal for #94

**Status: proposal for review, not approved or implemented.** This bounded
proposal for [#94](https://github.com/gajo357/dsharplang/issues/94) refines the
[existing test API proposal](issue-94-test-api-proposal.md)'s unresolved
observation and pending-outcome representation. It proposes semantic
alternatives, not public D# names, signatures, package or implementation. The
[plan](issue-94-observation-model-plan.md) records scope and verification.
The issue requires applicable setup paths and pinned dependencies before API
approval; merging this proposal would not satisfy that gate, approve the API or
complete #94.

## Proposed evidence and observation model

Every observation identifies the boundary that produced it: a component fake,
a selected application host with its stated store, or a selected real-provider
conformance run. A component fake can report that it recorded a call and can
supply a labeled test token. Neither is a committed acceptance receipt or proof
that another actor executed. An application-host observation reports only what
its selected host/store actually established. A volatile store's acceptance is
not a durability claim; a real-provider run is not automatically proof of
restart recovery unless that recovery was actually exercised. These evidence
labels are conceptual, not names of available test helpers.

Represent three related observations independently rather than flattening them
into one success/failure value:

1. **Submission acknowledgement:** a known rejection of the current request;
   acceptance established by the selected store, with an identity only where
   that contract supplies one; or acknowledgement unknown when acceptance
   cannot be established. A rejection means this request did not create a new
   accepted invocation; it does not erase or rule out an earlier invocation
   with a conflicting identity. Unknown must not be rewritten as rejected or
   accepted merely because a caller timed out.
2. **Execution observation:** unobserved or pending at the observation point;
   normal completion carrying the declared result (including `Unit` or a
   business `Result.Error`); execution fault; or terminal cancellation only
   when the owning runtime establishes that outcome. A component test may
   report its own observed execution, but a recorded fake call alone cannot
   populate a downstream actor's result. A pending sample is not a terminal
   result or evidence that an uncooperative effect stopped.
3. **One wait observation:** a completed wait, a wait timeout, or cancellation
   of that wait. A wait timeout is not itself rejection, terminal execution
   cancellation or rollback. A later observation may show a completion or a
   still-unknown outcome; it must use the selected runtime's actual identity and
   inspection guarantees, not an invented handle or unconditional second await.

These are independent dimensions of evidence, not a proposed new production
state machine. An implementation may expose only observations its selected
boundary can support; it must not manufacture missing values. It may present a
single immutable snapshot or separately typed observations, but the distinctions
above must remain inspectable. Exact types, error payloads, source spelling,
serialization and an operation for obtaining each observation remain open.

## Illustrative controlled sequences

- A fake dispatcher records a detached call. Its observation is a recorded
  component call; no accepted receipt, durable commit or subscriber completion
  follows merely from that record.
- A selected host establishes acceptance and a barrier holds the handler. The
  test can observe accepted plus pending if that host exposes both facts. A
  caller's bounded wait then times out; after the barrier opens, a separate
  supported observation may report the actual terminal result. The timeout did
  not cancel the handler or undo its effects.
- A response is lost around an acceptance boundary. Until the selected store's
  supported reconciliation resolves it, report acknowledgement unknown. A
  retry or lookup must use the owning store's real identity, conflict and
  retention rules; this proposal neither guarantees such a lookup nor converts
  a volatile result into durable recovery evidence.
- A handler returns a declared business `Result.Error`. That is a normal
  completed declared result, not a retryable execution fault. A thrown fault,
  explicit cooperative cancellation and cleanup fault remain separately
  observable when the chosen runtime provides them.

These examples describe intended distinctions only. They do not claim current
host, retry, receipt, queue, HTTP or scheduler APIs exist.

## Verification and ownership handoff

Before claiming #94 implementation, the owning setup must supply exact enabled
projects, pinned dependencies and trusted failure/clean commands. Tests should
use controlled barriers and clocks to exercise a recorded fake call, an actual
host rejection, accepted-but-held work, wait timeout and late completion,
unknown acknowledgement and supported reconciliation, business error versus
fault, cancellation and cleanup failure. Assert provenance and the absence of
invented durable or downstream claims in each case. Use a real selected provider
and process/restart controls only for durability claims. HTTP routing/binding
belongs to its separate child; a direct actor call is not an HTTP test.

[#57](https://github.com/gajo357/dsharplang/issues/57) owns public Invoke wait
semantics, [#61](https://github.com/gajo357/dsharplang/issues/61) owns durable
admission, and #58/#64/#83 own host registry, durable execution and HTTP
preprocessing. Their current implementation is not supplied by this document.
The existing `VolatileTargetedStore` is an internal reference model, not a
production store or proof of durability. Public API shape, clock/scheduler
controls, replacement and disposal semantics, access/redaction and provider
setup remain with their owners. #94 remains open.
