# Issue 58: host registry and startup graph plan

## Freeze multiple explicit actor targets

Base `4acfbd6b573c29265ffbae068d0942ec71a728dc` on `main`.
[#792](https://github.com/gajo357/dsharplang/pull/792) emits separately typed
actor declarations from one checked startup entry. This slice extends the
[#775](https://github.com/gajo357/dsharplang/pull/775) host lifecycle and
[#782](https://github.com/gajo357/dsharplang/pull/782) specialization binding
to consume those declarations as one host-local registry. Use the merged #17
lifecycle, #9 runtime harness, and #74 settings resolver.

1. Validate every explicit target and specialization chain on a snapshot of
   the declarations. Reject an empty set, duplicate target keys and a recipe
   that uses a different provider or nominal binding. Validate the complete
   dependency graph before reading settings or opening the provider.
2. Keep each route's typed callbacks and freeze all routes together after one
   successful provider acquisition. Look up exact target keys and message and
   result types. Use the existing selection and isolated attempt code.
3. Reuse the same startup, admission, shutdown and cleanup paths for the
   original single-target caller. Keep the existing SQLite targeted dispatcher
   bound to one route. Multi-target durable dispatch, subscriptions, multiple
   provider bindings and policy integration retain their separate scopes.

| Acceptance criterion | Planned evidence |
| --- | --- |
| Validate all routes before startup work | Runtime features reject an empty registry, duplicate keys and a mismatched provider or nominal binding before reading settings or acquiring a provider. |
| Freeze a full host-local registry | A generated fixture starts two separate hosts, holds one at provider acquisition, and checks exact lookups, distinct Handle contracts, explicit candidate registration, and host-local results once ready. |
| Preserve isolation and shutdown | Runtime coverage mutates adapter input after validation, holds an admitted attempt across shutdown, and checks provider release after that attempt drains. Generated coverage checks zero actor work during startup. Existing single-target and SQLite regressions still run. |

Update `src/DSharp.Runtime/CheckedApplicationHost.cs`, add compiler and runtime
feature files, and update implementation status. Run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh`, focused compiler and runtime tests with checked
TRX reports, and `git diff --check`. Use `Refs #58` because subscription,
provider-group and policy integration remain open.

### Multiple-target verification

- SDK 11.0.100 passed bootstrap, locked restore and the Release solution build
  with zero warnings or errors. The guarded focused compiler run passed all 14
  tests, including executed generated C# on two hosts with distinct settings,
  providers and Handle contracts.
- The guarded focused runtime run passed all 14 tests. The new cases cover
  pre-acquisition rejection, immutable snapshots, separate route progress and
  shutdown draining. The first run caught a fixture returning the shared
  provider as both actor instances. The fixture now creates a fresh actor for
  each attempt and keeps the executor's instance-reuse guard in place.
- Documentation validation covered 260 files and 724 local links. The draft
  PR records full local and hosted results for the submitted head.
- The first hosted SQLite run found that reflective callers of the original
  host could see both startup overloads. Give the new route operations distinct
  method names so SQLite still finds one `StartAsync` by name. Preserve the
  existing SQLite tests and trusted verifier, and rerun them on the repaired head.

Base: `c416520380ec51cebadea22ea503542fedcd790e`.
Issue: [#58](https://github.com/gajo357/dsharplang/issues/58).

## Initial scope and dependencies

Plan the host-owned validation and startup graph in #58 without treating
proposal-only #54 closure as implemented registration metadata. #9 enables
the runtime and trusted test paths; #17 supplies the adopted startup lifecycle;
#239 supplies the actor handoff. #54's checked configuration receiver and recipe
emission are not present on this base. Production provider binding, policy
metadata, selection and Logger lifecycle belong to their respective owners.
This planning slice neither starts a host nor selects a public runtime API.

## Steps and affected paths

1. Review #58's actual acceptance criteria, DEC-07, the #54 registration
   decision and the existing internal selected-attempt catalog. Record a
   reviewable startup-graph design and distinguish already adopted lifecycle
   requirements from implementation choices that remain open.
2. Map validation, concurrent initialization, cancellation/rollback, frozen
   registry isolation and shutdown to deterministic tests, explicitly recording
   the missing checked metadata and provider interfaces as implementation gates.
   Do not invoke a handler or acquire resources to inspect metadata.
3. Planning changes are limited to this file and
   `docs/features/implementation/issue-58-startup-graph-design.md`. Future
   runtime code would belong under `src/DSharp.Runtime/**/*.cs` and new
   `tests/runtime-features/**/*.cs`, with generated-host feature coverage under
   `tests/features/**/*.cs` when checked metadata and adapters exist. These
   paths are not authorization to modify manifests or trusted verification.

## Acceptance-to-evidence plan

| #58 criterion | Future evidence required |
| --- | --- |
| Dynamic validation before work | Invalid identity, duplicate route/candidate/subscription, contract, binding, graph-cycle and unsupported-policy cases fail before any acquisition, handler or admission. |
| Concurrent startup and cleanup | Controlled gates prove independent readiness, prerequisite ordering, no dependent launch after failure, termination of in-flight starts and exactly-once reverse-dependency cleanup, including cleanup faults. |
| Host-local frozen registry | Competing hosts use distinct registries and resources; late mutation fails; public target and explicit subscription rules do not imply discovery or standalone specialization routes. |
| Lifecycle and isolation | Test failed initialization and shutdown, independent routes and concurrent dispatch under actually supported policy; keep #132 logging shutdown and #64 ownership/fencing evidence with their owners. |

The exact checked metadata representation, stable identities, provider binding
and host-facing API remain unresolved by this plan. A controlled test graph
would be evidence for an internal algorithm only, not the missing source-to-host
integration. Keep #58 open and do not bypass its actual prerequisites.

## Verification commands

In a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`; record actual
results, check documentation and `git diff --check`. These planning checks do not
prove a host or startup behavior. Future runtime implementation additionally
requires `bash scripts/verify-runtime.sh`, focused controlled-barrier tests and
hosted exact-base trusted verification and real failure/clean pilots.

## Results for this planning slice

- Bootstrap passed from a verified external source-matching snapshot.
  Documentation checks passed for 235 files and 573 local links; all 127
  automation checks passed. Full verification then reached isolated compiler
  verification, where the pinned MCR image pull returned `Forbidden`; no
  isolated success is claimed.
- The unchanged compiler verifier passed 18 baseline and 516 feature tests in
  291/225 partitions, with all previous feature identities retained. Reports
  were 368,054 and 275,619 bytes. Exact-head hosted trusted-base and real
  failure/clean pilots remain required. No source, tests, dependencies or
  trusted guards changed. These checks do not establish #58 host behavior.

## Independent graph-validation slice, before implementation

Base: `c2a7890e546441003a5d8eb37214c18330529215`. Validate the topology
of a finite, caller-supplied dependency graph before any future startup work.
Add a small internal graph snapshot and new runtime/feature tests: copy input
edges; reject out-of-range node references and return an index-only cycle
witness; accept acyclic graphs without recursion proportional to depth. Node
indices are local to this validation input, not names, identities, registration
metadata, public diagnostics or a persisted encoding. Validation performs no
factory, handler, policy, provider or host operation.

Map the independent portion of AC1 to valid empty/diamond/long graphs, a
missing edge, self and multi-node cycles, witness closure and input mutation
checks. A generated-actor test-host control checks that its own graph-gated
callback is not invoked on failure; this is not a production host gate.
This does not implement registry validation, bindings, startup,
rollback, publication or any source-to-host integration; actual #54 metadata
and the unresolved representation gates remain. Preserve existing tests,
projects, guards and verifiers. Run focused tests, `bash scripts/verify-runtime.sh`,
`bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh` from verified external snapshots with external
reports, compare prior test identities and record exact outcomes. Update the
implementation status only with the tested internal boundary.

### Verification for graph-validation slice

- The focused runtime graph test passed, covering empty and diamond graphs,
  copied inputs, missing indices, closed cycle witnesses, a 20,000-node chain
  and a 20,000-node cycle. The generated-actor test-host control passed after
  its initial reflection code was corrected to await the generated Task; it
  demonstrates only the test host's graph gate, not production admission.
- Bootstrap passed, documentation passed for 235 files and 573 local links,
  and all 127 automation checks passed in a source-matching external snapshot.
  Full verification reached isolated compiler verification, but the pinned MCR
  image pull returned `Forbidden`; no isolated success is claimed.
- The unchanged compiler verifier passed 18 baseline and 517 feature tests in
  292/225 partitions (all 516 prior feature identities plus one). Reports were
  369,264 and 275,619 bytes. No compiler test or trusted check was removed.
- The runtime verifier's tests executed successfully (2 baseline and 400 feature
  tests; all 399 prior feature identities plus one), but its unchanged 512,000
  byte guard rejected the 513,703-byte feature TRX. Retrying from a shorter
  external source snapshot executed all tests again; the 512,903-byte TRX was
  still rejected. Therefore the local runtime verifier did **not** pass.
  Exact-head hosted base, prior-feature, aggregate and real failure/clean
  pilots must pass without changing the cap or dropping coverage before merge.

### Runtime pilot repair

The first hosted run passed the trusted base and proposed runtime harnesses but
its real failure/clean pilot could not collect the trial `runtime-features.trx`.
The local verifier rejected its complete report at the unchanged size cap. A
separate external snapshot with the repository's intentional failing pilot
fixture produced a 516,046-byte report; substituting the hosted `/w` prefix for
analysis only yielded 512,026 bytes. This is evidence of a size-driven failure,
not a hosted passing report. The hosted artifact could not be downloaded locally.
The new graph test's class/method/display name was shortened to reduce report
size without changing its assertions or any prior test, verifier or size limit.
A repeated local trial retained the named intentional failure and all 400 other
features; its estimated `/w` size was 511,856 bytes. The new name is
`Host graph topology`. Actual exact-head hosted base and real failure/clean
verification remains required; local path-adjusted estimates are not proof.

On the repaired candidate, the focused graph test passed. The runtime suite
again executed 2 baseline and all 400 features with all 399 prior identities,
but its unchanged local report guard rejected the 512,733-byte short-snapshot
TRX. Bootstrap, documentation (235 files/573 links) and all 127 automation
checks passed; isolated compiler verification again stopped at the known MCR
`Forbidden` pull. The unchanged compiler verifier passed 18 baseline and 517
features (292/225), preserving the prior compiler identities; reports were
369,264 and 275,619 bytes. No local strict runtime success or hosted pilot
success is claimed for this repair.

## Start one checked application

Base `49ad2319edd5cb9578ef4b3400133ff230732594` on `main`.
The [first-slice decision](https://github.com/gajo357/dsharplang/issues/58)
and [delivery order](https://github.com/gajo357/dsharplang/issues/101) use
the checked startup entry from [#774](https://github.com/gajo357/dsharplang/pull/774),
the package-free runtime enabled by [#9](https://github.com/gajo357/dsharplang/issues/9),
[DEC-07](DEC-07.md), the graph validator from
[#556](https://github.com/gajo357/dsharplang/pull/556), the internal
[#74](https://github.com/gajo357/dsharplang/issues/74) settings resolver and
the [#56](https://github.com/gajo357/dsharplang/issues/56) scoped executor.

1. Extend the generated checked recipe with internal typed actor activation
   and Handle delegates. The embedding host invokes the real generated entry
   with its fresh configuration receiver and one inert provider description.
   The delegates stay idle until the scoped executor admits an attempt.
2. Add an internal host startup path in `src/DSharp.Runtime`. Validate the
   declared binding and dependency graph, resolve the immutable settings
   snapshot, and await the typed provider factory. Freeze the one-target
   registry before making it visible to attempts. The host owns the successful
   acquisition and borrows its interface implementation for each attempt.
3. Keep admission closed through startup failure and cancellation. Await the
   opener before rollback, record cleanup failure separately from the redacted
   startup failure, and release a successfully opened provider once. Shutdown
   closes admission, waits for active attempts and then releases the provider.
4. Add an executed generated-host test in `tests/features` and record results
   in the implementation status and this plan. Keep public configuration,
   durable admission/execution, specialization, subscriptions and route/policy
   integration with their existing owners. Use `Refs #58`.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Consume the checked recipe and validate before source reads | Execute compiled D# startup with one exact binding. Reject missing, duplicate and mismatched declarations with zero settings reads and opens. |
| Resolve settings, acquire and freeze before readiness | Hold two eager providers at barriers while attempts remain closed. Use distinct validated values and provider instances, then run the generated Handle through the scoped executor for each host. |
| Roll back failure and cancellation | Reject bad settings without opening a provider. Exercise a failed open and cancellation after successful acquisition. Verify admission stays closed, release runs once and a cleanup failure is separately redacted. |
| Close admission before shutdown release | Hold a generated attempt in an awaited interface operation, begin shutdown, reject further attempts, complete the active attempt and verify one provider release. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
the focused generated-host test and `git diff --check`. Record hosted evidence
and any local infrastructure limitations separately. The first slice uses an
internal embedding contract. Public configuration and dispatch contracts
remain with their owning issues.

### First-slice verification

- `bash .github/ai/bootstrap.sh` and the pinned .NET 11.0.100 locked Release
  build passed. The combined `StartHostTests` and `StartupRecipeTests` run
  passed all 31 tests with strict TRX validation.
- The generated test starts two hosts with distinct settings and provider
  instances. It holds both opens at barriers, admits only after each registry
  freezes, and calls each generated Handle through the scoped executor. It also
  tests malformed and late registration, invalid settings, provider failure,
  cancellation after acquisition with a throwing release, and shutdown while
  a generated Handle still borrows its provider.
- The pinned Docker image download returned `Forbidden` during local isolation
  preflight. The PR records the full verifier runs and hosted isolation results.

### Trusted runtime verification repair

The [first hosted CI run](https://github.com/gajo357/dsharplang/actions/runs/51604360485)
passed the trusted compiler suite with 18 baseline and 702 feature tests. The
trusted runtime verifier then required a new test under `tests/runtime-features`
for the runtime source change. `HostStopTests.StopsDuringOpen` exercises shutdown
during an in-flight startup directly. Barriers verify that shutdown signals
cancellation, awaits the opener and rollback, keeps admission closed, and
releases the acquisition once. The generated-host test continues to exercise the
checked source-to-host path. Both test paths use the existing trusted verifiers.

The unchanged staging code accepted the new file and preserved all 145
pre-existing runtime feature source files. `bash scripts/verify-runtime.sh`
passed 2 baseline and 530 runtime feature tests in the guarded 290/240
partitions with the repaired source.

## Freeze checked specialization bindings

Base `c26636d2e87e122e9aba23b3f0421af7bb064285` on `main`. The
[#101 delivery order](https://github.com/gajo357/dsharplang/issues/101)
puts this #58 slice after the checked flat recipe in
[#781](https://github.com/gajo357/dsharplang/pull/781) and the checked
host in [#775](https://github.com/gajo357/dsharplang/pull/775), and before
[#242](https://github.com/gajo357/dsharplang/issues/242) selection. Reuse
the #9 runtime harness, DEC-07 lifecycle, and existing #74 settings path.

1. Extend the internal checked host declaration to carry the exact fallback
   CLR type and the generated ordered candidate identities, actor types and
   required interface types. Snapshot and validate the candidate list during
   registration, before settings reads and acquisition. Reject conflicts with
   the fallback, duplicate identities or actor types, and missing interface
   bindings. The generated recipe already checks the common Handle and
   predicate signatures.
2. Freeze one route with its ordered, read-only candidate binding requirements
   and the actual typed provider acquired for that host. Publish the snapshot
   under the existing readiness gate. Release the provider through the
   existing shutdown and rollback paths. Expose only immutable metadata for
   route inspection and keep the provider inside the host.
3. Keep specialized routes closed to the existing default-only attempt and
   intake paths. A candidate has no standalone route. #242 owns predicate
   purity, predicate execution, selection and its handoff to #61. No new
   source syntax, public API, subscription surface or policy is decided here.

| Slice acceptance | Verification |
| --- | --- |
| Validate before work | A runtime feature test rejects duplicate and fallback identities, duplicate actor types and an unbound interface before settings or provider work. |
| Freeze ordered, host-local bindings | Execute the generated startup entry on two hosts with distinct settings and provider acquisitions. Gate acquisition, inspect order and types only after readiness, and verify shutdown and provider release are host-local. |
| Preserve the admission boundary | Exercise immutability under changes to adapter input. Check that neither candidates nor the fallback can enter a default-only attempt path, and retain the existing default-target coverage. |

Affected paths are `src/DSharp.Runtime/CheckedApplicationHost.cs`, new tests
under `tests/runtime-features` and `tests/features`, and implementation
status. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused
generated-host/runtime tests and `git diff --check`. Use `Refs #58` and record
exact-head hosted verification. Remaining #58 acceptance includes dynamic
registrations, subscriptions and route/policy integration.

### Candidate binding verification

The pinned .NET SDK 11.0.100 passed `bash .github/ai/bootstrap.sh` and
`dotnet restore DSharp.slnx --locked-mode --disable-parallel` in a private
source snapshot. Documentation validation checked 260 files and 709 local
links, and `git diff --check` passed. The draft PR records the resulting
compiler, runtime and exact-head hosted checks.
