# Scoped outbound HTTP resource decision for #80

**Status: decision for review; effective when this decision is reviewed and merged.**
This decision accepts the bounded outbound HTTP behavior in the
[#80 proposal](issue-80-proposal.md), as scoped below. It does not implement an
adapter, select public D# names or complete [#80](https://github.com/gajo357/dsharplang/issues/80).
The proposal reviewed here is Git blob `f1e35521499b961a6679f79e83a0fb55df6dfad1`
on base `037e61597d2c5291075b48ff83cd414cbca9ddc2`; this change only adds a
decision link to its status line. The [issue plan](issue-80-plan.md) records
scope and verification.

## Accepted boundaries

The proposal aligns with the mandatory factory and ownership requirements in the
[actor handoff](../DSharp_Actor_Runtime_Instructions.md#6-mandatory-http-implementation-ihttpclientfactory)
and the merged [DEC-06](DEC-06.md) and adopted [DEC-07](DEC-07.md). Subject to
review and merge, these are requirements for later setup and adapter work, not
claims about current runtime behavior:

1. Both web and background-only hosts use the same explicitly configured,
   finite set of named registrations and `IHttpClientFactory`. Reject an unknown
   or invalid name; an actor cannot create unbounded dynamic registrations.
   A shared adapter may retain the factory and immutable configured name, but
   obtains and disposes a client wrapper per bounded operation or configured
   attempt. Factory-managed handlers and connection pools keep their own lifetime.
2. Each attempt owns its request and content, response and any opened stream
   until copying and cleanup finish. Return only bounded, copied immutable
   response data; a non-2xx HTTP status is a response rather than an automatic
   transport fault. Enforce a finite configured body limit and never report a
   truncated success. No client, mutable foreign buffer, stream, credential or
   live handle escapes into actor data or diagnostic chains.
3. Headers, authorization, body and cancellation belong to the operation, not
   shared mutable defaults. Disable shared automatic cookies by default; a
   cookie-using integration needs an explicit isolated context with no cross-host,
   cross-invocation or cross-tenant sharing. Diagnostics exclude credentials,
   cookies, authorization headers, bodies and secret query values.
4. The owning cancellation signal and a configured finite deadline are distinct.
   If both are signalled before classification, owning cancellation takes
   precedence; an unrelated cancellation without established provenance remains
   a fault. Request cancellation and wait for the underlying operation to stop
   before reusing borrowed resources or claiming cleanup completed. An
   uncooperative operation is not made safe merely by a deadline; host shutdown
   policy must report incomplete work rather than pretend it stopped.
5. Automatic HTTP retries are initially off. An external write timed out or
   cancelled after send has an uncertain outcome, not a proved rollback. A later
   explicitly reviewed policy must bound HTTP attempts per actor attempt, expose
   the separate counts and retry writes only under an explicit repeat-safe or
   reconciliation contract. It must not turn an HTTP response into an implicit
   execution retry or multiply attempts invisibly.

The proposal's acceptance-to-evidence table remains part of this decision. The
setup child [#246](https://github.com/gajo357/dsharplang/issues/246) must verify
one registration model in both host types, locked restore and trusted nonzero
failure/clean checks. Adapter child [#247](https://github.com/gajo357/dsharplang/issues/247)
must use a recording factory/handler and local fake server to prove per-attempt
acquisition and cleanup, timeout/cancellation/fault distinctions, retry counts,
response limits and concurrent header, credential and cookie isolation. Those
are future requirements, not evidence of an implemented provider.

## Deferred decisions and downstream use

Exact D# resource names, response and error representation, selected response
headers, byte value API, cookie-isolation mechanism, numeric settings, package
version and host binding remain with their separately reviewed owners. #10 owns
optional setup, #45 owns compiler lifetime enforcement and #58 owns host binding;
#246/#247 supply the concrete setup and adapter evidence. Once this scoped
decision is reviewed and merged, #246 can use these boundaries without assuming
its other setup prerequisites are complete. #80 stays open through both children.
General streaming, circuit breaking and broader resilience policy are outside this
decision. It makes no durability, exactly-once external effect or rollback claim.
