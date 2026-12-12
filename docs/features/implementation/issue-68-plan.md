# Issue #68 — Atomic completion with in-memory follow-ups

## Reject the completing invocation as its own follow-up

Base `394fa5c6626eafb79f6c1cd3eddee8574a174665` on `main`. [#68](https://github.com/gajo357/dsharplang/issues/68) and the [DEC-04 atomicity contract](DEC-04.md#atomicity-and-provider-capabilities) require a follow-up identity conflict to leave the original completion and all staged admissions uncommitted. The [merged in-memory implementation](https://github.com/gajo357/dsharplang/pull/568) can reuse a separately accepted exact request. When the current invocation was accepted through Dispatch, an exact reference to its own submission and invocation also takes that reuse path. That allows the owner to commit without a separately accepted follow-up for that entry.

1. In `src/DSharp.Runtime/VolatileCompletionFollowUps.cs`, refuse reuse of the current invocation as an existing follow-up after the normal completion fence. Use the existing identity collision result and rollback path. Keep exact reuse for independent invocations and allow follow-ups with the same target and distinct identities.
2. Add a regression under `tests/runtime-features/VolatileFollowUpIdentityTests.cs` and update implementation status. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests on SDK 11.0.100. [#560](https://github.com/gajo357/dsharplang/pull/560) records the durable outcome plan. This slice covers the existing in-memory operation. Durable outcome transactions, restart recovery and host integration remain open.

| #68 acceptance | Planned evidence |
| --- | --- |
| AC1 | Decline the current Dispatch's exact invocation identity, while a new submission and invocation to the same target can be admitted and claimed. |
| AC2 | Put the alias after a valid follow-up. Verify the parent and earlier staged record remain uncommitted. Reuse the staged key and ID in a corrected retry. |
| AC3 | Run the existing fenced, stale-attempt, competing-batch and cancellation tests. |

Run the focused regression against the exact base with only the new test added. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior guarded test identities, repeat the focused case three times, and attempt the trusted exact-base runtime verifier and candidate failure and recovery pilot. Require all five exact-head hosted checks and actual isolated pilot evidence before merge.

### Follow-up identity verification

- The exact base with only the new test added returned `Applied` for the alias. The candidate returned `FollowUpIdentityCollision` and retained the running owner and original submission. The earlier staged follow-up was absent, and the corrected retry reused its key and invocation ID, committed the completion and admitted independently claimable work for the same target.
- Standalone runtime verification passed 2 baseline and 469 feature cases in guarded partitions of 290 and 179. All 468 prior identities remained, including the ordinary completion, conflict, stale-owner and cancellation cases. The new regression passed three additional runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 668 local links, and all 130 trusted automation checks passed. The full verifier, exact-base runtime verifier and candidate runtime pilot received `Forbidden` while pulling the pinned SDK image before isolation. Exact-head hosted isolation and both actual pilot outcomes remain required.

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

## Hosted runtime report repair

On head `e90a3f7e4ada4ae048c085622da36615b13e466e`, the [trusted hosted runtime verifier](https://github.com/gajo357/dsharplang/actions/runs/48270354127/job/148186330775) passed 2 baseline, 400 prior and 413 aggregate runtime cases, then rejected the aggregate raw TRX at its size guard. The compiler, SQLite, HTTP and PostgreSQL business jobs passed. The verifier pilots require a passing main verification step before they execute.

The 400 unchanged main cases already overflow a single standalone report in a local archive. Grouping this draft's new cases would leave that failure. Preserve all 413 case identities and partition the runtime feature reports using complementary JSON-class and other filters, with the existing raw-report guard and strict result validation on each part. Validate partition membership and disjoint test IDs and check that the full run retains every prior ID. Use a fresh offline stage for each partition so one run cannot modify the other's inputs. Keep the baseline, container settings and deliberate failure pilot. Use an exact-base, byte-pinned `ci.yml` migration for the temporary trusted verifier copy. The affected paths are `.github/ai/verify-runtime.mjs`, `.github/workflows/ci.yml`, `scripts/verify-runtime.sh` and additive verification tests. This repair changes reporting only. All original store cases and the deliberate failing pilot must still run.

Bootstrap, `actionlint` and the three additive report-validation cases passed in a byte-verified external archive. The new validator accepted the two existing reports with all 413 results and checked all 400 exact-main identities. The exact temporary-copy migration passed, and it rejected modified bytes and a symlink before writing. The normal standalone commands and the hosted trusted verification and real failure/clean pilots provide the remaining evidence for the repaired head.
