# Issue #240: remove the prototype service model

## Cutover plan

Base: `468383f664576eca3ef52ada574bdb198572e0e3`. The user reopened
[#240](https://github.com/gajo357/dsharplang/issues/240) and authorized the
breaking cutover and migration of affected feature expectations. The covered
scope also includes the fixture migration named by
[#45](https://github.com/gajo357/dsharplang/issues/45). #45 is assessed after
the compiler and executable cutover checks pass and the change lands.

The actor handoff places application operations in actors, external work in
resources or explicit providers, and pure calculations in functions. It retains
ordinary interface contracts, defaults and substitution. The public application
`service` declaration, positional construction, and any compatibility alias
are removed. .NET service APIs, actor registration syntax, durable execution,
and provider setup are outside this cutover.

### Replacement boundaries

1. Keep ordinary functions, actors and existing owned factories where they
   express the example directly. For a source-declared scoped resource that
   supplies an ordinary interface, use the resource signature's explicit
   interface list. Interface lookup, method signatures, defaults and overrides
   are checked. Calls on a live handle remain receiver-only, cleanup remains
   owned by `using`, and conversion of a scoped handle into an ordinary
   interface value remains prohibited.
2. Ordinary interface substitutions that carry no owned scope can be supplied
   by the host. For executable D# examples which need independent data-backed
   implementations, use a limited interface implementation on a named-field
   type, initialized with braces. Keep its fields immutable and data-only,
   keep method implementations explicit, and keep the result a checked
   interface capability. It cannot be persisted, captured or used to retain
   a live or borrowed capability. Use a scoped resource for dependency
   composition when it must retain an ordinary interface during its scope.
   This does not finalize a host registration form or a general provider API.
3. Preserve the independent #45 policy checks on compiler-checked direct
   factory acquisition and complete release before actor operations. Where a
   fixture exercises an interface default or override, retain both the method
   dispatch observation and the scoped ownership observation. Verify an active
   handle cannot cross an actor wait or escape through an interface alias.

### Implementation steps and evidence

- Inventory the actual base examples, raw and escaped C# fixture sources,
  custom harness entry points and existing diagnostic assertions. Use the
  [example](issue-240-example-migration-map.md),
  [interface and default](issue-240-interface-test-map.md),
  [owned factory](issue-240-owned-test-map.md), and
  [indirect inference and extension](issue-240-indirect-test-map.md) case maps.
  Extend them for any additional case discovered on this base.
- Change the compiler parser, resolver, checking and lowering in
  `src/DSharp.Compiler/Compiler.cs` and `MultiFileResolver.cs`. Keep the
  internal interface-call and deterministic argument evaluation machinery
  where it applies. Establish negative CLI/compiler evidence for old syntax
  and former construction at the source locations. Reject missing/duplicate
  fields, mismatched or ambiguous implementations and ownership escapes.
- Migrate the five `examples/*.ds` cases and the affected `tests/features/`
  entry points to the corresponding replacement. Keep the executable values,
  defaults, overrides, independent selected implementations, fault and cleanup
  event ordering and the unrelated inference/extension diagnostics. Preserve
  retained test identities and trusted harness entry points. Add focused
  cutover coverage for source rejection, cross-module dispatch, default
  forwarding, fresh owned return, typed error, and release on each exit.
- Record current public grammar in the language/compiler documentation and
  implementation status. Keep historical plans and fixture maps available as
  provenance. Record the exact verification results below before requesting
  merge readiness.

### Case mapping on the cutover base

| Existing evidence | Replacement and retained observations |
| --- | --- |
| `interfaces-services.ds` and `ServiceAcceptanceTests` | Named implementations select distinct prices through the same ordinary interface and expose multiple contracts. `WithFee` is a scoped resource with an explicit interface dependency. Receiver and argument order, named-field order, async completion, capability restrictions, and cross-module lookups remain separate checks. |
| `default-interface-methods.ds` and `DefaultInterfaceMethodTests` | Named implementations preserve the separate inherited and explicit method paths, including forwarding through the selected receiver, required methods, async defaults, and conflict diagnostics. |
| `owned-service-factories.ds` and `OwnedServiceFactoryTests` | The example uses a scoped provider whose child must release first. The feature fixture exercises separate ordinary interface and concrete calls, inherited and explicit implementations, ordinary-function and interface-method forwarding, shared signatures, ordered effects and cleanup, and missing or faulted operations. The test host's recorder is passed explicitly at the point of use. |
| `owned-result-resources.ds` and `OwnedResultResourceTests` | The example uses a nested scope with direct typed-result transfer. Existing generated paths preserve successful ownership, refusal with no acquisition, receiver and argument order, outer release, selected overrides, and asynchronous outcomes. The same explicit recorder still observes the exact events. |
| `multiline_declarations.ds` and `MultilineDeclarationBoundaryTests` | A named implementation still returns the multiline tuple through the interface. The module, generic record, line-ending and located diagnostic checks remain independent. |
| `ActorInlineProviderBeforeInvokeTests` | The direct named initializer supplies the same pure seed. The four direct/awaited, plain/typed-result factory combinations still exercise real generated dispatch after release, and the existing call, capability alias, wait and wrong-error checks retain their diagnostics. |
| `ExtensionAcceptanceTests`, `GenericListEmptyPartialAcceptanceTests`, `ListFoldPartialAcceptanceTests` | The named provider replaces each old constructor. Full interface and extension invocation, full fold callback, evaluation order and separate partial-capture negatives keep their existing assertions. |
| `AsyncExtensionPipeInferenceTests`, `BareCollectionPipeInferenceTests`, `BareExtensionPipeInferenceTests`, `CollectionExtensionPipeInferenceTests`, `CollectionMethodPipeTests`, `ConditionalInferenceTests`, `EmptyCollectionInferenceAcceptanceTests`, `EmptyExtensionPartialTests`, `ExtensionMethodValueTests`, `ExtensionPartialAcceptanceTests`, `PartialInferenceAcceptanceTests` | The previous fixture's interface or indirect dispatch remains a capability operation. The named initializer preserves the declaration-order, transitive, imported, closure, branch and partial-call scenarios listed in the indirect case map. |
| `UncontextualExtensionPartialTests` and `UniqueBareExtensionValueTests` | Keep separate receiver-capture rejections for immediately written partials and bare method values using the named implementation. |
| `ZServiceCutoverTests` | Reject the removed declaration, positional construction, an alternative keyword alias, and scoped handle or factory escape. Execute a scoped implementation's selected default, typed refusal, and awaited nested acquisition with measured child-before-parent release. |

The independent [#45](https://github.com/gajo357/dsharplang/issues/45) ownership
checks remain in their existing suites. **Receiver-only and immediate transfer**
map to the scoped resource, async lambda capture and owned factory tests.
**Actor wait versus ordinary resource await** maps to `ActorResourceBoundaryTests`,
`FinishedResourceBeforeInvokeTests`, and `ActorInlineProviderBeforeInvokeTests`.
**All exits and cleanup precedence** map to `ScopedResourceTests`,
`NestedAsyncResourceCleanupTests`, and the migrated factory coverage above.
**Positive examples and located negative diagnostics** map to the five migrated
examples, the existing invalid inputs, and the additive cutover tests.

### Verification

Run the pinned compiler and feature test suite with
`bash scripts/verify-compiler.sh`, all five migrated example paths with the
CLI and their generated-code behavioral checks, the targeted ownership and
actor-boundary regressions, `bash .github/ai/bootstrap.sh` and
`bash .github/ai/verify.sh`. Record exact base/candidate contrasts and require
the exact reviewed head's trusted hosted base/candidate runs, reported test
inventory and injected failure/clean recovery pilots. Preserve the trusted
verification, workflow permissions and safety invariants. If the existing
unchanged-baseline comparison cannot exercise the intentionally removed
surface, establish the smallest reviewed differential check that still
executes the original baseline independently and proves the retained and
migrated goals. Keep #45 open until its evidence is complete on landed main.

### Recorded verification

- A byte-verified archive of the base and a separate archive of
  [the tested implementation](https://github.com/gajo357/dsharplang/commit/a5b19293b50ba298112f5e5b5aa92994302a6061)
  each built with SDK 11.0.100. The base accepted the original service example
  and rejected both replacement declarations. The cutover accepted both
  replacement forms and rejected the old declaration with located `DS1002`.
- The implementation archive passed bootstrap, documentation (260 files and
  687 local links), five focused compiler fixtures including generated actor
  dispatch and nested cleanup, and the 18 compiler acceptance tests.
- An earlier implementation build executed all five migrated examples and
  returned 42 in each. The two async resource examples waited for a controlled
  input before returning 42. Exact-head example replay, the full partitions,
  trusted CI and verifier pilot receipts are tracked on the [cutover PR](https://github.com/gajo357/dsharplang/pull/769).

---

## Historical planning and proposals

## Provider replacement boundary, before implementation

Base `ccbb442e993471cb219b8d054123b9837e364d8f`. #240 requires replacement
declaration/provider forms before service removal, while #45 retains scoped
ownership and waits for the separate fixture migration. Existing case maps
identify the required behavior but do not choose the replacement. Prepare a
reviewable `issue-240-provider-boundary-proposal.md`; do not change compiler,
examples, tests, service behavior or the issue's completion state.

1. Compare the actor handoff and adopted #43/#44 interface behavior with the
   #45/#174 ownership rules and the actual example and test maps. Distinguish
   lexically owned resources from host-bound interface dependencies.
2. Compare an equivalent service rename, resource-scoped interface
   implementation and host-only substitutes. Recommend a bounded candidate
   without creating a general service compatibility alias, weakening non-escape
   rules or assuming host registration exists. Any syntax is illustrative.
3. Map the concrete default/override, multiple-interface, factory/Result,
   cleanup and cross-module cases to future implementation evidence. List
   unresolved host binding and migration work; do not claim this proposal
   completes #240 or #45.
4. Run bootstrap, full repository verification and compiler verification;
   record actual outcomes. Prerequisites #13/#17/#40/#43/#44/#51/#172/#174/#239
   are closed. This independently scoped proposal does not implement the
   separately gated breaking cutover.

Verification on this slice:

- The pinned CLI accepted the five currently supported service-bearing
  examples. A resource declaration in the illustrative interface form was
  rejected with `DS1002` at the colon; this is current behavior, not evidence
  of the proposed replacement or a promised future diagnostic.
- `bash .github/ai/bootstrap.sh` passed. The repository verifier passed
  documentation (189 files, 461 links) and all 121 automation checks, then the
  pinned MCR image pull returned `Forbidden`; local isolated compiler/runtime
  stages did not run. Exact-head hosted trusted checks remain required.
- `bash scripts/verify-compiler.sh` passed 18 compiler and 492 feature tests
  (271/221 partitions), preserving all 492 prior test identities. This verifies
  unchanged existing behavior, not the proposed provider form or cutover.

## Scope and plan

Base: `12d4eae1e6f0980646274e20a4243871120362f4`. Issue [#240](https://github.com/gajo357/dsharplang/issues/240) requires an inventory and reviewed case-level replacement map before removing the service model. Prepare an evidence-based first slice for the service-bearing examples and their feature-test entry points. Identify the behavior each case must retain and the replacement category or an unresolved replacement dependency, without modifying existing tests or choosing unadopted provider syntax. The remaining individual inline test cases and their precise replacement designs require follow-up; this slice does not authorize removal or claim the prerequisite replacement forms exist.

1. Inventory the named examples and other service-bearing examples on this base, and identify related inline feature-test evidence without claiming that it executes the example files.
2. Map each example case to retained behavior and a provisional actor, ordinary function, resource, or explicit provider replacement, noting cases whose exact replacement is not available.
3. Record the search and review boundaries and validate file and case references. Run the required bootstrap, documentation and automation checks and record all required compiler/runtime and isolated verification results.

Affected files: this plan, `issue-240-example-migration-map.md` and the implementation status link. No source, examples, tests, dependencies or verifier changes. The issue's inventory criterion maps to the source-case table and feature-test discovery list; its syntax rejection, executed replacements and full test-case map remain future work. Dependencies are the actor handoff and #240's replacement declaration/provider forms; this work does not adopt any form or settle their remaining choices.

Verification commands: `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `node .github/ai/check-docs.mjs .`, and fresh short-snapshot runtime and SQLite checks where available. The full verifier runs in the actual Git checkout. Record container isolation separately from local checks.

## Verification

- `bash .github/ai/bootstrap.sh` passed with the pinned .NET SDK.
- `bash .github/ai/verify.sh` in the actual Git checkout passed documentation (169 files, 394 local links at that point) and all 77 automation tests. It restored dependencies but the isolated compiler container did not start: the pinned MCR image pull returned `Forbidden`. This is not an isolated compiler pass.
- `bash scripts/verify-compiler.sh` in a fresh short snapshot of the unchanged base source passed 18 core tests and all 435 feature tests (248/187 identity-checked complementary partitions); raw guarded reports were 315,594 and 230,814 bytes.
- `bash scripts/verify-runtime.sh` and `bash scripts/verify-sqlite.sh` in that snapshot passed 2 + 393 and 1 + 56 tests respectively; the guarded runtime feature report was 507,294 bytes.
- The built CLI's `dsharp check` succeeded independently on each of the five inventoried examples. The row-to-source/test references and the explicit search limitation were manually checked. Final documentation validation passed 169 files and 395 local links.

These results check the current base and this documentation slice; they do not exercise a replacement provider or prove the remaining cutover acceptance criteria.

## Next slice: owned factory test inventory

Base `07970c78f7267255e9e0b1c0f6ceb3223230080d`. The example map above is merged, but #240 also explicitly requires case-level coverage of service-bearing compiler tests. Inventory the positive execution, cross-module and rejection cases in `OwnedServiceFactoryTests.cs` and `OwnedResultResourceTests.cs`, including the independent ordinary-function cases that must not be lost with service fixtures. Map the retained observable outcomes and appropriate provisional replacement category. Explain which inputs or groups remain separate cases, and keep unresolved replacement syntax and the rest of the test inventory open. Do not alter tests, compiler, trusted verifier, or service behavior.

Affected files: this plan, a new owned-test preservation map, and a link from the example map/status. Verify source-to-map coverage manually, run bootstrap, full checkout verifier, guarded compiler, runtime and SQLite suites, and documentation checks; record exact results below. This is not authorization for the cutover or for changing existing expectations.

### Verification

- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. `bash .github/ai/verify.sh` in the actual Git checkout passed documentation (170 files/397 local links) and all 77 automation tests; its isolated compiler container could not start because the pinned MCR image pull returned `Forbidden`. This is not an isolated compiler pass.
- `bash scripts/verify-compiler.sh` in a fresh short snapshot of the unchanged base source passed 18 core and 435 feature tests, with identity-checked 248/187 partitions and guarded raw reports of 315,594/230,814 bytes.
- In the same snapshot, `bash scripts/verify-runtime.sh` passed 2 + 393 tests (507,294-byte guarded feature report), and `bash scripts/verify-sqlite.sh` passed 1 + 56.
- Manually checked the named execution and cross-module cases and the source-order mapping of all 24 + 39 rejection inputs, plus the independent shadowing negatives. The documentation does not claim the remaining test families have been inventoried or their replacements implemented.

## Next slice: interface and service test inventory

Base `b9a3baf42a0bc9a2d9beb25b75d523acc84ae606`. Continue #240's explicit compiler-test inventory with the primary `ServiceAcceptanceTests.cs` and `DefaultInterfaceMethodTests.cs` families. Map generated execution, evaluation order, async and cross-module/name-resolution cases, and each source-ordered negative input; distinguish service-specific cutover assertions from independent interface, inference, type-safety and name-resolution guarantees. Document provisional preservation categories without choosing provider syntax or editing existing assertions. Other indirect fixture families, the replacement forms, actual migration and #240 closure remain open.

Affected files are this plan, a new interface/service test map and a link from the existing example map. Before changes, verify the two test sources and their entry points; map every negative input and the separate negatives outside those arrays, then manually check against current source. Run bootstrap, the full Git-checkout verifier, guarded compiler, runtime and SQLite suites, and documentation validation; record actual results. No compiler, test, dependency, verifier or public contract changes.

### Verification

- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. `bash .github/ai/verify.sh` in the actual Git checkout passed documentation (171 files/400 local links) and all 77 automation tests; its isolated compiler container could not start because the pinned MCR image pull returned `Forbidden`. This is not an isolated compiler pass.
- `bash scripts/verify-compiler.sh` in a fresh short snapshot of the unchanged base source passed 18 core and 435 feature tests, with identity-checked 248/187 partitions and guarded raw reports of 315,594/230,814 bytes.
- In the same snapshot, `bash scripts/verify-runtime.sh` passed 2 + 393 tests (507,294-byte guarded feature report), and `bash scripts/verify-sqlite.sh` passed 1 + 56.
- Manually checked named execution, cross-module and separate negative cases, and mapped all 44 + 5 + 14 array inputs in source order. The other direct and indirect test families, provider forms and cutover remain open.

## Next slice: indirect service fixture discovery

Base `ee267bb1253c3964e1ba0ecbab52736c91763f31`. #240 expressly requires indirect inference and extension fixtures in its case-level inventory. Reconcile the prior non-exhaustive word-boundary discovery against declaration text inside escaped C# strings, map each newly discovered service-bearing source case and the remaining directly discovered families to their existing diagnostic or behavioral assertions, and identify the `service.ds` filename false positive. Preserve neighboring non-service inference, extension, resource and actor assertions. Do not claim a regex proves exhaustive discovery, settle provider syntax, alter tests or complete #240.

Affected files are this plan, a new indirect-fixture map and a correction/link in the example discovery map. Check both searches against the current base, inspect service-containing source and its test assertions, preserve declaration-order variants and distinguishing diagnostic requirements, and record explicit remaining review. Run bootstrap, the full Git-checkout verifier, guarded compiler, runtime and SQLite suites, and documentation validation; record actual results. No compiler, test, dependency, verifier or public contract changes.

### Verification

- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. `bash .github/ai/verify.sh` in the actual Git checkout passed documentation (172 files/404 local links) and all 77 automation tests; its isolated compiler container could not start because the pinned MCR image pull returned `Forbidden`. This is not an isolated compiler pass.
- `bash scripts/verify-compiler.sh` in a fresh short snapshot of the unchanged base source passed 18 core and 435 feature tests, with identity-checked 248/187 partitions and guarded raw reports of 315,594/230,814 bytes.
- In the same snapshot, `bash scripts/verify-runtime.sh` passed 2 + 393 tests (507,294-byte guarded feature report), and `bash scripts/verify-sqlite.sh` passed 1 + 56.
- Repeated the word-boundary and declaration-shaped source searches (12 and 20 files), manually checked the nine added files and filename-only false positive, and checked the mapped service-containing inputs and their asserted paths/codes. These searches do not prove the full cutover inventory complete.
