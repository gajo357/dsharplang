# Issue 802: compile checked startup subscriptions

Base `fb9278bb6be90fa164e1255eb8874e7dca16567d` from `origin/main`.
Parent [#54](https://github.com/gajo357/dsharplang/issues/54) remains open.
[#801](https://github.com/gajo357/dsharplang/pull/801) adopted the
[subscription contract](issue-54-subscription-proposal.md). The compiler
already has checked actors, one startup interface binding, multiple public
targets and ordered specializations. This child implements the compiler part
of that reviewed contract.

1. Extend checked startup registration parsing in `StartupRecipes.cs`.
   Validate subscription clause placement and require one resolved message
   type and one ordinary ID literal. Keep non-startup member lookup.
2. Bind exact Handle input and enforce eligible message type and application-wide
   ordinal uniqueness of the decoded ID. Expose immutable metadata on each
   public target with the message, target and clause, type and ID locations.
3. Emit typed metadata alongside the existing candidates in `Compiler.cs`.
   Keep declaration side-effect-free and leave existing recipes compatible.
4. Add `SubscriptionStartupRecipeTests.cs` and
   [an example](../../../examples/explicit-startup-subscriptions.ds). Update
   [implementation status](../DSharp_Implementation_Status.md) with results.

| Acceptance | Evidence |
| --- | --- |
| Explicit declarations | Compile and execute the example's generated declaration. Assert distinct IDs on one target, two targets with the same message, a candidate-only actor, and a registered target without subscriptions. |
| Checked contracts | Reject duplicates, malformed/blank/NUL IDs, computed and missing arguments, incompatible/unknown messages, invalid message roots, misplaced clauses and escaping registration. Check a same-named ordinary member. |
| Typed, inert recipes | Inspect compiler metadata and generated message type, public target and source locations. Execute the startup entry with a provider that counts calls. Check it performs no reads and leaves the subscribed target results and specialization order intact. |

Run the repository verifiers and targeted checks:

```bash
bash .github/ai/bootstrap.sh
bash .github/ai/verify.sh
bash scripts/verify-compiler.sh
dotnet test tests/DSharp.Compiler.Tests --configuration Release -p:DSharpTestGroup=Features \
  --filter 'FullyQualifiedName~SubscriptionStartupRecipeTests|FullyQualifiedName~OrderedStartupRecipeTests'
dotnet src/DSharp.Cli/bin/Release/net11.0/dsharp.dll check examples/explicit-startup-subscriptions.ds
git diff --check
```

Host activation, codecs and registry assembly stay with #58. Subscription
selection stays with #242 and publication, migration and restart behavior
stay with #69. This child introduces no new runtime policy or dependency.

## Local verification

- `bash .github/ai/bootstrap.sh` passed with SDK 11.0.100.
- The Release CLI build succeeded without warnings. The CLI accepted
  `examples/explicit-startup-subscriptions.ds`.
- The focused subscription and ordered-startup feature suites passed all 40
  cases, including the generated execution tests. The initial run's SDK
  restore hit a read-only home directory. The rerun used the Cloud
  environment's prepared NuGet data directory.
- `node .github/ai/check-docs.mjs .` passed with 263 files and 743 local links.
- `bash scripts/verify-compiler.sh` completed locked restore and the Release
  solution build with zero warnings or errors. The baseline TRX passed all
  18 tests. The local invocation reached its 24-minute limit in the first
  feature partition and produced no feature-partition report. The focused
  run above has separate passing feature evidence.
- `bash .github/ai/verify.sh` passed documentation and 132 of 137 automation
  tests. Five inventory application checks exceeded their subprocess time
  limits during builds, before the isolated verifier. All five passed when
  rerun with `node --test --test-concurrency=1` on those same test files.
  The reviewed SDK image failed to pull independently with `Forbidden`.

## Preserve rejection of standalone subscription calls

On the first [Compiler run](https://github.com/gajo357/dsharplang/actions/runs/53022775083)
and [trusted CI run](https://github.com/gajo357/dsharplang/actions/runs/53022775081),
the same existing startup test failed. A direct `config.SubscribeTo<ReadNumber>()`
still failed to compile, but the suffix argument validator intercepted it and
changed the diagnostic. The compiler now examines subscription arguments only
on a member-call chain. The direct form keeps its existing startup diagnostic,
including when an ID is supplied. The existing rejection test and both
verifiers are unchanged.

After reproducing the failure locally, the pinned Release build and all 71
startup recipe cases passed with the repair. These cases include the
unchanged standalone rejection, valid chained subscriptions, malformed
suffix arguments and generated execution.
