# Issue 87 · Build against one explicit locked managed package

## Scope and baseline

[Issue #87](https://github.com/gajo357/dsharplang/issues/87) authorizes the first
explicit CLI package reference. Base `90e5589290b10cbe88e68fe248d8f7ecd78b0bf6`
contains the [#527 fixture and trusted verification](https://github.com/gajo357/dsharplang/pull/799).
[DEC-06](DEC-06.md#proposed-nuget-resolution-and-build-boundary) ([#150](https://github.com/gajo357/dsharplang/pull/150)
and [#252](https://github.com/gajo357/dsharplang/pull/252)) defines the build-input
boundary. [#143](https://github.com/gajo357/dsharplang/pull/143) supplies ordinary
module imports. [#253](https://github.com/gajo357/dsharplang/pull/253) supplies
the underlying trusted test infrastructure. No branch or draft owns #87 at
this base.

## Expected behavior

```text
dsharp compile --package DSharp.ManagedProbe@1.0.0 --package-lock packages.lock.json --package-source ./feed app.ds out
```

The CLI accepts all three inputs together. The one local source supplies the
reviewed `net11.0` archive, and the supplied NuGet lock must match its exact
version, target, graph and content. A generated C# project resolves the managed
asset with the pinned SDK from a private copy of those inputs. `DS0003`
diagnoses invalid package arguments or inputs before the backend build. The
existing package-free compile and check entry points remain available.

## Implementation and files

1. Extend the existing CLI entry point in `src/DSharp.Cli/Program.cs` to
   recognize the approved compile options and route the package-aware build.
2. In `src/DSharp.Cli/LockedPackageReference.cs`, read bounded inputs and
   compare the complete archive with the SHA-256 of the exact package examined
   by #527's trusted BCL inspector. Check the known asset layout and the
   single target, dependency and content hash in the caller's NuGet lock.
3. In `src/DSharp.Cli/LockedPackageBuild.cs`, stage the exact verified bytes,
   the generated C# and the pinned project in a private directory. Run locked
   restore against its sole local feed and private cache, check the SDK's
   managed `net11.0` asset selection, and build with `--no-restore`. Publish the
   generated source, project, lock and build outputs after success.
4. Reuse #527's fixture sources and inspector from compiler feature tests
   under `tests/features/NuGetLockedPackageCliTests.cs`. Record demonstrated
   behavior in `docs/features/DSharp_Implementation_Status.md`. Existing
   manifests, test inputs, workflows and trusted verifiers remain unchanged.

## Acceptance evidence

| Criterion | Planned proof |
| --- | --- |
| AC1 · Explicit locked input and diagnostics | Run the real CLI twice against the inspected package and existing lock. Cover missing, conflicting and malformed options and missing inputs. Verify the caller's lock and feed stay unchanged. |
| AC2 · Compatibility and asset policy | Reject a conflicting graph, non-`net11.0` target, missing or changed archive and altered hash before a package build. Check that the SDK selects the reviewed managed asset. |
| AC3 · Executable generated project | Pack and normalize the #527 fixture with the pinned SDK and existing inspector. Compile and execute an ordinary D# function from the output and exercise the selected managed asset separately. |

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-interop.sh`, the
focused `NuGetLockedPackageCliTests` filter through the existing feature project,
and `git diff --check`. Record local results and hosted evidence separately.

## Decisions and blockers

The issue approves an exact CLI flag contract for this fixture. D# imports,
managed value/call adapters (#88), broader graph/source handling and project
declarations retain their separate scopes. No new package or trusted test
harness is needed for the approved slice.

## Progress and results

- `bash .github/ai/bootstrap.sh` passed with SDK `11.0.100`. The CLI Release
  build passed with zero warnings and errors using locked dependencies.
- `dotnet test tests/DSharp.Compiler.Tests --configuration Release -p:DSharpTestGroup=Features -p:RestoreLockedMode=true --filter FullyQualifiedName~LockedPackageCliTests --logger 'trx;LogFileName=locked-package.trx' --results-directory artifacts/issue-87`
  passed all three feature tests. `node scripts/check-test-results.mjs artifacts/issue-87/locked-package.trx`
  recorded three passes and zero skips. Both generated D# runs returned `42`,
  and the selected managed assembly's addition returned `42` in each output.
- `bash .github/ai/verify.sh` validated 261 documentation files and 732 local
  links, then passed all 137 automation tests and locked restore. Docker
  returned `Forbidden` downloading the pinned SDK image configuration, so this
  invocation stopped before isolated compiler or runtime tests.
- The initial standalone compiler run (`bash /workspace/.dsharp/check-compiler.sh`,
  which invokes `bash scripts/verify-compiler.sh` from a short source snapshot)
  passed 18 baseline tests and all 755 feature tests with zero skips. The
  A–M partition's 415 tests produced a 514,945-byte TRX, exceeding the
  existing 512,000-byte guard. The N–Z partition's 340 tests produced 418,409
  bytes. Renaming the new package test class to
  `NuGetLockedPackageCliTests` places all three tests in the smaller N–Z
  partition using the existing filters. The verifier and test assertions stay
  intact.
- The focused filter `FullyQualifiedName~NuGetLockedPackageCliTests` passed
  all three tests with zero skips after the partition repair.
- `bash scripts/verify-interop.sh` completed its locked restore. The same
  `Forbidden` error pulling the pinned SDK image stopped local fixture
  preparation. The hosted interop workflow ran the pinned image.
- `AI_COMPILER_IMAGE=dsharp-local-sdk:11.0.100 node .github/ai/verify-runtime.mjs "$PWD" "$PWD/artifacts/issue-87/runtime-local"`
  passed two baseline and 563 feature tests with zero skips in the network-disabled
  container. This recovery used the environment's locally built SDK image.
- On repaired source head `1f9b08add7bb20a1b2b19b5239b0ca119ae73d07`, GitHub
  passed the unchanged guarded compiler verifier and uploaded its reports. The
  pinned-image interop job also passed the offline fixture and named failure
  pilot. The SQLite, HTTP and PostgreSQL jobs passed on the same head.
  [Compiler verification](https://github.com/gajo357/dsharplang/actions/runs/52521916691/job/162493214675)
  · [Interop verification](https://github.com/gajo357/dsharplang/actions/runs/52521916601/job/162493216370)

## Draft pull request

[PR #800](https://github.com/gajo357/dsharplang/pull/800)
