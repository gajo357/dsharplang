# Proposed provider receiver boundary for #129

**Status: proposal for review, not adopted or implemented.** [#129](https://github.com/gajo357/dsharplang/issues/129) requires partial application to preserve receiver dispatch and lifetime, including interface and default methods. Its [target](../DSharp_Pipes_and_Logging.md#3-automatic-partial-application) specifies evaluation and async timing, but the adopted [#43 contract](issue-43-contract.md) treats interface/service references as execution capabilities, rejects lambda capture, and defers method partials. This document offers a narrow lifetime candidate and evidence map; it does not change a compiler rule or close #129. The [plan](issue-129-plan.md) records this slice.

## Existing guarantees and the gap

A partial captures the callable receiver and supplied positional prefix exactly once, in source order, and runs the body only on each saturated invocation. Async partials start no task until saturation and return the same declared task without an implicit await. Supported interface calls preserve the actual receiver's dynamic dispatch and selected default/override behavior. None of those requirements alone authorizes a capability to escape.

The current checked #43 slice allows interface references as execution values in certain parameters, locals, returns and dependencies, but not as immutable data or lambda captures. A method partial would retain its receiver and therefore needs an explicit rule compatible with that restriction; treating it as an ordinary unrestricted immutable closure would silently widen the contract. The [actor handoff](../DSharp_Actor_Runtime_Instructions.md#5-replace-services-with-resources) and [#240](https://github.com/gajo357/dsharplang/issues/240) remove D# application service declarations while retaining ordinary interfaces and explicit providers. This proposal does not make the old service model permanent or choose host/provider registration.

## Choices for review

| Choice | Benefit | Unresolved cost |
| --- | --- | --- |
| Retain current rejection | Preserves existing capability-capture restrictions and tests. | Interface method partials remain unavailable; #129's related acceptance is not complete. |
| Bounded non-escaping receiver partial | Permit a uniquely resolved interface/provider receiver and immutable positional prefix only where a checker proves the partial remains inside the receiver's valid lifetime. | Requires an explicit borrowing/escape rule, exact allowed uses, diagnostics and async completion proof. It must not imply general lambda capture is safe. |
| Longer-lived method value | Allow returning or storing a partial when an owner can prove the provider remains valid. | Requires an adopted provider lifetime/ownership transfer contract across returns, hosts, wrappers and asynchronous work; current #43 does not supply one. |

For discussion, consider the middle option first, initially limited to a provably non-escaping partial that is saturated within the same checked expression. Its receiver and supplied immutable arguments would be evaluated once; its method body would run only after the remaining arguments are supplied. A later scoped-local or returned method value would require a separate reviewed lifetime rule. This is an **unadopted candidate**, not new syntax or permission to accept an expression today. Even this bounded candidate needs a precise rule for whether the partial representation counts as a prohibited capability capture and how the checker proves no escape.

A complete call through the selected interface must use the captured actual receiver, including the correct implementation or default override, not reconstruct a provider or bind by declaration order. A prefix argument that is a resource, builder, mutable foreign object, actor capability or another retained capability must not gain permission merely by being partially applied. Capturing or storing the resulting function inside data, a returned closure, an actor message, a queue, a generic wrapper or a foreign callback remains rejected until separately specified. No direct actor `Handle` call is introduced; actors use the dispatcher.

## Async and cleanup boundary

Saturating an async method may start work and returns its `Task<R>`; partial formation itself starts no task. Neither a same-expression restriction nor lexical scope exit proves the task has completed. For a provider or resource whose lifetime may end, reviewers must decide whether the permitted form requires a directly awaited completion within the owning scope, an explicit retained host lifetime, or continued rejection. A dropped or cancelled task cannot be assumed to have stopped using the receiver; cancellation is cooperative and does not roll back effects. Faults and business `Result.Error` stay distinct, with no implicit retry or conversion. Resource-handle capture and cleanup remain governed by [#45](https://github.com/gajo357/dsharplang/issues/45), not loosened by this proposal.

## Acceptance-to-evidence handoff

| #129 concern | Evidence needed before implementation or closure |
| --- | --- |
| Receiver, prefix and dispatch | With independently controlled providers implementing the same interface, execute default and override methods. Counters prove receiver and prefix expressions run once in source order at formation, body runs only at saturation, and each completed call retains the correct receiver and result. |
| Async timing and failure | Hold independently saturated calls at barriers; show no work starts at formation, distinct tasks remain independent, and completed/faulted/cancelled results preserve their channel. Verify any adopted lifetime rule with tasks completing after an attempted scope exit. |
| Non-escape and overload safety | Add positive and negative CLI/generated-code cases for the exact approved bounded form, returns, locals, generics, wrappers, nested lambdas, resource/builder captures, ambiguous methods and imports. Preserve all existing rejection assertions unless a separately authorized compatibility migration applies. |
| Cutover and ownership | Exercise ordinary provider substitution without requiring D# service declarations after #240. Do not claim resource registration, provider implementation, actor admission, foreign overloads or durable behavior; their owners remain separate. |
| Trusted verification | Add new focused feature tests for a code slice, retain dependencies, pinned SDK, report guards and trusted verifier, and run required bootstrap, compiler and full checks. |

Before implementation, decide whether the bounded form is permitted, what constitutes a provable provider lifetime, and what async completion must precede release. More general stored/returned partials and any change to the #43 capture restriction need separate review. This document changes no public contract, runtime, compiler or test and does not close #129.
