# Result composition: parent acceptance evidence

> **Later state:** The owner closed #42 on 6 December 2026. That closure does
> not implement task-valued Result payloads: #130's adopted `map` target still
> requires wrapping a returned Task without flattening, while the compiler
> rejects that shape. See the separate [task-valued Result proposal](issue-130-task-result-proposal.md).
> The observations and dependency state below describe the audit's recorded base.

This audit records evidence on base `5348f2795993b40f431fe971531b2106d286dfed`
for [#130](https://github.com/gajo357/dsharplang/issues/130). It neither
changes nor adopts an API, and it does not close the parent. The synchronous
child [#136](https://github.com/gajo357/dsharplang/issues/136), task-input
`map` [#219](https://github.com/gajo357/dsharplang/issues/219), `andThen`
matrix [#221](https://github.com/gajo357/dsharplang/issues/221), and async
error mapping and observers [#223](https://github.com/gajo357/dsharplang/issues/223)
are closed. #130's dependency wording also names #41 and #42: #41 is closed;
[#42](https://github.com/gajo357/dsharplang/issues/42) remains open for the
separately proposed task-valued collection boundary. Passing the helper tests
does not resolve that dependency or imply support for `List<Task<T>>`.

## Where the tests actually run

[`ResultCompositionTests.HelpersPreserveOutcomesAndCallbackEvaluation`](../../../tests/features/ResultCompositionTests.cs)
is a discovered feature fact and executes generated code. The async source files
are **not** individually discovered facts. The discovered
[`ScopedResourceTests.ScopedResourcesExecuteAndRejectEscapes`](../../../tests/features/ScopedResourceTests.cs)
awaits `AsyncResultMapTests`, `AsyncResultAndThenTests`, `AsyncAndThenPreludeTests`,
`AsyncResultObserversTests`, and `AsyncResultObserversPreludeTests` in sequence.
A failure in an earlier operation prevents later calls in that aggregate; a
passing execution of the entire aggregate provides evidence that they completed.
The current prelude is embedded D# in [`Result.ds`](../../../src/DSharp.Compiler/Prelude/Result.ds),
not evidence of a separate library project or of any future setup boundary.

## Parent criterion to current evidence

| #130 criterion | Executed or checked evidence | Limit |
| --- | --- | --- |
| Five callback-first/data-last helpers and their typed outcomes | The synchronous fact tests success/error branches of all five helpers, a typed `andThen` error, transformed error type, Unit observers, and rejects incompatible error types and non-Unit observers. [`AsyncResultObserversTests`](../../../tests/features/AsyncResultObserversTests.cs) also tests changed and nullable error types and rejects async observers. | This establishes the tested functions and cases, not additional overloads or a public library packaging decision. |
| Four `andThen` Result/Task input and sync/async callback combinations; other task-input helpers with sync callbacks | [`AsyncResultAndThenTests`](../../../tests/features/AsyncResultAndThenTests.cs) executes the four combinations, a typed async lambda and controlled source/callback gates; [`AsyncResultMapTests`](../../../tests/features/AsyncResultMapTests.cs) and `AsyncResultObserversTests` execute task-input `map`, `mapError`, `tap` and `tapError`. | #42 remains open; this does not claim task-valued immutable collections or completion of that issue. |
| Await once, at-most-once callbacks, eager creation, faults and cancellation | The synchronous fact uses counters and callback factories. Async `andThen` records creation/invocation order and uses distinct source/callback gates, including source and callback faults and cancellation. Async `map` and observers check order, skipping, source faults/cancellation and callback faults. | These are specific instrumented cases, not an exhaustive cross-product of every helper and every fault timing. |
| No implicit flattening or Option/null unwrapping | The synchronous fact executes nested Result, `Success(None)`, `Success(Some(null))` and nullable cases. The three async test files also execute nullable, Option and nested Result cases. | These observations do not add task storage, retries, transactionality or durable queue behavior. |

The full parent has not been independently closed. Its explicit #42 dependency
and any remaining acceptance questions must be reconciled before a closing PR;
[#42's proposal](issue-42-plan.md) records alternatives without adopting one.
The linked tests use controlled substitutes and generated execution, rather than
production hosts. For this audit's actual run and isolation limitation, see the
[plan](issue-130-plan.md).
