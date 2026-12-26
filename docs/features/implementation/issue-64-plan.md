# Issue 64: durable execution handoff plan

Base: `c7f20b40b37b5f3ea14ceb0eb25b80fa0acc54f1`.
Issue: [#64](https://github.com/gajo357/dsharplang/issues/64).

## Scope and dependencies

Plan the join from persisted selected work through an owned actor attempt to a
fenced typed outcome, under the [actor handoff](../DSharp_Actor_Runtime_Instructions.md).
The owner closed #53 and #63 after planning and #56 after bounded internal
execution evidence. Checked production policies/registry and durable
admission, claims, completion, codec and provider binding are not established
by those closures. This slice supplies no durable executor, host API, policy,
codec, schema, registry or production behavior.

## Steps and affected paths

1. Trace the pinned SQLite work reader, volatile claim snapshot, caller-supplied
   execution catalog and scoped observation through the #56 audit. Separate
   present evidence from actual registration, compatibility and live ownership.
2. Map the required resolution, malformed input, no-fallback, owned completion,
   cleanup and failure-isolation tests across a real restart. Leave identity
   mapping, contract compatibility, fault normalization and blocked-state
   operations to their approved owners.
3. Change only this plan and `issue-64-execution-boundary.md`. Implementation
   needs the actual prerequisite integration and approved source/test paths;
   no manifest, workflow, verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Resolve pinned code and schemas | Real-store accept/restart/execute with a changed registry uses the stored implementation and validates the approved input and result contracts. |
| Make incompatible work actionable without fallback | Missing or incompatible code is explicitly blocked/failed under its approved contract; a compatible update can run, with no alternate candidate on any failure. |
| Persist owned typed outcomes and clean up | Values, `Unit` and business errors complete normally; execution faults remain separate, every exit cleans acquired resources and stale finalization cannot commit. |
| Isolate failures and maintain admission/wait boundaries | Malformed input and a failed handler do not prevent unrelated healthy work; targeted Dispatch acknowledges admission and Invoke waiting remains #57. |

## Verification commands

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh` in a verified external source-matching
snapshot, plus documentation and `git diff --check`; record actual results.
Planning checks do not prove execution. Later integration requires trusted
runtime and SQLite checks, real-store restart and fencing cases, and exact-head
failure/clean pilots without weakening existing tests or guards.

The verified external snapshot passed bootstrap, documentation (245 files,
596 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.

## First generated SQLite execution slice

Base `e6863811dedaa786ce4c48ebd2c436bbf769a5a3` on `main`.
Follow the December 24 [#64 decision](https://github.com/gajo357/dsharplang/issues/64),
[queue](https://github.com/gajo357/dsharplang/issues/101) and [DEC-04](DEC-04.md).
The #56 scoped executor and #78 typed codecs are present. [#775](https://github.com/gajo357/dsharplang/pull/775)
freezes the checked #54 default recipe and typed resource binding in a ready
host. [#776](https://github.com/gajo357/dsharplang/pull/776),
[#777](https://github.com/gajo357/dsharplang/pull/777) and
[#778](https://github.com/gajo357/dsharplang/pull/778) supply targeted intake,
SQLite ownership and fenced exits. The embedding host supplies a bounded lease
period and an exact invocation to process.

1. Pair the frozen generated recipe with the exact intake route bound to the
   ready host and SQLite application store. Match requested target, selected
   implementation ID and the complete stored input and result contract bytes.
   Decode Unit and flat records through the existing bounded JSON decoder.
2. Claim or reconcile one invocation through SQLite. Run the matching Handle
   with a fresh scoped actor and the host provider, await attempt cleanup and
   persist a completed answer or normalized fault through #63. Never hold a
   transaction during decoding, execution, cleanup or result encoding. Use the
   exact exit readback if committing returns an uncertain acknowledgement.
3. Use the existing unavailable/incompatible blocked states under the same
   lease fence. Keep the selected identity and block reason inspectable. A
   compatible host can explicitly release the observed block without reselection.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Pinned default generated execution after restart | Real SQLite acceptance, reopen, claim and generated Handle execution. Compare stored identity and exact typed result on readback. |
| Compatibility and no fallback | Replace the ready recipe with a different ID or mismatched schemas. See a durable block and zero alternate calls. Reopen with the same ID and exact schemas and explicitly release the observed block. |
| Typed answers, redaction and cleanup | Verify scalar, Unit and business error outcomes. Use a redacted malformed payload and an independently failing Handle beside healthy work. Count resource acquisitions/releases and retain cleanup faults separately. |
| Fencing and host lifetime | Hold a Handle across expiry/takeover, reject its stale outcome and confirm the winning exit. Verify one fresh scope per attempt and shutdown drain. |

Change only the runtime checked host, targeted contract adapters, SQLite
execution/ownership, feature tests and this issue's evidence. Keep existing
project definitions, dependencies, schema, trusted verification and tests.
The first checked host freezes one recipe. Reordered specialization candidates
await #54/#58/#242. Public waits, automatic retry and provider-specific
resource effects remain with #57, #65 and their provider issues. Use `Refs #64`.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh` and `git diff --check`. Record actual results and
exact-head hosted verification.

### First-slice verification

- `bash .github/ai/bootstrap.sh` passed with the pinned SDK 11.0.100. Locked
  Release builds succeeded without compiler or runtime warnings.
- All six focused SQLite execution tests passed, including a separate process
  that executes the generated recipe after reopening an accepted invocation.
  The remaining cases exercise missing and incompatible registrations, explicit
  block recovery, malformed input, fault isolation, stale completion, typed
  scalar/Unit results and acceptance attributed to an owned parent.
- Both focused runtime codec tests and the focused compiler recipe test passed.
  The SQLite suite uses the generated C# from a clean compiler build of this
  base. The compiler fixture checks the current source's dispatch signature and
  generated startup delegates. The tests keep the trusted compiler and SQLite
  projects independent.
- The SQLite harness uses the existing provider reflection boundary for core
  internals. The full runtime suite identified a test-only friend declaration
  that the repository disallows. The same branch removed that declaration and
  preserved the existing access test. All six SQLite execution tests and the
  existing committed-claim process restart test passed together after the repair.
- The local Docker pull of the unchanged pinned MCR SDK image returned
  `Forbidden`. The draft records the full pinned-SDK and hosted verifier results.

## Execute a pinned specialization in SQLite

Base `69b396a732e15d11f8c7284f3edf7acb6504096f` on `main`.
[#781](https://github.com/gajo357/dsharplang/pull/781)–[#784](https://github.com/gajo357/dsharplang/pull/784)
provide ordered checked recipes, frozen candidate bindings, pure predicate
selection and real SQLite admission. [#779](https://github.com/gajo357/dsharplang/pull/779)
provides scoped generated execution and fenced completion for the default
actor. Apply that path to the recipe selected by the stored implementation ID.

1. Emit typed creation and `Handle` delegates for the fallback and its checked
   specializations. Carry them as internal metadata, retaining the existing
   registration syntax, typed Handle contract and single interface slot.
2. Freeze a host execution catalog from the same stable IDs used by intake.
   Construct the exact recorded actor in a fresh scope after claim. Acquire an
   attempt resource only when its recipe needs the interface. Admission and
   startup still run no actor bodies.
3. Resolve a claimed pin and verify its stored target and canonical contracts
   through the existing SQLite completion and block paths. Handle failures,
   missing IDs and incompatible contracts without another selection. A
   compatible ready recipe can release a retained block through the existing
   fenced operation.

Affected source is `src/DSharp.Compiler/Compiler.cs`, `StartupRecipes.cs`,
`src/DSharp.Runtime/CheckedApplicationHost.cs`, `CheckedTargetedDispatcher.cs`
and `src/DSharp.Runtime.Sqlite/ActorSqliteTargetedExecutor.cs`. Add independent
compiler, runtime and real SQLite feature tests. Keep codec, persistence,
trusted verification and dependency contracts. Use `Refs #64` and leave public
Invoke, specialized retry integration (#65) and subscription delivery to their
owners. No new public-contract decision is needed for this bounded path.

| Slice acceptance | Planned evidence |
| --- | --- |
| Use checked generated candidate bodies | Run emitted C# with resource-backed and resource-free candidates as well as the fallback. Verify the scoped dispatcher and the exact selected body's result. |
| Use the persisted pin after restart | Stop and reopen the SQLite host, reverse the candidate order and let the ready executor use the original ID without running predicates. Check one attempt, its typed result and scoped cleanup. |
| Preserve fences and incompatibility | Remove the selected implementation and change its contract in separate cases. Observe retained blocked work and zero alternate bodies. Restore a compatible ID and explicitly release the block. |
| Preserve outcome and resource boundaries | Complete a typed business error as an answer, retain a handler fault without fallback and check exact scope acquisition and release. Keep existing stale-ownership coverage. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, strict focused TRX checks, documentation and
`git diff --check`. Record the exact-head trustworthy hosted checks on the draft.

### Specialized execution verification

- The pinned .NET SDK 11.0.100 passed bootstrap and locked Release build.
  The emitted C# also built through `dsharp compile`. The SQLite test fixture
  uses that generated output with its namespace isolated from older fixtures.
- The five focused runtime checks passed, including rejection of ill-typed,
  unpaired and multicast execution bindings before provider acquisition.
- Documentation validation passed across 260 files and 712 local links.
  The pinned MCR image pull returned `Forbidden` in the saved environment.
  The draft PR records the remaining direct SDK runs and hosted checks.

## Execute multiple pinned targets through one SQLite host

Base `545109a847f3d5e51dd717d76f3c9a6c9b1bee7a` on `main`.
The [delivery queue](https://github.com/gajo357/dsharplang/issues/101) places
[#64](https://github.com/gajo357/dsharplang/issues/64) after admission and
owned outcomes. [#794](https://github.com/gajo357/dsharplang/pull/794) admits
multiple checked routes into one application-bound SQLite store. [#777](https://github.com/gajo357/dsharplang/pull/777)
and [#778](https://github.com/gajo357/dsharplang/pull/778) provide the existing
route-independent claims and fenced outcomes. [#779](https://github.com/gajo357/dsharplang/pull/779)
and [#785](https://github.com/gajo357/dsharplang/pull/785) proved execution for
a single public route, including its specializations.

1. Freeze execution delegates for every checked declaration in the ready
   host. Use the same route bindings, stable target and implementation IDs,
   typed codecs and per-attempt scope as admission and single-route execution.
2. Let one SQLite executor claim an invocation by ID, find its requested
   target and pinned implementation in the ready host, and check its retained
   contract before decoding or running that exact Handle. Keep typed work
   within its route and hand an encoded completion or the original fault
   stages to the existing fenced outcome transaction.
3. Keep the ready-host/store lifetime gate, expiry and uncertain-commit
   recovery. Reuse the existing unavailable and incompatible block reasons
   and exact-block release. Retain the existing single-route entry point.
   Changes are scoped to the checked host and dispatcher, the SQLite executor,
   additive feature tests, this plan and implementation status.

| Slice acceptance | Planned evidence |
| --- | --- |
| One executor runs distinctly typed public targets | Generated compiler coverage distinguishes Unit and record Handle delegates. Real SQLite closes and reopens the host, then one executor persists exact typed results for both pinned routes. |
| Resolve only the recorded target and implementation | SQLite tests reverse specialization order, reuse an implementation ID on another target, and verify no new predicate or alternate Handle runs. |
| Missing or incompatible code blocks without harming healthy work | Execute beside an absent route, observe the retained block without fallback, and explicitly release it from a compatible host. Keep the existing incompatible-contract, stale-owner and retry regressions. |
| Keep startup, shutdown and resource lifetime scoped | Runtime and SQLite tests verify the host/store gate and scoped actor setup and cleanup while the host drains. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh`, focused guarded feature runs and
`git diff --check`. Record actual local and exact-head hosted results.
The existing contracts cover this slice. Public Invoke waits, subscriptions,
new policy forms and provider schema or dependency changes are outside it.
Use `Refs #64` while its broader integration remains open.

### Multiple-target execution verification

- Pinned SDK 11.0.100 passed `bash .github/ai/bootstrap.sh`, locked
  restores of `DSharp.slnx` and the SQLite test project, and the Release
  solution build with zero warnings or errors. The generated SQLite fixture
  was emitted from the compiler feature test's D# source with that SDK and
  compiled before staging under the SQLite fixture namespace. Both focused
  compiler cases passed, covering generated recipe metadata and dispatch.
- Focused runtime tests passed all six cases with zero skips, including
  the store binding and shutdown drain. Focused SQLite tests passed all 13
  cases with zero skips, including both generated multi-target scenarios,
  existing single-target and specialized execution, and retry regressions.
  TRX validation confirmed nonzero results and zero skips in all three suites.
- Documentation validation passed across 260 files and 726 local links.
  `git diff --check` passed. Local checks used a private SDK snapshot with
  `UseAppHost=false`.
  The draft records the remaining local gates and exact-head hosted results.
- The initial hosted Compiler job passed 18 baseline and 752 feature tests.
  Its A–M feature report exceeded the unchanged 512000-byte cap. The new
  compiler test now runs in the existing N–Z partition under
  `PinnedMultipleTargetRecipesTests`. Its source, assertions and generated
  fixture are identical. Both partition filters, all previously merged tests
  and the report size guard still apply.
- The full local SQLite verifier passed 1 baseline and 94 feature tests, and
  the full local runtime verifier passed 2 baseline and 560 feature tests.
  The compiler partition repair only changes the new test class name.
