# Issue 58: host registry and startup graph plan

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
