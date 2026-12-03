# Owned factory test preservation map for #240

This is a proposed inventory of two existing test families on base `07970c78f7267255e9e0b1c0f6ceb3223230080d`, continuing the [example map](issue-240-example-migration-map.md). [#240](https://github.com/gajo357/dsharplang/issues/240) requires preserving their assertions when service fixtures eventually migrate. Both families are invoked by `ScopedResourceTests` and compile and execute generated C#; they are not direct executions of the example files. This map changes no test, compiler or provider contract. An explicit provider replacement is a candidate, not an adopted construction or binding form. Ordinary-function cases must remain independently tested rather than being removed with the service fixture.

## Execution and cross-module cases

`OwnedServiceFactoryTests.ServiceFactoriesTransferAndRejectEscapes` uses a `Tracker` proxy: marks 1/2/3/4/5 represent receiver, argument, acquisition, read and release respectively. Preserve each named observation, including order; all successful named calls return 42.

| Existing case | Observation to retain | Candidate after cutover |
| --- | --- | --- |
| `order` | `1,2,3,4,5`: receiver evaluated before argument, factory, read and release. | Explicit provider invocation with controlled receiver and argument effects. |
| `direct`, `inherited`, `forwardedFunction`, `forwardedMethod`, `alias` | Each observes `3,4,5`; cover concrete receiver, interface default, ordinary function, provider relay and second interface separately. | Provider plus ordinary function for its independent forwarding case; retain both interface views and the relay. |
| `overridden` | `4,5`: selected implementation overrides the default. | Explicit provider override; do not replace with an inherited default. |
| `failArgument` | Divide by zero and only mark `1`: acquisition and release never occur. | Keep argument fault before acquisition. |
| `asyncAnswer`, `asyncConcrete`, `asyncDefault` | Each is incomplete before its gate resolves, then `4,5`; acquisition exception is the same object and cancellation propagates, both without marks. | Awaited provider factory for each dispatch shape, with controlled success, exception and cancellation. |
| Non-public owned methods and `forwarded` | Owned factories/methods are not public CLR escape paths. | Preserve the reflection assertions for replacement lowering. |
| `CrossModuleDispatch` | First inherited, second override and qualified ordinary-function forwarding each produce a cursor reading 40; `answer` returns 42. `later` remains pending until its gate, then returns 42; owned methods are not public. | Separate cross-module provider dispatch and qualified ordinary-function tests; exact provider declaration remains open. |

`OwnedResultResourceTests.OwnedResultsTransferAndRejectEscapes` uses marks 1/2/3/4/5/6 for receiver, argument, acquisition, read, cursor release and outer guard release. Preserve the distinct success, business error and exception outcomes:

| Existing case | Observation to retain | Candidate after cutover |
| --- | --- | --- |
| `functionCode` | Success 42 with `3,4,5`; missing error maps to 7 with `3`. | Independent ordinary-function result transfer and forwarding. |
| `explicitCode`, `validatedCode` | Explicit standard `Success` gives 42 with `4,5`; validation success does likewise and invalid error maps to 8 with no marks. | Keep qualified case construction and early error independently of services. |
| `serviceCode`, `overrideCode` | Provider default success 42 with `1,2,3,4,5`, error 7 with `1,2,3`; selected override 42 with `4,5`. | Explicit provider plus default and override, retaining dispatch and ordered effects. |
| `outerCode` | Error 7 with `3,6`; outer release failure throws divide-by-zero with `3,6`. | Preserve outer resource cleanup and its exception across failed acquisition. |
| `asyncCode` | Incomplete until gate; success 42 with `4,5`; business error 7, same acquisition exception, and cancellation each have no marks. | Awaited provider default; retain each controlled outcome. |
| `asyncFunctionCode` | Independent ordinary-function pending/success 42 with `4,5` and error 7 with no marks. | Keep independent of any provider replacement. |
| `asyncOuterCode` | Business error and cancellation each release outer guard (`6`); a failing guard replaces cancellation with divide-by-zero (`6`). | Preserve failure ordering and awaited cleanup with provider acquisition. |
| Owned producer reflection | Six named ordinary owned-result producers are not public CLR static methods. | Retain all six checks on replacement lowering. |
| `CrossModuleDispatch` | Imported provider default and qualified ordinary factory each return 42; async provider waits then returns 42. Same-named resources from different modules do not unify (`bad.ds` diagnostic). | Separate provider/default and qualified ordinary-function paths; preserve nominal mismatch negative. |
| `ResolveShadowedCases` | Qualified standard `Result.Success` works despite imported case names and method `Success`; an unqualified shadowed case is rejected. | Keep standard-case resolution and shadow rejection independent of provider spelling. |

## Rejection matrix

Identifiers below are the 1-based order of each string in the corresponding existing `invalid` array; they are navigation aids for this base, not stable diagnostic identifiers. Each remains a distinct program. The existing service-factory test also asserts a nonempty diagnostic, its path, and no parser `DS1` diagnostic for each case; the owned-result test asserts nonempty diagnostics and its path. Preserve those assertions or an explicitly reviewed, equally meaningful replacement, never just a count.

| Service factory cases (`S`) | Distinct rejected forms to preserve |
| --- | --- |
| S01–S09 | Storing owned result; retaining method; method through generic `id`; underapplied method; wrapping result in `Some`; tuple; generic `id`; lambda; using generic-wrapped result. |
| S10–S13 | Storing async factory task; storing awaited owned value; using unawaited task; awaiting generic-wrapped task in `using`. |
| S14–S17 | Owned resource as interface argument; in `Option`; in `Task`; nullable. |
| S18–S22 | Wrong concrete factory result; concrete producer returning after nested `using`; default producer returning after nested `using`; default storing a pending owned result; default retaining its producer method. |
| S23–S24 | Ordinary producer forwarding after nested `using`; passing owned producer to an ordinary argument. |

| Owned result cases (`R`) | Distinct rejected forms to preserve |
| --- | --- |
| R01–R12 | Storing result; storing propagated value; retaining producer; `Some`; tuple; generic `id`; lambda; `using` without `?`; propagated value outside `using`; mismatched error type; propagated generic wrapper; matching directly on the owned result. |
| R13–R16 | Storing async producer task; storing awaited result; propagating without `await`; awaiting generic-wrapped producer. |
| R17–R22 | Retaining method; storing method result; wrapping in `Some`; generic `id`; storing async method task; storing awaited method result. |
| R23–R31 | Owned result as argument, record field, union payload, nullable result, optional owned success, owned error, function error, generic producer return, and locally stored `Success(Cursor())`, respectively. |
| R32–R34 | Passing an owned resource to an ordinary argument; generic-wrapping it inside `Success`; nesting an owned result in `Success`. |
| R35–R39 | Returning a pending owned result across lexical `using`, block `using`, conditional return with `using`, concrete interface implementation with `using`, and interface default with `using`, respectively. |

`shadow-result.ds` and `shadow-success.ds` are two additional independent rejection checks outside the `invalid` array: source-defined `Result` and a same-named source `Success` function must not acquire standard owned-result semantics. `CrossModuleDispatch`'s nominal mismatch and `ResolveShadowedCases`' unqualified shadow case are additional negatives outside that array as noted above.

## Boundary

The current service declarations in these fixtures remain executable until their actual migration. #240 still needs a case-level map of the other service-bearing and indirectly affected compiler tests, reviewed replacement forms, old-syntax rejection and executed replacement examples. This map neither satisfies those gates nor changes any existing assertion; a future baseline migration must be explicitly scoped and reviewed as in [#138](https://github.com/gajo357/dsharplang/issues/138).
