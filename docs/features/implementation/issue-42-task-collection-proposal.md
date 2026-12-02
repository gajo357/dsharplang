# Proposed task-valued collection boundary for #42

**Status: proposal for review, not adopted or implemented.** [#42](https://github.com/gajo357/dsharplang/issues/42) asks for ordinary map with an async callback to return tasks *where its types permit*, without implicit awaiting or a parallel-map API. The [merged plan](issue-42-plan.md) records that immutable data currently rejects `Task<T>` in lists and that an execution-collection boundary needs separate approval. This document compares concrete choices and future evidence. It does not change compiler behavior, select syntax or close #42.

## Current boundary and acceptance gap

[DEC-01](DEC-01.md#immutable-collections) describes `List<T>` as immutable data; `map` applies a callback in order and returns `List<U>`. Existing [async-lambda status](../DSharp_Implementation_Status.md) and #42 tests reject an async map callback whose task result would be stored in that list. Async functions and lambdas can produce `Task<T>`, but an ordinary task value is an awaitable computation, not a durable immutable result. Current resource and builder capture rules still apply, including rejection of an async closure retaining a scoped resource.

If `U` is `Task<T>`, accepting the existing `List.map` signature would therefore require a reviewed change to the immutable-data type boundary or a separately specified meaning for that exact call. The presence of async lambdas alone does not satisfy this conditional acceptance case. A different API returning a different collection may be useful but does not, by itself, prove ordinary `List.map` returns `List<Task<T>>`.

## Choices for review

| Choice | What it would mean | Consequence to resolve |
| --- | --- | --- |
| Keep today's rejection | `List<Task<T>>` remains invalid immutable data; the conditional #42 case remains unavailable. | Safe existing boundary, but ordinary map-of-tasks is not demonstrated. Review whether that conditional is an accepted completion limit. |
| Permit task-bearing `List` with an escape discipline | Ordinary `map` could yield `List<Task<T>>` locally while task-bearing values are barred from data, actor messages, durable storage and escaping scopes. | This changes the meaning and eligibility of an established immutable type. Generic substitution, nesting, aliasing and all existing consumers must enforce the distinction; old rejection tests cannot simply be removed. |
| Separate execution collection | Introduce a distinct non-durable collection/handle of task references with explicit observation, without widening ordinary immutable `List`. | Preserves the data boundary, but needs its own type/API and lifetime policy. A separate operation does **not** meet the literal ordinary-`List.map` case without another reviewed binding decision. |

A candidate for discussion is the third choice, with a locally scoped execution collection and explicit observation, while retaining ordinary `List<Task<T>>` rejection until an independent decision says otherwise. Its name, syntax, creation and observation APIs, generic restrictions and completion policy are deliberately unselected. A separate issue/approved child would own any implementation. This candidate is not an adopted API or a proposal to reinterpret ordinary `map` as implicit await, bounded parallel map or automatic task scheduling.

## Timing, failure and lifetime questions

Under existing ordered `List.map` semantics, callback invocations occur in input order. An async callback returns a task on each invocation; it may start work immediately and tasks may complete in a different order. Merely collecting references does not await, serialize work, impose a concurrency limit or preserve completion order. Any future adapter must specify whether it invokes callbacks eagerly and what it returns if callback creation fails after earlier tasks have started; it must not silently lose references to those earlier operations or promise rollback.

A task may succeed, fault or be cancelled. Explicit observation needs a reviewed policy for multiple faults, cancellation, ordering, repeated observation and tasks still running when an enclosing operation exits. One failed task must not be silently converted to `Result.Error`, and an unobserved failure must not be presented as success. No policy here promises automatic cancellation, implicit join or forced termination: leaving a lexical scope or disposing a collection handle does not by itself stop tasks already running. An implementation must prove any stronger guarantee it adopts.

A scoped execution handle must not become a durable value, actor message, resource property, closure escape or implicit permission to capture a builder or scoped resource. Constraints must be checked transitively through generics, records, unions, `Option`, `Result`, tuples, aliases and foreign boundaries; multiple hosts must not share invocation-owned capabilities. The compiler cannot guarantee that arbitrary foreign work has stopped merely by dropping a reference. Whether individual tasks may outlive the handle, and how all started tasks are accounted for on return, `?`, fault or cancellation, remain explicit review questions. #130's task-valued Result payload boundary and production dispatcher/cancellation policies have separate owners and are not changed by this proposal.

## Acceptance-to-evidence handoff

| Concern | Evidence required before any implementation claim |
| --- | --- |
| Ordered creation without implicit await | A controlled generated-code host records callback creation exactly once in input order, proves returned tasks can remain incomplete and complete out of order, and checks empty/single/multiple inputs without treating the handle as completed results. |
| Fault, cancellation and partial creation | Barriers drive callback throw after earlier starts, simultaneous task failures, cancellation and late completion. Tests must verify the eventually adopted explicit observation policy and account for every started task; no implicit retry, silent failure or manufactured cancellation. |
| Type and lifetime safety | New positive and negative diagnostics cover direct and transitive escapes, generic substitution, actor/durable boundaries, builder/resource capture and two isolated hosts. Existing immutable-data and resource rejection tests remain intact unless a separately authorized compatibility migration is approved. |
| #42 AC3 and API ownership | Test ordinary `List.map` only if reviewers explicitly approve its task-bearing result and the exact binding. A separate execution-collection test must be labeled as separate and cannot close that acceptance point by implication. |
| Trusted checks | Preserve existing assertions, pinned dependencies, report guards and base-anchored verification. Any code slice needs new focused generated execution/CLI evidence and the required bootstrap, compiler and full checks. |

Before implementation, decide which type boundary, if any, is wanted; whether and how #42's conditional ordinary-map case should be satisfied; and the ownership/observation behavior for already-started tasks. This planning document changes no public contract, runtime, compiler or tests and does not close #42.
