# Scoped shared resource decision for #77

**Status: decision for review; effective when this decision is reviewed and merged.**
This decision accepts the shared database and filesystem boundaries in the
[#77 proposal](issue-77-proposal.md), as scoped below. It does not implement a
provider, bind a host, select a public D# API or complete [#77](https://github.com/gajo357/dsharplang/issues/77).
The proposal reviewed here is Git blob `83ce62724f7c68137f8b1373203dbef2619c3148`
on base `95e9a482be412befcfb016edba7fe4d559749925`; this change only adds a
decision link to its status line. The
[issue plan](issue-77-plan.md) records the review and verification.

## Accepted boundaries

The reviewed proposal is consistent with the adopted resource and lifecycle
rules in [DEC-07](DEC-07.md), the merged interop boundary in [DEC-06](DEC-06.md)
and the [actor handoff](../DSharp_Actor_Runtime_Instructions.md#5-replace-services-with-resources).
Subject to review and merge, the following are requirements for the separate
provider work, not claims about current runtime behavior:

1. Share only configured, concurrency-safe infrastructure; an invocation scope
   owns its borrowed connection, reader, transaction, file or stream. Track
   foreign operations through actual completion and cleanup; cancellation alone
   is not evidence that a handle is safe to reuse. A live transaction ends before
   a durable actor wait, cross-actor invocation or restart boundary.
2. Commit is explicit and only covers the chosen database transaction. Report
   known rollback, unknown commit and cleanup failures distinctly; never infer
   rollback or automatically replay an uncertain commit. Return a connection to
   the pool only when the selected driver's contract establishes it is safe;
   otherwise quarantine or dispose it. Repeated external effects require a
   repeat-safe identity/mechanism or explicit reconciliation.
3. A filesystem capability states an allowed root and operations. Enforce it at
   the actual operation against traversal and symlink/rename races, failing closed
   where confinement cannot be established. Ordinary writes can be partial;
   explicit atomic replacement has only the documented guarantees of its chosen
   implementation. Neither transaction nor filesystem cleanup undoes arbitrary
   external effects.
4. Do not put live handles or secrets into messages, persisted outcomes or
   diagnostic chains. Runtime observation retains primary and cleanup faults as
   required by the lifecycle decisions; this does not change the existing D#
   `using` rule where a cleanup exception can supersede an in-flight outcome.

The proposal's acceptance-to-evidence table remains part of this decision. The
[#244](https://github.com/gajo357/dsharplang/issues/244) database child must
supply real-driver pool, transaction, ambiguity and cleanup evidence; the
[#245](https://github.com/gajo357/dsharplang/issues/245) filesystem child must
supply real-filesystem confinement, partial-write and explicit-replacement
evidence. Both need their applicable setup and host binding, generated D# and
negative escape tests, concurrent scopes, failure/cancellation controls and
trusted failure/clean verification. A document review is not that evidence.

## Deferred decisions and downstream use

No database driver, filesystem primitive or platform guarantee, exact error
representation, public D# names, provider registration syntax, dependency,
secret-provider API or outbox mechanism is selected here. #10, #45, #58 and #75
retain their setup, lifetime, binding and secret-initialization responsibilities;
#244/#245 own provider-specific choices and tests. [#95](https://github.com/gajo357/dsharplang/issues/95)
owns coordination with a separate RuntimeStore. Once this scoped decision is
reviewed and merged, #95 can use these shared boundaries for its design without
assuming those implementation prerequisites are complete. It must still satisfy
its other stated prerequisites. This is not an atomic cross-store, exactly-once,
crash-durability or distributed-transaction guarantee.
