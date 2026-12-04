# Proposed outbound HTTP resource contract for #80

**Status: shared boundaries are subject to the separate [scoped decision](issue-80-decision.md); not implemented.** This document
proposes the contract requested by [#80](https://github.com/gajo357/dsharplang/issues/80).
It does not change D# syntax, add a public runtime API, enable packages or
claim transport behavior. The per-issue [plan](issue-80-plan.md) records scope
and checks. The later setup [#246](https://github.com/gajo357/dsharplang/issues/246)
and implementation [#247](https://github.com/gajo357/dsharplang/issues/247)
remain separate; #80 stays open until their acceptance is complete.

## Existing boundaries and proposed surface

The [actor handoff, sections 5–6](../DSharp_Actor_Runtime_Instructions.md#6-mandatory-http-implementation-ihttpclientfactory)
selects `IHttpClientFactory`/`AddHttpClient` for built-in HTTP in both ASP.NET
and background-only hosts. It requires finite named registrations, a client
acquired per bounded operation or attempt, request-local context, disposal,
deadlines, cancellation, isolated cookies and initially disabled automatic
retries. It does not define the D# resource spelling, a response type or an
error union. The lifecycle and foreign-boundary decisions
[DEC-07](DEC-07.md) and [DEC-06](DEC-06.md) keep borrowed handles scoped,
require cleanup on all exits and distinguish cancellation from unrelated faults.
The host registry and resource binding are owned by #58 and #45; this proposal
specifies what their HTTP integration must preserve, not how to implement them.

For review, the first adapter should expose a bounded request operation to a
scoped actor resource and return either an owned immutable response value or a
classified operation failure. The response contains the status, selected copied
headers and bounded copied body bytes; an HTTP status alone, including a non-2xx
status, is a response, not an implicit transport failure. Applications may map
status to their own business errors. Exact D# names, header selection and byte
value types are not frozen here. No raw `HttpClient`, request, response, stream,
foreign mutable buffer or factory escapes into D# data, a message, a durable
result or diagnostic chain. General streaming and arbitrary polymorphic CLR
exposure are out of scope.

## Registration, ownership and concurrent isolation

1. Configuration declares a finite set of nonempty names and their client
   settings before work is admitted; reject unknown names and invalid settings
   rather than deriving a client name from a message or tenant. Configuration
   and dependency graph validation belong to #58. The proposed operation selects
   only a configured name; it does not create registrations or resolve a service
   locator from actor code.
2. A shared, concurrency-safe adapter may retain its factory and immutable name.
   Each bounded operation or configured attempt obtains a client from that
   factory. Dispose the client wrapper when its attempt ends; factory-managed
   handlers and connection pools retain their own lifetime. Do not construct a
   separate production `HttpClient` pool or hold a factory client indefinitely.
3. Each attempt owns a fresh request and its content. After send, it owns the
   response and any body stream until copying completes. Dispose each acquired
   object on success, bad status, failed copy, fault, timeout and cancellation;
   if acquisition fails, clean up only what was acquired. Await asynchronous
   cleanup where applicable. Do not claim cancellation finished cleanup before
   underlying work has stopped. Respect the applicable #45 cleanup semantics.
4. Copy request headers, authorization context and body into per-operation
   objects; do not mutate shared client defaults. Copy response data before
   returning it, enforce an explicitly configured finite response-size limit
   while reading, and fail without returning a truncated success if exceeded.
   The actual limit is host configuration, not a number chosen here.
5. Disable shared automatic cookies by default. Cookie-requiring integrations
   must explicitly provide an isolated cookie context and demonstrate no
   cross-invocation or cross-tenant sharing; do not rely on a pooled shared
   handler's mutable cookie container. This proposal does not settle the public
   cookie API or let cookie isolation create unbounded client registrations.

## Outcomes, deadlines and retries

The following mapping is proposed for review; names and D# representation are
intentionally deferred. A successful bounded read produces a response value
regardless of HTTP status. Invalid configuration or an unconfigured name is a
startup/configuration failure. Transport failure before a usable response,
response-body read failure and response-size limit exceeded are distinct
operation failures; none is silently converted to an HTTP status or business
`Result.Error` chosen by the adapter. Diagnostics may retain a safe failure
category and operation context but must not include credentials, authorization
headers, cookies, request/response bodies or secret query values.

Each operation receives the owning invocation's cancellation signal and a
configured finite deadline. A cancellation associated with the signalled
owning token is cancellation, not a domain failure. A deadline expiry is a
separate timeout outcome when its own deadline signal is established. If both
are signalled before classification, prefer owning cancellation; if provenance
cannot be established, preserve an execution fault rather than guessing. The
adapter requests cancellation, awaits the actual operation's termination and
then cleans up; a timeout or cancellation does not prove a remote write did
not happen. External writes may already have taken effect and need stable
idempotency or reconciliation.

No automatic HTTP retry is enabled initially. A future explicitly configured
policy must bound HTTP attempts per actor attempt, report the configured counts
and preserve the separately configured actor retry count. It may retry a write
only when the integration has an explicit repeat-safe/idempotency contract or
reconciliation strategy; a deadline alone never establishes safety. It must
not multiply retries invisibly or convert a business HTTP response to an
execution retry by default. Circuit breaking, streaming and general resilience
policies require separate work.

## Acceptance and verification handoff

| Requirement | Evidence required from the implementation children |
| --- | --- |
| Finite configured names and factory ownership | #246 resolves `IHttpClientFactory` from the same registration in both host types; #247 records per-attempt factory calls and rejects an unknown name before send. Verify no unbounded dynamic names or alternative production client path. |
| Ownership on every exit | With a controlled factory/handler and local fake server, #247 observes exactly-once disposal of acquired request/content/response/stream and client wrapper on success, non-2xx response, send fault, failed read, size limit, timeout and cancellation. Include failures at partial acquisition. |
| Scoped data and isolation | Run overlapping invocations with distinct headers, credentials, bodies and explicit cookie contexts. Assert each sees only its own data and that returned bytes are copied. Verify bounded reads and no handles in returned data or diagnostic chains. |
| Deadline, cancellation and faults | Use controlled gates to distinguish owning-token cancellation, adapter deadline and unrelated/unknown cancellation. Exercise the simultaneous-signal rule, late completion and cleanup; a timed-out write remains uncertain. Check that diagnostics redact secrets. |
| Retry boundaries | Assert zero automatic retries by default, then count explicitly configured HTTP attempts per actor attempt. Test a repeated write with a stable idempotency mechanism or explicit reconciliation, and that unsafe writes are not retried without that contract. |
| Verification integrity | #246 supplies pinned dependencies, locked restore, nonzero discovered tests and a trusted verifier whose deliberate failing test is rejected, followed by a clean pass. Run compiler regressions and retain compiler-only and background-only builds without optional HTTP dependencies. |

No live service, retry policy or durability guarantee is established by this
proposal. Header selection, public type/spelling, cookie isolation mechanism,
configuration values and exact failure representation must be resolved by the
appropriate reviewed contract/implementation work. Their being deferred does
not block reviewing the boundaries above and does not adopt a default for them.
