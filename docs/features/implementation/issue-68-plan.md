# Issue #68 — Atomic completion with in-memory follow-ups

## Scope and baseline

[RUN-13 #68](https://github.com/gajo357/dsharplang/issues/68) starts from `3677bd7914386525e84059b7c495407cd2514aa4` on `main`. The issue had no review comments, and live GitHub showed no open PR or existing issue branch. [RUN-08 #63](https://github.com/gajo357/dsharplang/issues/63) was owner-closed after its [planning PR #560](https://github.com/gajo357/dsharplang/pull/560). The merged main branch supplies fenced **volatile** completion. The [#63 plan](issue-63-plan.md) leaves durable claims and outcome persistence pending. The [DEC-04 atomicity section](DEC-04.md#atomicity-and-provider-capabilities) defines the same-store invariant.

[SET-02 #9](https://github.com/gajo357/dsharplang/issues/9) and its [merged setup PR #253](https://github.com/gajo357/dsharplang/pull/253) enable managed runtime source under `src/DSharp.Runtime/` and additive tests under `tests/runtime-features/`, compiled by `tests/DSharp.Runtime.Tests/DSharp.Runtime.Tests.csproj`. The repository pins .NET SDK `11.0.100` and `net11.0`. The runtime project has no external package references. Runtime tests use the locked pins `Microsoft.NET.Test.Sdk` `17.14.1`, `xunit` `2.9.3` and `xunit.runner.visualstudio` `3.1.5`. Standalone verification is `bash scripts/verify-runtime.sh`. The base-owned `.github/ai/verify-runtime.mjs` stages permitted runtime code and new feature tests for isolated verification. [SET-03 #10](https://github.com/gajo357/dsharplang/issues/10) provides separate [SQLite setup](issue-10-plan.md) and supplies no durable outcome implementation.

The reference operation pairs one normal completion with one or more caller-selected targeted Dispatch requests in the same application and store instance. SQLite transactions, restart and durable recovery, publication fan-out, production host integration, public D# syntax, and cross-store effects remain outside this slice. #69 retains its existing gates.

## Expected behavior and steps

1. Add an optional internal RuntimeStore operation with an explicit in-process targeted follow-up guarantee. Retain fail-closed behavior for the existing broader follow-up and durability guarantees.
2. Check validated targeted Dispatch inputs in the same application. Calling host code supplies stable submission/invocation identities, selected implementation, and immutable opaque request data. The store checks shape and identity. Host selection, codec and authorization remain caller responsibilities.
3. Use the reference gate and the normal completion fence. A current unexpired owner can commit its exact completion and all accepted follow-ups together. An already accepted follow-up can be reused only if its comparable request, invocation identity and pinned selection match. Older or expired attempts, incompatible follow-ups and rejected admission cannot publish partial results. Preserve cancellation precedence and terminal completion behavior.
4. Exercise the feature directly through the internal store interface with controlled time and synchronization. Record the tested boundary in implementation status.

## Files and interfaces

- `src/DSharp.Runtime/RuntimeStoreContract.cs` adds the optional operation and scoped capability.
- `src/DSharp.Runtime/VolatileCompletionFollowUps.cs` holds the typed follow-up input and in-memory batch commit.
- `src/DSharp.Runtime/VolatileTargetedOwnership.cs` shares the ordinary completion fence and records rejection status for the new operation.
- `src/DSharp.Runtime/VolatileTargetedStore.cs` documents the scope of the existing broad requirement.
- `tests/runtime-features/VolatileCompletionFollowUpsTests.cs` adds feature evidence without modifying prior tests.
- `docs/features/DSharp_Implementation_Status.md` and this plan describe the verified behavior. No active PR or scheduled repository run overlaps these paths.

## Acceptance evidence

| Criterion | Planned evidence | Result |
| --- | --- | --- |
| AC1 | Commit retained completion bytes and multiple claimable targeted follow-ups. Check capability gating, input eligibility, exact retained-identity reuse, and rejection of conflicting submission IDs, invocation IDs or selections. | Passed in `VolatileCompletionFollowUpsTests`. |
| AC2 | Reject a later follow-up after an earlier one is staged. Verify the parent is still running, prior records are intact, and the first follow-up key and invocation ID can be reused. Race two batches and verify only the winner commits its complete set. | Rollback and competing-commit tests passed. Crash/reopen remains pending at the durable provider boundary. |
| AC3 | Use the simulated clock to check exact lease expiry and stale-owner rejection after takeover. Verify cancellation precedence suppresses follow-ups and a repeated completion cannot replace a committed outcome. | Passed in the expiry, takeover, cancellation and completed-owner cases. |

## Verification

Run bootstrap and standalone checks from a byte-verified external Git archive of the candidate. Run the full and targeted trusted verifiers from a byte-verified `main` archive, with `$candidate` and `$reports` pointing to external paths. Check the candidate diff with `git diff --check`.

```sh
bash .github/ai/bootstrap.sh
bash .github/ai/verify.sh "$candidate"
bash scripts/verify-compiler.sh
bash scripts/verify-runtime.sh
node .github/ai/verify-runtime.mjs "$candidate" "$reports"
```

The runtime feature suite was also executed with complementary filters so both reports fit under the existing size limit. The focused run uses the same command with `FullyQualifiedName~VolatileCompletionFollowUpsTests`. Each partition and the focused report passed `compilerResults` from `scripts/validation.mjs`, and the complementary test IDs were checked for overlap and complete coverage.

```sh
dotnet test tests/DSharp.Runtime.Tests --no-build --no-restore --configuration Release -p:DSharpTestGroup=RuntimeFeatures --filter 'FullyQualifiedName~Json' --logger 'trx;LogFileName=json.trx' --results-directory "$reports"
dotnet test tests/DSharp.Runtime.Tests --no-build --no-restore --configuration Release -p:DSharpTestGroup=RuntimeFeatures --filter 'FullyQualifiedName!~Json' --logger 'trx;LogFileName=other.trx' --results-directory "$reports"
dotnet test tests/DSharp.Runtime.Tests --no-build --no-restore --configuration Release -p:DSharpTestGroup=RuntimeFeatures --filter 'FullyQualifiedName~VolatileCompletionFollowUpsTests' --logger 'trx;LogFileName=follow-ups.trx' --results-directory "$reports"
```

## Results

- Bootstrap and the whitespace check passed. The full verifier passed documentation checking (258 files, 637 local links) and all 127 automation cases. The full verifier and the separate trusted runtime invocation both reached the pinned Microsoft Container Registry image pull, which returned `Forbidden` before isolated test execution.
- `bash scripts/verify-compiler.sh` passed locked restore, build, 18 compiler baseline tests and 517 feature tests in the existing 292-case and 225-case partitions, with zero skips.
- Standalone locked runtime restore and build passed. Both baseline cases and all 413 feature cases passed execution. The standalone verifier then rejected the 538,898-byte combined feature TRX at the existing 512,000-byte limit. Exact `main` reproduced the same local failure with a 521,533-byte report after all 400 prior feature cases passed execution. The 290-case and 123-case candidate partitions passed the unchanged validator, with zero skipped cases. All 400 prior test IDs were retained, and all 13 focused cases passed.
- Hosted verification and the runtime failure pilot are required on the draft head. [Exact-main hosted CI](https://github.com/gajo357/dsharplang/actions/runs/48224058890) validated the existing 400 feature cases in isolation.

## Decisions and blockers

A reference capability explicitly names its in-process targeted scope. Runtime-owned persistence, crash/commit tests and any production contract depend on the missing durable outcome transaction from #63 and subsequent reviewed provider integration. This draft carries an incremental reference implementation of #68.
