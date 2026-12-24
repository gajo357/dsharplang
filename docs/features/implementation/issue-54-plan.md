# Issue 54: explicit actor registration recipes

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
