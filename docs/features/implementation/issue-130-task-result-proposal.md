# Proposed task-valued Result boundary for #130

**Status: proposal for review; not adopted or implemented.** [#130](https://github.com/gajo357/dsharplang/issues/130) adopts the [Result helper target](../DSharp_Pipes_and_Logging.md#4-result-composition-through-ordinary-functions): `map` wraps a callback's returned Task instead of flattening or awaiting it. The owner closed [#42](https://github.com/gajo357/dsharplang/issues/42), but the existing compiler still rejects a Task inside Result. This document recommends a narrow execution-value boundary for review. It does not reopen #42, permit `List<Task<T>>`, change compiler behavior or close #130. The [plan](issue-130-plan.md) records this slice.

## The exact gap

The packaged [`Result.ds`](../../../src/DSharp.Compiler/Prelude/Result.ds) implements synchronous `map` by constructing `Success(transform(item))`; its task-input form awaits the source once and then constructs the same success. Neither body is intended to await or flatten the transformed value. The target's other async overloads and the five helper symbols are distinct from this question.

On base `1b90efa823264b2826b4d59ba9ced64f92881142`, an ordinary function declared to return `Result<Task<int>, string>` from `map` is rejected at the return type with `DS2003` (unsupported return type). An inferred-return version is also rejected (`DS2026`, function values cannot be stored in data types). These are observed diagnostics, not proposed diagnostic contracts. In [`Compiler.cs`](../../../src/DSharp.Compiler/Compiler.cs), supported execution types and immutable-data checks recursively exclude tasks nested in ordinary generic data; the generic Result is not presently a special task-bearing execution envelope. Existing rejection protects more than this one call. #42's separately documented [task-collection proposal](issue-42-task-collection-proposal.md) remains unadopted and does not authorize changing that protection.

The target says these helpers' callbacks remain synchronous. The narrow case here is an ordinary callback which **returns** an existing or newly obtained `Task<T>`; the helper invokes that callback normally and does not await the returned task. This proposal does not decide additional async-callback overloads or change `andThen`'s existing four combinations.

## Choices

| Choice | Consequence |
| --- | --- |
| Retain current rejection | Preserves the existing data boundary, but leaves #130's explicit Task-wrapping target unsatisfied. |
| Treat the direct `Result<Task<T>, E>` shape as an execution value | Can represent the specified result while retaining a separate non-transportable classification and explicit task observation. It requires checking every applicable generic and escape boundary, not a blanket exception to data validation. |
| Allow Tasks recursively in immutable data | Would also affect records, collections, unions and durable values, far beyond this issue's `map` requirement, and needs a broader lifecycle and serialization decision. |

Recommend the second choice, **only after review and a separately tested implementation**. For a first bounded slice, accept a non-null intrinsic `Result<Task<T>, E>` as an execution value when `T` and `E` are otherwise supported immutable data. Also permit the outer `Task<Result<Task<T>, E>>` produced by `map` with a task input. Keep the ordinary `Result` tag and exact inner Task reference; no new public symbol, conversion or automatic await is introduced. This recommendation is a proposed type-classification change, not a claim the current generic prelude or compiler accepts it.

For example, the following illustrates the requested *type relationship*, not executable current D#:

```text
async fn later(value: int): int { value + 1 }
fn start(value: int): Task<int> { later(value) }
fn mapped(input: Result<int, string>): Result<Task<int>, string> {
    map(start, input)
}
```

A successful input invokes `start` once and wraps the returned task. An Error preserves its original error without invoking `start`; ordinary eager evaluation of the callback expression still happens. A task returned on Success can already be incomplete, faulted or cancelled. `map` neither starts it again nor observes, retries, converts, cancels or joins it. Explicitly matching the Result and awaiting its contained task observes the task through the existing async rules. The type relationship for task input is `Task<Result<A, E>>` plus the same ordinary task-returning callback to `Task<Result<Task<T>, E>>`: awaiting the outer task yields a Result, and observing the inner task requires a separate explicit await. A source fault or cancellation reaches the outer task; an inner fault or cancellation is observed only through the inner task. No implicit double await or flattening is permitted.

## Safety boundary and remaining owners

A direct task-bearing Result is **not immutable application data**, a serialized message or a persisted business outcome. It may cross a checked ordinary function boundary only as the specifically classified execution value, subject to the existing rules for the contained Task and callback. Generic substitution, aliases, returns and type inference must retain that classification. Reject its use as a record/union field, collection element or key, actor message or result, durable state, capability container or other data position, including transitive nesting and generic wrappers; do not make arbitrary `Result` values data-safe merely because their syntax matches the prelude. Non-intrinsic or user-shadowed types named `Result` or `Task` must not acquire the special rule.

Preserve #40/#45 builder and resource capture/escape restrictions, including immediately awaited resource operations and actor-wait boundaries. A task reference does not establish that foreign work has stopped, that captured external resources are safe, or that a caller has observed an outcome. This proposal adds no automatic cancellation or structured-concurrency guarantee. Existing rules continue to determine which tasks and captures may be created, returned or invoked; no new capability or scoped-resource borrowing is authorized. The classification must not bypass the checks by placing a task behind a generic type parameter, another `Result`, `Option`, tuple, collection or a user declaration. The first slice deliberately does not permit nested `Task` in the error type or otherwise widen task-bearing shapes.

The implementation must specify and check the precise permitted direct locals, arguments, return types, match bindings and `?` uses under this classification. If a case cannot be proven to retain the execution-only boundary through its full path, reject it until separately supported. Existing unrelated immutable-data and capability diagnostics and tests remain in force; any narrowly conflicting rejection expectation must be changed only for the deliberately adopted shape and keep its unrelated assertions. Broader task-valued collections, nested envelopes, foreign adapters, host lifetime policy and durable operation ownership have separate owners. This recommendation does not decide them or claim `List.map` of tasks works.

## Evidence required for a future implementation

| Contract | Required evidence |
| --- | --- |
| Exact shape and identity | Execute generated code for both input shapes with independently controlled task sources. Prove the same inner task is wrapped, the outer task is distinct where applicable, and explicit inner observation is required. Cover direct, pipe, typed, generic and imported uses without declaration-order guesses. |
| Evaluation and branches | Count eager callback-expression evaluation, one invocation on Success and zero on Error; verify the original error is unchanged and side effects after an explicit propagated error are skipped. A task-producing callback may start work on invocation, but the helper must not start it twice. |
| Faults and cancellation | Independently drive source and inner task success, fault and cancellation with gates; distinguish source failure from an Error value and from inner failure. Ensure no implicit conversion, retry, await or discarded task reference. |
| Substitution and escapes | Add exact positive and negative compiler/CLI cases for direct `Result<Task<T>, E>`, outer task, generic substitution and shadowed names. Reject transitive record, union, Option, tuple, list/map, actor message/result, durable and resource/builder capture paths, with no unexpected output. Preserve unrelated existing tests. |
| Trusted verification | Run the pinned bootstrap, compiler suite and full verifier with required exact-head hosted base checks and real failure/clean pilots. This document is not executable evidence and does not close #130. |

Before coding, the implementation plan must resolve the specific allowed expression contexts and prove they remain execution-only throughout binder resolution, substitution and lowering. If that cannot be established without broadening immutable data or resource lifetimes, keep the rejection and split out the necessary owner decision. This proposal neither changes the implementation nor decides the separate general task-collection boundary.
