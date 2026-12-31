# Issue 54: explicit actor registration recipes

## Propose explicit subscription registration

Base `f33f79dd6f866e22eb540d7c4efd2fd140d3a168` on `origin/main`.
The [registration decision](issue-54-target-registration-decision.md) reserves
subscription spelling and identity. [#781](https://github.com/gajo357/dsharplang/pull/781)
and [#792](https://github.com/gajo357/dsharplang/pull/792) supply ordered
specializations and multiple explicit public targets. The
[actor handoff](../DSharp_Actor_Runtime_Instructions.md#untargeted-dispatch-publication)
and [DEC-04](DEC-04.md#publication-and-detached-delivery) supply the routing and
durable identity invariants. No open PR or remote source branch owns this slice.

1. Write [the subscription proposal](issue-54-subscription-proposal.md)
   for the existing checked startup entry. Compare explicit and derived IDs,
   and specify the proposed declaration, validation and inert metadata.
2. Separate compiler evidence from host freezing, selection and durable
   delivery. Document the exact proposed source and test paths and leave the
   public spelling and identity contract for this proposal's review.
3. Verify the current base and run the checks below. Open one draft marked
   `Refs #54`. This slice changes this plan and the proposal only.

| #54 criterion | Evidence for this slice |
| --- | --- |
| AC1 · Explicit registration | Compare the proposed checked chain against the merged registration boundary. Compile an existing registration and probe the proposed form on the unmodified compiler. |
| AC2 · Static validation | Specify nominal message matching, application-wide ID conflicts and diagnostics. Map each rejection to a future feature test. |
| AC3 · Inert metadata | Define the references a compiler recipe must retain and the pre-acquisition checks owned by #58. |
| AC4 · Independent subscriptions | Map distinct and repeated declarations to compiler tests and give #242 and #69 separate execution and recovery evidence. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, and `git diff --check`. Use the pinned
SDK and existing test configuration. Record the results separately from
any proposed acceptance evidence.

### Current compiler probe

After the locked Release build, `dotnet src/DSharp.Cli/bin/Release/net11.0/dsharp.dll check examples/multiple-startup-targets.ds`
returned 0. A scratch copy with `.SubscribeTo<Unit>("example.next")` appended
to the second registration returned 1 and DS2049 at line 18, column 34
(`Use startup capabilities only in top-level Bind and Register statements.`).
This establishes the baseline for the proposed change.

### Local verification

- `bash .github/ai/bootstrap.sh` passed with SDK `11.0.100`. The documentation
  checker passed with 262 files and 738 local links.
- `bash .github/ai/verify.sh` passed documentation and 134 of 137 automation
  tests. Three application example processes exceeded their build timeouts,
  before the verifier reached the isolated checks. An independent pull of the
  reviewed image from `.github/ai/compiler-image.txt` failed with `Forbidden`
  while downloading the image configuration.
- `bash scripts/verify-compiler.sh` completed locked restore, a Release build
  with zero warnings and errors, and 18 passing baseline tests. The local
  command reached its 13-minute limit during the first feature partition.
  This invocation supplied no feature-partition result.

## Declare separate public targets in one startup entry

Base `93978634e7c674e54972f6064576e80dde4fa2f8` on `main`. The
[registration decision](issue-54-target-registration-decision.md) permits a
specialization to become a public target through a separate registration.
[#774](https://github.com/gajo357/dsharplang/pull/774) and
[#781](https://github.com/gajo357/dsharplang/pull/781) currently emit one
checked target per entry. [#782](https://github.com/gajo357/dsharplang/pull/782)
and [#783](https://github.com/gajo357/dsharplang/pull/783) establish the
existing host and selection seams. This compiler slice uses the current
`Bind`, `Register` and `SpecializeWith` forms and one nominal provider binding.

1. Keep complete registration statements in source order. Resolve defaults by
   nominal actor identity, reject duplicate defaults and validate each chain
   independently with the existing Handle, predicate and resource checks.
2. Expose the ordered recipes through compiler inspection and emit each typed
   recipe. Publish the generated declarations together on the supplied receiver.
   Look up multi-target declarations by exact target and CLR types. Preserve
   the existing single-target inspection and lookup APIs for their callers.
3. Add a new compiler feature file and example. Exercise generated C# with
   a separately registered specialization, same-contract targets, a distinct
   contract, a rejected unknown target and a second configuration attempt.
   Verify that declaration acquires no provider and calls no predicate or
   handler. Preserve the old malformed and duplicate registration coverage.

| Acceptance criterion | Planned evidence |
| --- | --- |
| Explicit nominal targets and typed recipes | Check cross-module declarations, source order and locations, same-contract targets with different identities and an independently typed target. |
| Duplicate, incompatible and missing declarations | Check repeated nominal targets using different spellings, an incompatible binding in a later entry, wrong typed lookup and omitted candidate-only target. |
| Inert and isolated setup | Execute the generated entry and check one complete declaration set, unsuccessful reconfiguration, and zero provider or actor work. |

Change `StartupRecipes.cs`, compiler binding/emission and the new startup
feature tests and example. The older single-default rejection case conflicts
with the accepted `Register` composition in this slice. Keep the independent
duplicate and incompatible binding assertions. Verify with
`bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, guarded focused compiler tests and
`git diff --check`.

Subscription syntax and identity, multiple provider bindings, a multi-target
runtime registry, durable identity, HTTP and policy metadata remain with their
owners. Use `Refs #54` and leave the issue open.

### Multiple-target verification

- The first pinned SDK build completed with zero warnings or errors. The new
  generated actor case, both new refusal cases, and 51 unchanged focused
  cases passed. The guard rejected the one failing legacy row that expected
  two distinct default targets to fail. The same branch changes that row to
  reject repeating a target after registering a different one. The other
  malformed, incompatible and duplicate registration cases still run.
- `dsharp check examples/multiple-startup-targets.ds` passed. Documentation
  validation covered 260 files and 723 local links before this evidence
  update. [Draft #792](https://github.com/gajo357/dsharplang/pull/792) records
  the final focused and hosted verification for the repaired head.

## Verification of this proposal

- The current CLI accepted a typed actor with an empty `main`; an illustrative
  `Register<Worker>()` call failed with DS2009 (`Unknown function`). This probe
  establishes no public registration spelling or implementation.
- Bootstrap and documentation checks passed (200 files, 484 local links); all
  127 automation tests passed. Full local verification restored packages but
  could not pull the pinned MCR SDK image (`Forbidden`), before isolation.
- The unchanged compiler verifier passed from an exact-source short archive:
  18 baseline and 500 feature tests (276 and 224), with all 500 previous
  feature identities retained. Feature reports were 348536 and 274373 bytes.
  Hosted exact-head checks and trusted pilots remain necessary evidence.

## Plan before drafting

Base `8fe4b6e2a20e8ac0c901eeb332cfb5d7c97ebb8b` (`origin/main`).
[#54](https://github.com/gajo357/dsharplang/issues/54) owns the checked
registration boundary for public/default actors, ordered specializations,
explicit subscriptions and resource recipes. Its listed #239, #46, #51–#53
and #17 prerequisites are closed. Those issue states do not establish all
planned implementations: #52's HTTP Dispatch/codec work and #53's policy
metadata remain unimplemented, and the owner-closed #240 provider cutover is
not inferred from a proposal. This independently scoped design does not require
or claim those missing implementations.

Add `issue-54-registration-proposal.md` as an explicitly unadopted comparison
of code-based registration representations and an acceptance-to-evidence
handoff. Separate statically checked identities, ordered candidate and
subscription relationships from dynamic startup validation (#58), selection
(#242), delivery (#69), resource binding and lifecycle. Preserve the handoff's
no-implicit-registration, no-handler-execution and host-isolation boundaries.
Do not select public syntax, a stable identity algorithm, provider forms, policy
fields, a codec or runtime API; do not change compiler behavior or close #54.

Check a small actor and an illustrative registration-shaped source against the
exact compiler, stating only observed results. Run bootstrap, full verifier,
compiler verification, documentation validation and `git diff --check`;
preserve existing tests and trusted checks, record actual results and isolation
limits, and leave one draft for independent review.

## Checked startup implementation plan

Base `6c0f4435a121af566b63020d1f1bd49aa782ddc4` (`origin/main`).
The live [#54 first-slice decision](https://github.com/gajo357/dsharplang/issues/54)
and [delivery order](https://github.com/gajo357/dsharplang/issues/101) authorize
one checked startup entry, one default actor and one nominal interface binding.
This uses merged multi-file resolution (#46), actor signatures (#51), scoped
resource rules (#45), named interface implementations (#240, #769), the #241
compiler seam and the spelling adopted by #534. The broader #52/#53 work is
outside the prerequisite boundary for this slice.

1. Resolve `ApplicationConfig` and `ResourceProvider<T>` through explicit
   `import DSharp.Hosting`, retaining normal source type resolution. Isolate
   the validated startup declaration from ordinary expressions and calls.
2. Bind the top-level `Bind` and `Register` statements to one provider parameter,
   one declared interface and one actor's checked `Handle` contract. Preserve
   source locations and exact nominal identities across files.
3. Expose compiler inspection metadata and emit a typed callable for an
   embedding host to supply a fresh receiver and a provider recipe. The emitted
   declaration records inert metadata and retains the provider description.
4. Add the checked D# example, feature tests and precise implementation status.
   A compiler test exercises generated C# from the ordinary CLI and shows that
   inspection and startup recipe declaration do not call or open anything.

| First-slice acceptance | Evidence |
| --- | --- |
| Explicit startup and checked registration | CLI check and compile the example, inspect the input/result and exact nominal dependency in compiler and generated CLR metadata |
| Exact interface binding and inert recipe | Execute the generated typed startup with a host-supplied provider probe, inspect the binding and registration source locations and observe zero provider/actor work |
| Diagnostics and ordinary resolution | Feature tests for malformed signatures and capabilities, escapes, duplicate/mismatched/missing bindings and registrations, two entries, missing import and ordinary same-named types/members |

Affects `MultiFileResolver.cs`, `Compiler.cs`, startup binding and emission
in `src/DSharp.Compiler`, a new `tests/features` fixture, one D# example and the
implementation status. Check `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and
`git diff --check`. Hosted trusted checks remain required. The follow-up scopes
retain ordered candidates, subscriptions, inbound HTTP, policies, startup
acquisition/readiness (#58) and logger activation (#132). The first-slice
spelling is decided. This PR uses `Refs #54` and leaves the issue open.

## Verification during the maintenance run

The pinned SDK built the compiler and CLI. The checked startup example passed
`dsharp check` and `dsharp compile`, and the generated-host control executed.
`bash .github/ai/bootstrap.sh` passed. The short exact-source archive built with
zero warnings or errors and passed all 18 baseline tests. Its first full feature
partition was interrupted when the environment's overlay filled. Existing
feature fixtures failed to create scratch directories with `No space left on
device`. The local trusted verifier also could not create its report directory.
The draft retains this evidence while the full checks are retried with private
scratch space. Hosted trusted checks remain required.

## Hosted verification

At source revision `773dc15c4af2fac44d8d6a5255e2b948532f1f2c`, the
[Compiler workflow](https://github.com/gajo357/dsharplang/actions/runs/51591185497)
passed the locked Release build, all 18 compiler baseline tests and 701 feature
tests in the guarded 396/305 partitions. The `StartupRecipeTests` fixture runs
in the existing second partition. It checks ordinary CLI compilation and an
executed generated host that inspects the recipe, supplies two separate
receivers, and calls Handle explicitly as a control. Provider opens and reads
stay at zero until that explicit control runs.

The [CI workflow](https://github.com/gajo357/dsharplang/actions/runs/51591185429)
passed both trusted base and candidate verifier runs. Each passed 130 automation
checks, 18 compiler baseline tests, 701 compiler feature tests, 2 runtime
baseline tests and 529 runtime feature tests. The candidate documentation check
validated 260 files and 695 local links. SQLite, HTTP and PostgreSQL business
verification also passed.

The private tmpfs retry restored the local locked build and 18 compiler baseline
tests. After the hosted runs passed, the duplicate local feature run was stopped
while its first partition was still executing. The complete feature counts
above come from GitHub Actions.

## Compiler workflow repair

GitHub cancelled the [Compiler job on `171555c`](https://github.com/gajo357/dsharplang/actions/runs/51595593254)
at its ten-minute job limit. An [earlier main run](https://github.com/gajo357/dsharplang/actions/runs/51457428592/attempts/1)
hit the same limit. The preceding successful Compiler run for this PR took
8 minutes 21 seconds. The Compiler job now allows 15 minutes for runner
variation. It still runs the same locked build, both feature partitions, and
the existing TRX guards. The trusted CI verifier and its limits are unchanged.

## Checked ordered specialization recipes

Base `9bf4260216e2cbdbf045de64f51defa3c8099d9c` (`origin/main`). The
[December 24 queue](https://github.com/gajo357/dsharplang/issues/101) puts
checked flat recipes before candidate freezing in [#58](https://github.com/gajo357/dsharplang/issues/58)
and predicate execution in [#242](https://github.com/gajo357/dsharplang/issues/242).
The checked startup contract and its single provider binding landed in
[#774](https://github.com/gajo357/dsharplang/pull/774), and the first fixed-delay
durable retry gate landed in [#780](https://github.com/gajo357/dsharplang/pull/780).
The merged [#534 spelling decision](issue-54-target-registration-decision.md)
provides the source form and exact signature boundary for this slice.

1. Resolve a complete `Register<Default>().SpecializeWith<Candidate>()` statement
   on the nominal hosting receiver. Reuse ordinary multi-file type resolution.
   Preserve one default and one provider binding in this checked startup form.
2. Bind candidates in source order, require the fallback's exact resolved
   Handle input and result, and require a synchronous `canHandle` with
   exactly that input and a `bool` result. Validate that candidate
   dependencies are covered by the single available binding. Record the
   candidate identity, dependency, chain site, Handle and predicate locations.
3. Emit read-only candidate recipes for CLR inspection. The generated entry
   declares its recipe and provider without invoking user code. A declaration
   with candidates supplies no default-only execution callbacks before #58
   supports freezing candidate bindings and #242 implements selection.
4. Add a checked example and new compiler feature tests. Keep subscriptions,
   multiple default targets and bindings, predicate purity and execution,
   HTTP routes, policy metadata and durable selection with their existing
   owners. Use `Refs #54` and keep the broader issue open.

| Acceptance for this slice | Verification |
| --- | --- |
| Adopted flat chain and exact nominal identities | Compile imported actors and inspect fallback, fixed source order, common Handle types, bindings, and both registration and declaration source locations. |
| Malformed entries and construction handle isolation | Reject unknown or non-actor candidates, repeated candidates and fallback, malformed calls, escaped and nested chains, incompatible Handle or predicate signatures and uncovered dependencies. |
| Inert checked recipes and ordinary receiver behavior | Execute generated C# and inspect the read-only recipe without provider, predicate or Handle work. Verify the default-only startup control and ordinary same-named members. |

Affects `src/DSharp.Compiler/StartupRecipes.cs`, compiler emission in
`src/DSharp.Compiler/Compiler.cs`, a new `tests/features` file, a D# example and
implementation status. Run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
validation and `git diff --check`. Verify the hosted results on the exact PR
head. The adopted registration shape and static signature are decided.
Subscriptions and the broader completed-host behavior stay with their owners.

### Ordered recipe verification

The pinned .NET 11.0.100 SDK passed `bash .github/ai/bootstrap.sh`, a locked
solution restore and a Release build with zero warnings or errors. The compiler
test filter `FullyQualifiedName~StartupRecipeTests` passed all 51 cases, including
the generated multi-file recipe and the existing default-only startup fixture.
The compiled host validated candidate order, types, bindings and sources. The
CLI accepted `examples/ordered-startup-recipe.ds` via `check` and `compile`, and
the generated C# project built successfully.

The first [hosted trusted run](https://github.com/gajo357/dsharplang/actions/runs/51667473330/job/159711367706)
passed automation, all 18 compiler baseline tests and the first compiler feature
partition. Its second partition rejected the new generated-host test because
the test tried to start a native app host on the verifier's temporary mount.
The test project now sets `UseAppHost=false` so `dotnet run` executes its
managed assembly through the pinned SDK's host on that mount. The verifier's
mount, image, test partitions and evidence requirements are unchanged.

On `a323f6250865957f04c51152470a9d1e981a88a2`, the
[base-owned and proposed hosted verifiers](https://github.com/gajo357/dsharplang/actions/runs/51669658728/job/159718571048)
each passed 130 automation checks, 18 compiler baseline tests and 728 compiler
feature tests, plus two runtime baseline and 539 runtime feature tests. The
compiler failure and clean controls also passed. GitHub reached the 30-minute
job limit during the final runtime pilot. The `documentation-and-automation`
job now allows 40 minutes for both complete verifications and all pilots.
The workflow still uses the same verifier commands, individual deadlines,
isolation, test counts and artifact requirements.
