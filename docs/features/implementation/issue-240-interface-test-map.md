# Interface and service test preservation map for #240

This proposed inventory covers `ServiceAcceptanceTests.cs` and `DefaultInterfaceMethodTests.cs` on base `b9a3baf42a0bc9a2d9beb25b75d523acc84ae606`, continuing the [example](issue-240-example-migration-map.md) and [owned-factory](issue-240-owned-test-map.md) maps. [#240](https://github.com/gajo357/dsharplang/issues/240) requires a reviewed case-level replacement map before removing services. These two tests compile and execute generated C#, and also reject invalid source; they are distinct from the example files. Explicit providers are candidates for retaining dispatch, not an adopted provider declaration, construction or binding contract. No test, compiler behavior or public syntax is changed here.

## Generated behavior to retain

| Existing case | Observable assertion and preservation intent |
| --- | --- |
| `ServiceAcceptanceTests.ServicesDispatchAndEnforceCapabilityBoundaries`: `answer` | Returns 42 only if distinct selected `Price` implementations, `Quote`/`Mirror` views, concrete dispatch, generic identity forwarding, decorated dispatch and dependencies behave as written. Preserve each interface/provider scenario, not just the final sum. |
| Same `answer`: `ReadBox`, `Names`, `Transformer` | Retain nullable generic `Box<int?>`, interface methods named `Equals`/`ToString`/`GetType`, and callback plus nullable `Result` behavior. These are independent language and name-resolution assertions even if a provider fixture changes. |
| Same `answer`: `choose`, `chooseMatch`, `listAndService`, `safeFunctionPartial` | Preserve both interface-valued conditional and match branches, collection inference (`get`/`count`) beside dispatch, and a safe function-valued partial whose later parameter is an interface. Do not infer permission to capture a capability in a closure. |
| Documentation comments | Parser checks interface, async interface and two service method documentation comments separately. Preserve equivalent parser coverage where the declarations remain meaningful; old-service grammar removal is a separate #240 acceptance criterion. |
| `dependencies`, `receiverOrder` | Both return 42; marks are respectively `4,2` for constructor arguments and `1,2` for receiver before method argument. Preserve ordering independently with whatever reviewed replacement is selected. |
| `asyncFactory`, `asyncDispatch`, `delayedBoundary` | Factory returns 42; dispatch is incomplete before its gate and returns 42 after input 40; a failed gate propagates `service failure`. Boundary success 40 and business error -1 are each observed only after the gate and both map to 42 by the existing source. Keep success, failure and business-error paths distinct. |
| `MultiFileDispatch` | Unqualified, module-qualified and lexical-shadow paths each return 42. Preserve the cross-module distinction in a supported provider form; do not silently conflate local and module names. |
| `MultiFileDispatch` negatives | Ambiguous imported interfaces emit `DS2031`; a type parameter shadows the service name; mismatched conversion reports `app.ds`, the `S()` span and source names `Lib.S`/`Other.I`, without internal mangling; identically named interfaces in distinct modules remain distinct and report both source names without mangling. Some old-service-specific text must be reviewed for the actual replacement, while nominal identity and user-facing diagnostics remain independent guarantees. |
| `NominalShadows` | User-defined `Map`/`MutableList` names, prelude case names `Some`/`None`/`Success`/`Error`, and imported `List`/`Task` names execute as their selected source nominals; both sync and async results are 42. Keep these separate from service syntax and preserve their name-resolution meaning. |
| `DefaultInterfaceMethodTests`: `answer` | Inherited defaults call the selected implementation; an override changes the chain; recursive default factorial yields 120; explicit implementations resolve two views and required/default collisions; parameter/local shadowing and nullable echo work. The aggregate returns 42. Retain the individual predicates rather than replacing them with one constant. |
| `order`, `constantDefault`, `delayed`, `overrideAsync` | Order returns 42 with marks `1,2`. Constant default returns 42. Delayed default stays pending, then returns 42 on 40 or propagates `default failed`; async override stays pending and returns 42 on 42. Preserve each controlled case and receiver/argument evaluation order. |
| `CrossModuleBodiesResolveInTheirDeclaringFile` | The default uses `Support.increment`, not the same-named function in the implementation's module; parameter and local `read` shadow member lookup. All three results produce the checked 42. Preserve declaring-file lookup independently of provider construction. |

## Existing negative programs

The identifiers are 1-based positions in the source arrays at the stated base, not stable diagnostic IDs. Every numbered item is a separate input. `ServiceAcceptanceTests` requires no generated C#, nonempty diagnostics at `service-invalid.ds` and no parser `DS1` code for its first array; the separate shadow array requires rejection, diagnostics and no `DS1`. `DefaultInterfaceMethodTests` requires no generated C#, nonempty diagnostics and `invalid-default.ds` for each input. Preserve those checks or a specifically authorized, reviewed migration of genuinely obsolete service syntax; never replace the distinct cases with a count.

| Service contract cases (`S`) | Distinct source-order inputs |
| --- | --- |
| S01–S11 | Missing implementation; duplicate interface method; duplicate implementation method; wrong parameter type; wrong result; wrong async result; async implementation of sync contract; incompatible methods across interfaces; duplicate implemented interface; extra implementation member; service inheritance. |
| S12–S17 | Wrong constructor argument type; missing argument; method parameter shadowing dependency; local shadowing dependency; task dependency; function dependency. |
| S18–S27 | Interface in record; generic record of interface; generic `Option` wrap; generic forward to `Option`; lambda capture; list; mutable list; nullable interface; map key; map value. Preserve the capability/data boundaries independently of old service spelling. |
| S28–S37 | Returning, storing, immediately invoking, piping, generic inference, passing, function-valued invocation, generic factory and generic forwarded factory of a partial that captures a capability; then a generic function reference whose body stores its type in `Option`. Each path is distinct. |
| S38–S44 | Equality of concrete service values; equality of interface values; conversion to unimplemented interface; missing member; inferred `get` via interface; recursive inferred `get` through service; inferred `count` via interface. Preserve nominal/capability and inference rejection even where service syntax is replaced. |
| Shadow S01–S05 | User nominal `Map`, `Set`, `MutableList`, `MutableMap`, then service named `Map`, each shadows rather than invoking an intrinsic factory. Keep all five source-name collisions separate. |

| Default method cases (`D`) | Distinct source-order inputs |
| --- | --- |
| D01–D06 | Missing required method despite another default; default wrong result; unresolved call; `await` in non-async default; wrong required-method argument; duplicate default. |
| D07–D11 | Two conflicting defaults; default plus missing required member; conflicting interface result types despite implementation; interface state; service inheritance. Preserve independent interface constraints when old-service syntax is retired. |
| D12–D14 | Capturing implicit receiver in a lambda; nested lambda capture; implicit method partial. Do not treat review of this inventory as adopting method partials or changing capability escape rules. |

The first service suite additionally accepts an interface default without an implementation and rejects unattached documentation; those are separate from its negative array. The cross-module ambiguity, type-parameter shadow, nominal mismatches and source-name diagnostics above are additional negatives outside the arrays.

## Boundary

The existing declarations and all assertions remain unchanged. This map does not grant a blanket exception to test immutability; [#138](https://github.com/gajo357/dsharplang/issues/138) was a narrowly authorized baseline migration. #240 still requires case-level inventory of the other direct and indirect fixtures, reviewed replacement forms, old-syntax rejection, migrated execution and all remaining issue acceptance. Neither this map nor the two prior maps completes the cutover.
