# Issue 45: Scoped resource lifetime

## Optionally run a second batch with a named reader result

Base `dd6d14d996892c046e933e173e2c105f82f2b104` on `main`. A directly awaited same-actor helper can finish a first batch and run a second batch from a released named reader Result. A checked selection can already run or skip an inline second batch. Support that same selection when the second reader's result is stored and propagated after release. This is the existing scoped resource, immutable selection and helper contract. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#680](https://github.com/gajo357/dsharplang/pull/680) [#700](https://github.com/gajo357/dsharplang/pull/700)

1. Reuse the named-batch ownership proof for the continuing arm of the checked optional helper batch in `src/DSharp.Compiler/Compiler.cs`. Retain the pure selector, empty skip arm, second-reader value provenance and original helper and Invoke request checks.
2. Add one generated case to `tests/features/BatchWriterReleasedResultTests.cs` and record the behavior in `docs/features/DSharp_Implementation_Status.md`. Preserve existing assertions and trusted verification. Legacy fixture migration remains assigned to #240.

| #45 requirement | Planned evidence |
| --- | --- |
| Check the selected reader and writers as one ordered batch | Compare existing inline selection and required named batch controls to both named selection polarities on exact main and candidate. Execute both outcomes with a would-fail second reader and writer on the skip path. |
| Finish release before proceeding or returning | Cover first-batch faults even on a skip, second reader and guard refusals after release, empty batches and writer cleanup precedence. Keep the original request and exact Invoke reply. |
| Preserve ownership and branch boundaries | Reject Result and list aliases, the first batch's list as the second source, an unchecked selector, a nonempty skip arm and a live Invoke. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` in byte-verified external archives with SDK `11.0.100`. Verify exact CLI and generated tests, prior test identities and whitespace. Repeat the new case three times with resource fixture cleanup. Attempt both local trusted isolated verifiers and the runtime pilot using the pinned SDK image.

### Verification results

- Exact base `dd6d14d996892c046e933e173e2c105f82f2b104` accepted the required named batch and both inline optional controls, and reported `DS2047` for the two optional named forms. Candidate `8ee739d4c413672ed6390343346edd7ffb0d5201` (tree `a6b7834575df5b486be1ac3129b72340df21ec18`) accepted all five. Both revisions reported `DS2047` for the Result alias and reused first list.
- All 32 focused cases passed. The new generated case verifies six continuing Invokes, four writer refusals, two second-reader refusals, two second guard refusals, 18 fault paths and seven located rejections. Both polarities skip a would-fail second acquisition and preserve the first batch and original Invoke request and reply.
- Standalone compiler verification passed 18 baseline and 604 feature cases (353/251), retaining all 603 prior identities. The new case passed three subsequent runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 features (290/227), retaining all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and 130 trusted automation checks passed. Both local trusted isolated verifiers and the runtime pilot received `Forbidden` when pulling the pinned SDK image, before isolated tests executed. Hosted verification will run on the draft.

## Use tuple projections from a named reader result

Base `997bc4bd2146d8cfb13246eefacd4aa69a8044cb` on `main`. After releasing an owned reader, direct Handle, ordinary relay and a directly awaited same-actor helper can propagate its original named Result and use a record field for a guard and a checked writer batch. Extend this proof when a tuple field of that same record is destructured into the list and guard input. The checked tuple projections, iteration, ownership and Result behaviors are implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#36](https://github.com/gajo357/dsharplang/issues/36) [#39](https://github.com/gajo357/dsharplang/issues/39) [#666](https://github.com/gajo357/dsharplang/pull/666) [#698](https://github.com/gajo357/dsharplang/pull/698)

1. Reuse the compiler's materialized tuple projection check in `src/DSharp.Compiler/Compiler.cs` between propagation of the original result and the existing guard and writer loop. Permit projections from that exact value and preserve the immutable selector, one guard, owned loop and original Invoke request rules.
2. Add one generated execution case in `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md`. Preserve existing assertions and verification including invalid aliases. Legacy fixture migration remains under #240.

| #45 requirement | Planned evidence |
| --- | --- |
| Use data from the original reader after release | Compare exact-main and candidate direct, relay and helper controls and named tuple-field forms. Execute the projected list and guard before Invoke. |
| Preserve failure and release order | Exercise reader and guard refusal, empty batches, writer failure, release precedence and original Invoke request and reply. |
| Require exact checked ownership | Reject Result and list aliases, a reconstructed tuple, an unrelated source, a live actor wait and an altered Invoke request. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` with SDK `11.0.100` in byte-verified external archives. Exercise exact CLI and generated tests, compare prior test identities, repeat the new case three times with cleanup, and check whitespace. Attempt the exact-base isolated compiler and runtime verifiers and runtime pilot using the pinned image.

### Verification results

- Exact base `997bc4bd2146d8cfb13246eefacd4aa69a8044cb` accepted the three named record controls and returned `DS2047` on the three tuple-field forms. Candidate `9aec1c2e14b4009041c5f7c690e5dac199004e7f` (tree `4086d1c13636639708f590b64445388daf9b9199`) accepted all six. Both revisions returned `DS2047` on all three alias probes.
- All 30 focused cases passed. The new generated test exercises six continuing Invokes, six writer refusals, three reader refusals, three projected guard refusals, 21 resource fault paths and six located rejections. It retains the original Invoke request and exact reply.
- Standalone compiler verification passed 18 baseline and 602 feature cases (351/251), retaining all 601 prior feature identities. The added case passed three more runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 features (290/227), retaining all prior identities.
- Bootstrap, whitespace, 260 documentation files, 683 local links and 130 trusted automation checks passed. Both local isolated verifiers and the runtime pilot received `Forbidden` before isolated execution when pulling the pinned SDK image. Hosted verification will run on the draft.

## Iterate a record field from a named reader result

Base `c1259ed27807ee64e2467aee21f8e5e1d4d34c87` on `main`. Direct Handle, ordinary relay and a directly awaited same-actor helper can propagate a named reader Result into the immediately following writer batch. Extend that same ownership proof when the batch iterates a list field of the immutable record returned by that propagation. Checked reads, typed Result, record fields, iteration and lifetime rules are already implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#25](https://github.com/gajo357/dsharplang/issues/25) [#39](https://github.com/gajo357/dsharplang/issues/39) [#664](https://github.com/gajo357/dsharplang/pull/664) [#696](https://github.com/gajo357/dsharplang/pull/696)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing materialized loop source check to trace a field path to the exact immutable binding produced by propagation of the original released reader Result. The existing loop and actor request checks still validate the field path, writer and Invoke.
2. Add a generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md`. Preserve every existing assertion and verification rule. Legacy service fixture migration remains with #240.

| #45 requirement | Planned evidence |
| --- | --- |
| Project the checked immutable result after release | Compare direct, ordinary relay and directly awaited helper controls and record projections on exact main and candidate. Execute the nested list writer batch through each entry and verify the original Invoke request and exact reply. |
| Preserve cleanup and typed failure order | Cover empty lists, selected item refusal, reader refusal before writer acquisition, acquisition and cleanup exceptions and release taking precedence over the typed refusal. |
| Keep ownership and provenance checks | Reject aliased Result and record values, arbitrary batch sources, a live actor wait in the reader and an altered Invoke request. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` in byte-verified external archives with SDK `11.0.100`. Run exact CLI probes, focused and full generated tests, prior identity comparison and whitespace verification. Repeat the added case three times and check fixture cleanup. Attempt the local isolated compiler/runtime verifiers and runtime pilot with the pinned image.

### Verification results

- Exact base `c1259ed27807ee64e2467aee21f8e5e1d4d34c87` accepted the three bare-list controls and rejected the three named record projections with `DS2047`. Candidate `6914cffb4beacf657f4cfab11ded43e8bc2d82d3` (tree `f858dcc9ab33f6cb4a4b325f35bd9a568051963a`) accepted all six direct, relay and helper forms. Both revisions rejected the three CLI aliases with `DS2047`.
- All 28 focused cases passed. The added generated test checks six continuing Invokes, six writer refusals, three reader refusals, and 21 acquisition, operation and cleanup fault paths. It preserves six located negative cases, the original request and the exact Invoke reply.
- The standalone compiler passed 18 baseline and 600 feature tests (349/251), retaining all 599 prior feature identities. The added test passed three more runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 features (290/227), retaining all prior identities.
- Bootstrap, whitespace, 260 documentation files, 683 local links and 130 trusted automation checks passed. The local isolated compiler/runtime verifiers and runtime pilot reached the pinned SDK image pull and returned `Forbidden` before isolated execution. Hosted verification will run on the draft.

## Use the selected reader result for a whole batch

Base `e24fa7d51591afbb44d57be92a5b0329299ad8c2` on `main`. A Handle can name the Result from a single checked reader, propagate it after release, and iterate the resulting immutable list before Invoke. Extend that same checked sequence to a conditional or exhaustive match whose arms each complete an owned reader. Scope this to the original Result binding and its immediately used list. The checked selection, typed Result, iteration and lifetime rules have landed. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#661](https://github.com/gajo357/dsharplang/pull/661) [#694](https://github.com/gajo357/dsharplang/pull/694)

1. Reuse the existing completed owned-selection proof in `src/DSharp.Compiler/Compiler.cs` for the first binding in the checked three-statement batch sequence. Preserve the direct binding and list identity checks, the immutable selector, all owned arms, and the unchanged Invoke request.
2. Add one generated test to `tests/features/BatchWriterReleasedResultTests.cs` and record the behavior in `docs/features/DSharp_Implementation_Status.md`. Preserve every existing assertion and the trusted verifier. Legacy service fixture migration remains under #240.

| #45 requirement | Planned evidence |
| --- | --- |
| Use the original immutable result after the selected reader releases | Compare exact-base and candidate CLI controls for direct and ordinarily relayed Invoke. Execute both arms under both entry paths with a faulting unselected acquisition and retain the exact Invoke request and reply. |
| Preserve refusal and failure order | A selected reader's typed refusal skips writer work and Invoke. Its release fault supersedes the refusal or a would-fault writer. Exercise the inherited empty-list and writer fault cases. |
| Retain ownership checks | Reject Result and list aliases, a non-owned arm, an unchecked selector, a live Invoke in the reader and a changed final request. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` in byte-verified archives with SDK `11.0.100`. Exercise the exact CLI matrix and generated tests, compare prior test identities, repeat the added case three times, check fixture cleanup and run whitespace verification. Attempt isolated compiler/runtime verification and the runtime pilot with the pinned image.

### Verification results

- Exact base `e24fa7d51591afbb44d57be92a5b0329299ad8c2` accepted the single-reader controls and returned `DS2047` on the conditional and match forms before direct and ordinarily relayed Invoke. Candidate `ecc695aae3433964982e3778fcf76fbe89acd88c` (tree `32ef695a9202ad76abe9157f334abf7d90a068f1`) accepted all six controls and selections. Both revisions rejected all four CLI alias probes with `DS2047`.
- All 26 focused cases passed. The new generated test exercised each reader under four entry paths, confirmed that an unselected faulting acquisition does not run, and verified the selected reader's typed refusal and asynchronous release precedence before writer work and Invoke. Six located negative cases preserved ownership and request checks.
- Standalone compiler verification passed 18 baseline and 598 feature cases (347/251), retaining all 597 prior feature identities. The added generated case passed three more runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases (290/227), retaining all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and 130 trusted automation checks passed. The local trusted compiler/runtime verifiers and runtime pilot reached the pinned SDK image pull and returned `Forbidden` before isolated execution. Hosted verification will run on the draft.

## Propagate a named batch reader result after release

Base `35d7318e40ad9059ff4543c8bf9fd50b5baafcd4` on `main`. Per-item reads can propagate the result of an inline checked `using`, or store the result of a checked conditional or exhaustive match for later propagation. A named result from a single completed reader scope instead reports `DS2047` when its immutable success value should feed a separately acquired writer. Direct Handle and ordinary awaited relay forms reproduce the rejection. The approved ownership, typed Result and resource release rules are implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#661](https://github.com/gajo357/dsharplang/pull/661) [#692](https://github.com/gajo357/dsharplang/pull/692)

1. In `src/DSharp.Compiler/Compiler.cs`, use the current iteration's already checked completed-owned binding for propagation into an immutable local. Reuse the same provenance proof for a single `using` and checked selections, retaining Unit checks on statements and terminal results.
2. Extend `tests/features/BatchCompletedResultTests.cs` with an additive execution case and update `docs/features/DSharp_Implementation_Status.md`. Reuse the existing generated host and preserve its earlier assertion bodies and fixture behaviors. Production provider binding and obsolete fixture migration remain subject to their own prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)
3. Apply the maintainer's Dec 17 decision to allow `?` on the named result after the first reader releases. In `tests/features/PerItemScopeResultTests.cs`, replace the one conflicting rejection with a case that stores the result in a second local and applies `?` to that alias. Keep the `DS2047` check and all other existing cases.

| #45 requirement | Planned evidence |
| --- | --- |
| Use a checked immutable result after release | Compare the two inline controls and named forms on exact base and candidate. Execute both writer inputs, forward the exact Invoke result and original request, and await the result. |
| Release before the next operation | Check that typed refusal skips writer acquisition, later items and Invoke. Check reader operation and release faults, cleanup precedence, failed writer acquisition and writer cleanup precedence. |
| Preserve ownership and provenance | Reject an alias, unrelated result, unproved acquisition, a live actor wait and a changed Invoke request. |

Run the exact CLI matrix and focused generated tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace verification in byte-verified external archives with SDK `11.0.100`. Compare prior test identities, repeat the new case three times and check fixture cleanup. Attempt exact-base runtime isolation and its failure and recovery pilot.

### Named batch reader Result verification and compatibility decision

- The exact landed compiler accepted inline propagation and reported `DS2047` for both stored reader forms. The narrowed candidate accepted all four CLI probes and passed 23 focused tests. Standalone runtime passed all 2 baseline and 517 feature cases. Bootstrap, 260 documentation files and 683 local links, and 130 trusted automation cases passed. Local isolation reached the known pinned SDK image `Forbidden` before execution.
- The first broader candidate conflicted with the existing negative assertion for a named later validator. The narrowed proof preserved that unchanged guard, passed the 18 compiler baseline tests and all 345 cases in the first feature partition. The second feature partition passed 250 cases and failed the existing `PerItemScopeResultTests.EachItemReleasesItsReaderBeforePropagatingAResult`. Its case at `tests/features/PerItemScopeResultTests.cs:110` explicitly expects `DS2047` for the same first named reader result this candidate accepts.
- This checkpoint preceded the maintainer's Dec 17 compatibility decision. The authorized assertion change is recorded in step 3.

### Authorized assertion verification

- Byte-verified archives of candidate `4e0e9cb0c66259a1d5eddc25d13c371b1db16112` (tree `a1251e205db58c7327d61f00fb392d1c8f971839`) and the exact base showed that both inline controls still compile. Both named reader forms compile on the candidate after returning `DS2047` on the base. An added alias returns `DS2047` under both entry paths on both revisions.
- All 24 focused tests passed, including the authorized alias assertion, the unchanged later-validator assertion and the generated direct and ordinary relay paths. The new case covers six continuing Invokes, four typed refusals, fourteen fault paths and five located rejections.
- With SDK `11.0.100`, the standalone compiler passed 18 baseline and 596 feature tests (345/251). The runtime passed 2 baseline and 517 feature tests (290/227). All prior identities were retained. The new regression passed three additional runs with fixture cleanup.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and 130 trusted automation checks passed. Both trusted isolated verifiers and the runtime pilot reached the pinned SDK image pull locally and received `Forbidden` before isolated execution. Hosted verification is queued when the draft opens.

## Check a released writer result before opening the next item scope

Base `19ccfe2f82ba038861ca9b446f410baa85f6faef` on `main`. Checked batches can propagate a named writer's immutable `Result<Unit, E>` after release at the end of the iteration. If a second owned operation follows that check in the same iteration, direct Invoke, a same-actor helper, and an ordinary Invoke relay report `DS2047`. The batch must handle the writer's typed refusal before opening that next scope. The lifetime, typed result, async, iteration, interface, and preceding writer scopes are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#691](https://github.com/gajo357/dsharplang/pull/691)

1. Track the immutable bindings of scopes already checked in the current iteration in `src/DSharp.Compiler/Compiler.cs`. Reuse their proof for a Unit-valued propagation statement before later checked work. Keep the same terminal propagation, selected scalar propagation, list provenance, purity, non-escape and actor wait checks.
2. Add a generated execution case to `tests/features/BatchWriterReleasedResultTests.cs` and update implementation status. Keep prior test identities and assertions. Production resource binding and fixture migration retain their prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Finish release and handle the original refusal before opening the next scope | Compare three terminal controls and three follow-up forms on exact base and candidate. A first writer refusal skips a would-fail follow-up, later iterations and Invoke. |
| Release every acquired scope and preserve fault precedence | Selected writer cleanup faults take precedence over refusal. A follow-up cleanup fault happens before a deliberately faulting next item. Continuing batches await one original-request Invoke and forward the exact reply. |
| Keep the result and follow-up tied to checked work | Reject result aliases or ordinary calls, live actor waits in either scope, unproved loop inputs, a missing final owned operation and changed relay arguments. |

Run the exact base and candidate CLI probes, focused generated execution, three repeats and fixture cleanup, compiler and runtime verification with guarded prior identity comparison, bootstrap, trusted documentation and automation, and whitespace checks in byte-verified external archives using SDK `11.0.100`. Attempt exact-base runtime isolation and its failure and recovery pilot.

### Writer follow-up scope verification

- The exact landed compiler accepts all three terminal propagation controls and reports `DS2047` when each adds separately owned work after the propagation. The byte-verified candidate accepts all six CLI probes.
- Twenty focused generated tests pass. The new case checks six continuing Invokes with original request and exact reply, six typed refusals, twenty-one acquisition, operation and release fault paths, and seven located ownership rejections. A writer refusal skips a would-fail follow-up. A follow-up cleanup fault prevents a deliberately faulting next item and Invoke. Temporary generated projects are removed.
- Pinned SDK `11.0.100` standalone verification passes 18 compiler baseline tests and 595 feature tests in guarded partitions of 344 and 251, plus 2 runtime baseline and 517 runtime feature tests. All 594 earlier compiler and all 517 earlier runtime feature identities remain. The new case passes three additional runs with fixture cleanup.
- Bootstrap, documentation checks for 260 files and 683 local links, all 130 unchanged trusted automation cases and whitespace pass. The trusted Node test runner schedules the unchanged files one at a time. The pinned SDK configuration returns `Forbidden` before local compiler isolation, exact-base runtime isolation and the runtime pilot baseline execute. The final plan-only commit records this evidence.

## Propagate the selected writer's result after release

Base `debb40e5bcd0053dc8ac5f28f41de00b3037e6d0` on `main`. A per-item actor batch can propagate a named Unit result from a checked writer after the scope releases. When an immutable conditional or exhaustive match selects the writer, direct, same-actor helper and ordinary relay paths report `DS2047` for the same terminal propagation. The scoped Unit result, selection, iteration and actor checks are implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#689](https://github.com/gajo357/dsharplang/pull/689) [#690](https://github.com/gajo357/dsharplang/pull/690)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize the terminal Unit propagation of a named selection whose arms have already passed the completed owned-binding proof. Keep the proof tied to the direct checked local and preserve list provenance, lexical match payload, live waits and the original Invoke request.
2. Add an independent generated case to `tests/features/BatchWriterReleasedResultTests.cs` and update implementation status. Reuse the existing execution fixture and preserve all preceding cases. Production provider binding and obsolete service fixture migration retain their own prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Only the chosen writer acquires and releases | Compare exact base and proposal for three named controls and three selected forms. Execute both branches with faulting unselected inputs and unchanged Invoke identity. |
| Propagate only after release | Verify typed refusal skips later items, failed acquisition releases nothing, release failure supersedes refusal or operation fault, and the exact result reaches the caller. |
| Keep the proof scoped to a checked writer | Reject substituted aliases, an arm without owned work, unchecked selectors or guards, a live wait, replaced list provenance and changed Invoke input. |

Run exact base and proposal probes and focused generated cases, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK `11.0.100`. Compare prior test identities and repeat the new case three times with fixture cleanup. Attempt exact-base runtime isolation and the failure and recovery pilot.

### Selected batch writer result verification

- The exact landed compiler accepted all three named single-writer controls and reported `DS2047` for the conditional or exhaustive-match selection variants. The candidate accepted all six CLI probes and passed nineteen focused generated tests.
- The generated execution exercised six continuing Invokes, six typed refusals, eighteen fault paths and seven located rejections. A successful two-item batch passed through both alternatives with faulting unselected inputs. A release fault superseded a typed refusal or operation fault, and continuing paths preserved the original request and exact Invoke result.
- Standalone compiler verification passed 18 baseline and 594 feature cases in guarded partitions of 343 and 251. All 593 prior feature identities remained, and the new case passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation cases passed. Trusted automation ran one test file at a time. The pinned SDK image configuration returned `Forbidden` before local compiler isolation, exact-base runtime isolation and its failure and recovery pilot.

## Propagate a named per-item writer result after release

Base `585e8c56c28d6a5ea92d20b40544c150d746d5a7` on `main`. Direct Handle code, a directly awaited same-actor helper and an ordinary Invoke relay can propagate the `Result<Unit, E>` returned by a checked per-item writer scope. Naming that same immutable result and using `written?` at the end of the iteration reports `DS2047` in all three entry forms. The exact landed compiler accepts each corresponding inline control. The resource lifetime, sequential iteration, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#689](https://github.com/gajo357/dsharplang/pull/689)

1. Reuse the checked iteration bindings in `src/DSharp.Compiler/Compiler.cs`. Terminal Unit propagation must reference the same immutable local bound directly to a completed owned scope in that iteration. Keep the existing operand type, live-wait, materialized list and Invoke argument checks.
2. Extend the generated execution fixture in `tests/features/BatchWriterReleasedResultTests.cs` with a separate named-result case and retain the prior test identity. Update the implementation status. Production resource binding and service fixture migration retain their own prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Propagate the result only after the iteration's writer releases | Compile the three named forms and their inline controls. Execute generated continuations and typed refusals before later work or Invoke. |
| Preserve fault and actor wait ordering | A release fault supersedes refusal, an earlier reader failure prevents acquisition, and a continuing batch awaits exactly one Invoke using the original request and exact reply. |
| Keep the ownership proof with the actual writer result | Reject aliases or unrelated results, live actor waits, unchecked owned inputs or list sources, and changed relay input. |

Run exact base and candidate CLI probes, focused generated execution, three repeats with fixture cleanup, compiler and runtime verification with prior TRX identity comparison, bootstrap, trusted documentation and automation checks, and whitespace checks. Use byte-verified external archives with SDK `11.0.100` and attempt exact-base runtime isolation and the failure and recovery pilot.

### Named batch writer result verification

- The exact landed compiler accepts all three inline controls and reports `DS2047` on the three named forms. The byte-verified candidate accepts all six through the CLI.
- Eighteen focused generated tests pass. The new case verifies six continuing Invokes with the original request and exact awaited reply, six typed refusals, eighteen acquisition, operation and release fault paths, and six located ownership rejections. Release takes precedence over refusal and a refused first item skips a deliberately faulting next item. Temporary generated projects are cleaned.
- Pinned SDK `11.0.100` standalone verification passes 18 compiler baseline and 593 compiler feature cases (342/251), and 2 runtime baseline and 517 runtime feature cases (290/227). Guarded report comparison retains all 592 prior feature identities in the compiler and all 517 in the runtime. The named result case passes three additional runs with cleanup.
- Bootstrap, documentation (260 files and 683 local links), all 130 trusted automation cases and whitespace checks pass. The local test runner schedules the unchanged trusted automation files one at a time. The pinned SDK image configuration returns `Forbidden` before local compiler isolation, exact-base runtime isolation and the runtime pilot baseline execute. The final commit after the tested source records verification only.

## Propagate per-item writer errors after the writer releases

Base `e421ddf378f8ccb217e5b0b1305eb8b1de732a93` on `main`. A direct Handle or its directly awaited helper can iterate an immutable list from a released reader and propagate a typed Unit writer outcome inside the writer scope. Both otherwise equivalent batches report `DS2047` when the propagation applies to the completed scope itself. The scoped writer, immutable iteration, typed error and actor boundary prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#619](https://github.com/gajo357/dsharplang/pull/619) [#688](https://github.com/gajo357/dsharplang/pull/688)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a Unit-valued propagation as the final expression of a checked per-item loop when its operand is a checked owned scope. Reuse the completed-owned-binding proof for acquisition, receiver, immutable data and release. Preserve the list provenance, direct await, unchanged Invoke request and live-wait rules.
2. Add `tests/features/BatchWriterReleasedResultTests.cs` and update the implementation status. Use the existing Unit, Result, scoped resource and Invoke contracts. Production resource integration and legacy fixture migration have separate prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Release each writer before propagating its typed refusal | Compare inside-scope controls and post-release source probes. Run generated direct and helper examples through success, early error, then a release failure that takes precedence over the error. |
| Finish or skip work in the correct order | Exercise empty lists, later items that would fault after an earlier refusal, failed acquisitions, operation faults and cleanup precedence. Continuing paths await exactly one Invoke with the original request. |
| Keep the proof restricted to checked owned work | Reject an unrelated propagated call, an effectful acquisition, live waits, missing owned work, an unproved helper list and rewritten Invoke data. |

Run exact base and proposal probes, focused generated tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK `11.0.100`. Compare prior identities and repeat the new test three times with fixture cleanup. Attempt exact-base runtime isolation and its failure and recovery pilot.

### Released batch writer result verification

- The exact landed compiler accepted direct and helper batches with inside-scope propagation and reported `DS2047` for both post-release forms. The candidate accepted all four CLI probes and passed seventeen focused generated tests.
- The new generated host exercised four continuing Invokes, four typed writer refusals, twelve resource fault paths and seven located rejections. It verified a refusal skips a later item with a would-fault operation. A writer release fault superseded both an operation fault and a typed refusal. Continuing paths forwarded the original request and returned the exact Invoke result.
- Standalone compiler verification passed 18 baseline and 592 feature cases across guarded partitions of 341 and 251. All 591 prior feature identities remained, and the new case passed three further runs with temporary fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. Trusted automation ran one test file at a time. The pinned SDK image configuration returned `Forbidden` before local compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Prepare first-writer inputs from the released helper reader

Base `1422b8590ecb0e78b953ec02740438e092f8c23a` on `main`. A directly awaited actor helper can read and release the first batch's resource, then open a separately checked writer for each item. The existing second-batch and selected-arm forms can derive immutable writer inputs. The required first batch rejects analogous pure preparation before its own writer loop with `DS2047`. Keep the first loop tied to that reader's list and all later reader and Invoke checks. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#687](https://github.com/gajo357/dsharplang/pull/687)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the pure immutable local proof after the first reader and its verified projections. The reader must release before the derived guard or first writer starts. Derived preparation requires the corresponding checked writer loop on continuation.
2. Add `tests/features/ActorHelperFirstReaderDataTests.cs` and update implementation status. Preserve existing language syntax, live-wait and non-escape proofs, materialized list provenance and original Invoke. Production binding and service fixture migration remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Derive data only from immutable, released reader values | Reproduce both direct controls and both derived forms. Run generated examples using the reader's routing value to decide the first writer cleanup input and an early outcome. |
| Keep the first writer loop checked and preserve downstream ownership | Execute continuing paths with a required or selected second batch, including a skipped second acquisition. Test reader and writer faults and cleanup precedence before any Invoke. |
| Preserve purity, provenance and Invoke identity | Reject effects or waits in derived inputs, list aliases or unrelated lists, missing first writer work and transformed same-type Invoke requests. |

Run exact base and candidate probes, focused generated tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` from byte-verified external archives with SDK `11.0.100`. Compare guarded TRX identities and repeat the new case three times with fixture cleanup. Attempt exact-base runtime isolation and its verifier pilot.

### Released first reader data verification

- Exact landed `1422b8590ecb0e78b953ec02740438e092f8c23a` accepts both direct controls and reports `DS2047` for both derived first-loop forms. The byte-verified candidate accepts all four.
- Fifteen focused generated cases pass. The new test checks four continuing Invokes with original request identity, two typed outcomes before first-writer acquisition, two retained outcomes after second-reader release, sixteen scoped faults and nine located rejections. A selected path uses the released routing value to keep its first writer cleanup valid and skips a deliberately faulting second reader. Temporary projects are cleaned.
- Pinned `dotnet 11.0.100`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` pass 18 compiler baseline and 591 compiler feature cases (340/251), and 2 runtime baseline and 517 runtime feature cases (290/227). Standalone compiler verification uses `DOTNET_PROCESSOR_COUNT=4`. Guarded TRX comparison retains all 590 former compiler and 517 runtime test identities. The new case passes three further runs with cleanup.
- Exact-base `bash .github/ai/bootstrap.sh` and `bash .github/ai/verify.sh <byte-verified-candidate>` pass documentation (260 files, 683 local links) and all 130 automation cases. The local Node test runner schedules the unchanged trusted files one at a time. Compiler isolation, exact-base runtime isolation and the runtime pilot baseline receive `Forbidden` during the pinned SDK configuration download before execution. Whitespace checks pass. The sealed change after the tested source records this evidence.

## Derive writer inputs after the second helper reader releases

Base `9580288a8cc57e3990826160895bb1d2f1044af1` on `main`. A directly awaited actor helper can use released first-reader data to route its required or selected second reader. It already accepts a direct pure guard after that reader releases. Required and selected second stages, including a required stage after an optional first batch, report `DS2047` if the helper names immutable inputs from the second reader before checking the guard and opening its writers. The first and second reader ownership, async, iteration and ordinary interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#682](https://github.com/gajo357/dsharplang/pull/682) [#686](https://github.com/gajo357/dsharplang/pull/686)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the pure immutable local proof after the completed reader's structural projections and before the existing guard and writer loop. Keep the optional arm's data in that arm. Keep the list provenance independent from other immutable data so the writer loop must use its own freshly released reader.
2. Add `tests/features/ActorHelperSecondReaderDataTests.cs` and update implementation status. Use existing source forms and runtime ABI. Production resource bindings and migration retain their separate prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Use the second reader's released data | Compare exact base reports and candidate results for the three verified helper arrangements. Generated execution uses the derived writer cleanup input and guard. |
| Release before guard, writers and Invoke | Exercise selected and skipped stages, typed early results and fault precedence. Verify continuing paths await one Invoke with the original request. |
| Keep data proof separate from ownership | Reject effectful data, live waits, earlier and replacement loop sources, escaped arm locals and rewritten Invoke input. |

Run the exact base and candidate CLI probes and focused generated cases, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK `11.0.100`. Compare prior test identities and repeat the new case three times with fixture cleanup. Attempt exact-base runtime isolation and its failure and recovery pilot.

### Released second reader data verification

- The exact landed compiler accepted both second-stage controls and reported `DS2047` for derived writer data after the required or selected second reader and after a required second reader following an optional first batch. The candidate accepted all five CLI probes and passed thirteen focused generated tests.
- The generated host exercised nine continuing Invokes, eight typed early returns, twenty-one resource fault paths and eleven located rejections. It checked that the writer used derived cleanup inputs and that the released reader's cleanup took precedence over guarded returns. Owned writer-loop provenance stayed with the second reader.
- Standalone compiler verification passed 18 baseline and 590 feature cases across guarded partitions of 339 and 251. All 589 prior feature identities remained, and the new case passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before local compiler isolation, exact-base runtime isolation and its failure and recovery pilot.

## Route a second helper batch using released first-reader data

Base `542dbc810502915975cfce71a4a63d45441003fd` on `main`. A directly awaited helper can finish a first reader and writer loop before checking a second required or conditional batch. Immutable locals are accepted between batches when the first batch is optional. A required first batch already permits direct conditions on released data, but deriving an immutable second-reader input or selector after that batch reports `DS2047`. Keep the first list linked to its completed reader and the second list linked to its own reader. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#685](https://github.com/gajo357/dsharplang/pull/685)

1. Reuse the pure immutable local proof at the start of the checked second stage in `src/DSharp.Compiler/Compiler.cs`. Keep the optional inter-batch typed guard, fresh second-reader list provenance, first-batch cleanup, conditional skip and original Invoke checks.
2. Add `tests/features/ActorHelperRequiredBatchDataTests.cs` and record the executed behavior in implementation status. The change uses existing syntax and runtime interfaces. Production binding and service fixture migration remain with their existing owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Finish the first batch before deciding later work | Reproduce direct selector and guard controls and both derived forms on the exact landed compiler. Run generated helpers with a released reader's immutable routing value and verify first-reader and first-writer cleanup failures take precedence. |
| Keep the required or selected second work separately checked | Exercise derived acquisition, skipping a deliberately faulting second reader, typed returns before acquisition, and original-request Invoke after continuing work releases. |
| Preserve data and ownership boundaries | Reject effects or waits in common inputs, first-list reuse, nonempty alternative work and changed same-type Invoke messages. Retain earlier optional-first coverage. |

Run exact base and candidate probes, focused generated tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` from byte-verified external archives with SDK `11.0.100`. Compare guarded TRX identities and repeat the new case three times with fixture cleanup. Attempt the exact-base runtime isolation and runtime verifier pilot.

### Required first batch data verification

- Exact landed `542dbc810502915975cfce71a4a63d45441003fd` accepts both direct controls and reports `DS2047` for the derived required and selected stages. The byte-verified candidate accepts all four.
- Twelve focused generated cases pass. The new test verifies four awaited Invokes with original request identity, two typed outcomes before second acquisition and two after second reader release, fourteen fault paths and nine located rejections. A selected skip leaves a deliberately faulting reader unopened, and first-reader or first-writer faults take precedence. Temporary projects are cleaned.
- Pinned `dotnet 11.0.100`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` pass 18 compiler baseline and 589 compiler feature cases (338/251), and 2 runtime baseline and 517 runtime feature cases (290/227). Guarded TRX comparison retains all 588 former compiler and 517 runtime identities. The additional case passes three further runs with cleanup. A Cloud reconnect interrupted the second compiler partition. The verifier's same second-partition command resumed from the existing exact build, and the retained baseline and first partition reports were revalidated.
- The exact-base `bash .github/ai/bootstrap.sh` and `bash .github/ai/verify.sh <byte-verified-candidate>` pass documentation (260 files, 683 local links). Two inventory subprocesses exceeded the local deadline. The unchanged exact-base suite passed all 130 cases when rerun one test file at a time. Compiler isolation, exact-base runtime isolation and the runtime pilot baseline receive `Forbidden` on the pinned SDK configuration download before execution. Whitespace checks pass. The sealed change after the tested source records this evidence.

## Derive immutable inputs after the optional first helper batch

Base `8ce3a1a934dc20a0a53d668e22fe6734e530d76d` on `main`. A directly awaited actor helper can skip its first reader and writers and check a typed return guard before its required second reader. The guarded form fails with `DS2047` if the common path computes immutable inputs for the guard and the required reader first. Direct Handle already checks pure immutable locals. The checked optional batch, independently required second batch and typed return prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#683](https://github.com/gajo357/dsharplang/pull/683) [#684](https://github.com/gajo357/dsharplang/pull/684)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing pure actor-data proof for consecutive immutable locals on the common path after the optional first batch. The guard and next acquisition may use those locals. Keep the separately proven required second reader and projected writer-loop source and the final Invoke request.
2. Add `tests/features/ActorHelperInterBatchDataTests.cs` and update implementation status. Keep the existing language forms and runtime ABI. Production resource bindings and migration retain their own prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Use common immutable inputs after the optional scope | Compare exact base and candidate in both arm positions. A computed acquisition input enables continuing execution, and a dependent test returns before a would-fault second reader. |
| Preserve resource order and return precedence | Generated execution exercises selected and skipped first batches, both typed guards, resource faults and cleanup precedence before any final wait. |
| Keep scoped ownership and original request proof | Reject effectful or live inputs, escaped first-arm locals, replacement writer-loop sources, missing required owned work and rewritten Invoke input. |

Run the exact base and candidate probes, focused generated cases, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK `11.0.100`. Check retention of prior test identities and repeat the new test three times with fixture cleanup. Attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Common actor helper data verification

- The exact landed compiler accepted both guarded optional-first controls and reported `DS2047` when common immutable locals supplied the return guard and second acquisition. The candidate accepted all four CLI probes and passed eleven focused generated tests.
- The generated host exercised eight continuing Invokes, four common guarded returns, four retained second-reader returns, sixteen resource fault paths and ten located rejections. It checked that normalized input reached the required reader after either first-arm result. The required writer loop kept its source in the newly released second reader.
- Standalone compiler verification passed 18 baseline and 588 feature cases across guarded partitions of 337 and 251. All 587 prior feature identities remained, and the new case passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before local compiler isolation, exact-base runtime isolation and its failure and recovery pilot.

## Check a common return guard after the optional first batch

Base `7aba23020af88bfd6e4920ce27b8dad19c06368c` on `main`. A directly awaited helper can select or skip its first checked reader and writer batch, then run a required second batch. The unconditional first form permits an inter-batch decision. With an optional first batch, both branch positions report `DS2047` when the helper uses the same pure return guard after the first selection and before the required reader. The two controls pass on the exact landed compiler. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#683](https://github.com/gajo357/dsharplang/pull/683)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing checked typed guard after the optional first batch, with the outer immutable input proof. A selected first batch must finish releasing its reader and per-item writers. On continuation, the independently acquired second reader and its checked writer loop still finish before Invoke.
2. Add `tests/features/ActorHelperOptionalFirstGuardTests.cs` and record the tested boundary in implementation status. The existing ownership, provider, runtime and syntax contracts apply. Production binding and the service fixture migration remain within their owners' scopes. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Check the early result after finishing or skipping the first batch | Compile both selected arm positions and run the generated helper. A returning guard skips a faulting second acquisition and Invoke on either path. First-reader and first-writer cleanup faults take precedence when selected. |
| Complete required work before Invoke on continuation | Continuing paths use the second reader's immutable list, await writer release and invoke once with the original request. Preserve the existing guard after the required reader, and verify that continuing paths surface second-batch faults. |
| Preserve proof and scope boundaries | Reject impure and repeated guards, out-of-scope first-arm data, a missing or optional second batch, live owned waits and changed same-type Invoke inputs. |

Run the exact base and candidate probes, focused generated tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` from byte-verified external archives with SDK `11.0.100`. Compare guarded TRX identities and repeat the new case three times with fixture cleanup. Attempt the exact-base runtime isolation and runtime verifier pilot.

### Optional first batch guard verification

- Exact landed `7aba23020af88bfd6e4920ce27b8dad19c06368c` accepts the unguarded optional and guarded required-first controls. The guarded optional forms report `DS2047` in both arm positions. The byte-verified candidate accepts all four.
- Ten focused generated tests pass. The added test covers four awaited Invokes, four typed outcomes before second acquisition, four retained post-reader outcomes, fourteen faults and nine located rejections. Selected first-batch releases precede the guard, and continuing paths verify second-batch failures and original request identity. Temporary projects are cleaned.
- Pinned `dotnet 11.0.100`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` pass 18 compiler baseline and 587 compiler feature cases (336/251), and 2 runtime baseline and 517 runtime feature cases (290/227). The guarded TRX reports preserve all 586 previous compiler and 517 previous runtime feature identities. The added test passes three additional runs with cleanup.
- The exact-base `bash .github/ai/bootstrap.sh` and `bash .github/ai/verify.sh <byte-verified-candidate>` pass documentation (260 files, 683 local links) and all 130 automation cases. Compiler isolation, exact-base runtime isolation and the runtime pilot baseline receive `Forbidden` on the pinned SDK configuration download before execution. Whitespace checks pass. The sealed change after the tested source only records this evidence.

## Skip the first batch while keeping the second batch required

Base `e02d06c444192c8e4873d608a0c3107c0fc31d05` on `main`. A directly awaited actor helper can run two reader/writer batches in order and conditionally skip the second. It reports `DS2047` when either arm placement skips the first batch while a separately checked second reader still always runs on continuation. The direct ownership, branch, iteration and helper prerequisites are implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#680](https://github.com/gajo357/dsharplang/pull/680) [#682](https://github.com/gajo357/dsharplang/pull/682)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the checked optional reader/writer selection as the first statement of a directly awaited helper. Require the following linear batch to acquire its own reader and complete its checked writer loop on continuation. Keep the first reader and its projections in the selected arm. Preserve the original request and the existing pre-Invoke ownership proof.
2. Add `tests/features/ActorHelperOptionalFirstBatchTests.cs` and update compiler implementation status. Use the existing D# syntax and runtime ABI. Production resource bindings and legacy migration retain their own prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| An unused batch acquires nothing | Compare exact base and candidate checks in both arm positions. Generated execution skips a would-fault first acquisition while the required second batch completes and reaches Invoke. |
| Later required owned work and release remain ordered | Exercise selected and skipped first batches, a fault at the required second reader, its checked early-return guard, and resource and cleanup precedence. Verify continuing paths await exactly one Invoke with the original request. |
| Keep conditional branches lexical and checked | Reject two optional batches, absent required writers, impure selection, reused sources, exposed branch locals, live waits and changed arguments. |

Run the exact base and candidate probes and focused generated cases, followed by `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` using byte-verified external archives and SDK `11.0.100`. Compare all prior test identities and repeat the new case three times with fixture cleanup. Attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Optional first helper batch verification

- The exact landed CLI accepted both required-first controls. It reported `DS2047` for both optional-first positions and for two optional batches. The candidate accepted the four eligible forms and rejected two optional batches.
- Nine focused generated tests passed. The new host exercised four continuing Invokes, four typed early returns, sixteen resource fault paths and ten located rejections. A skipped first batch bypassed an acquisition configured to fail, and a failing required reader or writer prevented Invoke.
- Standalone compiler verification passed 18 baseline and 586 feature cases across guarded partitions of 335 and 251. All 585 prior test identities remained, and the new case passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before local compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Check a return guard after the selected second reader releases

Base `9dd13f4567351d781427a4dfb66a4dda308fb0b5` on `main`. An awaited same-actor helper can already process a checked first batch and select or skip a second batch. Its unconditional second batch accepts a typed return guard after the reader releases. Both selected arm positions currently report `DS2047` when the helper makes this decision from the selected reader's immutable result before opening writers. The two helper controls reproduce the difference on the exact landed compiler. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#681](https://github.com/gajo357/dsharplang/pull/681)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the pure typed return-guard proof after the selected reader and its immutable projections. Accept at most one guard before a loop with the selected reader's proven list source. Keep purity, lexical ownership, effects, data provenance, empty alternative and the original final Invoke proof.
2. Add `tests/features/ActorHelperSelectedBatchGuardTests.cs` and record the executed behavior in implementation status. Use existing syntax and the current runtime ABI. Production provider integration and obsolete service fixture migration remain under their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Return only after the selected reader releases | Compile both selected-arm positions with a guard on projected data. Run generated helpers to prove the typed early result skips a would-fault writer and Invoke, while acquisition, operation and release failures take precedence. |
| Continue using the checked source and original request | Exercise selected and skipped paths in both arm positions, including deliberately failing unused acquisition. Continue through one awaited Invoke with original identity only after checked scopes release. |
| Preserve ownership, wait and guard restrictions | Reject effectful conditions and return values, repeated guards, nonempty alternatives, unrelated list provenance, live-scope waits, escaped guard data and changed same-type Invoke requests. |

Run exact base and candidate probes, focused generated cases, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` from byte-verified external archives with SDK `11.0.100`. Compare old test identities and repeat the new case three times with fixture cleanup. Attempt exact-base runtime isolation and the runtime verifier failure and clean pilot.

### Selected helper batch guard verification

- Exact landed `9dd13f4567351d781427a4dfb66a4dda308fb0b5` accepts the unguarded selected and guarded unconditional controls. The guarded selected cases report `DS2047` in both arm positions. The byte-verified candidate accepts all four.
- Eight focused generated tests pass. The new case verifies four continuing Invokes, two early results, sixteen faults and eight located rejections, with temporary project cleanup. The selected reader releases before either outcome. An early outcome skips a deliberately faulting writer; first-batch and selected reader or writer failures prevent Invoke.
- Pinned `dotnet 11.0.100`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` pass 18 compiler baseline and 585 compiler feature cases (334/251), and 2 runtime baseline and 517 runtime feature cases (290/227). The guarded TRX reports preserve all 584 prior compiler and 517 prior runtime case identities. The new generated case passes three additional runs, with fixture cleanup after each.
- The exact-base harness `bash .github/ai/bootstrap.sh` and `bash .github/ai/verify.sh <byte-verified-candidate>` pass documentation (260 files, 683 local links) and 130 automation cases. The compiler isolation, exact-base runtime verification and the runtime pilot baseline reach the pinned SDK configuration download and receive `Forbidden` before execution. Whitespace checks pass. The sealed final change after the tested code and tests records only this verification.

## Destructure a released reader in the selected second helper batch

Base `ba4c7bf4adf9619dc952c10ac462530db726e33d` on `main`. A directly awaited helper can skip its second reader and writer batch or select both. The selected arm can already use the reader's direct immutable list or record field. Both arm positions report `DS2047` when the selected reader returns a tuple that supplies the list and per-item metadata through immutable projections. Direct and ordinary relay controls already accept the projected second reader. The scoped ownership, tuple, iteration and helper prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#36](https://github.com/gajo357/dsharplang/issues/36) [#39](https://github.com/gajo357/dsharplang/issues/39) [#677](https://github.com/gajo357/dsharplang/pull/677) [#680](https://github.com/gajo357/dsharplang/pull/680)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the immutable projection proof with the selected arm's lexical data and fresh reader provenance. Require its final checked writer loop to derive its source from that reader. Preserve the pure selector, one empty arm, checked inter-batch guard, original request identity, and single final directly awaited Invoke.
2. Add `tests/features/ActorHelperOptionalBatchProjectionTests.cs` and update implementation status. Use existing D# forms and the current runtime ABI. Production provider binding and obsolete service fixtures remain separately tracked. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Use only the selected reader's released data | Compare direct, ordinary relay and simple optional helper controls with projected readers in both arm positions. Generated execution checks the immutable list and two writer input values in selected batches. |
| Finish scopes before an actor wait and skip unused acquisition | Reaching Invoke through the empty arm skips a deliberately faulting second reader. Continuing selected paths include empty and populated lists. First-batch failures prevent later work, and selected writer release failures retain precedence. |
| Keep lexical ownership and original argument checks | Reject previous or unrelated list sources, ordinary aliases, extra work, live waits, impure selectors, exposed arm locals and changed helper or Invoke inputs. |

Run exact base and candidate probes and focused generated cases. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK `11.0.100`. Compare all prior test identities and repeat the new test three times with fixture cleanup. Attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Actor helper selected batch projection verification

- The exact landed CLI accepted the direct, ordinary relay and unprojected optional helper controls. Both helpers with projected selected readers reported `DS2047`. The candidate accepted all five and passed seven focused generated cases.
- Fourteen continuing Invokes, one guarded return and twenty-five resource fault paths exercised both selected arm positions, empty lists, deliberately faulting skipped acquisitions, writer inputs derived from the released reader and fault precedence. Fifteen rejected sources retained located condition, provenance, ownership and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 584 feature cases across guarded partitions of 333 and 251. All 583 prior test identities remained, and the new case passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before local trusted compiler and runtime isolation and the runtime failure and recovery pilot.

## Select an optional second batch in a directly awaited actor helper

Base `3da7f4d8809e0d5473aceb40c60c0a3f64e622b7` on `main`. A directly awaited helper can finish two independently materialized batches and can return between them. It reports `DS2047` when an immutable condition skips the second reader and its writers but still continues to Invoke. [#45](https://github.com/gajo357/dsharplang/issues/45) [#676](https://github.com/gajo357/dsharplang/pull/676) [#679](https://github.com/gajo357/dsharplang/pull/679)

1. In `src/DSharp.Compiler/Compiler.cs`, check a pure conditional in the second-stage slot after the first batch. One arm is empty Unit. The other binds a completed reader and finishes a loop whose list or record field comes from that binding. Keep the binding lexical to its arm and reuse the existing per-item ownership proof. The existing inter-batch guard and original request and literal checks still apply.
2. Add `tests/features/ActorHelperOptionalSecondBatchTests.cs` and update implementation status. The iteration, lifetime, async and ordinary interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Bypass the second acquisition while continuing to Invoke | Both condition polarities can skip a would-fault second reader. Selected empty lists still acquire and release their reader. Continuing paths await one Invoke with the original request. |
| Keep first and second effects ordered | First-batch failures prevent selection and acquisition. A selected second reader and each writer finish release before Invoke. A checked inter-batch return still precedes the optional work. |
| Require pure selection and real separately owned work | Reject effectful conditions, both-empty or both-active arms, changed or aliased sources, missing owned work, live waits, extra stages and altered helper or Invoke input. |

Compare exact landed and candidate CLI output and run generated ownership regressions. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified archives using SDK 11.0.100. Repeat the new case three times with fixture cleanup, compare retained test identities, and attempt exact-base runtime isolation and the runtime failure and recovery pilot. Registry/provider binding and legacy fixture migration track their prerequisites separately. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Optional second helper batch verification

- The exact landed CLI accepted the direct, ordinary relay and unconditional helper controls. Both optional second-batch helpers reported `DS2047`. The candidate accepted all five and passed seven focused generated cases.
- The generated host exercised twelve continuing Invokes, one guarded return and twenty-one resource fault paths. Skipped second batches bypassed a would-fault reader, and selected empty batches still opened and released theirs. Fifteen rejected sources retained located condition, provenance, ownership and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 583 feature cases across guarded partitions of 332 and 251. All 582 prior identities remained, and the new case passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. Trusted automation ran before compiler feature builds. The pinned SDK image configuration returned `Forbidden` before trusted compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Return a typed outcome between completed batches in an actor helper

Base `65f04c3778a36f36898bb96446bc2abe45aaa30f` on `main`. The directly awaited helper can complete two owned batches and can return after releasing the second reader. When a decision depends on finishing the first batch, acquiring the second reader can be unnecessary. A direct Handle accepts the pure return guard after the first batch and before the next acquisition. Both typed helper forms report `DS2047`. The ownership, iteration, projection and typed guard prerequisites are implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#676](https://github.com/gajo357/dsharplang/pull/676) [#677](https://github.com/gajo357/dsharplang/pull/677) [#678](https://github.com/gajo357/dsharplang/pull/678)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the checked pure return guard exactly after the first batch and before a required second owned read on the continuing path. Keep each batch's source proof and the existing guard after each read, active-scope wait boundary and original helper and Invoke arguments.
2. Add `tests/features/ActorHelperBetweenBatchGuardTests.cs` and update implementation status. Exercise generated code using test-owned scopes and the existing runtime ABI. Production provider binding and legacy service fixture migration remain tracked separately. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Release the first batch before evaluating the boundary guard | An immutable value from the first reader produces a typed refusal or success, skips a would-fault second acquisition and prevents Invoke. A first-batch writer body or release failure preempts an otherwise-returning guard. |
| Continue with independently checked work when the guard does not return | The two batches process separate immutable data and one awaited Invoke receives the unchanged request. Empty and populated paths and existing pre-reader and post-reader guards remain covered. |
| Keep the boundary pure and lexical | Reject effectful, repeated or dangling inter-batch guards, unrelated or stale second sources, live Invoke, modified requests and nonliteral helper arguments. |

Compare exact base and candidate CLI results and run the generated tests using SDK `11.0.100`. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Verify prior test identities, repeat the new case three times with fixture cleanup, and attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Actor helper inter-batch guard verification

- The exact landed CLI accepted the direct guard, unguarded helper and guard after the second reader. Both inter-batch helper guards reported `DS2047`. The candidate accepted all five forms and passed seven focused generated cases.
- The new host checked eight continuing Invokes, three early outcomes, twenty-eight resource fault paths and fifteen located rejections. A typed refusal or success after the first batch skipped an intentionally faulting second acquisition. First-batch body and release failures preempted an otherwise-returning guard. Continuing paths preserved independent ownership, original request identity and the exact Invoke reply.
- Standalone compiler verification passed 18 baseline and 582 feature cases in guarded partitions of 331 and 251. It retained all 581 prior feature identities. The new case passed three further runs with fixture cleanup. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation for 260 files and 683 local links, and all 130 unchanged trusted automation cases passed. The pinned SDK image configuration returned `Forbidden` before the local trusted compiler, exact-base runtime and runtime failure and recovery checks could execute in isolation.

## Check a typed return guard after the second reader releases in an actor helper

Base `0bfb9dcc81345c1db9d561e3e67431b2503c325a` on `main`. A direct Handle can return a typed outcome using projections from its newly released second reader. A directly awaited helper can run both checked batches and use a pure guard after the first reader, but reports `DS2047` when a guard uses the second reader's data before its writers. [#45](https://github.com/gajo357/dsharplang/issues/45) [#676](https://github.com/gajo357/dsharplang/pull/676) [#677](https://github.com/gajo357/dsharplang/pull/677)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the same optional pure return guard proof after the second completed reader and its checked projections. Require the second batch's loop to use its own completed binding. Preserve lexical ownership, the existing first guard and the direct await, literal and original-input checks.
2. Add `tests/features/ActorHelperSecondBatchGuardTests.cs` and record the generated acceptance evidence in implementation status. The lifetime, async, tuple and ordinary interface requirements are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#36](https://github.com/gajo357/dsharplang/issues/36) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Return a typed outcome from released immutable data | The second reader's projected threshold can produce a typed refusal or a derived success. Both early outcomes skip the second batch's writers and Invoke. The continuing paths complete both batches and await one Invoke with the original request. |
| Respect ordering and cleanup | A first-batch fault prevents the second guard from running. Second reader acquisition, body and release faults precede the guard. A first guard can still finish before the second reader. |
| Preserve the checked proof and effects boundary | Reject effectful guard conditions or arms, multiple second guards, a guard after the loop, missing owned work, aliased or reused list sources, live waits and changed helper or Invoke inputs. |

Compare exact landed and candidate CLI results and run focused generated ownership cases. Repeat the new case three times with fixture cleanup, and compare retained identities. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified archives using SDK 11.0.100. Attempt exact-base runtime isolation and the runtime failure and recovery pilot. Registry/provider binding and service fixture migration have their own tracked prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper second batch guard verification

- The exact landed CLI accepted the direct second-guard and the unguarded and first-guard helper controls. Both typed second-guard helper forms reported `DS2047`. The candidate accepted all five and passed seven focused generated cases.
- The generated host exercised eight continuing Invokes, a typed refusal, a success derived from the second reader's projected origin, and an existing first-guard success. Twenty-six fault paths checked that failures precede the guarded result and that early outcomes skip the later writer or Invoke. Fourteen rejected sources retained located ownership, provenance and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 581 feature cases across guarded partitions of 330 and 251. All 580 prior identities remained, and the new case passed three further runs with fixture cleanup. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed on a separate serial run after three application subprocesses timed out under concurrent builds. The pinned SDK image configuration returned `Forbidden` before trusted compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Destructure the second released reader in sequential actor helper batches

Base `ba1edb23851abd1a1dc6a0ea6d8671c0f5d4425f` on `main`. The direct and ordinary relay paths accept two sequential batches when the second released reader supplies a tuple and a record field holding its immutable list and writer inputs. A directly awaited helper also supports two independent batches, and its first batch can use checked projections. The second batch still reports `DS2047` when it uses the second reader's destructured values. Sequential iteration, tuple destructuring, async and lifetime requirements are implemented. [#45](https://github.com/gajo357/dsharplang/issues/45) [#36](https://github.com/gajo357/dsharplang/issues/36) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#667](https://github.com/gajo357/dsharplang/pull/667) [#675](https://github.com/gajo357/dsharplang/pull/675) [#676](https://github.com/gajo357/dsharplang/pull/676)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the helper's checked immutable tuple projection proof after the second owned read. Reestablish the loop's source proof at that newly completed binding. Keep the first batch's ordinary immutable data, the current pure guard, the two-stage limit, direct await and exact same-type forwarding.
2. Add `tests/features/ActorHelperSecondBatchProjectionTests.cs` and update implementation status. Prove both ownership boundaries with test-owned readers and writers and the existing runtime ABI. Production provider binding and obsolete service fixture migration remain separately tracked. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Complete the scopes before later work and Invoke | Compare direct, ordinary relay and unprojected helper controls with a mixed second batch and a helper projecting both batches. Execute empty and populated combinations. Verify that writer inputs come from each reader and the helper awaits one Invoke with the unchanged request. |
| Preserve release and failure order | A failed first batch prevents the second reader from opening. The projected second batch's failures prevent Invoke, and cleanup faults take precedence. The existing pure guard still skips later work. |
| Keep the second batch tied to its own completed source | Reject reusing first-batch projections, fallback lists, ordinary aliases, extra owned batches, live waits and changed helper or Invoke inputs. |

Compare exact base and candidate CLI output and run focused generated tests. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK `11.0.100`. Compare prior test identities, repeat the new test three further times with fixture cleanup and attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Second actor helper batch projection verification

- The exact landed CLI accepted both direct and ordinary relay forms with the projected second reader and the existing unprojected two-batch helper. The two projected helpers reported `DS2047`. The candidate accepted all five and passed seven focused generated cases.
- The new host checked eight continuing Invokes across empty and populated combinations, one pure guard, twenty-three acquisition, body and release fault paths, and thirteen located rejections. It verified the projected list, threshold and origin, faults stopping later work in either batch, cleanup precedence and unchanged request and reply value.
- Standalone compiler verification passed 18 baseline and 580 feature cases in guarded partitions of 329 and 251. It retained all 579 prior feature identities and repeated the new case three further times with fixture cleanup. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, 260 documentation files, 683 local links, all 130 unchanged trusted automation cases and whitespace passed. The pinned SDK image configuration returned `Forbidden` before the local trusted compiler, exact-base runtime and runtime failure and recovery checks could execute in isolation.

## Complete two independently materialized batches inside an awaited actor helper

Base `38b5428b29dad9820ca702c784c366501786ef29` on `main`. A direct Handle and an ordinary relay can finish one reader and its per-item writers before acquiring a second reader and processing its separate batch. An awaited same-actor helper accepts one completed batch but reports `DS2047` when a second independently materialized batch follows. [#45](https://github.com/gajo357/dsharplang/issues/45) [#667](https://github.com/gajo357/dsharplang/pull/667) [#675](https://github.com/gajo357/dsharplang/pull/675)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the helper's checked first batch and allow a following completed owned binding with a separate checked materialized loop. Root that second loop in the second released binding. Retain the existing pure guard, lexical provenance and original input checks, and finish both batches before the final directly awaited Invoke.
2. Add `tests/features/ActorHelperSequentialBatchTests.cs` and record the tested behavior in implementation status. Lifetime, async and ordinary interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Check each completed batch and its provenance | Compare direct, ordinary relay and single helper controls to two helper batches. The second reader supplies its own immutable list or record field. Each batch can independently be empty. |
| Finish first-batch work before the second acquisition | Distinguishable first and second faults prove release order and that a first failure skips a would-fault second acquisition. A checked early return skips both batches after the first reader releases. One awaited Invoke follows successful batches and preserves the original request and reply. |
| Retain ownership, scope and actor restrictions | Reject a reused or request-derived list, a missing reader or writer, an unrelated binding, a third batch, a live Invoke, deferred resource work and altered helper inputs. |

Compare exact landed and candidate CLI results, run focused generated tests and repeat the new case three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified archives with SDK 11.0.100. Compare retained test identities and attempt exact-base runtime isolation and the runtime failure and recovery pilot. Registry/provider integration and legacy fixture migration follow their tracked prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper sequential batch verification

- The exact landed CLI accepted the direct, ordinary relay and single-batch helper controls. Both sequential helper forms reported `DS2047`. The candidate accepted all five and passed seven focused generated cases.
- The new host exercised eight Invokes after different empty and nonempty batches, one early guard and nineteen resource fault paths. It checked source independence, writer release before the second reader, failure precedence and original request and reply identity. Thirteen rejected sources retained located ownership, provenance and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 579 feature cases in guarded partitions of 328 and 251. All 578 prior identities remained, and the new case passed three further runs with temporary project cleanup. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before trusted compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Destructure released reader data for a batch inside an actor helper

Base `37cab148991322b282b48e21dcb2ff7f555d9cb5` on `main`. A Handle and an ordinary relay can destructure a released reader's tuple, then destructure a record field containing the immutable list and per-item writer metadata. A directly awaited same-actor helper can already iterate the reader's list or a list field. It reports `DS2047` when it uses the same destructured values before that one loop. Tuple destructuring, sequential iteration, lifetime, async and ordinary interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#36](https://github.com/gajo357/dsharplang/issues/36) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#666](https://github.com/gajo357/dsharplang/pull/666) [#674](https://github.com/gajo357/dsharplang/pull/674)

1. Share the existing materialized tuple projection check in `src/DSharp.Compiler/Compiler.cs`. Retain the released binding's provenance through the helper's checked immutable tuple components and compiler-created field tuple temporary. Require one checked loop after the projections and any current pure return guard. Preserve the active-scope wait restriction, exact same-type request, helper input and existing nonprojected preparations.
2. Add `tests/features/ActorHelperBatchProjectionTests.cs` and update implementation status with the generated cases. This compiler slice uses existing ownership and iteration syntax, runtime ABI and test-owned resources. Production provider and legacy service fixture migration remain in their tracked areas. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Transfer only immutable data from a completed scope | Compare direct, ordinary relay and field-list helper controls with plain and guarded mixed tuple helpers. Check the writer uses the projected list, threshold and origin, and each continuing path awaits one Invoke with the unchanged request. |
| Finish and release ownership before the actor wait | Empty lists skip the writer. The immutable guard can return before the batch, a read release failure preempts the guard, and paired resource faults prove cleanup ordering before Invoke. |
| Preserve lexical provenance and execution limits | Reject fallback fields, named aliases, copied or unchecked inputs, an extra acquisition, projections without the required loop, live actor waits and changed or computed helper arguments. |

Compare exact base and candidate CLI output and run focused generated execution. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK `11.0.100`. Verify retained test identities, run the new case three further times with fixture cleanup, and attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Actor helper batch projection verification

- The exact landed CLI accepted the direct and ordinary relay forms and the helper's existing field-list control. Both mixed projection helpers reported `DS2047`. The candidate accepted all five forms and passed seven focused generated cases.
- The new host exercised six continuing Invokes, one guard outcome and eighteen resource fault paths. It verified the projected list, threshold and origin, original request and reply value, and release precedence. Twelve located rejections retained the provenance, helper input and live-wait boundaries.
- Standalone compiler verification passed 18 baseline and 578 feature cases in guarded partitions of 327 and 251. It retained all 577 prior identities and repeated the new generated case three more times with fixture cleanup. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, 260 documentation files and 683 local links, all 130 unchanged trusted automation cases and whitespace checks passed. The pinned SDK image configuration returned `Forbidden` before the local trusted compiler, exact-base runtime and runtime failure and recovery checks could execute in isolation.

## Process a released immutable batch inside a directly awaited actor helper

Base `6bfebb5f11ce6419b2d1d1099c44614bc6354933` on `main`. A direct Handle and an ordinary relay can use a completed reader's immutable list for separately scoped writes per item. The same preparation in a directly awaited actor helper reports `DS2047`, although its existing fixed-writer form works. [#45](https://github.com/gajo357/dsharplang/issues/45) [#641](https://github.com/gajo357/dsharplang/pull/641) [#673](https://github.com/gajo357/dsharplang/pull/673)

1. In `src/DSharp.Compiler/Compiler.cs`, let the helper's checked immutable binding supply one materialized loop before its final Invoke. Reuse the existing loop-source proof for an immutable list or record field rooted in the released reader, and the existing proof for completing each item's owned work. The helper's optional pure return guard, input identity and literal argument checks still apply.
2. Add `tests/features/ActorHelperMaterializedBatchTests.cs` and record the tested shape in implementation status. The lifetime, async and interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Use immutable materialized data after release | Compare direct-list, ordinary record-field relay and fixed helper controls with both batch helper shapes. Nonempty and empty batches finish with one awaited Invoke using the original request. |
| Finish cleanup before the next acquisition or Invoke | Empty input and a checked early return avoid the writer. A writer refusal or resource fault stops the batch and skips Invoke. Fault pairs verify release precedence and item ordering. |
| Keep the source provenance and actor boundaries | Reject a computed or aliased list, unrelated local, deferred operation, missing writer, live Invoke, second loop and altered helper or Invoke input. |

Compare the exact landed and candidate CLI results. Run focused generated tests and repeat the new case three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare retained test identities and attempt exact-base runtime isolation and the runtime failure and recovery pilot. Registry/provider binding and legacy fixture migration have their own tracked prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper materialized batch verification

- The exact landed CLI accepted the direct list, ordinary record-field relay and fixed-writer helper controls. Both batch helper forms reported `DS2047`. The candidate accepted all five and passed seven focused generated cases.
- The new host exercised four Invokes after empty or nonempty batches, four typed writer refusals, one early guard and seventeen resource fault paths. It checked original request and reply identity, item ordering and release precedence. Twelve rejected sources retained located provenance, ownership and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 577 feature cases in guarded partitions of 326 and 251. All 576 prior identities remained, and the new case passed three further runs with temporary project cleanup. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before trusted compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Select an optional writer inside a directly awaited actor helper

Base `128083f1aef6ac1118ecb10253a5d7bb5b270a83` on `main`. Direct Handle supports a conditional or exhaustive match that uses the released reader's immutable value to decide whether a separate writer is needed. A directly awaited same-actor helper supports a fixed second writer. The helper reports `DS2047` for both optional forms, where the skipped writer should leave the final Invoke reachable. The lifetime, async, interface, completed helper handoff and checked Unit selection prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#628](https://github.com/gajo357/dsharplang/pull/628) [#671](https://github.com/gajo357/dsharplang/pull/671) [#672](https://github.com/gajo357/dsharplang/pull/672)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing completed owned Unit proof for the helper's optional single trailing operation. Check pure selections and require a real checked owned scope in at least one arm. Continue to reject further preparation or branch-local statement sequences. Preserve direct await, pure return guard, immutable binding, unchanged same-type message and helper argument checks.
2. Add `tests/features/ActorHelperOptionalWriterTests.cs` and record the tested behavior in implementation status. Use existing D# forms, generated code and test-owned resources. Production provider binding and obsolete service fixture migration remain separately tracked. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Finish owned work before an actor wait | Compare direct conditional and match controls and the fixed helper writer with the two optional helper forms. Generated execution checks selected writer input, deliberately faulting unused writer input on the skip path, and one awaited Invoke with the original request and exact reply for each path. |
| Preserve refusal and release ordering | A typed read refusal prevents writer acquisition. A selected write refusal returns after its release. Reader release takes precedence before a would-fault writer, and writer release takes precedence over a body fault or refusal. |
| Preserve lexical ownership and purity | Reject effectful selectors or empty alternatives, a nonexhaustive match, a selection with no owned work, deferred work, live Invoke, an escaped match binding, and changed or nonliteral helper inputs. |

Compare exact-landed and candidate CLI output, run focused generated execution and repeat the new case three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK `11.0.100`. Verify retained test identities and attempt exact-base runtime isolation and the runtime failure and recovery pilot.

### Actor helper optional writer verification

- The exact landed CLI accepted both direct selectors and the fixed writer helper. Both optional-writer helper forms reported `DS2047`. The candidate accepted all five forms and passed seven focused generated cases.
- The generated host checked six continuing paths, including skipped acquisitions with intentionally faulting writer input. It verified four typed refusals, one early guard, twenty acquisition, body and release fault paths, and twelve located rejections. Both selectors kept immutable operation inputs, release precedence, and the original request and exact Invoke reply.
- Standalone compiler verification passed 18 baseline and 576 feature cases across guarded partitions of 325 and 251. It retained all 575 prior feature identities. The new execution passed three additional runs with fixture cleanup. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 unchanged trusted automation cases passed. The pinned SDK image configuration returned `Forbidden` before the local trusted compiler, exact-base runtime isolation and the runtime failure and recovery pilot could execute in isolation.

## Forward a released writer receipt from a directly awaited actor helper

Base `a033e5bba3b935fd138a764b1b2b3b89746988e8` on `main`. A direct Handle can bind a released reader's immutable value, feed it to a separate writer and construct a typed Invoke message from the released writer's receipt. A directly awaited helper accepts the Unit writer control but reports `DS2047` when the second scope supplies an immutable binding. [#45](https://github.com/gajo357/dsharplang/issues/45) [#670](https://github.com/gajo357/dsharplang/pull/670) [#671](https://github.com/gajo357/dsharplang/pull/671)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing completed owned binding proof for a second immutable local in the helper. Feed the released result into the final Invoke message proof. Retain one optional pure return guard after the reader, the existing completed Unit scope path, the same-type request identity rule and the literal argument check.
2. Add `tests/features/ActorHelperResultHandoffTests.cs` and update implementation status. The lifetime, async and ordinary interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Transfer immutable values across completed scopes | The reader supplies the separate writer's acquisition and operation inputs. The writer receipt supplies a distinct typed message for one awaited Invoke. Compare direct and Unit control shapes with typed propagation inside and after the writer. |
| Finish cleanup before any actor wait | Reader refusal and the checked guard avoid the writer. Writer refusal and each acquisition, operation and release fault avoid Invoke. Paired faults prove release precedence. |
| Enforce proven data and helper input rules | Reject an unchecked receipt source, additional bindings, an effectful acquisition, an incompatible error type, a deferred operation, live Invoke and rewritten or nonliteral inputs. |

Compare exact landed and candidate CLI output, run generated ownership tests and repeat the new case three times with fixture cleanup and retained test identities. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK 11.0.100. Attempt exact-base runtime isolation and the runtime failure and recovery pilot. Registry/provider binding and legacy service fixture migration keep their tracked prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper result handoff verification

- The exact landed CLI accepted direct receipt forwarding and the Unit helper control. The two helper receipt forms reported `DS2047`. The candidate accepted all four and passed seven focused generated cases.
- The new generated host checked four Invokes carrying the completed writer receipt in a distinct typed contract, four typed refusals, one guarded outcome, and twenty resource fault paths. Both return forms retained release precedence and the exact awaited Invoke reply. Nine rejected sources retained located ownership, type and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 575 feature cases in guarded partitions of 324 and 251. It retained all 574 prior identities. The new case passed three further runs with fixture cleanup. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before trusted compiler isolation, exact-base runtime isolation and the runtime failure and recovery pilot.

## Pass a released reader value to a separate writer inside an actor helper

Base `d32c3c9591ce5d392bcf823eb51c31bafab90ea1` on `main`. A direct Handle can use an immutable reader result in a separately acquired writer before Invoke. A directly awaited same-actor helper accepts the first completed binding and an optional pure return guard. Adding a following owned writer reports `DS2047`. Check the corresponding lexical handoff inside the helper. The resource, async, interface, direct handoff and post-release typed Result prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#642](https://github.com/gajo357/dsharplang/pull/642) [#670](https://github.com/gajo357/dsharplang/pull/670)

1. Extend the existing helper preparation check in `src/DSharp.Compiler/Compiler.cs`. After the checked immutable binding and its optional pure return guard, accept one independently checked braced Unit scope. The writer can use the released value for acquisition and a directly awaited operation. Keep the final directly awaited Invoke, lexical ownership, pure data, and unchanged same-type request and helper argument checks.
2. Add `tests/features/ActorHelperResourceHandoffTests.cs` and document the tested subset in the implementation status. Reuse the existing owned-binding and same-owner operation proofs. This slice uses existing language forms, generated code and the approved runtime ABI. Production provider binding and service fixture migration remain in their owning issues. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Only immutable data crosses the completed scopes | Compare direct and one-scope helper controls with a reader-to-writer helper, with and without its existing pure guard. Check two read values in the generated writer acquisition and same-owner operation, then one awaited Invoke with the original request. |
| Early termination and cleanup precede the actor wait | Reader Result refusal or the pure guard avoids the second acquisition. Writer refusal returns after its release. A failed acquisition releases nothing, and paired body and release faults prove which scope runs and that release has precedence. |
| Preserve resource and helper boundaries | Reject deferred writer operations, live Invoke, an empty owned body, an unchecked acquisition argument, extra preparation, altered same-type requests and altered or nonliteral Handle arguments. |

Run exact-base and candidate CLI probes and focused generated execution in byte-verified external archives with SDK `11.0.100`. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Compare previous compiler and runtime identities and repeat the new execution three times with fixture cleanup. Attempt exact-base runtime isolation and the isolated failure and clean pilot.

### Actor helper resource handoff verification

- The exact landed CLI accepted the direct handoff and one-scope helper controls. Both two-scope helper forms reported `DS2047`. The candidate accepted all four, including both forms using the typed Result after reader release. All seven focused generated cases passed.
- The new generated host checked two values in each helper, four typed reader or writer refusals, one early guard, and twenty acquisition, body, or release fault paths. It verified immutable acquisition and operation data, release precedence, original request and reply identity, and one awaited Invoke. Nine rejected sources retained located ownership and helper diagnostics.
- Standalone compiler verification passed 18 baseline and 574 feature cases across 323 and 251. All 573 prior feature identities remained. The new case passed three further runs with temporary projects removed. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 unchanged trusted automation cases passed. Local trusted compiler and runtime isolation encountered `Forbidden` while acquiring the pinned SDK image, before isolated execution. The hosted workflows verify the exact draft.

## Propagate a checked reader Result after release in an actor helper

Base `48211471c2a99d6939fa45f44f01c1f72fa89c07` on `main`. Direct Handle and ordinary relays can propagate the typed result of a completed braced reader scope with postfix `?`. A directly awaited same-actor helper accepts the equivalent owned binding with propagation inside the scope, but applying `?` to the completed scope reports `DS2047`. [#45](https://github.com/gajo357/dsharplang/issues/45) [#650](https://github.com/gajo357/dsharplang/pull/650) [#669](https://github.com/gajo357/dsharplang/pull/669)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the shared completed owned binding check to the helper's single immutable local. Preserve the direct-await and literal argument restrictions, the pure return guard proof, the original request requirement for a same-type Invoke and the closed ownership boundary.
2. Add `tests/features/ActorHelperOwnedResultTests.cs` and update implementation status. The lifetime, async and ordinary interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Propagate an owned reader result only after release | Preserve the typed business error and skip Invoke. A successful immutable value can form a different target contract or feed a pure return guard before forwarding the original request. |
| Preserve cleanup and failure ordering | Failed acquisition releases nothing. Body failures prevent Invoke, and a release failure supersedes either the body failure or the pending result. |
| Preserve helper and actor boundary checks | Reject deferred operation, incompatible error type, unchecked factory and aliases, live Invoke, altered same-type request and nonliteral helper argument. |

Compare exact landed and candidate CLI results for direct propagation, the inside-scope helper control and both helper uses of the released Result. Run focused generated cases and three repeats with fixture cleanup and compare all prior identities. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Attempt exact-base runtime isolation and the failure and recovery pilot. Production provider binding and obsolete fixture migration follow their own issues. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper owned Result verification

- The exact landed CLI accepted direct propagation and the helper with propagation inside the scope. Both helper forms applying postfix `?` after the scope reported `DS2047`. The candidate accepted all four. Six focused generated cases passed.
- The new generated host checked four continuing paths, two typed refusals, one successful early guard, and eleven resource fault paths. It verified release precedence, distinct-contract value forwarding, original request identity, and one awaited Invoke. Eight rejected sources retained located ownership, type and helper-boundary diagnostics.
- Standalone compiler verification passed 18 baseline and 573 feature cases in guarded partitions of 322 and 251. It retained all 572 prior feature identities. The new case passed three further runs with temporary projects removed. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 unchanged trusted automation cases passed. The trusted compiler, exact-base runtime isolation and candidate runtime failure and recovery pilot received `Forbidden` while acquiring the pinned SDK image, before isolated execution.

## Check a post-reader return guard in a directly awaited actor helper

Base `5875844969b5c5904c639424ba1c45e7303da5f9` on `main`. A directly awaited same-actor helper can bind one immutable result from a completed reader and then Invoke with the original request. A direct Handle can return a checked typed outcome after the corresponding release. The helper now reports `DS2047` when the same pure guard follows its own completed reader. [#45](https://github.com/gajo357/dsharplang/issues/45) [#631](https://github.com/gajo357/dsharplang/pull/631) [#632](https://github.com/gajo357/dsharplang/pull/632) [#668](https://github.com/gajo357/dsharplang/pull/668)

1. In `src/DSharp.Compiler/Compiler.cs`, let the helper's one checked immutable scope binding supply a following pure return guard. Reuse the same immutable-condition, return and empty-branch check as the direct Handle. Keep the helper's direct-await, literal argument and original-request rules.
2. Add `tests/features/ActorHelperReturnGuardTests.cs` and update implementation status. The async, lifetime and ordinary interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Release before returning or waiting | A directly awaited helper returns the original typed failure or a zero business success after the reader releases. Continuing paths await one Invoke with the original request and forward its result. |
| Retain fault and cleanup precedence | Acquisition failure releases nothing. Reader operation and cleanup faults prevent the guard from returning or invoking, and release failure supersedes a pending result. |
| Preserve helper and actor boundary guards | Reject a guard before the reader, effectful guard conditions or branches, unrelated extra statements, live Invoke and changed helper or Invoke inputs. |

Compare exact landed controls and candidate CLI output for both helper guard polarities. Run generated ownership cases, repeat the new fixture three times, check fixture cleanup, and compare prior guarded test identities. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Attempt exact-base runtime isolation and the failure and recovery pilot. Production provider binding and service fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper return guard verification

- The exact landed CLI accepted the guarded direct Handle and the unguarded helper. Both helper guard polarities reported `DS2047`. The candidate accepted all four fixtures. The new generated test and four neighboring ownership tests passed.
- Four continuing paths awaited one Invoke and forwarded its exact result. Two early outcomes preserved the typed refusal and zero success after release. Ten resource fault paths checked acquisition, operation and cleanup ordering, including cleanup replacing either early outcome. Ten located rejections retained ownership, return and unchanged helper input restrictions.
- Standalone compiler verification passed 18 baseline and 572 feature cases in guarded partitions of 321 and 251. All 571 prior feature identities remained. The new fixture passed three further runs and removed its temporary files. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 trusted automation cases passed. Local trusted isolation, exact-base runtime isolation and the candidate failure and recovery pilot encountered `Forbidden` acquiring the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Check standalone return guards before a direct Invoke

Base `380a7fe78ff8010c2de89f6ceeca79a63617cad6` on `main`. An ordinary relay accepts standalone immutable return guards after a checked reader releases. The same Handle reports DS2047 when it awaits Invoke directly. A reader can return a typed refusal or a completed immutable value before entering shared validator and writer scopes. [#45](https://github.com/gajo357/dsharplang/issues/45) [#649](https://github.com/gajo357/dsharplang/pull/649)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing immutable return guard proof for direct Handle statements after a completed owned binding. Track the binding when the owned proof succeeds. Keep the empty continuing arm, checked later scopes, lexical data and direct Invoke message checks.
2. Add `tests/features/DirectReturnGuardTests.cs` and update implementation status. Lifetime, async and interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Check early results after releasing the reader | Direct and relayed handlers return the exact typed refusal or immutable completion data and skip would-fault validator and writer acquisitions. |
| Preserve lifetime ordering before the actor wait | Continuing paths run the shared validator and writer, await release, then await one Invoke on the proven request. Reader release faults take precedence over planned early results. |
| Keep the condition, effects and message bounded | Reject a guard without owned provenance, unchecked conditions and return values, an effect in the continuing arm, a live actor wait, and an unproved message. |

Compare exact landed and candidate CLI output for the ordinary relay and unguarded direct controls and both direct guard polarities. Run focused generated cases and three repeats of the new case and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior identities and attempt trusted isolation and genuine failure and recovery. Production provider integration and obsolete fixture migration require their implemented prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Direct Invoke return guard verification

- Exact landed CLI accepted the unguarded direct and guarded ordinary-relay controls. Both guarded direct forms reported `DS2047`. The candidate accepted all four. Five focused generated cases passed.
- The new host exercised four continuing successes, four early outcomes and sixteen resource faults across the two entries. A typed refusal or immutable completion returned after reader cleanup and skipped a would-fault validator and writer. Reader release took precedence over either return, and later scope faults stopped Invoke. Eight rejected sources retained located diagnostics for absent ownership, unproved conditions and returns, effects in the continuing arm, missing owned work, live waits and invalid Invoke or relay input.
- Standalone compiler verification passed 18 baseline and 571 feature cases in guarded partitions of 320 and 251. All 570 prior feature identities remained. The new case passed three extra runs with temporary-project cleanup. Standalone runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation cases passed. Local trusted isolation and its runtime failure and recovery pilot stopped during the pinned SDK image pull with `Forbidden`. Exact-head hosted workflows supply the remaining evidence.

## Complete independently materialized batches before an Invoke relay

Base `dd02a349e0c282219dc48588ac7151878349e2ad` on `main`. A checked Handle can process one completed reader's immutable list before an ordinary Invoke relay, and can process two successive lists before direct Invoke. The same two successive batches report `DS2047` before the relay. Each list has its own completed reader and each item has a separate writer. The second reader starts after the first batch has finished. [#45](https://github.com/gajo357/dsharplang/issues/45) [#641](https://github.com/gajo357/dsharplang/pull/641) [#664](https://github.com/gajo357/dsharplang/pull/664) [#666](https://github.com/gajo357/dsharplang/pull/666)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing materialized loop check for preceding batch statements in an ordinary relay prefix whose final preparation is a checked batch. Consume the relation to each completed reader after its checked loop. Keep each loop's ownership, immutable data and cleanup checks. Keep the original request and literal relay argument checks.
2. Add `tests/features/SequentialBatchRelayTests.cs` and update implementation status. Sequential iteration, async, ordinary interfaces and scoped ownership are implemented. [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Release every scope before later work and the actor wait | Direct and ordinary relay handlers process two independent reader results and per-item writes. Empty and populated combinations await one Invoke with the original request. |
| Preserve order and exception precedence | Distinct first batch reader and writer failures stop the next reader. Second batch failures prevent Invoke. A cleanup fault wins over the pending operation fault. |
| Keep the checked source and actor boundary | Reject reuse of a previous list, request-supplied lists, unchecked or empty work, live waits and changed relay arguments. |

Compare exact landed and candidate CLI controls and run the generated fixture with neighboring ownership cases. Repeat the new case three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior guarded cases and attempt exact-base runtime isolation and the failure and recovery pilot. Production provider binding and service fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Sequential batch relay verification

- The exact landed CLI accepted the single relayed batch and two direct batches. It reported `DS2047` for the same two-batch sequence through an ordinary relay. The candidate accepted all three. The new generated case and four neighboring cases passed.
- Eight successful generated paths covered all empty and populated combinations, with separate writers using each reader's list and original request forwarding through one awaited Invoke. Sixteen fault paths checked reader and writer acquisition, release ordering and cleanup precedence across both batches. Eight located rejections kept the source, ownership and relay guards.
- Standalone compiler verification passed 18 baseline and 570 feature cases across guarded partitions of 319 and 251. All 569 prior identities remained. The new case passed three further runs and removed its temporary fixtures. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 trusted automation cases passed. Local trusted isolation, exact-base runtime isolation and the candidate failure and recovery pilot encountered `Forbidden` acquiring the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Preserve released batch data through record and tuple projections

Base `30a7addb8fc8697d48f894e51c3304d6ae2fd2d7` on `main`. A reader can return a page and an origin value as a tuple, with the page holding a nested tuple for its items and write limit. Direct Handle can destructure the page's tuple and complete checked writes. The ordinary relay loses the owned-source proof at the intervening record fields, even though every component comes from the released reader. [#45](https://github.com/gajo357/dsharplang/issues/45) [#664](https://github.com/gajo357/dsharplang/pull/664) [#665](https://github.com/gajo357/dsharplang/pull/665)

1. In `src/DSharp.Compiler/Compiler.cs`, trace a checked tuple projection through pure record fields and tuple components to a still-proven released binding. Mark the binder's single-evaluation destructuring temporary so direct field destructuring preserves provenance while an explicit alias clears it. Reuse the existing immutable data, lexical, loop source, effect, lifetime and original-request relay checks.
2. Add `tests/features/BatchMixedProjectionTests.cs` and update implementation status. Lifetime, immutable iteration, async and ordinary interface prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Use immutable data after releasing ownership | Both direct and relayed handlers use the page's extracted list and write limit plus the outer origin value. Successful calls await one Invoke with the original request. |
| Keep release and fault ordering | An empty list skips a would-fault writer. Selected list data and sibling metadata govern writes. Reader release precedes writing, and a writer fault prevents later work and Invoke. |
| Bound provenance and effects | Reject an unrelated request record, a repacked or aliased page, a superseded source, computed list input, a live actor wait and changed relay arguments. |

Compare the exact landed and candidate CLIs on the previous tuple relay control, direct mixed projection and mixed relay. Run focused generated cases and three repeats with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare retained test identities and attempt trusted isolation and failure and recovery. Production provider integration and obsolete fixture migration require their implemented prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Mixed batch projection verification

- Exact landed CLI accepted the earlier tuple relay and the mixed-projection direct handler. The mixed-projection relay reported `DS2047`. The candidate accepted all three. Five focused generated cases passed.
- The new generated host exercised four successes and eighteen faults across both entries. It checked the nested list and rejection limit with the outer reader metadata, empty-list short-circuiting, reader and writer cleanup precedence, and one awaited Invoke with the original request. Nine rejected sources retained located diagnostics for unrelated, aliased, repacked or superseded data, computed list sources, live waits and changed relay inputs.
- Standalone compiler verification passed 18 baseline and 569 feature cases in guarded partitions of 319 and 250. All 568 prior identities remained. The new case passed three additional runs with its temporary projects removed. Standalone runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and 130 unchanged trusted automation checks passed. The local pinned SDK image pull returned `Forbidden` before trusted isolation and the runtime failure and recovery pilot. Exact-head hosted workflows supply that evidence.

## Iterate a list unpacked from a completed reader tuple

Base `a400ce4e8f4aa702a547c7be082d5896f3289de6` on `main`. A checked reader can return an immutable tuple containing a list and application metadata for its per-item writers. The nested destructuring form works with direct Invoke. An ordinary relay reports `DS2047` because the generated component bindings lose the completed reader relation when the list becomes the loop source. The direct record-field relay control passes. [#45](https://github.com/gajo357/dsharplang/issues/45) [#641](https://github.com/gajo357/dsharplang/pull/641) [#647](https://github.com/gajo357/dsharplang/pull/647) [#664](https://github.com/gajo357/dsharplang/pull/664)

1. In `src/DSharp.Compiler/Compiler.cs`, preserve the checked loop-source relation through immutable tuple destructuring projections rooted at the immediately completed owned binding. Clear the relation for unrelated locals, ordinary aliases and intervening work. Keep the existing immutable source, scoped writer, lifetime and unchanged relay argument checks.
2. Add `tests/features/BatchTupleRelayTests.cs` and update the implementation status. The sequential iteration, tuple destructuring, async, interfaces and ownership prerequisites are implemented. [#36](https://github.com/gajo357/dsharplang/issues/36) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Use immutable results only after releasing the reader | Direct and ordinary relay handlers finish the reader, unpack a nested tuple, and use the list and sibling metadata in separate writers. Test empty and two-item batches and one awaited Invoke with its original request. |
| Retain failure and cleanup ordering | Resource acquisition, operation and release faults stop later work. The per-item writer's failure depends on a tuple-supplied value that differs from the original request field. |
| Keep the checked source and actor boundary | Reject request lists, ordinary aliases, unrelated tuple construction, superseded reader bindings, unchecked list calls, live waits and changed relay arguments. |

Compare exact landed and candidate CLI controls and run the generated fixture with neighboring ownership cases. Repeat the new case three times and confirm fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior guarded identities and attempt exact-base runtime isolation and the failure and recovery pilot. Production provider binding and service fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Tuple batch verification

- The exact landed CLI accepted the record-field relay and direct tuple controls, and reported `DS2047` for the same tuple-destructuring loop before an ordinary relay. The candidate accepted all three fixtures. All five focused generated ownership cases passed.
- Four successful generated paths exercised empty and two-item batches. Separate writers consumed the list and sibling metadata unpacked after release. Eighteen fault paths checked acquisition, cleanup ordering and failures dependent on the tuple's transformed metadata. Eight located rejections kept the checked source and relay boundaries.
- Standalone compiler verification passed 18 baseline and 568 feature cases across guarded partitions of 318 and 250. All 567 prior identities remained. The new case passed three further runs and removed its temporary fixtures. Runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 trusted automation cases passed. Local trusted isolation, exact-base runtime isolation and the candidate failure and recovery pilot encountered `Forbidden` acquiring the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Iterate a released reader's record field before an Invoke relay

Base `ebb751baf441147319dca7d5987146ba6fdc71f9` on `main`. A reader can return a record containing a materialized immutable work list and associated data. A direct Handle can iterate the record's list after the reader releases, while the ordinary relay's immediate-source check requires a bare list binding. Admit the field path rooted in that same immediately completed owned binding. [#45](https://github.com/gajo357/dsharplang/issues/45) [#641](https://github.com/gajo357/dsharplang/pull/641)

1. In `src/DSharp.Compiler/Compiler.cs`, let a checked loop source traverse declared immutable record fields from the immediately preceding completed reader binding. Reuse the loop's existing purity, immutable data, per-item scope and release checks. Continue requiring the original request and checked literal relay inputs.
2. Add `tests/features/BatchRecordRelayTests.cs` and update implementation status. The immutable iteration, lifetime, async and ordinary interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Use immutable data after completing ownership | Direct and ordinary relay entries iterate the nested list from the reader's record. Each item completes its checked writer and successful calls await one Invoke with the original request. |
| Preserve failure and cleanup ordering | Empty lists skip writers. The selected field supplies the actual items, reader release takes precedence before the writer, and writer faults skip remaining work and Invoke. |
| Keep the list source and relay bounded | Reject request-derived fields, an intermediate alias, a prior reader displaced by another binding, computed sources, and changed relay arguments or a live actor wait. |

Compare exact landed and candidate CLI output for the ordinary bare-list control, the direct record control, and the relayed record source. Run focused generated cases and three further runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK 11.0.100. Compare prior test identities and attempt trusted runtime isolation and genuine failure and recovery. Production provider integration and obsolete fixture migration require their implemented prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Batch record relay verification

- Exact landed CLI accepted the bare-list relay and the direct nested record control. It reported `DS2047` for the record-field relay. The candidate accepted all three. Five focused generated cases passed.
- The new host exercised four successes and fourteen faults. Both entry forms consumed the nested list, skipped writes for an empty list, awaited one Invoke with the original request, and preserved reader and writer cleanup precedence. Seven rejected sources kept located diagnostics for unrelated or stale source bindings, list aliases, computed work, live waits, and changed relay inputs.
- Standalone compiler verification passed 18 baseline and 567 feature cases in guarded partitions of 317 and 250. All 566 prior feature identities remained. The new case passed three additional runs and removed its temporary projects. Standalone runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and 130 unchanged trusted automation cases passed. The local pinned SDK image pull returned `Forbidden` before trusted isolation and its runtime failure and recovery pilot. Exact-head hosted workflows supply that remaining evidence.

## Select optional validation before each batch writer

Base `bbf7a0fbfee53e2814460cdf328fad61ddab20b8` on `main`. A checked batch can release its reader, run a Unit validator and then open a separate writer. The landed compiler reports `DS2047` when the immutable reader value selects whether to open the validator before the common writer. Standalone Unit selection and final per-item owned selection are already supported. This slice covers optional preparation when the item still needs a write. [#45](https://github.com/gajo357/dsharplang/issues/45) [#628](https://github.com/gajo357/dsharplang/pull/628) [#639](https://github.com/gajo357/dsharplang/pull/639) [#658](https://github.com/gajo357/dsharplang/pull/658) [#662](https://github.com/gajo357/dsharplang/pull/662)

1. In `src/DSharp.Compiler/Compiler.cs`, share checked Unit selection between the existing final owned-work proof and the per-item preparation check. Restrict preparation to a completed earlier owned binding and a pure conditional or exhaustive match with simple checked scope or Unit arms. Retain the separate return guard, required final work, list-source and original-request proof.
2. Add `tests/features/BatchOptionalValidationTests.cs` and update implementation status. The iterator, async, ordinary interfaces and scoped lifetime prerequisites are implemented. [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Finish selected ownership before the writer and actor wait | Direct and ordinary relay handlers write both selected and skipped items. A skipped validator has a faulting acquisition and never opens. Mixed batches await one Invoke with the original request. |
| Preserve typed refusal and cleanup ordering | A selected validator refusal releases the scope and skips the writer, later items and Invoke. Distinct fault paths order reader, validator and writer cleanup. |
| Enforce the lexical, ownership and actor boundary | Reject unchecked selectors and branch work, all-empty selections, selection before a completed binding, live actor waits and changed relay input. |

Compare the exact landed unconditional control and equivalent optional preparation in both entry modes. Run generated ownership regressions and repeat the new test three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior guarded cases and attempt exact-base runtime isolation and the failure and recovery pilot. Production provider binding and service fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Optional batch validation verification

- The exact landed CLI accepted both unconditional validation controls and reported `DS2047` for the corresponding conditional and exhaustively matched validation choices. The candidate accepted all four fixtures. Five focused generated cases passed.
- Six successful generated paths exercised empty and mixed batches with selected and skipped validation in both item orders. A skipped item carried a would-fault validator and still wrote the original reader value. Two selected typed refusals and two retained return guards skipped the current writer, subsequent items and Invoke. Twelve fault paths and seven located rejections preserved cleanup precedence, lexical ownership and relay guards.
- Standalone compiler verification passed 18 baseline and 566 feature cases across guarded partitions of 316 and 250. All 565 prior identities remained. The new case passed three further runs and removed its temporary fixtures. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 trusted automation cases passed. Local trusted isolation, exact-base runtime isolation and the candidate failure and recovery pilot encountered `Forbidden` acquiring the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Return from a batch item before its shared validator and writer

Base `51b876a1447e16808084c9361962783419a047df` on `main`. A batch handler can return from the last conditional in an iteration after its reader releases, and it can complete separately owned validation and writing in sequence. A separate condition that returns a typed business error before this shared sequence reports DS2047, even though it uses only released reader data and has no continuing effect. [#45](https://github.com/gajo357/dsharplang/issues/45) [#640](https://github.com/gajo357/dsharplang/pull/640) [#658](https://github.com/gajo357/dsharplang/pull/658)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing immutable early-return guard proof to per-item statements after a proven completed owned binding. The continuing arm must be empty, and the later scopes must still pass their owner, cleanup and immediate-operation checks. Keep the original request and literal relay-argument checks.
2. Add `tests/features/BatchReturnGuardTests.cs` and update implementation status. The lifetime, immutable iteration, async and ordinary interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Complete resource work before Invoke | Both direct and ordinary relay entries run the shared validator and writer for every continuing item, and await one Invoke on the original request. |
| Preserve ownership cleanup and typed results | A business rejection returns the exact reason after reader release and before a would-fault validator, writer or later reader. Reader cleanup failure takes precedence. Later scope faults still stop work and Invoke. |
| Bound the early exit proof | Reject guards preceding checked ownership, unproved conditions and return values, effects in the continuing arm, live waits and changed relay inputs. |

Compare both exact landed CLI controls and guarded forms with the candidate. Run focused generated cases and three repeat runs with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior test identities and attempt trusted isolated runtime verification and genuine failure and recovery. Production provider integration and obsolete fixture migration require their implemented prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Batch return guard verification

- Exact landed CLI accepted both unguarded controls and reported `DS2047` for the standalone return guard in both the direct and ordinary relay entry. The candidate accepted all four. Five focused generated cases passed.
- The new host exercised four successes, four guard rejections, two validator refusals and ten resource faults across both entry forms. Guard rejections preserved the reason and skipped a would-fault validator and writer and the next item. Reader release failure won over a would-return guard, and the validator's fault and release and the writer's release retained their ordering. Six unchecked source forms retained located `DS2047` diagnostics.
- Standalone compiler verification passed 18 baseline and 565 feature cases in guarded partitions of 315 and 250. All 564 prior feature identities remained. The new case passed three additional runs and removed its temporary projects. Standalone runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- After the Cloud session disconnected, all archived candidate source blobs and modes were rechecked. The interrupted second compiler partition was rerun using the original filter and the valid baseline and first partition reports.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and 130 unchanged trusted automation cases passed. Local trusted verification, exact-base runtime isolation and the runtime failure and recovery pilot stopped on the pinned SDK image pull with `Forbidden` before isolation. Hosted exact-head verification supplies isolation and pilot evidence.

## Propagate a named batch reader Result after release

Base `6deaa19f98bd1bca4cfe83b71f203cee77064ab0` on `main`. A batch can select an owned reader with a conditional or exhaustive match, and propagate a typed result inside the selected scope. Naming the completed selection's Result and applying `?` in a later item binding currently produces `DS2047` with either direct Invoke or an ordinary relay. This leaves no checked way to inspect a completed item's named Result as immutable data and then propagate its error after release. [#45](https://github.com/gajo357/dsharplang/issues/45) [#652](https://github.com/gajo357/dsharplang/pull/652) [#659](https://github.com/gajo357/dsharplang/pull/659) [#660](https://github.com/gajo357/dsharplang/pull/660)

1. In `src/DSharp.Compiler/Compiler.cs`, track directly checked completed reader selections within each item. Admit later typed propagation from that lexical conditional or match binding. Keep the single-scope immediate propagation proof and reuse existing checked acquisition, immutable result and error typing, list-source, writer, live-wait and original request checks.
2. Add `tests/features/BatchCompletedResultTests.cs` and record compiler behavior in implementation status. The iteration, lifetime, async and interface prerequisites are implemented. [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Use immutable data after the selected owner releases | Generated direct and relay handlers inspect the named result and pass success values to the later writer. Exercise empty and mixed batches and confirm one awaited Invoke with the original request on success. |
| Keep typed failures and cleanup precedence | The original typed refusal leaves the completed binding before the current writer, later item or Invoke. A cleanup fault supersedes refusal and prevents the next acquisition. |
| Restrict the proof to scoped values | Reject propagation from a pure alias or unrelated result, an unchecked selector, a live Invoke and changed relay input. |

Compare the exact landed inside-scope controls and named propagation on the candidate. Run neighboring ownership cases, three further repetitions of the new fixture and check temporary fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Durable actor binding and service fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Completed batch Result verification

- The exact landed CLI accepted both inside-scope controls and reported `DS2047` when either entry propagated from a named completed selection. The candidate accepted all four CLI fixtures. Five focused generated cases passed.
- Six successful generated paths exercised empty and mixed batches. The writer received the value observed in the named Result and the dispatcher received the original request exactly once. Four typed refusals retained the selected reader's error and skipped the would-fault writer, the following item and Invoke. Fourteen fault paths and five located rejections preserved ownership, cleanup precedence and relay guards.
- Standalone compiler verification passed 18 baseline and 564 feature cases across guarded partitions of 314 and 250. All 563 prior identities remained. The new case passed three further runs and removed its temporary fixtures. Runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 trusted automation cases passed. Local trusted isolation, exact-base runtime isolation and the candidate failure and recovery pilot encountered `Forbidden` acquiring the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Select a completed reader independently for each batch item

Base `bf963ce9c0e717a650b67b2f31951c6e0e3485f2` on `main`. The compiler supports a fixed owned reader feeding a later writer inside a batch and can select a value-producing owned reader before a non-batch Invoke. A batch that selects a reader from each item's immutable routing data still rejects the binding because its initializer must be a direct scope. Work routed to different readers must release the selected reader before using its immutable result, and the unselected reader must remain unused. [#45](https://github.com/gajo357/dsharplang/issues/45) [#646](https://github.com/gajo357/dsharplang/pull/646) [#659](https://github.com/gajo357/dsharplang/pull/659)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing completed-owned-binding proof for each value-producing iteration initializer. Require checked ownership in every continuing arm and use the existing immutable conditional, exhaustive match and guard checks. Keep receiver-only awaited operations, lexical arm and item data, and the proven binding requirement before the later scope. Keep the existing check of the original request forwarded to the relay.
2. Add `tests/features/SelectedBatchReaderTests.cs` and update implementation status. The lifetime, async, interface and immutable list prerequisites are implemented. [#17](https://github.com/gajo357/dsharplang/issues/17) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Complete checked work before an actor wait | A mixed batch selects the corresponding reader per item, releases it and supplies its value to that item's separately owned writer. Direct and relayed handlers await one Invoke with the original request. |
| Preserve cleanup and typed failure semantics | The unselected reader has a would-fault input. A selected release failure takes precedence over the reader fault and prevents writer acquisition. Typed refusal returns after cleanup and skips the writer, later items and Invoke. |
| Keep handles receiver-only and data immutable | Reject an unchecked selector, an arm without owned work, deferred operations, a live actor wait and changed relay arguments. |

Compare the fixed-reader controls and selected readers against the exact landed and candidate compilers. Run the focused generated cases, repeat the new case three more times, and check fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare exact test IDs and attempt trusted runtime isolation and the genuine failure and recovery pilot. Production provider binding and obsolete fixture migration keep their own implementation prerequisites. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Selected batch reader verification

- The exact landed CLI accepted both fixed-reader controls and reported `DS2047` for the conditional direct handler and the exhaustive-match relay. The candidate accepted all four. Five focused generated cases passed.
- The new generated host exercised six empty or mixed-batch successes, four typed refusals and fourteen fault paths across both entries. Each successful call reached one awaited Invoke with the original request. A deliberately faulting input established that the other reader stayed unused. The selected reader's release fault superseded an operation failure or refusal and prevented writer acquisition. Six rejected sources covered unchecked selectors and guards, an arm without a scope, deferred work, a live actor wait and a changed relay request.
- Standalone compiler verification passed 18 baseline and 563 feature cases in guarded partitions of 313 and 250. All 562 prior feature identities remained. The new case passed three additional runs and removed its temporary projects. Standalone runtime verification passed 2 baseline and 517 feature cases with every prior identity retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 unchanged trusted automation cases passed. The full verifier, exact-base runtime isolation and runtime failure and recovery pilot received `Forbidden` while pulling the pinned SDK image locally before isolation. Exact-head hosted checks supply the remaining isolation and pilot evidence.

## Derive immutable inputs from a released batch reader

Base `0216de2fabda147294149f6fcf6128648b943aa6` on `main`. A batch may pass a reader's raw immutable result to a separate Unit validator and writer. The landed compiler reports `DS2047` when the same item builds a checked immutable value from that result before those scopes. This prevents ordinary per-item normalization at the point where the reader has already released. Direct and ordinary relay Invoke both reproduce the gap. [#45](https://github.com/gajo357/dsharplang/issues/45) [#650](https://github.com/gajo357/dsharplang/pull/650) [#658](https://github.com/gajo357/dsharplang/pull/658)

1. In `src/DSharp.Compiler/Compiler.cs`, allow the existing pure immutable expression proof for per-item bindings after the first completed checked owned value binding. Add the derived binding only to this iteration's data. Keep the first binding, later scoped operations, final owned work, source and original input relay checks.
2. Add generated execution in `tests/features/BatchItemProjectionTests.cs` and record the tested compiler boundary in implementation status. The prerequisite iteration, async, interface and lifetime implementations are merged. [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Keep values lexical after resource release | Both direct and relayed generated handlers process an empty batch and two items whose immutable projections take different branches. Later validator and writer compare the projected values to item expectations. |
| Preserve failure and cleanup ordering | Reader release fault beats a would-fault validation acquisition. Validation refusal or release fault skips the current writer, later items and Invoke. Writer faults still prevent Invoke. |
| Limit the pre-wait proof to checked owned work and immutable data | Reject a projection before any completed item binding, unchecked calls or waits in a projection, a live writer Invoke and altered relay inputs. Preserve prior ownership and typed failure regression cases. |

Compare the exact landed CLI controls and projected inputs with the candidate. Run four neighboring generated cases plus the new fixture, repeat the new case three times and verify temporary fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and service fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Batch projection verification

- The exact landed CLI accepted both sequential scope controls and reported `DS2047` when their released reader result was projected into immutable validator and writer input. The candidate accepted all four fixtures. The new generated test and four neighboring cases passed.
- Four successful generated paths exercised empty and two-item batches with both clipped and unchanged values. Validator and writer checked the derived values. Both typed refusals skipped a would-fault writer, the following item and Invoke. Eight fault paths checked reader and validator cleanup precedence, writer failure and no subsequent wait. Six located rejections preserved checks on unchecked prefixes, side effects, live waits and relay inputs.
- Standalone compiler verification passed 18 baseline and 562 feature cases across guarded partitions of 313 and 249. All 561 prior identities remained. The new case passed three further runs and removed its temporary fixtures. Runtime verification passed 2 baseline and 517 feature cases and retained all prior identities.
- Bootstrap, whitespace, 260 documentation files and 683 local links, and all 130 trusted automation cases passed. Local trusted isolation, exact-base runtime isolation and the candidate failure and recovery pilot encountered `Forbidden` acquiring the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Complete Unit validation between a batch reader and writer

Base `91d5c7950dc62dafdc5094a1c748acc8a67396e1` on `main`. Checked batches can bind successive reader and validator results before an item writer. A separate validator whose operation succeeds with Unit has no value to pass onward. The corresponding statement between reader and writer reports `DS2047` before direct or ordinary relay Invoke. A typed validation refusal must release the validator and skip writing this and subsequent items. [#45](https://github.com/gajo357/dsharplang/issues/45) [#645](https://github.com/gajo357/dsharplang/pull/645) [#653](https://github.com/gajo357/dsharplang/pull/653)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a checked Unit scope statement among per-item preparations after a completed immutable value binding. Use the same owned receiver, argument and release proof as existing standalone Unit scopes. Retain the number of actual bound locals and keep the final owned work, item source and relay arguments checked.
2. Add generated reader/validator/writer evidence in `tests/features/BatchUnitValidationTests.cs` and update implementation status. The lifetime, async and ordinary interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Finish each scope before the next acquisition and actor wait | Every continuing item validates after reader release and its writer uses the original immutable reader result. Both entry forms forward the original request and await one Invoke. |
| Preserve typed refusal and cleanup precedence | Unit validation refusal releases its scope and skips a would-fault writer, the following item and Invoke. Real acquisition, operation and release faults establish ordering. |
| Keep the batch and relay proofs bounded | Reject unchecked Unit work or bindings, a validation prefix without the completed binding, incompatible types, deferred work, a live actor wait and altered relay inputs. |

Compare both exact landed CLI controls and equivalent Unit validation entries on the candidate. Run four focused generated tests, repeat the new case three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Per-item Unit validation verification

- The exact landed CLI accepted both value-returning validation controls and reported `DS2047` for the equivalent Unit validation statements before direct and ordinary relay Invoke. The candidate accepted all four CLI fixtures. Four focused generated cases passed.
- Four successful generated paths exercised empty and two-item batches. The validator released before the writer used the original reader value. Both typed refusals preserved their original error and skipped the would-fault writer, the next item and Invoke.
- Sixteen resource fault paths verified acquisition and release order, cleanup precedence over operation failure or refusal, and no actor wait after a failure. Nine rejected cases kept located diagnostics for unchecked work, missing preceding ownership, incompatible failure types, deferred operations, live waits and altered relay arguments.
- Standalone compiler verification passed 18 baseline and 561 feature cases in guarded partitions of 312 and 249. All 560 prior identities remained. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 local links, and all 130 trusted automation cases passed. The local trusted verifier, exact-base runtime isolation and failure and recovery pilot received `Forbidden` during pinned SDK image acquisition before isolation. Hosted verification supplies the remaining exact-head evidence.

## Check sequential reader and validator scopes for each batch item

Base `eed597d57b8218116407aa93c6958f8ae67a789d` on `main`. The landed compiler accepts one owned read and a separate writer per item before direct or relayed Invoke. Adding a separately owned validator between them reports `DS2047` on both entries. The validator can consume the released reader value and return a typed refusal before the current writer and later items run. [#45](https://github.com/gajo357/dsharplang/issues/45) [#638](https://github.com/gajo357/dsharplang/pull/638) [#652](https://github.com/gajo357/dsharplang/pull/652)

1. In `src/DSharp.Compiler/Compiler.cs`, verify consecutive immutable per-item bindings in order with the existing completed-scope proof. Each binding must come from one checked owned scope, possibly followed by immediate typed propagation. Add a binding to the iteration data only after its scope is proven. Keep the existing final Unit work and the list, owner and relay restrictions.
2. Add one generated feature case for a reader, an independently acquired validator and a writer. Update implementation status. Lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Check lexical ownership across dependent scopes | Each released reader result goes to its validator, and the released validation value goes to its writer. Empty and successful batches await one Invoke with the original request. |
| Preserve typed refusal and resource cleanup order | A refused validation releases its resource and skips the writer and following items. Distinct faults prove earlier release before a later acquisition and cleanup taking precedence over a pending outcome. |
| Keep unchecked work outside the ownership proof | Reject arbitrary and aliased bindings, deferred work, incompatible typed failure, unchecked arguments, live actor waits, and changed relay inputs. |

Compare exact landed and candidate CLIs on the two reader/writer controls and the equivalent batches with validation. Run four focused generated tests, repeat the new case three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Sequential batch validation verification

- The exact landed CLI accepted both reader/writer controls and reported `DS2047` for the equivalent batches with a separate validation scope. The candidate accepted all four. Four focused generated tests passed.
- Four successful paths covered empty and two-item batches through direct Invoke and an ordinary relay. Each writer received the expected normalized value. Both typed validation refusals preserved the original error and skipped the would-fault writer, the later item and Invoke.
- Sixteen fault paths exercised reader release before validator acquisition, failed validator acquisition, validator release before the writer and cleanup precedence over refusal or an operation fault. Nine rejected forms kept located diagnostics for unchecked or aliased bindings, deferred work, incompatible errors, live actor waits and changed relay arguments.
- Standalone compiler verification passed 18 baseline and 560 feature cases in guarded partitions of 311 and 249. All 559 prior identities remained. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolated execution. Hosted verification supplies remaining exact-head evidence.

## Propagate a batch item's Result after its reader releases

Base `a1decdd17e4d8c0b9d681f543c3c50d45269919f` on `main`. Checked batch handlers can propagate a reader operation's typed refusal inside each item's scope before direct or relayed Invoke. Moving the same postfix `?` to the completed scope reports `DS2047` on both entries. A typed refusal must stop the batch after the current reader releases and before the current writer or later items run. [#45](https://github.com/gajo357/dsharplang/issues/45) [#651](https://github.com/gajo357/dsharplang/pull/651)

1. In `src/DSharp.Compiler/Compiler.cs`, use the checked completed-scope binding proof for the one immutable read in an existing per-item handoff. Require a single checked `using` for the read and permit its immediate typed Result propagation. Keep the loop source, receiver, effect and relay checks.
2. Add generated batch and negative evidence in `tests/features/PerItemScopeResultTests.cs` and update implementation status. The scoped ownership, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Complete each owned read and write before the actor wait | Direct and relayed handlers process immutable values in order and await one Invoke with the original request when all items succeed. |
| Preserve typed refusal and cleanup precedence | A refused item releases its reader and returns the exact failure without acquiring its writer or touching a later faulting item. Release and acquisition faults establish ordering between items. |
| Keep the batch proof bounded | Reject unrelated or aliased propagation, deferred work, mismatched failure data, unchecked acquisition inputs, a live wait and changed relay arguments. |

Compare the exact landed and candidate CLI on both inside-scope controls and after-scope entry forms. Run four focused generated tests, repeat the new case three times and check fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK 11.0.100. Compare guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Per-item Result verification

- The exact landed CLI accepted both inside-scope controls and gave `DS2047` for after-scope propagation on both direct and ordinary relay entries. The candidate accepted all four. Four focused generated tests passed.
- Four successes covered empty and two-item batches. Direct and relay entries forwarded the original request, awaited one Invoke and returned its exact reply. Two refusal paths stopped after the second reader released, preserving the exact typed failure and skipping a would-fault writer and third item.
- Twelve resource faults checked ordering across items, reader release taking precedence over refusal or read failure, failed writer acquisition and writer release taking precedence over operation failure. Eight negative cases kept located diagnostics for unrelated or aliased propagation, deferred work, incompatible errors, unchecked arguments, a live wait and altered relay arguments.
- Standalone compiler verification passed 18 baseline and 559 feature cases in guarded partitions of 310 and 249. All 558 prior identities remained. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolation. Hosted verification supplies the remaining exact-head evidence.

## Propagate a reader Result after its scope releases before Invoke

Base `90f7848c7da6e07428defbea504b4dfcf3e165df` on `main`. A checked actor can propagate a reader operation's typed error inside its owned scope before either direct or ordinary relay Invoke. Moving the same postfix `?` to the completed reader scope reports `DS2047` on both entries. The handle has already released before the propagation expression inspects the Result. [#45](https://github.com/gajo357/dsharplang/issues/45) [#619](https://github.com/gajo357/dsharplang/pull/619) [#650](https://github.com/gajo357/dsharplang/pull/650)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a local initialized by postfix propagation whose immediate operand is a single completed checked `using` returning an immutable Result. Reuse the owned receiver, argument, lifetime and error-type checks. Apply the proof to direct and ordinary relay Handle bindings while preserving the relay argument and materialized-list proofs.
2. Add generated feature coverage and update implementation status. The lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Release before later writer and actor wait | Direct and relay handlers pass the unwrapped immutable value to a separate writer, release it, then await one Invoke with the original request. |
| Preserve typed failures and cleanup precedence | Propagate the original typed read refusal after release. The writer and Invoke stay unused. A release fault supersedes a refusal or read fault. |
| Bound the ownership proof | Keep located diagnoses for unrelated propagation, a deferred call, incompatible error type, an unchecked scope argument, a live actor wait and altered relay arguments. |

Compare the exact landed and candidate CLIs on both inside-scope controls and equivalent after-scope propagation. Run four focused generated tests, repeat the new case three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Post-scope Result verification

- The exact landed CLI accepted both inside-scope propagation controls. Applying postfix `?` after the scope reported `DS2047` before direct Invoke and the ordinary relay. The candidate accepted all four. Four focused generated tests passed.
- Four successful generated paths passed the unwrapped value to a distinct writer and awaited one Invoke with the original request. Both read refusals propagated their original typed errors after release and skipped a writer that would have faulted.
- Twelve fault paths exercised read failure, release before a later acquisition, and cleanup precedence over both a read refusal and a read or write fault. Eight located rejections cover deferred work, incompatible error data, an unchecked argument, a live actor wait, unrelated or aliased propagation, and changed relay arguments.
- Standalone compiler verification passed 18 baseline and 558 feature cases in guarded partitions of 310 and 248. All 557 prior identities remained. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolated execution. Hosted verification supplies remaining exact-head evidence.

## Derive immutable writer input after a completed relay reader

Base `b0b25f8199811a012d84f7dec405d93e9e462d39` on `main`. Its compiler accepts a checked reader whose immutable result is transformed by a conditional or exhaustive match, then placed in a separate writer input record before a direct Invoke. Both equivalent ordinary relays report `DS2047`. The existing relay supports checked scoped results, tuple projections and separate return guards. It needs the established immutable data proof for values derived between a released reader and a checked writer. [#45](https://github.com/gajo357/dsharplang/issues/45) [#647](https://github.com/gajo357/dsharplang/pull/647) [#649](https://github.com/gajo357/dsharplang/pull/649)

1. In `src/DSharp.Compiler/Compiler.cs`, admit immutable local expressions already covered by the checked actor data proof after a completed owned binding. Keep existing tuple component handling, the immediate materialized-list relation, and literal and original-input forwarding rules.
2. Add generated evidence in `tests/features/DerivedReadRelayTests.cs` for transformed immutable values passed to a separately owned writer. Update implementation status. The ownership, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Transfer immutable data between completed scopes | Conditional and exhaustive match results feed a writer input record after reader release. Both relays await one Invoke with the original request. |
| Preserve scope cleanup | Reader release faults prevent writer acquisition. Writer operations and release preserve existing fault precedence and prevent Invoke on failure. |
| Keep ownership and input checks | Keep located rejection of unchecked initializers and match guards, a new binding before ownership, altered relay arguments, and a materialized loop whose list is only an alias. |

Compare exact landed and candidate CLI controls and relays. Run four focused generated tests plus three repeats and fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Derived read relay verification

- The exact landed CLI accepted both direct controls and returned `DS2047` for their ordinary relays. The candidate accepted all four fixtures. Four focused generated tests passed.
- The generated conditional and exhaustive match supplied the correct writer input on positive and fallback paths. All four successes forwarded the unchanged request, awaited one Invoke and returned its exact reply.
- Twelve resource fault runs covered failing reads and writes, reader release before writer acquisition, failed acquisition with no release, and cleanup precedence. Eight rejected cases kept located diagnostics for unchecked initializers or guards, a binding before ownership, a live wait, changed relay arguments, and an aliased materialized list. The original list binding still passed.
- Standalone compiler verification passed 18 baseline and 557 feature cases in guarded partitions of 309 and 248. All 556 prior identities remained. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local SDK image acquisition before isolated execution. Exact-head hosted verification supplies the remaining evidence.

## Guard later owned work after a completed reader before an Invoke relay

Base `889cbf2a044d9b749ba1b2e19f61f31b93ca7269` on `main`. The landed compiler accepts a completed reader with an early return in the final checked writer selection. Moving the same writer into a following common statement reports `DS2047` for both return arms. Separate decisions let the handler return a typed refusal or an immutable result before opening a common writer. [#45](https://github.com/gajo357/dsharplang/issues/45) [#648](https://github.com/gajo357/dsharplang/pull/648)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing pure early return check for a separate conditional after a completed immutable owned binding. Only an empty Unit arm can continue. Keep the final checked owned work and original relay argument proofs. The guard clears the immediate list-binding relation and supplies no owned operation.
2. Add generated coverage for successive return guards before one checked writer and ordinary relay. Update implementation status. The resource lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Release ownership before an actor wait | The reader releases before either guard or writer. Continuing work releases the writer before one awaited Invoke with the original request. |
| Preserve early exits and cleanup precedence | A typed refusal and an immutable success skip a would-fault writer and Invoke. Release faults take precedence and no acquisition runs after an earlier exit. |
| Keep the proof bounded | Keep located diagnostics for unchecked conditions and results, useful work in the continuing guard arm, absent checked work, deferred work, a live actor wait, and changed relay input. |

Compare exact landed and candidate CLIs against the original final conditionals and the separated guards. Run four focused generated tests and three extra runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration are separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Relay return guard verification

- The exact landed CLI accepted the two final conditional controls and returned `DS2047` for both equivalent separated return guards. The candidate accepted all four. Four focused generated tests passed.
- The generated Handle executed two separate guards before one shared writer. A negative read returned the exact typed refusal. A zero read returned the immutable value. Both skipped a would-fault writer and Invoke. Two continuing paths awaited one Invoke with the original request after the writer released and returned the exact reply.
- Six fault paths checked reader failure, release before either early result and writer acquisition, failed writer acquisition and writer cleanup precedence. Eight rejected forms kept located diagnostics for unchecked guards and return values, an extra binding in the continuing arm, absent ownership, a live actor wait and changed relay inputs.
- Standalone compiler verification passed 18 baseline and 556 feature cases in guarded partitions of 308 and 248. All 555 prior identities remained. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Return after a completed reader before an ordinary Invoke relay

Base `66753e85f033a3b56ef963509ae494da41cac251` on `main`. The landed compiler accepts a post-read conditional with a Unit skip arm and a checked writer in the other arm. An explicit return in either arm instead reports `DS2047`. The reader has already released when the decision runs. A business decision may complete the Handle without opening the writer or waiting on another actor. The existing early return inside a live scope and the existing per-item checked return have their own proofs. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing immutable return proof for the final conditional of a checked ordinary relay prefix after a completed owned value binding. Require the continuing arm to finish checked owned work. Keep direct Invoke proof, per-item proof and the existing original-input and literal relay rules.
2. Add generated success, early success or refusal, and negative tests in `tests/features/PostReadReturnRelayTests.cs`. Update implementation status with the exact scope.

| #45 requirement | Planned evidence |
| --- | --- |
| Complete ownership before an actor wait | The reader releases before either returning or opening a writer. The continuing arm releases its writer before one awaited Invoke with the original request. |
| Preserve early exit and cleanup precedence | Return a typed refusal or the immutable read result without opening a would-fault writer or invoking. Reader release failure takes precedence and prevents either path. |
| Keep the proof bounded | Retain located diagnostics for unchecked selectors or returns, an early return without an owned prefix, a missing checked continuing arm, a live wait or a changed relay argument. |

Compare exact landed and candidate CLIs against the Unit skip control and early return in both branches. Run four focused generated tests and three additional runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Provider binding and legacy fixture migration remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Post-read return relay verification

- The exact landed CLI accepted the ordinary relay with a Unit skip and returned `DS2047` for both explicit return arms. The candidate accepted all three. Four focused generated tests passed.
- Four continuing paths forwarded the original request, awaited one Invoke and returned its exact result. Two early exits returned a typed refusal or the immutable read result while skipping a would-fault writer and Invoke.
- Ten fault paths covered failed reads, reader release preceding both the early result and writer acquisition, writer acquisition failure, and release precedence. Eight rejected cases retained located diagnostics for unchecked decisions, missing ownership, a live actor wait and altered relay arguments.
- Standalone compiler verification passed 18 baseline and 555 feature cases in guarded partitions of 308 and 247. All 554 prior identities remained. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The local trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot returned `Forbidden` pulling the pinned SDK image before isolation. Hosted verification supplies the remaining exact-head evidence.

## Destructure a completed reader tuple before an ordinary Invoke relay

Base `ec9d04dd074be86dc6e47b7b8c8c06669df4a56e` on `main`. Its compiler accepts nested tuple destructuring of a fixed or selected owned reader before a checked writer and direct Invoke. Both equivalent ordinary relays report `DS2047`. The binder lowers tuple patterns into an immutable tuple binding and pure element projections. An ordinary relay needs to recognize those projections after proving the tuple binding. [#646](https://github.com/gajo357/dsharplang/pull/646)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize immutable generated tuple element projections of already checked relay prefix data. Preserve the checked ownership of the tuple-producing binding, the direct binding relation for materialized loops, and the original request and literal forwarding rules.
2. Add generated coverage for nested tuple bindings in fixed and conditional reader scopes feeding a writer and ordinary Invoke relay. Exercise released reader values, typed refusal, fault precedence and existing rejection paths with test-owned resources. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Pass immutable data across released ownership scopes | Nested tuple elements produced by a checked reader reach a separate writer after reader release, followed by a single awaited Invoke with the original request. |
| Preserve failure and cleanup order | Typed writer refusal releases the writer before returning and skips Invoke. Faulting reads and releases exercise cleanup precedence and the unselected reader stays unused. |
| Reject unchecked actor-boundary work | Keep located diagnostics for unchecked tuple producers and selectors, deferred work, a wait inside a live owned scope and altered relay arguments. |

Compare the exact landed and candidate CLIs for two direct controls and their equivalent ordinary relays. Run the focused generated cases and three additional runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration require their own implementation work. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Completed reader tuple verification

- The exact landed CLI accepted the fixed and conditional direct controls. Their equivalent ordinary relays reported `DS2047`. The candidate accepted all four. Four focused generated tests passed.
- The generated relays passed distinct scalar and nested tuple values to the writer. Three success paths skipped the unused reader, reached one awaited Invoke with the original request and returned its exact result. Both typed writer refusals completed after release and skipped Invoke.
- Twelve resource fault paths checked read failure, reader release before writer acquisition and cleanup precedence over read failure or writer refusal. Seven rejected programs kept located diagnostics for unproved tuple producers, an unchecked selector or arm, deferred work, a live actor wait and changed relay inputs.
- Standalone compiler verification passed 18 baseline and 554 feature cases in guarded partitions of 308 and 246. All 553 prior identities remained. The new case passed three additional runs and removed temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local SDK image acquisition before isolated execution. Exact-head hosted verification supplies that remaining evidence.

## Select a completed reader before a writer and an ordinary Invoke relay

Base `e59943c74701a9d13f5b5199958feada88f0e7c9` on `main`. Its compiler accepts a conditional or exhaustive match that selects between two owned readers before a writer and direct Invoke. The same checked reader selection before an ordinary Invoke relay reports `DS2047` in both forms. [#644](https://github.com/gajo357/dsharplang/pull/644) and [#645](https://github.com/gajo357/dsharplang/pull/645) check ordered relay prefixes when a binding opens a single fixed scope. A handler that selects a reader from immutable request data needs the same completed ownership proof before using the result.

1. Reuse the compiler's checked owned selection for immutable scoped value bindings in an ordinary relay prefix. Require every selectable arm to complete one checked scope with an immutable result. Keep the original input and literal relay rules, the materialized-list relation and the existing checks on subsequent work.
2. Add generated evidence for conditional and exhaustive match selectors feeding a separate writer. Update implementation status and use only test-owned resources. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

| #45 requirement | Planned evidence |
| --- | --- |
| Keep scoped values immutable and finish ownership before a cross-actor wait | Each selector opens only its chosen reader. Its immutable result feeds a separate writer; the original request reaches one awaited Invoke. |
| Preserve propagation and cleanup order | Reader release precedes writer acquisition. Typed writer refusal returns after release and skips Invoke. Fault pairs prove cleanup precedence and that the unselected reader is skipped. |
| Reject unchecked work at the boundary | Reject a computed selector or guard, an unchecked or incomplete arm, a deferred owned operation, a wait inside an owned scope and changed relay arguments. |

Compare the exact landed and candidate CLIs for the two direct controls and equivalent ordinary relays. Run the focused generated cases and three additional runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot. Production provider binding and legacy fixture migration require their own implementation work. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Selected reader relay verification

- The exact landed CLI accepted the direct conditional and match controls. Their equivalent ordinary relays each reported `DS2047`. The candidate accepted all four fixtures. Four focused generated tests passed.
- Both relay forms invoked the original target once with the original request and returned its exact result after release. Four successes chose distinct readers and left faulting unselected branches unrun. Two typed writer refusals propagated after release and skipped Invoke.
- Twelve fault executions checked the selected read, reader release before writer acquisition, and cleanup failure taking precedence over a pending read fault or writer refusal. Eight negative cases retained located diagnoses for unchecked selectors, missing or unchecked arms, deferred operations, a live actor wait and altered relay arguments.
- Standalone compiler verification passed 18 baseline and 553 feature cases in guarded partitions of 308 and 245. All 552 prior identities remained. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. Local trusted verification, exact-base runtime isolation and the candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Complete a Unit validation scope between a read and a write before an Invoke relay

Base `25040826a6293db22d715f6fff0bf082f6244384` on `main`. The landed compiler accepts a completed immutable read, a separate Unit validation scope and a writer before a direct Invoke. The equivalent ordinary relay reports `DS2047`. #644 checks sequential scoped value bindings. A validation can complete without returning new data, and its typed refusal must leave the writer and relay uncalled. The ownership, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#619](https://github.com/gajo357/dsharplang/pull/619) [#641](https://github.com/gajo357/dsharplang/pull/641) [#644](https://github.com/gajo357/dsharplang/pull/644)

1. In `src/DSharp.Compiler/Compiler.cs`, check standalone braced Unit scope statements after the initial immutable scoped binding in an ordinary relay prefix. Each scope must acquire, operate and release through the existing ownership proof. A Unit statement adds no value binding. The final materialized loop still requires its list from the immediately preceding proved binding.
2. Add generated execution and diagnostic tests in `tests/features/UnitScopeRelayTests.cs` and update implementation status. Keep the existing relay input and literal limits and the live-resource checks.

| #45 requirement | Planned evidence |
| --- | --- |
| Complete ordinary work and release each resource before an actor wait | The read result feeds validation and a separate writer. The relay awaits one Invoke with the original request. |
| Preserve refusal and cleanup precedence | A typed Unit validation refusal skips the writer and Invoke after release. Resource faults distinguish the order and show release failure superseding refusal or operation failure. |
| Keep the prefix and its inputs checked | Reject unproved Unit work or selectors, an escaping or deferred operation, a live wait, and altered relay inputs. Keep the existing materialized-list and all-Unit prefix boundaries. |

Compare exact landed and candidate CLIs with the direct control. Run four focused generated cases and three additional runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot.

Production provider binding and legacy fixture migration still depend on their corresponding implementation work. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Unit validation relay verification

- The exact landed CLI accepted the direct Invoke control and returned `DS2047` for the ordinary relay with the same separately owned scopes. The candidate accepted both CLI fixtures. Four focused generated tests passed.
- Both generated entry points used two distinct immutable reader values in their validator and writer scopes. All four successes forwarded the original request and awaited one exact Invoke result. Both typed validation refusals released the validator and withheld the writer and Invoke.
- Nine exception scenarios per entry checked acquisition and operation faults, release before the next scope, and release failure taking precedence over typed refusal or a writer fault.
- Eleven rejected forms kept located diagnostics for unproved inputs, deferred work, a live actor wait, changed or computed relay arguments, a prefix without a preceding immutable binding and a materialized loop separated from its source binding by Unit work. The direct materialized control still passed.
- Standalone compiler verification passed 18 baseline and 552 feature cases in guarded partitions of 308 and 244. All 551 prior identities remained. The new case passed three additional runs and its temporary fixtures were removed. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full trusted verifier, exact-base runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated execution. Hosted verification supplies the remaining exact-head evidence.

## Complete dependent resource scopes before an ordinary Invoke relay

Base `9ea90bb87ba108f607698438a46fe4a75749af15` on `main`. [#642](https://github.com/gajo357/dsharplang/pull/642) passes a released reader's immutable result to a separate writer before an ordinary relay. [#643](https://github.com/gajo357/dsharplang/pull/643) checks an optional writer. A Handle can directly Invoke after separate read, validation and write scopes, but the equivalent ordinary relay rejects the additional scoped binding. [#619](https://github.com/gajo357/dsharplang/pull/619) supplies typed error propagation inside owned scopes. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, check the prefix's scoped value bindings in order. Each checked `using` must produce immutable data before that binding becomes available to later acquisitions. Keep the existing final checked Unit work, the materialized-loop source relation, and the original input and literal forwarding rules.
2. Add `tests/features/SequentialScopeRelayTests.cs` and update implementation status. Exercise separate readers and writers in compiled Handle bodies. A checked middle operation may return a typed business refusal, then release before the handler exits.

| #45 requirement | Planned evidence |
| --- | --- |
| Finish owned scopes before a cross-actor wait | Successful read, validation and write use their respective checked data and release before one Invoke with the original request. |
| Preserve failure and cleanup precedence | Typed validation failure returns after the validator releases and skips the writer and relay. Fault pairs establish release before the next acquisition and cleanup precedence over the pending outcome. |
| Keep data and resource ownership checked | Retain located diagnostics for unchecked initializers or arguments, deferred work, a wait within a scope, and altered or computed relay inputs. |

Compare the exact landed and candidate compiler with a direct Invoke control. Run four focused generated cases and three extra runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior guarded identities and attempt isolated exact-base runtime verification and the candidate failure and recovery pilot.

Production provider binding and legacy fixture migration retain their existing prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Sequential resource scope relay verification

- Exact main accepted the direct Invoke control and returned `DS2047` for the same three scopes before an ordinary relay. The candidate accepted both entries and passed the new generated case and three adjacent scope and relay cases.
- Both generated entries passed two sets of distinct read and validation values to the writer. The successful handler awaited one Invoke with the original request and forwarded its exact result. A typed validation refusal returned after the validator released and skipped the deliberately faulting writer.
- Eight fault paths per entry withheld Invoke. They checked first release before validator acquisition, validator release before writer acquisition, an operation fault in the validator, faulting releases left unused after failed acquisitions and cleanup precedence over a typed refusal or write fault.
- Nine rejected forms retained located diagnostics for unchecked initializers and inputs, deferred owned work, an extra unproved binding, a live actor wait, a changed request and a computed relay argument.
- Standalone compiler verification passed 18 baseline and 551 feature cases in guarded partitions of 308 and 243, retaining all 550 prior identities. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining all prior identities.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification supplies remaining isolation evidence.

## Select or skip a second scope after an owned read before an Invoke relay

Base `923c0be134187c55b7d769b27c1bff08451a6a15` on `main`. The landed compiler accepts a read followed by a conditional or exhaustively matched second scope before a direct Invoke. Both forms report `DS2047` before an ordinary relay. #642 permits the relay after an unconditional second scope. This slice lets a released reader's immutable outcome determine whether a writer needs to be acquired. #628 supplies the optional Unit selection proof. Ownership, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#628](https://github.com/gajo357/dsharplang/pull/628) [#642](https://github.com/gajo357/dsharplang/pull/642)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing Unit statement proof to a conditional or match in the second position of the checked relay prefix. Preserve proof of the reader, immutable selector and lexical match data, selected acquisitions and operations, and the original relay input and literal arguments.
2. Add generated execution and diagnostic tests in `tests/features/OptionalWriteRelayTests.cs`. Update implementation status with the checked scope and selected or skipped writer behavior.

| #45 requirement | Planned evidence |
| --- | --- |
| Release ownership before later work and an actor wait | A completed read selects the writer or skips acquisition, including deliberately faulting unused writer inputs. Successful paths await one relay using the original request. |
| Preserve lifetime and outcome precedence | A reader release fault prevents the selected or skipped relay path. Writer failure or typed refusal withholds Invoke, and release failure takes precedence. |
| Keep selector and relay restrictions | Reject an unproved condition or guard, an incomplete match, unchecked or absent owned work, a live actor wait, and payload use outside the selected arm. |

Compare exact landed and candidate CLIs for both selections and their direct controls. Run focused generated tests and three additional runs with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior identities and attempt the exact-base runtime verifier and candidate failure and recovery pilot.

Production provider binding and legacy fixture migration retain their implemented prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Optional writer relay verification

- The exact landed CLI accepted both direct Invoke controls and returned `DS2047` for the conditional and matched write before an ordinary relay. The candidate accepted all four CLI fixtures. Four focused generated tests passed.
- Both relays acquired a writer for two distinct immutable read values and skipped deliberately faulting writer inputs on the no-change path. Each success forwarded the original request and awaited one exact Invoke result.
- Both selected typed refusals withheld Invoke and preserved the writer error after release. Seven exception scenarios per relay checked failed acquisition, operation faults, reader release failure on either branch, and writer release failure taking precedence over an operation fault or typed refusal.
- Eight rejected sources validated the existing diagnostics for unproved conditions and guards, an incomplete match, absent owned work, an unchecked branch, a live actor wait, an arm payload used outside the arm and an unproved reader.
- Standalone compiler verification passed 18 baseline and 550 feature cases in guarded partitions of 308 and 242. All 549 prior identities remained. The new case passed three more runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full trusted verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated execution. Hosted checks supply the remaining exact-head evidence.

## Pass a completed read to a second scope before an ordinary Invoke relay

Base `9b3a6e60a814f4a348518af49db4893a2943ece7` on `main`. A Handle can read immutable data in one scope, complete a checked write in a separate scope, and await Invoke directly. The ordinary relay still rejects that prefix. [#641](https://github.com/gajo357/dsharplang/pull/641) checks a materialized list followed by an owned loop. [#619](https://github.com/gajo357/dsharplang/pull/619) checks typed error propagation inside owned operations. Use those proofs for a read and an independently acquired write before a relay. Lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#636](https://github.com/gajo357/dsharplang/pull/636)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a second directly checked braced Unit scope after one immutable binding from a completed read. Prove the acquisition and operation of each scope against its own immutable arguments. Keep the materialized-list relay proof and the ordinary relay's original-input, primitive literal, immediate await and live-owner checks.
2. Add `tests/features/ResourceHandoffRelayTests.cs` and document the tested behavior. Compare the direct and relayed entry shapes, including an awaited write that returns a typed business error before the relay.

| #45 requirement | Planned evidence |
| --- | --- |
| Use ordinary operations before the later actor wait | A completed reader supplies the writer with an immutable result. Healthy work releases both resources and awaits one Invoke with the original request. |
| Preserve cleanup and business result precedence | A typed writer error prevents Invoke and survives successful release. A release fault takes precedence. A reader release fault prevents the writer acquisition. |
| Keep both ownership and relay boundaries | Retain located diagnostics for unchecked producers and arguments, a deferred operation, an extra binding, a live actor wait and a changed or impure relay argument. |

Compare the exact landed and candidate compiler on the direct control and relay. Run four focused generated cases and repeat the new case three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot.

Production provider binding and legacy fixture migration retain their existing prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Resource handoff relay verification

- Exact main accepted the direct Invoke control and returned `DS2047` for the same owned prefix before an ordinary relay. The candidate accepted both entry shapes and passed the new generated case and three adjacent cases.
- Both generated entries executed the write with two distinct immutable read values, then awaited one Invoke with the original request and forwarded its exact result. A typed writer error returned unchanged after release and withheld Invoke.
- Six fault paths per entry covered read failure, reader release before writer acquisition, writer acquisition without release, writer operation failure, and release failure taking precedence over either the operation fault or its typed error.
- Seven located rejections retained the checks for an unchecked producer or acquisition argument, a deferred read, an extra binding, a live actor wait, a changed request and a calculated relay argument.
- Standalone compiler verification passed 18 baseline and 549 feature cases in guarded partitions of 308 and 241, retaining all 548 prior identities. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining all prior identities.
- A Cloud reconnect interrupted the second compiler partition. Verification rechecked the exact archive and the retained baseline and first-partition reports, then ran the complementary partition and the focused repetitions.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Hosted checks supply remaining exact-head evidence.

## Materialize an owned work list before an ordinary Invoke relay

Base `604fa6818374254ea8db81781aa08e11ed926b52` on `main`. A Handle can release an owned reader, process its immutable list in separate per-item scopes, and directly await Invoke. The exact landed CLI returns `DS2047` when the otherwise identical Handle awaits an ordinary relay. #636 establishes the relay boundary, #637 establishes the per-item ownership proof, and #638 proves immutable handoffs between separate resources. The sequential iteration, ownership, async, interface and module prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#46](https://github.com/gajo357/dsharplang/issues/46) [#636](https://github.com/gajo357/dsharplang/pull/636) [#637](https://github.com/gajo357/dsharplang/pull/637) [#638](https://github.com/gajo357/dsharplang/pull/638)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize one checked braced scope that yields a lexical immutable list followed by one checked loop that directly consumes that binding. Prove reader completion and the per-item scopes using the existing checks. The final ordinary async relay still directly awaits the operation and forwards the unchanged input and only eligible literals.
2. Add `tests/features/MaterializedBatchRelayTests.cs` and update implementation status. Exercise the direct control, the new relay, and rejection of altered data, unchecked effects and live resources.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary awaits and keep scopes separate | The generated reader can yield an empty or populated list. Each selected item consumes the materialized value through its own scope, and the relay receives the unchanged request. |
| Release before further acquisition and the actor wait | A reader release fault precedes a faulting writer acquisition. A writer release fault precedes the next item and takes precedence over an operation fault. Failed acquisition leaves release unused. |
| Keep the lifetime, lexical and relay restrictions | Reject unchecked or deferred list producers, a different list, an extra prefix statement, a live actor wait and a rebuilt relay argument. |

Evaluate the same direct control and relay on the exact landed and candidate CLIs. Run focused generated execution and three additional runs with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior guarded test identities and attempt the exact-base isolated runtime verifier and candidate failure and recovery pilot.

Production provider binding and legacy fixture migration retain their existing prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Materialized batch relay verification

- Exact main accepted the direct Invoke control and returned `DS2047` for the ordinary relay with the same materialized list and loop. The candidate accepted both CLI fixtures. Four focused generated tests passed.
- The direct and relayed handlers each accepted an empty reader result and a populated result of two items. The writer consumed the reader's materialized value. The empty list skipped deliberately faulting writer inputs. All four success paths sent the original request through a single awaited Invoke.
- Seven resource fault scenarios per handler withheld Invoke. Reader release failure preceded a subsequent writer acquisition that would fail. Writer release failure preceded the next acquisition and took precedence over an operation fault. A failed acquisition left its faulting release unused.
- Seven rejected forms retained located diagnostics for an ordinary or deferred list producer, iteration over a different list, an extra prefix statement, a live actor wait, a changed request and a computed relay argument.
- Standalone compiler verification passed 18 baseline and 548 feature cases in guarded partitions of 308 and 240. All 547 prior cases remained and the new case passed three more runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining all prior identities.
- Bootstrap, whitespace, documentation for 260 files and 679 local links, and all 130 trusted automation cases passed. A retry without competing build suites cleared three initial application build timeouts. The full trusted verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated execution. Hosted checks supply the remaining exact-head evidence.

## End a checked resource batch with an immutable result

Base `be966ab6d89496354aafcd47cf71029a5d14764d` on `main`. [#638](https://github.com/gajo357/dsharplang/pull/638) allows one resource to return immutable data for another scope within a list iteration. [#639](https://github.com/gajo357/dsharplang/pull/639) allows that data to select completed work. [#621](https://github.com/gajo357/dsharplang/pull/621) checks a pure early return from inside an owned scope. A batch still cannot return a business error from its per-item condition after the read scope has released. The sequential iteration, lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the immutable return proof on one noncompleting arm of an iteration's checked Unit condition. The continuing path must still prove owned work. Preserve the existing purity, loop lexical scope, immediate await, live-resource and relay checks.
2. Add generated execution and located diagnostic coverage in `tests/features/PerItemResourceEarlyReturnTests.cs`. Exercise the prior read scope, the optional second scope and the final actor wait in both the direct and ordinary relay paths. Update implementation status for the tested subset.

| #45 requirement | Planned evidence |
| --- | --- |
| Return immutable data after scope cleanup | A rejected item returns the typed business reason after its reader finishes. Deliberately faulting writer and later-item inputs remain unused. |
| Preserve actor wait and release ordering | An empty list or successful batch reaches one Invoke. A reader release fault prevents a business result, and an earlier writer release fault prevents later item work. |
| Keep handles and unproven work outside the return path | Retain diagnostics for an impure selector or return, missing continuing owned work, a dispatcher call in the branch, and access to a loop local after the loop. |

Compare the exact landed compiler and candidate on the same fixture with a skip-arm control. Run four focused generated cases, repeat the new case three times and check fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare all prior guarded test identities and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot.

Production provider binding and legacy fixture migration retain their existing prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Checked batch early-return verification

- Exact main accepted the skip-arm control and returned `DS2047` when an item's checked condition could return the business error. The candidate passed the new generated case and three adjacent ownership cases.
- The generated direct Handle and ordinary relay each exercised an empty batch, a successful three-item batch, and business rejection on the first or a later item. Both successful cases awaited one Invoke and kept its exact result. A rejected item returned its own typed reason after its reader released, with deliberately faulting writer and later-item inputs unused.
- Four resource fault paths per caller prevented Invoke. Reader release failure prevented the pending business error, an earlier writer release fault stopped the next iteration, and failed writer acquisition left its faulting release unused.
- Six negative forms retained located diagnostics for an unproved condition or return, a continuing arm without checked work, an unsupported actor wait, a loop-local value outside the iteration and an unchecked extra binding.
- Standalone compiler verification passed 18 baseline and 547 feature cases in guarded partitions of 307 and 240, preserving all 546 prior identities. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases, preserving all prior identities.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Hosted checks supply remaining exact-head evidence.

## Select owned work independently for each immutable list item

Base `7e394ca9d5b1a0690aa26c79045c63bdfdcabcea` on `main`. The landed compiler accepts the one-scope loop control and reports `DS2047` when an immutable item condition or exhaustive guarded match selects whether to acquire a scope. An item that needs no work should proceed without acquiring a resource. #637 and #638 establish the list and lifetime proofs. #628 establishes checked optional Unit selection before Invoke. The list, ownership, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#628](https://github.com/gajo357/dsharplang/pull/628) [#637](https://github.com/gajo357/dsharplang/pull/637) [#638](https://github.com/gajo357/dsharplang/pull/638)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing checked Unit statement proof to the final expression of a qualifying per-item loop using only the proven enclosing data and lexical item or handoff binding. Require at least one proved owned acquisition in the selection, with immutable selectors or guards and receiver-only awaited operations.
2. Add `tests/features/FilteredItemScopeTests.cs` and update implementation status. Execute generated conditional and guarded-match loops through direct Invoke and an existing relay. Exercise faulting inputs on skipped entries, success and failure order.

| #45 requirement | Planned evidence |
| --- | --- |
| Complete ordinary awaits before the actor wait | Empty and mixed inputs reach Invoke, and deliberately faulting unselected work stays uncalled. |
| Preserve scope and visibility | Reject impure or incomplete selections, no owned work, deferred work, a live actor wait and use of a match payload after its arm. |
| Release once per acquired scope | Distinct acquisition, operation and release faults expose the order. An earlier release prevents later acquisition and has precedence over its operation fault. |

Compare exact landed and candidate CLIs on both selectors and the accepted control. Run focused generated execution and three more runs with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior identities and attempt the exact-base isolated runtime verifier and candidate failure and recovery pilot.

Production provider binding and legacy fixture migration still require their own implemented prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Per-item scope selection verification

- The exact landed CLI accepted the single-scope control and returned `DS2047` for a conditional or guarded match at the end of each iteration. The candidate accepted all three sources. Four focused generated tests passed, including the prior two-scope handoff.
- The generated host exercised the condition before a direct Invoke and a guarded match before an ordinary relay. Nine successful paths covered empty lists, all skipped items, selected and skipped items in both orders, and a matched item whose guard skipped acquisition. Deliberately faulting skipped inputs stayed uncalled, and each call awaited one Invoke with its original request.
- Ten selected-scope fault executions withheld Invoke. An acquisition failure skipped release. An earlier release failure prevented later acquisition, superseded an operation fault and stopped the actor wait.
- Eight negative forms retained diagnostics for an unproved condition or guard, an incomplete match, a selection with no owned work, an unrelated branch effect, deferred work, a live actor wait and a payload outside its arm.
- Standalone compiler verification passed 18 baseline and 546 feature cases in guarded partitions of 307 and 239. All 545 prior feature identities remained. The new case passed three additional runs with its fixtures removed. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full trusted verifier, the exact-base isolated runtime check and the candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated execution. Hosted checks supply the remaining exact-head evidence.

## Transfer immutable data between resource scopes for each list item

Base `1fb31b04739e9df62f76f7d272630d5636177313` on `main`. [#637](https://github.com/gajo357/dsharplang/pull/637) permits one completed owned scope per immutable list item before an actor wait. It rejects the common read-then-write form when the first scope returns data for a second scope in the same iteration. [#630](https://github.com/gajo357/dsharplang/pull/630) checks an equivalent handoff in a conditional branch. The sequential iteration and resource prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#39](https://github.com/gajo357/dsharplang/issues/39) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. Extend the per-item ownership proof in `src/DSharp.Compiler/Compiler.cs`. Before the final checked Unit scope, allow one lexical binding of immutable data returned by a separately checked braced scope. Prove each scope against its own owner. Add the first scope's value to the allowed data for the second scope only after the first scope is proven and complete. Keep current list source, immediate await, live-scope wait and relay restrictions.
2. Add `tests/features/PerItemResourceHandoffTests.cs`. Execute generated code for empty and two-item success, independent acquisition, operation and release faults, and rejected escape, impurity and deferred forms. Update implementation status with the tested compiler behavior.

| #45 requirement | Planned evidence |
| --- | --- |
| Use ordinary awaited operations in separate owned scopes | The first scope's result feeds the next acquisition and operation on the same item. Empty and two-item lists reach one Invoke with the original input. |
| Await release before later resource work and Invoke | Distinct faults distinguish acquisition, operation and release order across both scopes and list items. Both operation and release failures suppress Invoke, and release faults take precedence. |
| Keep results lexical and handles receiver-only | Report located diagnostics for an impure initializer or acquisition, a returned receiver, a deferred call, a live actor wait or a handoff value referenced after the iteration. |

Compare exact landed and candidate compiler output on the same fixture with the one-scope control. Run focused generated tests plus three extra runs of the new case and confirm fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior test identities and attempt the exact-base isolated runtime check and candidate failure and recovery pilot.

Production provider binding and legacy fixture migration retain their existing prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Per-item resource handoff verification

- Exact main accepted the one-scope control and returned `DS2047` for the same loop with two separate scopes. The candidate accepted both forms. Four focused generated cases passed.
- The generated host exercised empty and two-item lists. The separate writer checked the read result in both its acquisition and operation. Both successful cases forwarded the original request and waited for one exact Invoke result.
- Eight fault paths prevented Invoke. A failed acquisition left its faulting release unused. Release superseded an in-flight operation fault on either resource. A reader release fault took precedence over the writer acquisition, and a writer release fault preceded the next reader acquisition.
- Seven rejected forms kept located diagnostics for an unchecked initializer, receiver escape, deferred operation, additional binding, impure writer acquisition, a live actor wait or a handoff value used outside the iteration.
- Standalone compiler verification passed 18 baseline and 545 feature cases in guarded partitions of 306 and 239, retaining all 544 prior identities. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining every prior identity.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted checks and genuine pilots remain required.

## Finish a separate owned scope for each immutable list item before an actor wait

Base `5ad523daec4ac4ceffb9512c45b2f75f97dba6ed` on `main`. The landed compiler reports `DS2047` for a Handle whose `for` over an immutable request list acquires, awaits and releases a fresh resource for each item before a final directly awaited Invoke. The checked loop in #622 operates on one already-owned resource. #628 and #636 provide the checked Unit statement and ordinary relay prerequisites. The lifetime, async and interface prerequisites have landed. [#45](https://github.com/gajo357/dsharplang/issues/45) [#622](https://github.com/gajo357/dsharplang/pull/622) [#628](https://github.com/gajo357/dsharplang/pull/628) [#636](https://github.com/gajo357/dsharplang/pull/636) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. Accept an existing `for` Unit statement in the Handle prefix when the bound loop iterates a proven immutable list and each iteration is a single checked braced Unit resource scope. Reuse the existing owned-operation proof with only the iteration binding added to its immutable inputs. Use the same proof before a direct Invoke or the existing eligible directly awaited relay.
2. Add a generated compiler test for order, empty input, failure and cleanup, and rejected ownership forms. Update the implementation status with the supported form.

| #45 requirement | Planned evidence |
| --- | --- |
| Finish owned ordinary awaits before an actor wait | Empty input skips acquisition. A successful multi-item loop admits one unchanged request after every item scope completes. The direct and ordinary relay paths share the checked prefix. |
| Retain checked ownership and lexical scope | Unproved sources and inputs, an unchecked iteration, deferred work, a wait inside the scope and use of the item after the loop stay rejected. An empty loop inside an already acquired resource still cannot prove that resource's required operation. |
| Preserve ordering and faults | The first release completes or faults before the next acquisition. Acquisition fault skips release, a release fault supersedes an operation fault, and any failure prevents Invoke. |

Compare exact landed and candidate CLI behavior. Run the new generated case, adjacent lifetime and relay coverage, and three additional runs with disposable fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` through byte-verified archives on SDK 11.0.100. Compare guarded prior test identities. Attempt isolated exact-base runtime verification and the candidate failure and recovery pilot.

Production provider binding and fixture migration require their own implemented prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Per-item owned scope verification

- Exact main returned `DS2047` for the direct Invoke and ordinary relay preceded by the loop. The same loop without an actor wait passed. The candidate accepted all three CLI sources. Four focused generated cases passed.
- The generated host passed an empty list and a two-item list through a direct Invoke, an ordinary relay, and a same-actor helper. Each successful path forwarded its original request to one Invoke and awaited its result.
- Seven fault scenarios through each entry shape exercised acquisition failure, first-item and later operation failure, release before the next acquisition, and release failure before Invoke. A release fault superseded its operation fault and a failed acquisition left its faulting release unused.
- Eight rejected forms retained the expected diagnostics for an unproved list or acquisition argument, an unchecked loop or scope, a deferred operation, a live resource at an actor wait, an out-of-scope item and an unchecked relay prefix.
- Standalone compiler verification passed 18 baseline and 544 feature cases in guarded partitions of 306 and 238. The comparison retained all 543 prior identities and the new case passed three additional runs with its temporary fixtures removed. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full trusted verifier, isolated exact-base runtime check, and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated execution. Exact-head hosted isolation still supplies that evidence.

## Complete a Handle scope before an ordinary Invoke relay

Base `9046d4c40cb8d13dfa0ba39257668f441c43f9b7` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary resource awaits legal before a later actor wait. [#393](https://github.com/gajo357/dsharplang/pull/393) and [#395](https://github.com/gajo357/dsharplang/pull/395) check value-returning ordinary async relays, including qualified calls and primitive literal arguments. [#634](https://github.com/gajo357/dsharplang/pull/634) and [#635](https://github.com/gajo357/dsharplang/pull/635) check one owned statement that finishes before a same-actor helper. The ordinary function path still requires an empty Handle prefix even when the same checked scope is released before the first relay call. The lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing Handle ownership proof to the ordinary async relay path. Permit a final directly awaited call after one proven completed Unit statement. Keep unchanged input forwarding, primitive literal arguments, checked async targets, receipt restrictions, and the prohibition on forwarding while a resource is live.
2. Add `tests/features/OwnedScopeBeforeFunctionRelayTests.cs` and update implementation status. The generated fixture checks a qualified two-function chain, one optional preparatory scope in Handle, and an independent ordinary resource scope before the final Invoke.

| #45 requirement | Planned evidence |
| --- | --- |
| Release before the actor wait | An executed or skipped Handle scope reaches one qualified relay with the identical request and correct literal. The relay's own scope completes before the target Invoke. |
| Preserve ownership and relay restrictions | Reject unchecked and deferred work, an unproved selector or argument, a changed request, a live scope, indirect awaiting and a second preparatory statement. |
| Preserve cleanup and outcomes | Acquisition, operation and release failures stop later work. A release fault supersedes the operation fault. Separate dispatchers forward exact completion and fault independently. |

Run the exact landed compiler and candidate on the same sources, including an empty-prefix control. Run four focused generated tests, repeat the new case three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified archives on SDK 11.0.100. Compare prior guarded test identities and attempt the exact-base isolated runtime check and candidate failure and recovery pilot.

Production provider binding and legacy fixture migration depend on their own replacements. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Ordinary function relay scope verification

- Exact main accepted the empty-prefix control. The same relay with a completed Handle scope returned `DS2047`. The candidate accepted that source and passed the new generated case and three adjacent relay cases.
- One caller completed its preparatory scope and another skipped it with deliberately faulting inputs. Both directly awaited a qualified two-function chain, used the primitive literal and forwarded their original request objects to `Targets.Worker`. The recording hosts received one call each and retained independent completion and exact fault identity.
- Six generated fault paths withheld Invoke. A Handle release fault took precedence over an operation fault and preceded the relay acquisition that would have failed. A failed relay acquisition left release unused. A relay release fault also superseded an operation fault.
- Nine rejected forms kept the expected diagnostics for impure selectors and owned arguments, a selection with no checked operation, a deferred call, a computed or rebuilt relay argument, a live scope, indirect relay use and a second preparatory statement.
- Standalone compiler verification passed 18 baseline and 543 feature cases in guarded partitions of 306 and 237, retaining all 542 prior identities. The new case passed three additional runs and removed its fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining every prior identity.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted checks and genuine pilot results remain required.

## Select optional owned work before a Handle delegates to its helper

Base `131a4c30ff0f32f4f5ce908f2f4c714d58a0cc15` on `main`. Issue #45 permits ordinary awaited resource work before the actor wait. PR #634 accepts one completed Unit scope before the same-actor helper. PR #628 checks an immutable conditional or exhaustive match as a Unit statement before a direct Invoke. The landed CLI reports `DS2047` when a Handle uses either selector to perform or skip owned work and then delegates. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#628](https://github.com/gajo357/dsharplang/pull/628) [#634](https://github.com/gajo357/dsharplang/pull/634) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing Unit statement proof for the single Handle prefix. Require a completed owned scope or empty Unit in each branch, with proven immutable selectors, guards and lexical payloads. The selection must include checked owned work. Preserve unchanged input and primitive literal forwarding, the directly awaited same-actor helper requirement and the live scope restriction.
2. Add `tests/features/SelectedScopeBeforeActorHelperTests.cs` and update the implementation status. Run both selectors through generated Handle entry points and check that the helper still acquires its own resource, releases it and produces the dispatcher message.

| #45 requirement | Planned evidence |
| --- | --- |
| Allow ordinary awaits before the actor wait | The checked prefix can run or skip its scope. Each successful path then completes the helper's separate scope before one Invoke. |
| Retain ownership and the relay boundary | Reject impure selectors, guards and arguments, nonexhaustive or unproved arms, selection without owned work, an out-of-scope payload, an invalid relay argument and a live scope across the helper call. |
| Preserve release order and failure precedence | An owned prefix fault stops the helper. An empty branch proceeds to the helper without acquisition. A release fault takes precedence over an in-flight operation fault. |

Compare exact landed and candidate CLIs on the same fixtures. Run focused generated tests and three additional runs of the new case with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior test identities and attempt isolated exact-base runtime verification and the candidate failure and recovery pilot.

Production provider binding and the replacement declarations needed for fixture migration have separate prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Selected Handle scope verification

- The exact landed CLI returned `DS2047` for both the conditional and match fixtures, and the candidate accepted both. Four focused generated cases passed. The new test covered five paths through Handle, including active and skipped conditionals, a guarded union arm, its fallback and an explicit skip. The helper's scoped value `21` or `14` reached one Invoke in each successful run.
- Ten rejected forms kept their expected diagnostics. They covered an unproved selector, guard or acquisition argument, nonexhaustiveness, no owned work, an unrelated arm, a deferred operation, an invalid relay argument, a payload outside its arm and a helper call inside a live scope.
- Seven generated fault paths withheld Invoke. A Handle release fault took precedence over a helper acquisition that would fail. A skipped Handle arm reached that helper acquisition and surfaced its own fault. Release failures took precedence over operation faults in both scopes.
- Standalone compiler verification passed 18 baseline and 542 feature cases in guarded partitions of 306 and 236. All 541 prior feature identities remained present. The new case passed three additional runs and removed its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 503 feature cases in guarded partitions of 290 and 213, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification supplies the remaining isolated evidence.

## Release a Handle scope before delegating to its actor helper

Base `a10e6fee37c8af7a6845d8ffc4d4166885db61a1` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary awaited resource work legal before an actor wait. [#618](https://github.com/gajo357/dsharplang/pull/618) checks a completed Unit scope before a direct Invoke. [#399](https://github.com/gajo357/dsharplang/pull/399) checks the directly awaited same-actor relay with an unchanged input and primitive literals. [#632](https://github.com/gajo357/dsharplang/pull/632) and [#633](https://github.com/gajo357/dsharplang/pull/633) check owned work inside that helper. The current relay rejects preparatory work in Handle even when the scope releases before the helper runs. The lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, allow one braced Unit scope statement before Handle's final directly awaited call to its checked same-actor helper. Use the existing completed-scope proof over the bound statement and the original immutable input. Retain primitive literal helper arguments, exact input forwarding, and the checks on live resources and indirect or ordinary-function relays.
2. Add `tests/features/OwnedScopeBeforeActorHelperTests.cs` and update implementation status. Execute generated code with one scope in Handle and a second in its helper, then observe the final Invoke and the release/fault boundaries.

| #45 requirement | Planned evidence |
| --- | --- |
| Finish ordinary work before a later actor wait | The Handle scope finishes and the helper acquires and reads its separate scope. Two generated outcomes each reach one Invoke. |
| Keep the call and ownership boundaries | Reject a live-scope relay, unchecked or deferred work, an unproved acquisition argument, altered Handle input, a nonliteral relay argument and a second preparatory scope. |
| Await cleanup and preserve fault precedence | Faults in Handle stop the helper before acquisition. Faults in the helper stop Invoke. Failed acquisition leaves release unused, and release failure supersedes operation failure. |

Compare exact main and candidate against the same source. Run the generated case with adjacent ownership tests, repeat it three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare all prior guarded test identities, and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot.

Production provider binding and legacy fixture migration depend on their own replacements. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Handle scope relay verification

- On exact main, the additive test returned `DS2047` at the helper's final Invoke when Handle had a completed Unit scope before the relay. The candidate accepted the same source and passed the new generated fixture and three adjacent helper cases.
- The generated Handle finished its own scope before the helper's second scope. The values `21` and `14` each reached one Invoke. The tests paired a Handle release fault with a helper acquisition that would otherwise fail, and observed the release fault first.
- Seven fault paths withheld Invoke. The tests cover acquisition on each side of the relay, a Handle operation fault, release faults that take precedence, and a helper operation fault. Failed acquisitions left release unused.
- Eight rejected forms kept their expected diagnostics for a live scope, unchecked work, unproved acquisition, a deferred operation, changed forwarded data, a computed relay argument and an additional preparatory scope.
- Standalone compiler verification passed 18 baseline and 541 feature cases in guarded partitions of 306 and 235, retaining all 540 prior identities. The new case passed three additional runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining every prior identity.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted checks and genuine pilot results remain required.

## Select an owned scope in a directly awaited actor helper

Base `254ebd8e4986a1489acf277f7940eaec2452aba4` on `main`. Issue #45 permits ordinary awaited resource work before actor Invoke. PR #632 checks one completed owned initializer inside a directly awaited same-actor helper. PRs #624 and #627 check immutable conditional and exhaustive-match selections in Handle. The landed compiler reports `DS2047` for both selectors inside the helper even when each arm finishes its own scope. This blocks a helper whose checked provider choice depends on the forwarded input. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#624](https://github.com/gajo357/dsharplang/pull/624) [#627](https://github.com/gajo357/dsharplang/pull/627) [#632](https://github.com/gajo357/dsharplang/pull/632) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, share the existing owned selection proof with the helper's single immutable initializer. Check selectors and pattern guards against the helper's immutable parameters. Each arm must finish a checked owned scope. Retain the single local, statement-free conditional arm, directly awaited Handle call and same-type input forwarding restrictions.
2. Add `tests/features/ActorHelperOwnedSelectionTests.cs` and update the implementation status. Use two factories and cover each conditional arm, a guarded union arm, its fallback and a separate union case. Verify that only selected work supplies an immutable value to Invoke.

| #45 requirement | Planned evidence |
| --- | --- |
| Ordinary awaited operations before the actor wait | Execute both selectors through their normal Handle entry. Use lexical payload data within a match arm and send the selected result through one dispatcher call. |
| Ownership and the checked helper boundary | Reject unproven selectors and arguments, nonexhaustive or unchecked arms, escaping values and a live Invoke. Preserve exact input forwarding and allowed literal arguments. |
| Release ordering and failure precedence | Failed acquisition releases nothing. Selected operation and release faults withhold Invoke, and release failure takes precedence. |

Compare exact landed and candidate CLIs on the same fixtures. Run the focused generated cases, repeat the new case three times and verify cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior test identities and attempt isolated exact-base runtime verification and the candidate failure and recovery pilot.

Production provider binding and the replacement declarations needed for fixture migration have separate prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Helper owned selection verification

- The exact landed CLI returned `DS2047` for the conditional and match fixtures. The candidate accepted both. Four focused generated tests passed. The new test exercised two conditional arms, a guarded match arm, its fallback and a separate union case. The values `7`, `8`, `7`, `-12` and `6` each reached one Invoke while unselected faulting work stayed unused.
- Ten rejected forms kept their expected diagnostics. They covered an unproved condition, guard or acquisition argument, nonexhaustiveness, an unchecked arm, an escaping receiver, a live Invoke, an out-of-scope arm payload, an invalid Handle argument and an extra statement before the scope in a conditional arm.
- Seven generated fault paths withheld Invoke. Failed acquisition left release unused on both factory forms. Selected operation and release faults stopped Invoke. Release failure took precedence over operation failure.
- Standalone compiler verification passed 18 baseline and 540 feature cases in guarded partitions of 306 and 234, retaining all 539 prior feature identities. The new case passed three additional runs and removed its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 503 feature cases in guarded partitions of 290 and 213, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification supplies the remaining isolated evidence.

## Complete a scoped read inside a directly awaited actor helper

Base `8cd80f376a6819b63f0e883db63beda13bbdc0d7` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) allows ordinary awaited owned operations before an actor wait. [#394](https://github.com/gajo357/dsharplang/pull/394) and [#399](https://github.com/gajo357/dsharplang/pull/399) permit a Handle with no resource dependencies to directly await one same-actor helper with the unchanged input and primitive literals. [#422](https://github.com/gajo357/dsharplang/pull/422) checks owned factories before Invoke. The helper path currently rejects a local even when it carries only immutable data out of a completed scope. The lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, extend the existing same-actor relay to a helper with one local initialized by a checked braced owned scope and a final directly awaited Invoke. Reuse the completed-scope proof and pass only the resulting immutable data to the existing message proof. Preserve the zero-statement Handle, exact input forwarding, primitive literal arguments, same-type message identity and live resource boundaries.
2. Add `tests/features/ActorHelperOwnedScopeTests.cs` and update implementation status. Use generated code and two controlled recording dispatchers to verify the scope result, cleanup ordering and separate caller contexts.

| #45 requirement | Planned evidence |
| --- | --- |
| Finish ordinary owned work before one actor wait | An awaited factory prepares a scope, the helper awaits a read and release, and each host receives its own resulting immutable value through one Invoke. |
| Keep handles, waits and ownership bounded | Reject unrelated work, escaped and deferred resources, a live Invoke, an unproved Handle argument, an altered or rebuilt input and a Handle relay with an enclosing scope. |
| Preserve release on all tested exits | Acquisition and operation faults stop dispatch. A cleanup failure supersedes an operation fault, and completion or fault from either dispatcher reaches only its caller. |

Compare exact main and candidate on the same source, run the new and adjacent generated cases, then repeat the new case three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior test identities. Attempt exact-base isolated runtime verification and the candidate failure and recovery pilot.

Production provider binding and legacy fixture migration depend on their own replacements. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Actor helper scope verification

- Exact main rejected the helper's final Invoke with `DS2047` when its one local came from a completed owned scope. The candidate accepted the same source. The new generated case and three established helper, relay and ownership cases passed.
- Two independent dispatchers received `21` and `14` from the helper's completed scopes. Each had one pending Invoke. One returned `42`, and the other preserved its exact dispatcher exception. Either result affected only its own caller.
- A failed acquisition stopped before release or Invoke. A read fault withheld Invoke, and a release fault took precedence when the read also failed. A release fault after a successful read withheld Invoke as well.
- Nine invalid forms retained their diagnostics. They exercised unrelated or additional locals, an escaped handle, deferred or live actor work, a computed or copied Handle argument, a Handle call inside a live scope, and a rebuilt same-type target message.
- Standalone compiler verification passed 18 baseline and 539 feature cases in guarded partitions of 305 and 234, retaining all 538 prior identities. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining every prior identity.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted checks and genuine pilot results remain required.

## Return a selected scope result after dependent owned work

Base `449d9d7d6dc85327563f0c72060c17d3d1706cdd` on `main`. Issue #45 preserves ordinary awaited resource operations before a later actor Invoke. PR #624 allows a conditional local initializer with one completed scope in each branch, and #630 checks dependent scopes inside a Unit statement. The landed compiler reports `DS2047` when a value-producing branch needs the result of one released scope to acquire and operate another and send its final immutable result to Invoke. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#624](https://github.com/gajo357/dsharplang/pull/624) [#630](https://github.com/gajo357/dsharplang/pull/630) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing ordered branch proof when an immutable conditional initializes a non-Unit local. Check declarations and direct Unit scope statements in branch order. Each branch must end in a checked owned scope with an immutable result. Keep bindings lexical and retain the existing Unit initializer, selector and actor-wait restrictions.
2. Add `tests/features/ConditionalOwnedValueTests.cs` and update the implementation status. One branch uses a released read result in the next checked acquisition and operation, and the other runs a separate owned scope. Verify that each path supplies only its final immutable result to one Invoke.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary awaits before later actor work | Both owned choices return immutable results, and two first-read inputs produce distinct results through the dependent scope. |
| Retain lexical ownership and wait restrictions | Reject unproved selectors or arguments, incompletely owned branches, escaped receivers or local bindings, deferred operations and a live actor wait. |
| Preserve release ordering and failure precedence | Read or release faults in the first scope prevent the dependent acquisition. Faults in either selected path prevent Invoke, and release failure takes precedence over an in-flight operation fault. |

Compare exact landed and candidate CLIs on the same fixture. Run generated focused tests and three additional runs of the new case and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare all guarded prior test identities and attempt isolated exact-base runtime verification and the candidate failure and recovery pilot.

Production provider binding and the replacement declarations needed for fixture migration have separate prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Conditional owned value verification

- The exact landed CLI returned `DS2047` for the fixture that the candidate accepted. Four focused generated tests passed. In the new test, two first-read inputs produced `2` and `3` through the dependent scope, and the alternate branch produced `12`. Each value reached one Invoke while the unselected faulting work stayed unused.
- Nine rejected forms retained their expected diagnostics. They covered an unproven selector, local binding or acquisition argument, an escaping receiver, a deferred operation, a live Invoke, branch-local data outside its arm and a branch without a checked owned result.
- Eight generated fault paths withheld Invoke. One paired case showed a first release fault preceding a dependent acquisition that would fail. Its control reached the acquisition and showed that failed acquisition leaves its release unused. Release faults took precedence over operation faults in all three scopes.
- Standalone compiler verification passed 18 baseline and 538 feature cases in guarded partitions of 304 and 234. It kept all 537 prior feature identities. The new case passed three additional runs and removed its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 503 feature cases in guarded partitions of 290 and 213, retaining every prior test identity.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification supplies the remaining isolated evidence.

## Pass an immutable scope result to a later branch operation

Base `f9a961144d7282be7741bd9b005f8c810b095745` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) requires ordinary scoped awaits before a later actor wait and prohibits escaping handles. [#620](https://github.com/gajo357/dsharplang/pull/620) checks immutable values returned by completed inner scopes. [#629](https://github.com/gajo357/dsharplang/pull/629) permits independent consecutive Unit scopes in one conditional branch. A handler still needs to feed a read result from a released first scope into a separately acquired second scope in the same branch. The lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, validate conditional Unit branches in statement order. Extend each branch's own proof with immutable locals from pure expressions and completed owned scopes. Reuse existing acquisition, immediate-await and completed-scope checks. Keep the value-initializer, match, caller-message and live actor-wait boundaries.
2. Add `tests/features/BranchOwnedScopeResultTests.cs` and record the tested behavior in implementation status. The generated handler reads from one scope, releases it, and uses the immutable value to acquire and operate a second scope before Invoke.

| #45 requirement | Planned evidence |
| --- | --- |
| Finish owned operations before Invoke | Two successful reads feed the second scope's factory and operation. An empty arm skips both scopes. Each successful handler awaits one Invoke. |
| Restrict immutable results to the branch | Reject a local from an arbitrary call, use in a sibling or following statement, handle escape, deferred work, an unproven selector, a live actor wait and this branch shape inside a value initializer. |
| Await cleanup before dependent work | The first release fault takes precedence and prevents the second acquisition. A second operation or release failure prevents Invoke. |

Compare exact landed and candidate compilers on the same fixture. Run the focused generated tests, three additional repetitions and fixture cleanup. Use byte-verified archives on SDK 11.0.100 for `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Compare guarded prior test identities and attempt exact-base isolated runtime and candidate failure and recovery verification.

Production provider binding and legacy fixture migration depend on their own replacements. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Branch scope result verification

- The additive fixture on exact main reproduced `DS2047` at the conditional statement. The candidate accepted the fixture and passed four focused generated cases.
- In generated execution, the first scope returned either `42` or `21`. The selected branch bound that released scope's result and used it in both the async factory and the operation of the second scope. An empty arm skipped both acquisitions despite faulting inputs. All three successful paths reached one Invoke.
- Six generated fault paths withheld Invoke. The first release fault took precedence over a first read fault, and also superseded the dependent acquisition that would have failed. A failed second acquisition left its release unused. A mismatched input failed the second operation, and its release fault took precedence when both failed.
- Eight negative forms preserved their diagnostics for an unproven condition, arbitrary local initializer, escaping handle, deferred work, live Invoke, sibling and following uses of a local, and use of this branch shape inside a value initializer.
- Standalone compiler verification passed 18 baseline and 537 feature cases in guarded partitions of 303 and 234, retaining all 536 prior identities. The new case passed three additional runs and removed its temporary fixtures. Standalone runtime verification passed 2 baseline and 503 feature cases, retaining all prior identities.
- Bootstrap, whitespace, documentation checks for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot results remain required.

## Complete sequential owned scopes in one conditional branch

Base `84054381d0968f7470887333d243e66446d5cb4f` on `main`. Issue #45 permits ordinary awaited resource work before a later actor Invoke. PR #618 accepts consecutive braced Unit scopes, and #628 accepts a checked Unit conditional that selects one completed scope. The landed compiler reports `DS2047` when the selected branch needs two consecutive scopes, for example when it must release one owned handle before opening the next. The lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#618](https://github.com/gajo357/dsharplang/pull/618) [#628](https://github.com/gajo357/dsharplang/pull/628) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the completed-scope proof for each direct braced Unit scope statement in a conditional statement branch. Require a proven immutable selector, normal branch completion and a final Unit or checked Unit scope result. At least one branch must contain checked work. Retain the existing syntax, branch-local binding, receiver and value initializer rules.
2. Add `tests/features/ConditionalScopeSequenceTests.cs` and update the implementation status. Generated handlers put the two scopes on either side of an immutable conditional. Assert statement-only and scope-result forms, optional empty branches, both factories, ordered release and failure precedence.

| #45 requirement | Planned evidence |
| --- | --- |
| Keep ordinary awaits legal before an actor wait | Each selected branch completes both separately owned scopes before one Invoke. An empty arm leaves both faulting factories unused. |
| Retain lexical ownership and the wait boundary | Reject an unproven selector or acquisition argument, an unrelated statement, an unawaited operation, a receiver from the released scope and a live Invoke. |
| Preserve release on fault and acquisition ownership | Failed acquisition releases nothing. A failed first operation or release prevents the second acquisition. A failed second operation or release prevents Invoke, and release faults take precedence. |

Compare the landed and candidate CLIs on the same fixture. Run the new generated case with adjacent ownership cases, repeat it three times and check fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded prior test identities and attempt trusted exact-base isolated runtime verification and the candidate failure and recovery pilot.

Production provider binding and the replacement declarations needed for fixture migration have separate prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Conditional scope sequence verification

- The exact landed CLI returned `DS2047` for each conditional arm placement. The candidate accepted both fixtures. Four focused generated tests passed. The new test reached one Invoke on each selected and skipped path. Both skipped paths left the faulting inputs to both scopes unused.
- Eight rejected forms kept their expected diagnostics. They covered unproven selectors and acquisition arguments, an unrelated statement, an unawaited operation, a live Invoke, a reference to the earlier receiver, use inside a value initializer and a conditional without checked owned work.
- Seven generated fault paths withheld Invoke. A failed acquisition left its release unused. A first operation or release fault stopped the second acquisition. A second operation or release fault stopped Invoke, and release faults took precedence over operation faults in both scopes.
- Standalone compiler verification passed 18 baseline and 536 feature cases in guarded partitions of 302 and 234, retaining all 535 prior feature identities. The new case passed three additional runs and removed its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 503 feature cases in guarded partitions of 290 and 213, retaining all prior test identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification supplies the remaining isolated evidence.

## Select completed Unit scopes as Handle statements

Base `08842c6472f649040df176a7e896e055bf0e2022` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary awaited resource work legal before a later actor Invoke. [#618](https://github.com/gajo357/dsharplang/pull/618) accepts a directly written braced Unit scope as a statement. [#624](https://github.com/gajo357/dsharplang/pull/624) and [#627](https://github.com/gajo357/dsharplang/pull/627) check conditional and exhaustive-match selections for local initializers. A handler that needs only the effect of a selected operation should be able to write the selection as a Unit statement. An explicit empty Unit arm means no resource is acquired on that path. The lifetime, async and interface prerequisites are merged. [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. Reuse the binder's existing completed-scope, immutable selector and arm-local pattern checks in `src/DSharp.Compiler/Compiler.cs`. The statement must produce Unit. Each arm must prove a finished owned scope or be explicitly empty, and the statement must contain at least one proven owned scope. Preserve direct resource receivers, immediate awaits, lexical bindings, pure selectors, and the prohibition on actor operations while a scope is live.
2. Add generated execution and diagnostic evidence in `tests/features/SelectedUnitScopeStatementTests.cs` and record it in implementation status. Exercise optional work, distinct acquisition paths, and operation and release failures before a later actor wait.

| #45 requirement | Planned evidence |
| --- | --- |
| Ordinary awaited effects before Invoke | Both an immutable conditional and an exhaustive match select checked Unit work without a dummy binding. An explicit empty arm skips acquisition. The generated handler reaches exactly one Invoke on successful paths. |
| Receiver-only scope and immutable selectors | Reject unproven conditions, guards or acquisition arguments, an unrelated arm, a branch-local payload used after the match, deferred resource operations and a live Invoke. Keep exhaustiveness and Unit typing. |
| Cleanup before dispatch | Report selected acquisition or operation faults. Release failures prevent Invoke and take precedence over an in-flight operation fault. A second statement does not run after a prior release fails. |

Compare the exact landed and candidate compiler against the same positive sources. Run adjacent generated tests, repeat the added cases three times and check fixture cleanup. Use SDK 11.0.100 and byte-verified archives for `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Compare prior test identities, attempt the exact-base isolated runtime check and the real failure and recovery pilot, and require the hosted checks before review.

Production provider binding and legacy service fixture migration depend on their own replacements. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Unit selection verification

- The exact main compiler rejected both positive statements with `DS2047`. The candidate accepted both and passed four focused generated cases, including direct Unit statements and previously supported local initializers.
- The new generated host passed five paths. It exercised active and skipped conditional work, guarded and fallback match arms with different acquisition forms, and a match arm that skipped acquisition. Faulting unused inputs showed when work stayed unselected. Successful runs completed both statements and reached one Invoke.
- Six generated fault paths withheld Invoke. Failed acquisition left the release unused. Selected operations could fail, release failure took precedence, and the next statement did not run after a release fault. Nine invalid forms kept their expected diagnostics, including an all-empty statement, impure selectors and arguments, unproved effects, a deferred call, a live Invoke, nonexhaustiveness and an inaccessible arm payload.
- Standalone compiler verification passed 18 baseline and 535 feature cases in guarded partitions of 301 and 234. It kept all 534 prior identities. The new case passed three additional runs and cleaned up its disposable fixtures. Standalone runtime checks passed 2 baseline and 503 feature cases, retaining every prior identity.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot results remain required.

## Select a completed owned scope with an exhaustive match

Base `510962d9274a612e7ddef7daf4cd78efeb6e636d` on `main`. Issue #45 keeps ordinary awaited resource work legal before a later Invoke. The exact landed CLI reports `DS2047` when an immutable request carries a union and each arm acquires and completes its own checked resource scope. An arm can use its payload to open or read the selected resource. PR #624 allows an immutable conditional to choose between completed scopes, and #575 checks immutable match arms inside one scope. The scoped lifetime, async and interface prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#624](https://github.com/gajo357/dsharplang/pull/624) [#575](https://github.com/gajo357/dsharplang/pull/575) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing immutable scrutinee, pattern and guard proof to an exhaustive match that initializes a local before Invoke. Check each arm as a completed owned scope with its own lexical bindings. Preserve acquisition, immediate-await, receiver, result and live actor-wait rules.
2. Add `tests/features/MatchedOwnedScopeSelectionTests.cs` and update the implementation status. Exercise guarded and unguarded arms with different owned factories and an arm payload used for checked acquisition or operation. Use the existing lowering and a recording dispatcher.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary awaits before an actor wait | Each selected arm produces its own immutable result and releases before one Invoke. An unselected faulting factory or operation remains unused. |
| Keep ownership and bindings lexical | Reject an unproven scrutinee, guard or factory argument, an unchecked arm, an escaping handle, a live actor wait and an arm-local binding after the match. Exhaustiveness remains required. |
| Preserve acquisition and release semantics | A failed acquisition has no cleanup. Selected operation and release faults prevent Invoke, with release failure taking precedence. |

Compare exact landed and candidate CLIs on the same source. Run the focused generated test with adjacent scope and match coverage, repeat the new case three times, and check fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare all prior guarded test identities and attempt trusted exact-base isolated runtime verification and the candidate failure and recovery pilot.

Production provider binding and the replacement declarations needed for fixture migration have separate prerequisites. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Matched owned scope verification

- The exact landed CLI returned `DS2047` for the same source that the candidate accepted. Three focused generated tests passed. The new test ran a guarded primary arm, the unguarded fallback for the same union case, and the backup case. They delivered `14`, `48` and `8` to one Invoke apiece while unselected faulting work remained unused.
- Eight rejected forms preserved the expected diagnostics for an unproven scrutinee, guard or acquisition argument, an unchecked arm, an escaping handle, a live actor wait, an out-of-scope payload and a nonexhaustive match.
- Five generated fault paths withheld Invoke. Two failed acquisitions released nothing. Selected operation and release faults stopped Invoke, and release failure superseded an in-flight operation fault.
- Standalone compiler verification passed 18 baseline and 534 feature cases in guarded partitions of 301 and 233. All 533 previous feature identities were retained. The new case passed three additional runs and removed its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 503 feature cases in guarded partitions of 290 and 213, retaining all prior test identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Hosted verification on the draft head supplies the remaining isolated evidence.

## Choose a completed owned scope before actor Invoke

Base `4dff451ed7f0bf6bce8adc4fdac57609844b9981` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary scoped awaits legal before a later Invoke. [#422](https://github.com/gajo357/dsharplang/pull/422) supports directly acquired owned factories. [#570](https://github.com/gajo357/dsharplang/pull/570) selects operations within one acquired scope. The landed CLI reports DS2047 when an immutable request field chooses which of two complete owned scopes to acquire and bind to a Handle local. That selection keeps the unused resource unopened. Prerequisites [#17](https://github.com/gajo357/dsharplang/issues/17), [#22](https://github.com/gajo357/dsharplang/issues/22), [#41](https://github.com/gajo357/dsharplang/issues/41), [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, extend the proof of an immutable local before a direct Invoke to permit a conditional with a proven immutable condition. Require each branch to yield a completed checked owned scope as its result. Each scope retains its own acquisition, receiver, immediate-await and immutable-argument proof. Keep resource work out of Invoke messages and other pure expressions.
2. Add `tests/features/ChosenOwnedScopeTests.cs` and update implementation status. Use the existing conditional, scope, and cleanup lowering to execute both selections with distinct owned factories and one Invoke per successful branch.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary awaited operations | Select each source in turn while the other factory would fail. The selected scope releases and supplies its immutable result to one Invoke. |
| Preserve ownership and actor wait boundaries | Reject an unproven condition or acquisition argument, a branch with no checked owned scope, an escaping handle, a live actor call and an owned selection used directly as an Invoke message field. |
| Preserve acquisition and release semantics | A selected failed acquisition has no cleanup. A read or release fault prevents Invoke, with cleanup failure taking precedence. |

Run exact landed and candidate CLI checks on the same source, the generated test and three repeats, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Preserve all prior test identities and attempt the exact-base isolated runtime check and the candidate failure and recovery pilot.

Provider binding and production transaction classification still require their respective dependencies. #240 tracks migration to replacement declarations.

### Selected owned scope verification

- The exact landed CLI rejected the fixture with `DS2047`. The candidate CLI accepted the same source. Each successful generated path invoked the target once with its selected value, `14` or `12`, while the unselected factory would have faulted.
- All six compile-time rejection cases produced the intended diagnostics. They covered unproven selectors and factory arguments, a branch with no completed owned scope, a handle escape, a live scope across Invoke, and a selected scope embedded directly in the Invoke message.
- The six generated fault paths withheld Invoke. A selected factory that failed did not run cleanup. A read failure and a release failure each stopped Invoke, and release failure took precedence over a read fault.
- Standalone compiler verification passed 18 baseline and 533 feature cases in guarded partitions of 300 and 233, retaining all 532 prior feature identities. The new test passed three additional runs and cleaned up its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation tests passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot outcomes remain required.

## Use owned results in later list operations

Base `3c6da74d0b66406dc9d350b461d7b92a9dcdc2d4` on `main`. Issue #45 requires ordinary sequential awaits on a scoped resource before a later actor wait. PR #622 allows a single direct operation per item. The landed CLI rejects a batch whose second awaited operation uses the immutable result of the first operation on the same receiver. PR #581 checks the same ordered data flow in selection branches. Ownership, async, interface and default-method prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#622](https://github.com/gajo357/dsharplang/pull/622) [#581](https://github.com/gajo357/dsharplang/pull/581) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing proof for ordered direct operation statements and immutable bindings inside each iteration. Keep the same receiver, checked arguments, directly awaited async operations and direct Unit body result. Keep loop locals inside the iteration’s proof and require an independent owned operation before Invoke, since an immutable list may be empty.
2. Add `tests/features/OwnedIterationResultsTests.cs` and update the implementation status. Make a read produce an immutable value used by the next awaited operation. Verify empty and nonempty input, distinguish failures in read and dependent operation, preserve item order and release precedence, and reject unrelated work, deferred or escaping values and missing required work.
3. Check the same source through the base and candidate CLIs. Run focused generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded test identities, repeat the new feature three times, and attempt trusted exact-base and failure and recovery verification.

| #45 requirement | Planned evidence |
| --- | --- |
| Several ordinary awaits on one scoped resource | The generated batch uses each checked read result as the next operation’s argument and sends one output to Invoke after the scope completes. |
| Lifetime and lexical ownership | Reject arbitrary effects, deferred work, an escaped receiver, a reference to an out-of-scope iteration value, a live actor wait and a scope with only optional loop work. |
| Order and release | Reversed inputs produce distinct first faults. Release failure takes precedence, and all faults withhold Invoke. |

Production binding still requires checked host metadata. The obsolete service fixture migration is tracked under #240. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Owned iteration verification

- The exact landed CLI rejected the fixture with `DS2047`. The candidate CLI accepted it. The three focused generated cases passed, including the existing selection-branch and single-operation loop tests.
- The new generated case exercised empty and nonempty lists. Each successful call reached a single Invoke with the required operation’s result. A later operation depended on the value read in that iteration. Reversed input orders produced different first faults, and a failure on the second iteration stopped Invoke. The required operation could fault with an empty list. Release failure superseded a read fault and also stopped a successful batch before Invoke.
- Seven rejected forms kept the expected diagnostics. They covered an unrelated initializer and statement, a deferred call, an escaping handle, an iteration local used after the loop, a live Invoke and a missing separately required operation.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207. All earlier test identities were retained.
- Standalone compiler verification passed 18 baseline and 532 feature cases in guarded partitions of 299 and 233. All 531 earlier feature identities were retained. The new test passed three additional runs and removed its fixture directories.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Run sequential owned list operations before actor Invoke

Base `8c87c1b0df2b0a1ba5b33a3de0ff783a70740651` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary awaits legal inside a resource lifetime before an actor wait. [#206](https://github.com/gajo357/dsharplang/pull/206) supplies checked sequential async list iteration, and [#618](https://github.com/gajo357/dsharplang/pull/618) checks owned operations that finish before Invoke. The exact landed CLI rejects the ordinary batch form with DS2047 when it visits an immutable input list, awaits a direct operation on the same owner for each item and performs a required operation before leaving the scope. Prerequisites [#17](https://github.com/gajo357/dsharplang/issues/17), [#41](https://github.com/gajo357/dsharplang/issues/41), [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a list iteration used as a statement in a checked owned scope. Require a proven immutable list and one direct Unit operation on the current receiver as the body result. Add the element only to that iteration’s proof and keep direct awaiting and proven arguments. The list may be empty, so the loop alone cannot prove a required operation on a continuing scope.
2. Add `tests/features/OwnedListOperationsTests.cs` and update implementation status. Use existing loop and release lowering with a recording dispatcher to check order and failure precedence over a later Invoke.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary awaited resource batches | Execute both an empty and nonempty list, then complete the required operation, release, and Invoke once. |
| Preserve scope and wait restrictions | Reject an unproven list source, unrelated effect, deferred operation, escaping handle, live actor call and a loop as the only evidence of an owned operation. |
| Preserve fault and cleanup semantics | Distinct faults identify loop item order and stop the batch before Invoke. A later owned operation fault also prevents Invoke, and release failure supersedes the in-flight fault. |

Compare the exact landed and candidate CLIs, run the new generated case and repeat it three times. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Retain all prior test identities and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot.

Provider binding and production transaction classification still require their respective dependencies. #240 tracks migration to replacement declarations.

### Owned list iteration verification

- The exact landed CLI rejected the batch fixture with `DS2047`. The candidate CLI accepted the same source. The generated actor handled both an empty list and a two-item list. The required operation supplied value `6` to one Invoke in each successful run.
- The six negative cases covered an unproven list source, an unrelated effect, a deferred operation, an escaping handle, a live actor call and a loop without any separately required owned operation.
- Distinct failures in opposite input orders proved the loop stops on the first failing item. A later item and a required operation after an empty list could also fault. Release failure stopped Invoke after a successful batch and took precedence over an item fault. All six fault paths withheld Invoke.
- Standalone compiler verification passed 18 baseline and 531 feature cases in guarded partitions of 299 and 232, retaining all 530 prior feature identities. The new generated test passed three additional runs and cleaned up its disposable fixtures.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207, retaining all prior test identities.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation tests passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot outcomes remain required.

## Release an owned scope on early return before actor Invoke

Base `991f576ce3ecea1aca6d7b38208dbb4113258d29` on `main`. Issue #45 requires release on early return and prohibits an actor wait while a resource is live. The landed CLI reports DS2047 when a checked scope conditionally returns immutable handler data before a later ordinary operation and Invoke. PR #619 covers Result propagation from a checked operation. The existing `AsyncResourceTypedOutcomeTests` verify explicit early return in ordinary functions. The ownership decision, async, interface and default-method prerequisites are merged. [#45](https://github.com/gajo357/dsharplang/issues/45) [#619](https://github.com/gajo357/dsharplang/pull/619) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44)

1. In `src/DSharp.Compiler/Compiler.cs`, extend the existing owned-operation proof for a conditional statement whose one branch immediately returns proven immutable handler data and whose continuing branch is empty Unit. Require a proven condition and the existing required operation on the continuing path. Keep return typing and the existing `using` lowering.
2. Add `tests/features/ActorOwnedEarlyReturnTests.cs` and update implementation status. Execute generated handlers for both conditional branch positions, verifying that an early typed return still releases, a release fault supersedes it, and only the continuing path can execute the resource operation and Invoke. Reject impure conditions or return values, a live actor call, an escaping handle, and a continuing path without an owned operation.
3. Run exact landed and candidate CLI checks, focused generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK 11.0.100. Compare guarded test identities, repeat the added test three times, and attempt trusted exact-base verification and a real failure and recovery pilot.

| #45 requirement | Planned evidence |
| --- | --- |
| Ordinary awaits before an actor wait | A continuing path awaits a direct owned operation, releases, and reaches one Invoke. |
| Early return and release precedence | Either early-return branch skips the later operation and Invoke. A throwing release supersedes the early typed result. |
| Ownership and immutable data | Reject an unrelated condition, arbitrary return effects, an escaping handle, a live Invoke and a scope without a required owned operation on its continuing path. |

Production provider binding still requires checked host metadata. The obsolete fixture migration is tracked in #240. [#240](https://github.com/gajo357/dsharplang/issues/240)

### Owned early-return verification

- The landed CLI rejected both conditional branch forms with `DS2047`. The candidate accepted the same source for each form, and the focused generated test passed.
- In both generated handlers the early typed return left Invoke unused and skipped a later operation that would divide by zero. A throwing release replaced the typed return. The continuing path normally sent the owned result to one Invoke. Operation and release faults prevented Invoke, and when both failed the release fault surfaced.
- Five rejected forms kept their expected diagnostics for an arbitrary condition, an arbitrary return expression, an escaping handle, a live actor call, and a continuing path without an owned operation.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207, retaining all earlier identities.
- Standalone compiler verification passed 18 baseline and 530 feature cases in guarded partitions of 299 and 231, retaining all 529 earlier feature identities. The new test passed three additional runs and cleaned up its fixture directories.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Use immutable results from nested owned scopes before Invoke

Base `29585a606f261bc2c9eec0e4d7811fa9971c37f6` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary awaits legal within a resource lifetime and requires every live scope to finish before an actor wait. [#512](https://github.com/gajo357/dsharplang/pull/512) verifies nested asynchronous release, and [#618](https://github.com/gajo357/dsharplang/pull/618) verifies separate completed Unit scopes before Invoke. The landed CLI rejects with DS2047 when a nested braced scope binds an immutable result between two ordinary operations on an outer resource. The ownership, async, interface and default-method prerequisites [#17](https://github.com/gajo357/dsharplang/issues/17), [#41](https://github.com/gajo357/dsharplang/issues/41), [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the completed owned-scope proof for a nested initializer in an immutable local inside an outer owned scope. The nested scope receives the already-proven immutable data and must prove operations on its own receiver. The outer proof still requires an operation on the outer resource. Preserve the existing acquisition, immediate-await, data and live actor-wait checks.
2. Add `tests/features/NestedCompletedOwnedScopeTests.cs` and update implementation status. In generated execution, the inner acquisition consumes a result from the outer receiver, then the inner result feeds another awaited outer operation and one Invoke.

| #45 requirement | Planned evidence |
| --- | --- |
| Keep ordinary awaited operations legal | The completed inner scope returns immutable data to its outer scope, which releases before one Invoke. |
| Prevent escape and unproven effects | Reject a different receiver inside the nested body, an unproven acquisition argument, an escaped nested handle, a live Invoke, and a nested operation used as the only evidence for the outer scope. |
| Preserve cleanup and fault precedence | Fault each acquired scope. Distinct exception types demonstrate inner release before a later outer operation and the outer release taking precedence when both releases fail. |

Run the same source through the exact landed and candidate CLIs, execute the generated test and repeat it three further times. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Preserve prior guarded identities and attempt isolated runtime verification and its failure and recovery pilot.

Production provider binding, transaction classification and #240 fixture migration remain open.

### Nested owned scope verification

- The exact landed CLI returned `DS2047` for the fixture, and the candidate CLI accepted the same bytes. In generated execution, an outer read seeded the inner resource. The inner read returned immutable data to the next outer operation, and one Invoke received the computed value `7`.
- Five invalid forms produced the expected diagnostics. They covered the wrong resource receiver, an unproven acquisition argument, an escaping handle, a live actor invocation and an outer scope whose only operation belonged to the inner resource.
- All six generated fault paths withheld Invoke. An inner release fault surfaced even when a later outer operation would also fault. When both releases failed, the outer release fault superseded the inner fault.
- Standalone compiler verification passed 18 baseline and 529 feature cases in guarded partitions of 298 and 231, retaining all 528 prior feature identities. The new generated test passed three additional runs and left no fixture directory behind.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation tests passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot evidence remain required.

## Propagate an owned operation's typed error before actor Invoke

Base `f9f03d82a49df8e9d87066a9f4f8ef1f9fc620e5` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) requires ordinary resource awaits to remain legal and cleanup to precede an actor wait, including when a typed error leaves the scope. The exact landed CLI reports DS2047 for a method on the current resource whose awaited `Result` is propagated before a later operation and Invoke. The [ownership decision](https://github.com/gajo357/dsharplang/issues/17), [async support](https://github.com/gajo357/dsharplang/issues/41), [interfaces](https://github.com/gajo357/dsharplang/issues/43) and [defaults](https://github.com/gajo357/dsharplang/issues/44) are merged. [#618](https://github.com/gajo357/dsharplang/pull/618) checks completed owned operations before Invoke. The existing scoped Result tests cover factory errors before acquisition and error propagation in ordinary functions.

1. In `src/DSharp.Compiler/Compiler.cs`, let the existing proof for direct owned operations recognize a checked `?` over a direct synchronous or immediately awaited Result operation on the same handle. Require immutable Result data, existing checked arguments and the current scope proof. Reuse binder checks for the exact enclosing error type and existing lowering for cleanup and early exit.
2. Add `tests/features/ActorOwnedOperationResultTests.cs`. Execute a generated handler using the successful value in a later operation before one Invoke. A typed rejection must preserve its error after release and skip the next operation and Invoke. A throwing release must supersede the typed error. Assert diagnostics for unrelated propagation, mismatched error type, deferred calls and Invoke while the resource is live. Update the implementation status.
3. Compare landed and candidate CLI checks. Run focused generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded test identities and repeat the new test three times. Attempt trusted exact-base and proposed verification and a genuine failure and recovery pilot.

| #45 requirement | Planned evidence |
| --- | --- |
| Ordinary awaited operations within ownership | A checked Result supplies its successful immutable value to a second awaited operation before a completed scope allows Invoke. |
| No live handle, deferred call or arbitrary effect at the actor boundary | Diagnose a live Invoke, unrelated propagation, deferred use and incompatible error type. |
| Typed failure and cleanup precedence | Error skips the later operation and Invoke, and release failure supersedes that Error. |

Production provider binding still requires checked host metadata. [#240](https://github.com/gajo357/dsharplang/issues/240) owns migration of obsolete service fixtures. This change uses the existing compiler, runtime result representation and source syntax.

### Typed operation verification

- The exact landed CLI rejected both synchronous and immediately awaited operation fixtures with DS2047. The candidate accepted both, and the focused generated test passed.
- In generated execution, a successful owned value fed the next operation and reached one Invoke. A typed `Error` skipped the later operation and Invoke, including when the skipped operation would divide by zero. A throwing release superseded the typed error and the operation fault. A release fault also stopped Invoke after successful operations. All five negative forms produced the expected diagnostic.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207, with all prior identities retained.
- Standalone compiler verification passed 18 baseline and 528 feature cases in guarded partitions of 298 and 230. It retained all 527 prior feature identities. The new test passed three additional runs and cleaned up its temporary directories.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Finish standalone Unit resource scopes before Invoke

Base `d72966af3cba6a560bc81cc6a6124b281976d552` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary scoped resource operations legal before an actor wait. [#282](https://github.com/gajo357/dsharplang/pull/282) defines the active-scope rejection, and [#421](https://github.com/gajo357/dsharplang/pull/421) permits Unit operations inside a value-producing owned scope. The landed compiler rejects a standalone braced Unit scope with DS2047 even when it performs a direct awaited operation and finishes before Invoke. The lifetime, async, interface and default-method prerequisites [#17](https://github.com/gajo357/dsharplang/issues/17), [#41](https://github.com/gajo357/dsharplang/issues/41), [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a braced `using` statement in the existing direct-Invoke handler form. Apply the existing completed owned-scope proof to its bound Unit expression. Keep proof of a scoped operation, immutable arguments, immediate awaiting, and closed scopes before Invoke. Other statement forms and Invoke messages retain their existing checks.
2. Add `tests/features/CompletedOwnedUnitScopeTests.cs` and update the implementation status. Use generated execution and an observing dispatcher to verify two independent scopes in source order and a single Invoke. Preserve the existing release and fault semantics.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary awaited operations | Two braced Unit scopes complete without dummy bindings, then the unchanged immutable message reaches one directly awaited Invoke. |
| Reject live handles and unproven effects | Reject an active scope across Invoke, an unrelated effect, an empty scope, and deferred resource work. |
| Preserve fault and release precedence | An operation or either scope's asynchronous release fault stops Invoke. When the first release and a later operation could both fail, the first release fault wins. |

Check the same source with the base and candidate CLIs. Execute the focused generated test three additional times. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Preserve prior guarded test identities and attempt the isolated runtime verification and failure and recovery pilot.

Production transaction classification, provider binding and #240 fixture migration still require their respective dependencies.

### Standalone Unit scope verification

- The exact landed CLI rejected the two-scope fixture with `DS2047`. The candidate CLI accepted the same source. Generated execution completed the two scopes, passed the original immutable request to one Invoke, and waited for the dispatcher's result.
- The compiler rejected a standalone unrelated call, an unrelated operation inside the scope, an empty scope, a deferred resource call and two forms of Invoke inside a live scope. Generated faults in either operation or release prevented Invoke. Release faults took precedence over an operation fault, and the first-scope release fault surfaced when a later operation would also fault.
- Standalone compiler verification passed 18 baseline and 527 feature cases in guarded partitions of 297 and 230. All 526 prior feature identities remained. The new generated test passed three additional runs and cleaned up its disposable directories.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207, retaining all prior test identities.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation tests passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot outcomes remain required.

## Dependent reads through branch-local owned results

Base `2fba67f2cdd92b3b381a4e08e90b89dea7b22e10` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary scoped awaits legal before a later actor wait. [#577](https://github.com/gajo357/dsharplang/pull/577) permits binding a selected read in the surrounding scope. [#580](https://github.com/gajo357/dsharplang/pull/580) permits ordered Unit operations inside a selection branch. The exact landed CLI rejects with DS2047 when a branch needs a read result to choose and parameterize a later operation on the same handle. The lifetime, async, interface and default method prerequisites from [#17](https://github.com/gajo357/dsharplang/issues/17), [#41](https://github.com/gajo357/dsharplang/issues/41), [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, allow an ordered immutable branch-local binding only when its initializer is a direct checked operation on the same owned receiver. Add the binding to that branch's proof after the operation is validated. Use the extended data in later operations and selectors within the branch. Keep ordinary await, cleanup, all-path and actor-wait obligations, and keep unrelated branch declarations rejected.
2. Add `tests/features/BranchLocalOwnedReadTests.cs` and update the implementation status. Run generated paths in which a branch-local awaited read controls a nested selection and supplies an argument to a later read. Cover lexical isolation and ordering.
3. Run baseline and candidate CLI checks, focused compiler tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` in byte-verified archives using SDK `11.0.100`. Verify the previous test identities and keep the trusted verifier unchanged.

| #45 requirement | Planned evidence |
| --- | --- |
| Permit ordinary dependent awaited operations | Execute sibling branches and a nested selection using their branch-local read results before a single Invoke. |
| Keep handles scoped and reject live waits | Reject unrelated or deferred initializers, a different owned receiver, escaped handles, invalid lexical references and live actor calls. |
| Preserve cleanup and order | Verify that faults in the initializer, later read and cleanup stop Invoke. Verify cleanup-fault precedence. |

Production transaction classification and service fixture migration remain outside this compiler slice.

### Branch-local read verification

The landed CLI rejected the exact fixture with DS2047 and the candidate CLI accepted it. All six focused tests passed. The generated host executed both sibling branches and both nested match paths, and verified one Invoke with each dependent result. Initializer and later-read faults prevented Invoke, and cleanup failure superseded a read fault. Seven rejected forms retained their DS2047, DS2041 or DS2007 diagnostics.

Standalone compiler verification passed 18 baseline and 525 feature cases in partitions of 295 and 230. All 542 previous identities and one new focused identity were verified. Standalone runtime verification passed two baseline and 428 feature cases with every prior identity retained. Both suites reported zero skips.

Bootstrap, whitespace checks and documentation validation for 259 files and 643 local links passed. The local trusted verifier passed all 130 automation checks and locked restore. Microsoft Container Registry returned `Forbidden` for the pinned image configuration before the local isolated compiler ran. The draft uses the existing hosted verifier.

## Ordered operations inside owned selection branches

This slice starts at `0f5285dcf47a9708ee75291f6a89b56eb79e45cc` on `main`. The exact landed CLI reports DS2047 for two safe forms: a selected branch with an awaited Unit operation before its read, and a Unit selection whose branches each perform an owned operation before yielding `()`. [#576](https://github.com/gajo357/dsharplang/pull/576) checks nested selectors, and [#579](https://github.com/gajo357/dsharplang/pull/579) distinguishes optional Unit actions from an operation that is guaranteed before Invoke. Lifetime [#17](https://github.com/gajo357/dsharplang/issues/17), async [#41](https://github.com/gajo357/dsharplang/issues/41), and ordinary interfaces and defaults [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, admit ordered, direct Unit operation statements on the same owned handle before a previously supported branch result. Prove whether any or every complete conditional or match path performs an operation. A required branch statement counts even when the Unit result is empty. Keep immutable arguments, immediate awaits, pure selectors and lexical arm bindings. Continue rejecting branch locals, unrelated statements, different receivers and actor waits inside the scope.
2. Add `tests/features/OwnedBranchOperationTests.cs` and update implementation status. Execute branch statements followed by a nested selected read, and a Unit selection followed by an immutable value when both paths complete an owned operation. Verify branch order, skipped operations, failures and cleanup precedence. Diagnose a path with no owned operation when the scope has no other required operation, along with unrelated effects, branch locals and invalid owner use or awaits.
3. Run baseline and candidate CLI checks, focused compiler features, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` in byte-verified external archives on SDK `11.0.100`. Preserve trusted checks and compare prior test identities.

Production transaction classification and service fixture migration remain open under #45.

### Owned branch operations verification

The landed CLI rejected both fixtures with DS2047. The candidate CLI accepted both unchanged. All five focused tests passed. The new generated host executed three value-selection paths and both Unit paths, skipped unselected operations, and invoked the worker once per success. Seven diagnostic cases and the operation-order, failure and cleanup-precedence assertions passed.

Standalone compiler verification passed 18 baseline and 524 feature cases across the 294-case and 230-case partitions, with zero skips. All 541 prior identities were retained, and the one addition matched the focused branch-operation test.

Standalone runtime verification passed two baseline and 428 feature cases in the 290-case and 138-case partitions. All prior runtime feature identities were retained with zero skips.

Bootstrap passed. The trusted verifier passed documentation validation for 259 files and 643 local links and all 130 automation checks. The pinned Microsoft Container Registry image configuration returned `Forbidden` before local isolated execution. The hosted workflow provides isolated verification.

## Optional Unit operations before a required owned read

Base `0c82fab53593c24359bab3eed3726025cc3614bb` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) keeps ordinary awaited resource operations legal before an actor wait. [#578](https://github.com/gajo357/dsharplang/pull/578) supports Unit statements whose selected branches all perform an operation on the same owned receiver. The landed CLI reports DS2047 for an ordinary optional operation with an omitted else branch followed by a required read of that receiver. The [lifetime](https://github.com/gajo357/dsharplang/issues/17), [async](https://github.com/gajo357/dsharplang/issues/41), [interface](https://github.com/gajo357/dsharplang/issues/43) and [default method](https://github.com/gajo357/dsharplang/issues/44) prerequisites are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, let a checked Unit selection used as a statement contain empty Unit branches when another checked operation still guarantees an owned operation in the scope. Reuse the existing recursive selector, pure condition/scrutinee and guard rules, same receiver and immutable argument checks. Distinguish a selection with at least one real operation from one that has an operation on every branch, and keep the existing initializer and final-result rules.
2. Add `tests/features/OptionalOwnedUnitTests.cs` and update the implementation status. Execute an omitted else branch and an exhaustive match with a Unit fallback, followed by a required read. The generated host verifies invocation and cleanup ordering.
3. In byte-verified archives using SDK `11.0.100`, run baseline and candidate CLI checks, focused compiler tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check`. Preserve the prior test identities and trusted verifier.

| #45 requirement | Planned evidence |
| --- | --- |
| Keep ordinary awaited operations legal | Execute both active and skipped Unit branches before the required read and a single Invoke, including combinations with invalid inputs in skipped branches. |
| Reject unrelated effects and live owned handles across actor waits | Reject unrelated calls, a different receiver, deferred resource operations and a live actor wait. Reject an all-empty selection and a scope with only optional operations. |
| Preserve cleanup semantics | Verify a selected operation fault, required-read fault and cleanup fault stop dispatch. Verify cleanup supersedes an earlier in-scope fault. |

Production transaction classification and the separate service fixture migration remain outside this slice.

### Optional Unit verification

The landed CLI rejected the exact fixture with DS2047 and the candidate CLI accepted it. The five focused cases passed. The generated host executed all four combinations of active and skipped operations. Separate faults prove each optional operation runs before the required read when selected. Read and cleanup faults stop Invoke, and cleanup failure supersedes an earlier optional-operation fault. Seven rejected forms retain DS2047 or DS2041, including a scope with only optional operations and an all-empty selection.

Standalone compiler verification passed 18 baseline and 523 feature cases in partitions of 294 and 229. All 540 existing identities and one new focused identity were verified. Standalone runtime verification passed two baseline and 428 feature cases with every prior identity retained. Both suites reported zero skips.

Bootstrap, whitespace checks and documentation validation for 259 files and 643 local links passed. The local trusted verifier passed all 130 automation checks and reached locked restore. Microsoft Container Registry returned `Forbidden` for the pinned image configuration before isolated compiler execution. The draft runs the unchanged hosted verifier.

## Selected Unit operations before a later owned read

This slice starts at `8b6f8c3f1f73c65294b6f812baeaaea66358320d` on `main`. The exact landed CLI reports DS2047 for a Unit-valued statement whose conditional and exhaustive match choose direct, awaited operations on the same owned handle. [#421](https://github.com/gajo357/dsharplang/pull/421) established direct Unit resource statements. [#576](https://github.com/gajo357/dsharplang/pull/576) established composed selections, and [#577](https://github.com/gajo357/dsharplang/pull/577) reused the same check for immutable owned locals. Lifetime [#17](https://github.com/gajo357/dsharplang/issues/17), async [#41](https://github.com/gajo357/dsharplang/issues/41), and interface behavior [#43](https://github.com/gajo357/dsharplang/issues/43) and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing owned-operation selector check to a Unit-valued expression statement. Every leaf must be a direct operation on the original owned receiver, with immediate await for async calls and proven immutable arguments. Preserve binder Unit typing, statement-free selector branches, and the completed-scope boundary before Invoke.
2. Add `tests/features/SelectedOwnedUnitTests.cs`. Execute the selected Unit operations, a later owned read, asynchronous cleanup and one Invoke in a generated host. Exercise unselected branches, selected operation failure, later read failure and cleanup precedence. Reject impure selectors, unrelated effects, a different owner, deferred calls, non-Unit statements and a live actor wait. Update the implementation status.
3. In byte-verified external archives, run the baseline and candidate CLI checks, focused owned-operation tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` with SDK `11.0.100`. Preserve prior identities and trusted verification.

Production transaction classification and the separately tracked service fixture migration remain open under #45.

### Selected Unit operation verification

The landed CLI rejected the exact source with DS2047. The candidate CLI accepted it. All four focused tests passed, including generated execution of three selected Unit branches, their later reads and a single Invoke per success. Six diagnostic cases and all operation, read and cleanup failure assertions passed.

Standalone compiler verification passed 18 baseline and 522 feature cases in the 294-case and 228-case partitions with zero skips. All 539 prior identities were retained. The single addition matched the focused selected Unit case.

Standalone runtime verification passed two baseline and 428 feature cases in the 290-case and 138-case partitions. All prior runtime feature identities were retained with zero skips.

Bootstrap passed. The trusted verifier passed documentation validation for 259 files and 643 local links and all 130 automation checks. The pinned Microsoft Container Registry image configuration failed to download with `Forbidden` before local isolated execution. Hosted checks provide isolated verification.

## Sequential reads after a selected owned read

Base `65246f0adc34701da63d3ede5ab5d4dde558b940` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) requires ordinary awaited operations to remain legal before an actor wait. [#420](https://github.com/gajo357/dsharplang/pull/420) established sequential reads with immutable local results, and [#576](https://github.com/gajo357/dsharplang/pull/576) landed checked if and match selections at the end of completed owned scopes. The exact base reports DS2047 when a local inside the same scope binds a selected read and its immutable result is used as the argument of a later awaited read. The applicable [lifetime](https://github.com/gajo357/dsharplang/issues/17), [async](https://github.com/gajo357/dsharplang/issues/41) and [interface/default](https://github.com/gajo357/dsharplang/issues/44) prerequisites are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing owned-read selection check when an immutable local binds its result inside a completed owned scope. Add the result to the proven scope only after all leaves pass the same receiver, immediate-await, immutable-argument and statement-free branch checks. Keep direct Unit statement rules and actor wait boundaries.
2. Add a feature in `tests/features/SelectedOwnedLocalTests.cs` and update the implementation status. Test the full source through a generated host with a recording dispatcher.
3. In byte-verified external archives, run the baseline and candidate CLI checks, the focused owned-read compiler features, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` with SDK `11.0.100`. Preserve prior test identities and the trusted verifier.

| #45 requirement | Planned evidence |
| --- | --- |
| Keep ordinary awaited resource operations legal | Execute different if/match choices whose values drive the next awaited read before a single Invoke. Unselected operations have invalid inputs. |
| Prevent live owned handles crossing an actor wait | Reject a branch with a different receiver, deferred operation, unrelated effect or live Invoke. |
| Preserve cleanup semantics | Verify failures in the selected read, the later read, and cleanup prevent dispatch. Exercise cleanup-fault precedence. |

Production transaction classification and service fixture migration require their respective provider and replacement work. This scope uses the existing compiler and does not add a runtime or source API.

### Sequential selected-read verification

The landed CLI rejected the exact fixture with DS2047. The candidate CLI accepted it. All five focused tests passed. The generated host executed three selections, each feeding a second read and one Invoke. Five invalid forms retained the DS2047 or DS2041 diagnostics. A fault in either read or cleanup prevented dispatch, and a cleanup exception superseded the second read's fault.

Standalone compiler verification passed 18 baseline and 521 feature cases across the 294 and 227 feature partitions. All 538 prior identities were retained, and the only added identity matched the new focused case. Standalone runtime verification passed two baseline and 428 feature cases with every prior identity retained. Both suites reported zero skips.

Bootstrap and documentation validation passed for 259 files and 643 local links. All 130 automation checks passed. The local trusted verifier reached locked compiler restore, then Microsoft Container Registry returned `Forbidden` when pulling the pinned image configuration, before isolated compiler execution. The draft runs the unchanged hosted verifier.

## Composed selections in a completed owned scope

This slice starts at `968ac130b3e1c98b3510a773199c9de95b2f3511` on `main`. The exact landed CLI reports DS2047 when a final owned-scope conditional contains an exhaustive match whose guarded arm contains a second conditional, even though every leaf immediately awaits a read on the same handle. The merged [conditional](https://github.com/gajo357/dsharplang/pull/570) and [exhaustive match](https://github.com/gajo357/dsharplang/pull/575) slices cover each selector individually. Lifetime [#17](https://github.com/gajo357/dsharplang/issues/17), async [#41](https://github.com/gajo357/dsharplang/issues/41), interface behavior [#43](https://github.com/gajo357/dsharplang/issues/43) and defaults [#44](https://github.com/gajo357/dsharplang/issues/44) are merged.

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing final conditional and match checks recursively. Keep pure selector expressions and lexical match bindings. Require every leaf to be a direct operation on the same owned receiver with proven immutable arguments. Preserve the existing statement-free branch rule, direct-await check, scope completion and cleanup semantics.
2. Add `tests/features/NestedOwnedSelectionTests.cs`. Check four results in one generated host, prove that unselected operations with invalid arguments stay unevaluated, and verify that read and cleanup faults prevent Invoke. Add diagnostics for an impure nested condition, arbitrary call, different receiver, extra branch statements, live actor wait and non-exhaustive match. Update the implementation status with this tested boundary.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused owned-selection tests, the matching baseline and candidate CLI checks, and `git diff --check` in byte-verified archives using SDK `11.0.100`. Validate prior test identities and preserve the trusted verifier.

The nested selection still completes the owned scope before actor invocation. Production transaction classification and the separately tracked service fixture migration remain open under #45.

### Composed selection verification

The landed CLI rejected the exact nested example with DS2047. The candidate CLI accepted it. The three focused owned-selection tests passed, including the new generated-host test. Its four branches completed the expected read and made one Invoke, and all six diagnostic cases and the read and cleanup failure assertions passed.

Standalone compiler verification passed 18 baseline and 520 feature cases in the 294-case and 226-case partitions with zero skips. All 537 prior identities were retained. The single new identity matched the focused nested selection case.

Standalone runtime verification passed two baseline and 428 feature cases across the 290-case and 138-case partitions. All prior runtime feature identities were retained with zero skips.

Bootstrap passed. The trusted verifier passed documentation checks for 259 files and 643 local links and all 130 automation checks. The pinned Microsoft Container Registry image configuration failed to download with `Forbidden` before local isolated execution. Hosted checks provide isolated verification.

## Match within a completed owned scope before Invoke

This slice starts at `492ee621fe77f89f18de6687ede79a32858c78f5` on `main`. The exact tree rejects a final exhaustive match that selects an awaited operation on the same owned receiver with DS2047. [#45](https://github.com/gajo357/dsharplang/issues/45) requires ordinary scoped awaits to remain legal before a later actor wait. Adopted ownership and cleanup [#17](https://github.com/gajo357/dsharplang/issues/17), async [#41](https://github.com/gajo357/dsharplang/issues/41), existing interface/service [#43](https://github.com/gajo357/dsharplang/issues/43) and defaults [#44](https://github.com/gajo357/dsharplang/issues/44) are merged. The existing checked pure match rule and [conditional read slice](https://github.com/gajo357/dsharplang/pull/570) provide the data and completed-scope checks. No active PR or branch owns this slice.

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the checked pure data match rules for the scrutinee, arm patterns and guards. Accept a final match in a completed owned `using` scope only when every arm directly calls an operation on that same local handle and uses proven immutable arguments, including arm bindings. Preserve immediate-await and live-scope actor-call rejection, compiler emission and cleanup.
2. Add `tests/features/MatchedOwnedReadTests.cs`. Execute selected literal and guarded arms and the fallback in generated code. Use the exact resource result and selected failure to verify that unselected operations have no effects. Check that read and cleanup failures prevent Invoke, including cleanup precedence. Reject arbitrary scrutinee or guard calls, arbitrary arm bodies, deferred reads and a live actor wait. Update `docs/features/DSharp_Implementation_Status.md` with the tested boundary.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused match and owned-scope features, and `git diff --check` in byte-verified external archives using SDK `11.0.100`. Preserve prior test identities and trusted checks.

The receiver and wait rejections cover the #45 ownership criterion. Generated operations and failure tests cover ordinary awaits, release, cleanup precedence and positive/negative compiler evidence. Runtime transaction classification, production binding and #240 fixture migration remain pending. This slice leaves #45 open.

### Matched read verification

The exact starting tree rejected the owned-match form with DS2047 through the CLI. The candidate CLI accepted the same input. The candidate compiler executed all three arm selections in a generated host. The focused group passed six tests, including the new seven diagnostic cases and the existing conditional, pure match, actor resource, sequential read and Unit operation coverage.

Standalone compiler verification passed 18 baseline and 519 feature cases in the 294-case and 225-case partitions. The baseline identities and all 518 prior feature identities were retained. The only new identity was the focused owned-match feature. No cases were skipped.

Standalone runtime verification passed two baseline and 428 feature cases in the 290-case and 138-case partitions, retaining all 428 prior runtime feature identities. No cases were skipped.

Bootstrap passed. The full verifier passed documentation validation for 259 files and 643 local links and all 130 automation checks. The pinned Microsoft Container Registry image pull returned `Forbidden` before local isolated execution. Hosted isolated checks and pilots run on the draft.

## Conditional owned reads before actor Invoke

Base `6915afefd5714a7257f46ecd7bfd9fb03539e438` on `main`. [#45](https://github.com/gajo357/dsharplang/issues/45) requires ordinary awaited operations to remain legal while an owned scope finishes before an actor wait. The exact base rejects a conditional result in that scope with DS2047 even when its condition reads immutable request data and either branch directly awaits an operation on the same owned receiver. The earlier completed-scope rules landed in [#419](https://github.com/gajo357/dsharplang/pull/419), [#420](https://github.com/gajo357/dsharplang/pull/420), and [#421](https://github.com/gajo357/dsharplang/pull/421). The approved ownership and async prerequisites [#17](https://github.com/gajo357/dsharplang/issues/17), [#41](https://github.com/gajo357/dsharplang/issues/41), [#43](https://github.com/gajo357/dsharplang/issues/43), and [#44](https://github.com/gajo357/dsharplang/issues/44) are merged. The two historical #45 branches belong to prior merged slices.

1. In `src/DSharp.Compiler/Compiler.cs`, extend the completed owned-scope check for its final conditional expression. Require a proven pure condition and one direct operation on the same owned receiver in each statement-free branch. Use the existing direct operation, immutable argument, immediate awaiting, and completed-scope checks. Keep arbitrary calls, branch statements, escaped handles and actor operations within live scopes rejected.
2. Add a generated-host test in `tests/features/ConditionalOwnedReadTests.cs`. Both selections must produce the expected immutable value while skipping the other operation. Selected operation faults and asynchronous cleanup faults must prevent dispatch. Check the established cleanup-fault precedence. Add diagnostic assertions for conditions containing unproven calls, arbitrary branch calls, extra statements, handle escapes and an actor wait in a branch. Update `docs/features/DSharp_Implementation_Status.md`.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused `ConditionalOwnedReadTests`, and `git diff --check`. Use byte-verified external Git archives and the pinned SDK `11.0.100` for all builds. The candidate is a compiler-only behavior change with an additive feature test. The RuntimeStore, project setup and old fixtures are outside this slice.

| #45 requirement | Planned evidence |
| --- | --- |
| Keep ordinary awaits legal before a later actor call | Generated host chooses either owned operation and dispatches the resulting immutable value once. |
| Keep a scoped handle receiver-only and forbid live-scope actor waits | Exact source diagnostics for an attempted handle escape or Invoke, and rejections for effects outside the approved branch shape. |
| Preserve asynchronous release and failure precedence | The generated host observes selected operation and release failures before any dispatcher call, with release failure winning when both fail. |

There is no new syntax or provider decision. Actor-bound provider integration and service-fixture migration remain pending and this slice leaves #45 open. No other active PR owns these files.

### Conditional owned-read verification

- Exact `main` reproduced DS2047 before the change. The generated-host feature and three existing owned-resource/actor groups passed together after the locked solution build. Tests cover both conditional branches, five rejected forms, selected read and release faults, and release-fault precedence. The live-scope Invoke case retains the existing DS2047 scoped-entry diagnostic. The prior actor resource group still checks DS2041 for the recognized direct and transitive wait paths.
- Bootstrap and `git diff --check` passed. The full `bash .github/ai/verify.sh "$candidate"` run from the trusted base archive passed documentation checking (259 files and 639 local links) and all 130 automation tests. The pinned Microsoft Container Registry image pull returned `Forbidden` before local isolated tests ran. The draft uses the existing hosted verification and pilots.
- `bash scripts/verify-compiler.sh` passed 18 baseline and 518 feature cases in 293-case and 225-case partitions. All 517 prior feature identities were retained. `bash scripts/verify-runtime.sh` passed two baseline and 416 feature cases across 290-case and 126-case partitions. Neither suite had skipped cases.

The focused feature group ran after `dotnet restore DSharp.slnx --locked-mode` and `dotnet build DSharp.slnx --no-restore --configuration Release` in the candidate archive.

```sh
dotnet test tests/DSharp.Compiler.Tests --no-restore --configuration Release -p:DSharpTestGroup=Features --filter 'FullyQualifiedName~ConditionalOwnedReadTests|FullyQualifiedName~ActorResourceBoundaryTests|FullyQualifiedName~SequentialOwnedReadsBeforeInvokeTests|FullyQualifiedName~OwnedUnitOperationsBeforeInvokeTests' --logger 'trx;LogFileName=conditionals.trx' --results-directory "$reports"
node scripts/check-test-results.mjs "$reports/conditionals.trx"
```

## Async cleanup on typed outcomes, before implementation

Base: `9fc5c92f94a439f3bbd2142aa53c9d460c669b79`. #45 requires awaited
resource cleanup on success, early return and propagated typed failure, with a
cleanup fault replacing the in-flight outcome. Existing tests cover these
outcomes with synchronous cleanup and asynchronous cleanup on faults and
cancellation. Add a separate generated-code feature test with controlled body
and release tasks for async resource cleanup after `Result` propagation and
early return. Check that failure skips following effects, the typed result is
preserved until release completes, success continues once, and a release fault
supersedes the typed outcome. Retain every existing test and compiler behavior.

Change only the new feature test, this plan and implementation status.
Prerequisites #17, #41, #43 and #44 are closed. This evidence does not complete
the #240 fixture migration or claim host/provider integration. No new public
contract is proposed. Run the focused generated-code test, bootstrap, the full
repository verifier, and the compiler verifier; record actual results and require
exact-head hosted trusted checks before readiness.

Verification on this slice:

- The focused generated-code test passed for an asynchronously produced Error,
  successful continuation, an early Error return and release failures replacing
  each typed error. Controlled release tasks demonstrate the suspended outcomes.
- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. The repository
  verifier passed documentation (187 files, 445 links) and all 121 automation
  checks, but the pinned MCR image pull returned `Forbidden`; the local isolated
  compiler/runtime stages did not run. Hosted exact-head trusted checks remain
  required.
- `bash scripts/verify-compiler.sh` passed 18 compiler and 492 feature tests
  (271/221 partitions), retaining all 491 prior feature test identities and
  adding one.

## Nested asynchronous cleanup evidence, before implementation

Base: `45c350cbd3fb8745ee923c401e9f94522f4af44a`. #45 requires every
successful acquisition to be released once, asynchronous release to be awaited,
and the last cleanup failure to supersede an in-flight outcome, following C#
nesting. Existing evidence covers nested synchronous cleanup and individual
asynchronous cleanup. Add generated-code tests with independently controlled
inner and outer release tasks to check reverse ordering, suspension, body
cancellation and faults, competing cleanup faults, and failed inner acquisition.
Add `tests/features/NestedAsyncResourceCleanupTests.cs` and update this plan and
implementation status. Prerequisites #17, #41, #43 and #44 are closed. Keep all
existing assertions and compiler behavior. Do not claim host/provider integration
or complete the separate #240 fixture migration. No public decision is needed for
this evidence slice.

Run the focused generated-code test, bootstrap, the repository verifier, and the
compiler verifier. Record actual results, including any isolated environment
limitation; require exact-head hosted trusted checks before readiness.

Verification on this slice:

- The focused new test and the existing scoped-resource test passed together.
  An initial full run exposed a generated-assembly identity collision with the
  existing test; the new harness received its own assembly name, preserving all
  existing assertions, before rerunning both and the complete compiler check.
- `bash .github/ai/bootstrap.sh` passed with the pinned SDK. The repository
  verifier passed documentation (187 files, 445 links) and all 121 automation
  checks before the harness identity repair, then could not pull its pinned MCR
  image (`Forbidden`); it did not establish local isolated compiler or runtime
  evidence. Hosted exact-head trusted checks remain required.
- On the repaired source, `bash scripts/verify-compiler.sh` exited successfully:
  18 compiler and 491 feature tests passed (270/221 partitions). All 490 prior
  feature test identities were retained and one new identity was added.

## Inline provider factories before actor Invoke, before implementation

Base: `39cd42f68ff0c49ae0c91fb18752b39419c9ed13`. #45 requires immediate
consumption from eligible resource-provider factories, including interface
defaults and typed errors. After #423, actor-local owned scopes accept direct
function factories, but an inline constructed provider's default factory still
fails DS2047 before actor Invoke. Support only a direct method on an inline
constructed non-resource service provider, with immutable construction and call
arguments, returning the exact owned resource or directly propagated owned
Result; support immediately awaited async forms. Existing binder checks for
full application, owned transfer, correct error type and awaiting remain in
force. No local or host-bound provider capability, provider lifetime contract,
new syntax, general side effects, or active-scope actor waits are introduced.

Change only the bounded actor-local admission in `src/DSharp.Compiler/Compiler.cs`;
add a separate feature test and update status and this plan. Prerequisites #41,
#43, #44, #17 and #174 are closed. Exercise generated actors using inline
provider interface defaults for synchronous and awaited async direct and owned
Result factories. Verify business Error and cleanup faults prevent dispatch;
reject resource escape, impure provider/method arguments, unawaited operations,
wrong error types and actor waits within scopes. Preserve all existing tests.
Run bootstrap and full verifier in the checkout, guarded compiler/runtime and
SQLite checks and exact-base isolated compiler attempt; record actual results.
#45 remains open for host provider integration and #240 fixture migration.

Verification on this slice:

- Generated-host and three prior actor/resource focused tests passed. Sync and
  awaited interface-default factories cover direct and owned Result transfers;
  business Error and cleanup faults prevent dispatch. Seven negative cases
  assert ownership, type and actor-boundary diagnostics.
- Bootstrap, documentation 139 files/318 links and all 77 automation checks
  passed in the checkout. Full verification restored but its pinned MCR image
  pull returned `Forbidden` before isolated execution.
- Guarded runtime 2+393 and SQLite 1+56 passed. Compiler baseline 18 and
  complementary identity-checked feature partitions 244+185 passed. Runtime
  and compiler feature reports were 508866, 311625 and 229125 bytes.
- Exact-base isolated compiler restore succeeded; the pinned MCR pull also
  returned `Forbidden` before the container ran. No isolated clean or
  failure-pilot result is claimed; exact-head hosted proof remains required.

## Owned Result factory acquisition before actor Invoke, before implementation

Base: `ad72f42975abc4a33fab04b9a7798222dbc9d892`. #45 explicitly requires
immediate ownership transfer from eligible factories with typed errors. After
#422, a resource-free actor Handle can complete a scope acquired directly from
a checked owned function factory before its final Invoke, but an equivalent
`Result<Resource,E>` factory propagated directly into that scope fails DS2047.
Support only directly propagated owned Result function factories with allowed
immutable arguments, including an immediately awaited async factory. Reuse the
existing binder's direct-transfer and matching error-type checks and the existing
Result propagation semantics; no provider binding, public protocol or new syntax.
Keep live scopes, capability escape, arbitrary effectful locals, unawaited
factories and actor waits inside scopes rejected.

Change only the actor-local admission check in `src/DSharp.Compiler/Compiler.cs`;
add a separate feature test and update status and this plan. Prerequisites #41,
#43, #44 and #17 are closed; #174's owned Result support is merged. Execute
generated actors with synchronous and awaited async factories: success cleans
up before dispatch, factory Error is the unchanged business result without
dispatch or release, and cleanup failure prevents dispatch. Assert negative
diagnostics for error type mismatches, escape, unawaited factories, impure
arguments and actor waits within active scopes. Preserve existing tests. Run
bootstrap and full verifier in checkout, guarded compiler/runtime and SQLite
checks, and exact-base isolated compiler attempt. Record evidence; #45 remains
open for provider integration and #240 migration.

Verification on this slice:

- Generated-host and four prior actor/resource focused tests passed. Sync and
  awaited factories return a successful result after cleanup; a factory Error
  propagates without dispatch, cleanup faults stop dispatch, and six negative
  cases assert exact ownership, type and actor-boundary diagnostics.
- Bootstrap, documentation 139 files/318 links and all 77 automation checks
  passed in the checkout. The full verifier restored but the pinned MCR pull
  returned `Forbidden` before isolated execution.
- Guarded runtime 2+393 and SQLite 1+56 passed. Compiler baseline 18 and
  complementary identity-checked feature partitions 243+185 passed. Runtime
  and compiler feature reports were 508866, 310375 and 229125 bytes.
- Exact-base isolated compiler restore succeeded; the pinned MCR pull also
  returned `Forbidden` before the container ran. No isolated clean or
  failure-pilot result is claimed; exact-head hosted proof remains required.

## Owned factory acquisition before actor Invoke, before implementation

Base: `ba045dbc97e883b42a8bead9bf23c8f7f1af7477`. #45 explicitly requires
preserving immediate consumption by eligible resource factories. Direct
construction is supported in a completed actor-local scope, but the same scope
acquired from an already checked owned factory currently fails DS2047. Support
a fully applied direct function factory returning the exact scoped resource,
with previously allowed immutable data arguments, or its directly awaited async
form. The existing owned-factory and scope binder must still validate ownership,
immediate transfer, and awaiting; preserve all scope, escape, actor-wait, message
purity and arbitrary-effect restrictions. Interface provider factories and
Result-propagating acquisition remain outside this narrow slice; no public
contract or production binding is added.

Change only the actor local admission check in `src/DSharp.Compiler/Compiler.cs`;
add a separate feature test and update status and this plan. Prerequisites #41,
#43, #44 and #17 are closed and #172 is merged. Execute generated actor bodies
for synchronous and awaited async direct factories and cleanup, including an
acquisition fault before dispatcher admission. Reject resource escape, impure
arguments, unawaited factories, and actor waits inside an active scope with
expected diagnostics. Preserve prior tests. Run bootstrap and the full verifier
in the checkout, guarded compiler, runtime and SQLite checks and exact-base
isolated compiler attempt. Record actual evidence; #45 remains open.

Verification on this slice:

- Focused generated-host and existing actor/resource tests passed (5): sync and
  async factory scopes, acquisition and cleanup faults before dispatch, and
  five exact diagnostics for ownership and actor-boundary rejection.
- Bootstrap, documentation 139 files/318 links, and all 77 automation checks
  passed in the checkout. The full verifier restored then could not pull the
  pinned MCR image (`Forbidden`) before isolated execution.
- Guarded runtime 2+393 and SQLite 1+56 passed; compiler baseline 18 and
  complementary identity-checked feature partitions 242+185 passed. Runtime and
  compiler feature report sizes were 508866, 309116 and 229125 bytes.
- The exact-base isolated compiler restore initially failed NU1900 on NuGet
  HTTP 503 and succeeded on recovery; the pinned MCR pull then returned
  `Forbidden` before container execution. No local isolated clean or failure-pilot
  result is claimed; exact-head hosted verification remains required.

## Scoped Unit resource operations before actor Invoke, before implementation

Base: `756280d3131228f7fb5e8622b0fe21f72756eaca`. Issue #45 requires
ordinary awaited resource operations to remain legal while a resource scope
finishes before an actor wait. After #420, a resource-free actor Handle can read
sequential immutable values from a completed owned scope, but a direct Unit
resource operation used as a statement before the final read still fails DS2047.
This blocks ordinary write-like operations followed by reading within one scope.
Permit only direct Unit-valued calls on that scoped resource as statements, with
previously checked immutable arguments, including immediately awaited calls.
Maintain scope cleanup before Invoke and all existing receiver, non-escape,
actor-wait, message purity, and non-Unit-discard rules. Do not permit general
effectful calls, nested resources, control flow, provider binding or new syntax.

Change the bounded actor-local check in `src/DSharp.Compiler/Compiler.cs`;
add a separate feature test, update implementation status and this plan. #41,
#43, #44 and #17 are merged. Execute generated actors with synchronous and
asynchronous Unit operations followed by reads, and faults stopping dispatch;
assert negative diagnostics for non-resource calls, non-Unit discard, escapes,
and actor waits inside scope. Keep existing tests immutable. Run bootstrap and
full verifier in the checkout, guarded compiler/runtime and SQLite checks, and
exact-base isolated compiler; record results. #45 remains open for remaining
provider integration and #240 migration.

Verification on this slice:

- The generated-host feature and four existing actor/resource focused tests
  passed. Synchronous and awaited Unit operation faults prevent dispatcher
  admission; five negative cases assert specific lifetime, typing and boundary
  diagnostics.
- Bootstrap and documentation 139 files/318 links passed; all 77 automation
  checks passed in the checkout. The full verifier then encountered a pinned
  MCR image pull `Forbidden` before isolated execution.
- Guarded runtime 2+393 and SQLite 1+56 passed; compiler baseline 18 and
  complementary identity-checked feature partitions 241+185 passed. Runtime and
  feature report sizes were 508866, 307896 and 229125 bytes.
- Exact-base isolated compiler restore succeeded but its pinned image pull was
  also `Forbidden` before container execution. Hosted exact-head clean and
  failure-pilot evidence is required before readiness.

## Sequential owned reads before actor Invoke, before implementation

Base: `caaa69830d72886314af580df240451125945316`. #45 keeps ordinary
resource operations legal while rejecting resources live across actor waits.
The prior slice permits one resource call in a completed owned scope; a valid
actor Handle that completes two reads in the same scope still fails DS2047.
Permit a bounded sequence of immutable local bindings to direct calls on the
scoped resource, with arguments limited to previously proven immutable data;
then permit a pure immutable result or final direct resource call. The scope and
cleanup must finish before Invoke. Continue to reject actor waits inside the
scope, escaped handles, resource aliases or nested operations, arbitrary effectful
locals, resource operations in messages and unproven control flow. No new syntax,
provider binding, transaction policy, production host or public contract.

Change only the actor local validation in `src/DSharp.Compiler/Compiler.cs`;
add a separate feature test and update implementation status and this plan.
#41, #43, #44 and #17 are closed. Test generated actors with two synchronous
and two immediately awaited resource calls, local-data dependencies and cleanup
faults before dispatcher admission; reject active-scope actor waits, resource
escape, unrelated or nested calls and use-before-definition. Preserve existing
tests. Run bootstrap, full verifier in the checkout, guarded compiler/runtime
and SQLite checks, and exact-base isolated compiler; record actual evidence.
#45 remains open for remaining actor/provider and #240 migration work.

Verification on this slice:

- Focused generated-host test passed for synchronous and immediately awaited
  sequential reads and a cleanup fault before admission. Five negative cases
  assert actor-boundary, lifetime and unbound-local diagnostics; three prior
  actor/resource focused tests passed in the same run.
- Bootstrap and documentation 139 files/318 links passed; all 77 automation
  checks passed in the checkout. The local full verifier then could not pull
  its pinned MCR image (`Forbidden`) before isolated execution.
- Guarded runtime 2+393 and SQLite 1+56 passed. Compiler 18 baseline and
  241+184 feature tests passed in complementary identity-checked partitions.
  Runtime and feature report sizes were 508866, 307896 and 227884 bytes.
- Exact-base isolated compiler restore succeeded but its pinned MCR image pull
  was also `Forbidden` before the container ran. Hosted exact-head clean and
  failure-pilot evidence is required before readiness.

## Closed resource read before actor Invoke, before implementation

Base: `e4685bd0cb311f1f5f053e736f4669cf28138ce1`. #45 requires
owned resources to finish before an actor wait while allowing ordinary resource
operations. Existing ordinary host functions already support a closed `using`
expression before Invoke, but a resource-free actor Handle rejects that same
safe ordering because its pre-Invoke locals must currently be pure expressions.
Permit only a local whose initializer is a complete direct resource `using`
expression: construct the resource from already allowed immutable data, invoke
one of its own methods with allowed data, await it when required, and return
immutable data after the scope finishes. Keep the final Invoke's message pure.
Do not permit live resources across the wait, borrowed actor dependencies,
arbitrary effectful locals, resource/capability escape, helper or closure
dispatch, direct actor calls, or changes to existing tests.

In `src/DSharp.Compiler/Compiler.cs`, narrowly check this bound local form using
the existing lifetime checker; do not broaden general pure-message validation.
Add a separate feature test, update status and record results here. Execute
generated actors through a recording dispatcher: verify the resource value is
passed only after cleanup, and a release fault prevents dispatch. Cover both
sync and async resource operations where supported; reject waits inside active
scopes, resource-valued results and unrelated effectful locals. #41/#43/#44/#17
are closed. #45 stays open for its other actor/provider and #240 migration
work. Run focused and existing actor/resource regressions, bootstrap, full,
guarded compiler and runtime checks, plus exact-base isolated compiler attempt.
Verification on the proposed tree:

- Focused generated-host test passed, including synchronous and asynchronous
  cleanup faults before dispatch and seven rejected unsafe forms; five focused actor/resource tests passed
  before the final expanded fixture.
- Bootstrap and documentation checks passed (139 files, 318 links); 77
  automation checks passed in the checkout. The archive snapshot could not run
  Git-history-dependent automation, so those checks were rerun in the checkout.
- Guarded runtime 2+393 and SQLite 1+56 passed. Guarded compiler baseline 18
  and complementary feature partitions 241+183 passed with identity checks;
  runtime and compiler feature reports were 508866, 307896 and 226637 bytes.
- Full and exact-base isolated compiler verification restored but the pinned MCR
  image pull returned `Forbidden` before container execution. These local
  attempts do not establish isolated clean or failure-pilot evidence; exact-head
  hosted checks remain required before readiness.

Publish one partial draft.

**Base:** `a9fe0b5` (merged #44 / PR #168).
**Issue:** [#45](https://github.com/gajo357/dsharplang/issues/45).
**Status:** The direct-construction slice on PR #169 follows C# `using` semantics, as directed by the maintainer.

## Scope and decisions

The maintainer approved scoped owned resources, then explicitly directed D# to
follow C# cleanup behavior and remove the extra reporting clause. This supersedes
DEC-07's prior rule requiring separate reporting of a secondary cleanup fault for
this feature: if body and cleanup both fail, the cleanup exception is observable,
as with C# `using`. If cleanup succeeds, the original return, typed failure,
exception or cancellation is preserved.

Implement fresh `resource` declarations with `using handle = Resource(args)`
lasting through the remainder of its enclosing lexical block, and
`using handle = Resource(args) { ... }` for an explicit nested scope. Cleanup is
synchronous or awaited according to the declared release operation and runs once
for every successful acquisition. Nested resources release in reverse acquisition
order. Preserve receiver-only handles, immediate awaiting of async resource
operations, capability restrictions, constructor argument evaluation order,
lexical binding and existing source compatibility. No explicit cleanup callback.

The direct-construction slice does not support provider-returned owned tokens or
transfers through `Task` or `Result`; keep #45 open. No general borrowing,
application host, foreign disposable adapters or transaction behavior is claimed.

## Implementation and files

1. Adjust syntax, binder, emitter and multi-file resolver in `src/DSharp.Compiler`
   for declaration and braced forms, safe lexical lifetime and C#-like cleanup.
2. Adjust the still-unmerged scoped-resource feature tests and D# example for the
   explicitly requested change; preserve all unrelated established tests.
3. Update the resource contract and implementation status with precise behavior.

## Acceptance-to-test map

- Braced and enclosing-block scopes: execute both, nested blocks and loops;
  verify acquisition order, no use before binding or after scope, no shadowing,
  and inner-to-outer release including failure while acquiring a later resource.
- Cleanup: test exactly once on normal completion, early return, `Result` `?`,
  typed errors, faults and cancellation. If cleanup also faults, the cleanup
  failure replaces the in-flight outcome; if cleanup succeeds, preserve it.
- Async: use controlled tasks to verify release is awaited, including on
  cancellation; reject unawaited resource operations or escaping tasks.
- Safety: reject handle aliases, arguments, data, return, lambda captures,
  partial applications, direct release and non-fresh resources. Verify source
  paths and cross-module name resolution; compile generated C# with warnings as
  errors. Provider-returned resources remain outside this slice.

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash scripts/verify-compiler.sh`, and
`bash .github/ai/verify.sh`. Check, compile and execute the D# example. Record
actual results; fix any CI failures on the existing PR branch.

### Verification results

- `bash .github/ai/bootstrap.sh` passed.
- `bash scripts/verify-compiler.sh` passed 18 compiler tests and 377 feature
  tests, including generated C# built with warnings as errors for both using
  forms, lifetime boundaries and cleanup precedence.
- The D# example checks, compiles and runs; `Demo.run()` returns 42.
- Independent generated-code probes passed for nested scopes, async cleanup,
  cancellation, generic and nullable results, import resolution and escapes.
- `bash .github/ai/verify.sh` passed documentation and 25 automation tests. Its
  local isolated compiler stage could not download the pinned SDK image because
  the registry returned `Forbidden`; GitHub CI runs that stage.

Commands used SDK 11.0.100 via `/workspace/work/dotnet11`,
`XDG_RUNTIME_DIR=/tmp/dsharp-xdg-verify`,
`DOTNET_CLI_HOME=/tmp/dsharp-dotnet11-home`,
`NUGET_PACKAGES=/tmp/dsharp-dotnet11-packages`, and
`npm_config_cache=/tmp/dsharp-npm-cache` for writable caches.

## Use a released reader's named result as the batch source

Base `76aa9d54520295885e08fa04d1d85acd6e87768a` on `main`. A checked reader can return `Result<List<int>, E>` and its inlined post-release propagation can feed the entire writer batch. Giving the result a name before propagation reports `DS2047` in both direct Invoke and ordinary relay entries. This slice checks the distinct outer batch source and preserves the connection between the reader's original result and the list consumed by the loop. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#693](https://github.com/gajo357/dsharplang/pull/693)

1. In `src/DSharp.Compiler/Compiler.cs`, prove that the first scoped reader completes, its original named result is propagated, and the resulting immutable list is the source of the immediately following checked batch. Share that proof between direct actor code and ordinary relay.
2. Add a generated execution case in `tests/features/BatchWriterReleasedResultTests.cs` and update implementation status. Keep other ownership forms, actor wait rules, production binding, and legacy fixture migration outside this slice. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Release the reader before starting the batch | Compare equivalent inline controls and named forms in both entries. Exercise successful and empty batches, and a reader refusal with a deliberately failing writer acquisition. |
| Preserve cleanup and actor wait ordering | A reader release fault supersedes a pending refusal and skips the batch. Retain writer faults and typed refusal. Successful paths await one Invoke with the original request and exact reply. |
| Keep the list tied to proven ownership | Reject aliases of the Result or list, unrelated Results or loop sources, unchecked final work, a live actor wait and changed relay arguments. |

Run exact base and candidate CLI probes, focused generated execution, three repeats with fixture cleanup, compiler/runtime verification with guarded identity comparison, bootstrap, trusted documentation/automation and whitespace in byte-verified external archives using SDK `11.0.100`. Attempt exact-base runtime isolation and its failure and recovery pilot.

### Named batch source verification

- The landed compiler accepts both inline controls and reports `DS2047` for both named forms. The candidate accepts all four, and both alias probes retain `DS2047`.
- The 25 focused tests include generated direct and relayed batch execution. The new case exercises four successful Invokes, four writer refusals, two reader refusals, fourteen resource fault paths and eight located rejections. An empty list skips a deliberately failing writer, and released reader data feeds the checked loop before the original request and reply are forwarded.
- Standalone compiler verification passes 18 baseline and 597 feature cases across complementary partitions of 346 and 251. The bounded reports retain all 596 prior feature identities. The added case passes three further executions with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links, and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local trusted compiler, exact-base runtime and runtime pilot execution, including the retry with Docker-visible scratch. The source revision tested is `25c080f85caf1f01bfeeed9a9af2a5e084b5d0e7`.

## Propagate a released batch reader result in an actor helper

Base `f8256b1ec358e18d3e386563e3f9ca35cf6fee99` on `main`. A directly awaited same-actor helper can propagate an inline reader result into a checked writer batch before Invoke. Naming the result first reports `DS2047` for a direct reader, a conditional selection, and an exhaustive match. Direct Handle and ordinary relay already use a checked proof for these forms. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#695](https://github.com/gajo357/dsharplang/pull/695)

1. Reuse the checked named batch proof in src/DSharp.Compiler/Compiler.cs before the existing helper prefix analysis. The original named result must feed propagation, and the immediate writer loop must consume the propagated list. The helper still needs the directly awaited call and an eligible Invoke with the original request.
2. Add one generated helper case in tests/features/BatchWriterReleasedResultTests.cs and document the tested behavior. Service fixture migration and production binding remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Complete the owned reader before the helper's writer batch | Compare the inline control and named direct, conditional, and match forms. Generated execution exercises both selected readers and empty batches. |
| Preserve release and typed outcome ordering | Verify typed reader refusal prevents all writers and Invoke, reader release faults take precedence, and continuing paths preserve the original request and exact reply. |
| Preserve the proof boundary | Reject result and list aliases, unrelated sources, actor waits while a handle is live, changed helper inputs and changed same-type Invoke messages. Retain the landed direct and ordinary relay evidence. |

Run exact base and candidate CLI probes, focused generated execution, three repeats with fixture cleanup, standalone compiler and runtime verification with guarded identity comparison, bootstrap, trusted documentation and automation, and whitespace using SDK 11.0.100 from byte-verified external archives. Attempt exact-base runtime isolation and its failure and recovery pilot.

### Named reader batch helper verification

- The exact landed compiler accepts the inline helper control and reports `DS2047` for the named single-reader, conditional, and match forms. The candidate accepts all four. Both alias probes still report `DS2047`.
- The 27 focused tests include the generated helper case with eight successful Invokes, six writer refusals, five reader refusals, 23 resource fault paths, and nine located rejections. Both reader selections complete their checked cleanup before propagation, and continuing paths forward the original request and exact reply.
- Standalone compiler verification passes 18 baseline and 599 feature cases across guarded partitions of 348 and 251. All 598 prior feature identities remain, and the added case passes three further executions with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links, and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local isolated compiler, exact-base runtime, and runtime pilot execution in Docker-visible scratch. The source revision tested is `f3d5aeff4f64505b7dfe458dca3338b3f644fe9b`.

## Guard writer work using released named reader data

Base `f66c9d62ff39201b1b81f2ed7ce9f34598186de1` on `main`. Direct, relayed and helper Invoke can use the list from a released reader's named result. A pure typed return guard that inspects the reader's immutable metadata before the writer loop currently reports `DS2047`. Equivalent inline direct and helper controls already support that early return. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#697](https://github.com/gajo357/dsharplang/pull/697)

1. Reuse the existing pure typed return guard in `src/DSharp.Compiler/Compiler.cs` immediately after the original named result is propagated. Require the following checked loop to read the original materialized list or its immutable record field.
2. Add a generated direct, ordinary relay and same-actor helper case in `tests/features/BatchWriterReleasedResultTests.cs`. Record the executed behavior in the implementation status. Production host binding and service fixture migration remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Release the reader before deciding on writer work | Compare exact landed controls and named guards. Execute a reader-derived refusal with a deliberately failing writer acquisition so neither the writer nor Invoke can run. |
| Preserve outcome ordering and Invoke identity | Check reader typed refusal, cleanup fault precedence, successful empty and nonempty batches, and forwarding of the original request and exact reply. |
| Prove the original result and checked continuation | Reject aliases, unrelated sources, effects and work in the guard's continuing branch, repeated guards, live owned waits and changed relay arguments. |

Run exact base and candidate CLI probes, focused generated execution, three repeats with fixture cleanup, standalone compiler and runtime with guarded identity comparison, bootstrap, trusted documentation and automation, whitespace and exact-base runtime isolation and failure and recovery pilot attempts from byte-verified external archives with SDK `11.0.100`.

### Named reader batch guard verification

- The 22 exact base and candidate CLI probes confirm that the landed compiler accepts the unguarded named forms and the two inline guard controls. The three named guard forms report `DS2047` on the base and pass on the candidate. All six alias probes report `DS2047`.
- The 29 focused tests include the generated guard case with six successful Invokes, six writer refusals, three reader refusals, three guard refusals, 21 resource fault paths, and eight located rejections. An empty batch skips a deliberately failing writer. Reader release faults supersede the typed guard outcome, and continuing paths forward the original request and exact reply.
- Standalone compiler verification passes 18 baseline and 601 feature cases in partitions of 350 and 251. The reports retain all 600 prior feature identities. The added case passes three further runs with fixture cleanup. After the original feature run encountered local generated-build timeouts and was interrupted, the two feature partitions ran with standard shared Roslyn and two processors using the same filters and test deadlines.
- Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained. Bootstrap, whitespace, trusted documentation for 260 files and 683 local links, and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local isolated compiler, exact-base runtime, and runtime pilot execution in Docker-visible scratch. The executed source revision is `3f528faf99b9e2afa01b1c7961197e437cf31157`.

## Propagate the named second reader result in a two-batch helper

Base c1a434cd98debb710948f522226ba178718f9a2a on main. A directly awaited same-actor helper can complete a first reader and writer batch, then propagate a second reader result inline and use its list and guard data. Naming that second result before propagation reports DS2047. The single named batch and two-batch inline controls pass. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#699](https://github.com/gajo357/dsharplang/pull/699)

1. In src/DSharp.Compiler/Compiler.cs, reuse the checked named batch proof for the terminal second batch after a completed first writer loop. Require the second loop to use the original propagated second result and keep the existing helper and Invoke checks.
2. Add one generated helper case in tests/features/BatchWriterReleasedResultTests.cs and record the verified behavior. Production bindings and service fixture migration remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Release the first batch before acquiring the second reader | Compare single and inline two-batch controls with named second propagation. Generate first-reader and first-writer release faults that take precedence over a deliberately failing second acquisition. |
| Preserve second-reader refusal and writer ordering | Check typed reader refusal and release fault precedence, a guard from the second reader's tuple metadata, empty and nonempty second batches, and original request and reply forwarding. |
| Prove independent ownership and continuation | Reject earlier and unrelated list sources, aliases, live actor waits, repeated batch work and changed Invoke or helper arguments. |

Run exact base and candidate CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime, guarded identity comparison, bootstrap, trusted documentation and automation, whitespace, and exact-base isolation and failure and recovery pilot attempts from byte-verified external archives with SDK 11.0.100.

### Named second reader verification

- Ten exact base and candidate CLI probes confirm that both compilers accept the single named and inline second-batch controls. The named second result reports `DS2047` on the base and passes on the candidate. The Result alias and first-list reuse continue to report `DS2047`.
- All 31 focused generated ownership cases pass. The added case covers two successful Invokes with the original request and exact reply, two writer refusals, a second-reader refusal, a reader-derived guard refusal, ten resource fault paths, and eight located rejections. A first-batch release fault prevents a deliberately failing second acquisition. The second reader's release fault takes precedence over its typed result.
- Standalone compiler verification passes 18 baseline and 603 feature cases in partitions of 352 and 251. All 602 prior feature identities remain. The added case passes three further runs with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links, and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local isolated compiler, exact-base runtime, and runtime pilot execution in Docker-visible scratch. The executed source revision is `7ecce3a0c7e3d9441bbfc2ce4eea4e8dfffd75a9`.

## Propagate a named first reader result before a separate second batch

Base `c1158467ff25199bc40def91a4b39367a800ee73` on `main`. A same-actor helper can propagate the original result of a completed first reader, use its immutable tuple to guard and run the writer batch, and then Invoke. Requiring a separate second reader and batch or placing that second batch behind its existing pure condition currently rejects the named first form with `DS2047`. The single named and the inline-first two-batch controls pass. The first batch needs to propagate its own typed refusal before the second acquisition, and each loop needs its own reader's list. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#701](https://github.com/gajo357/dsharplang/pull/701)

1. In `src/DSharp.Compiler/Compiler.cs`, let the named batch proof identify its checked loop boundary. Reuse it as the first part of a directly awaited same-actor helper only if all remaining statements form the existing checked second stage. Preserve the existing full-batch callers, per-stage provenance, resource wait checks and Invoke argument proof.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and document the executed behavior. This compiler slice assumes the existing ownership and cleanup contracts. Production binding and service fixture migration remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Release and propagate the first reader before the second stage | Compare exact main and candidate with single named, inline-first and two named controls. Run required and optional second batches with successful and typed refusal outcomes. Probe first-reader and writer cleanup failures before a deliberately faulty second acquisition. |
| Preserve the second stage's own data and release ordering | Test a skipped optional acquisition, the second reader's typed and guard refusal, an empty second list, checked writer failures, and original request and reply forwarding. |
| Preserve checked provenance and wait limits | Reject a first Result alias, a second-list alias, either loop's unrelated source, work after the checked second stage, an actor wait with a live reader and changed Invoke or helper arguments. |

Run exact base and candidate CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime checks with guarded identity comparison, bootstrap, trusted documentation and automation, whitespace, and exact-base isolation and failure and recovery pilot attempts from byte-verified external archives with SDK `11.0.100`.

### Named first reader verification

- Eighteen CLI probes confirm that the exact base and candidate accept the single named and both inline-first controls. Naming the first reader result before a required or optional second batch reports `DS2047` on the base and passes on the candidate. Both compilers reject the two aliases and unrelated loop sources.
- All 33 focused generated ownership cases pass. The new case covers five continuing Invokes with the original request and exact reply, six writer refusals, eight reader or guard refusals, twenty resource fault executions, and eight located ownership rejections. First-batch refusal and cleanup faults prevent a deliberately failing second acquisition. The optional skip bypasses acquisition and the empty second list bypasses its writers.
- Standalone compiler passes 18 baseline and 605 feature cases in partitions of 354 and 251. All 604 prior feature identities remain, and the added case passes three further runs with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links, and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local isolated compiler, exact-base runtime, and runtime pilot execution in Docker-visible scratch. The executed source revision is `bdb908a63c7c0bebfde6cc1beed81baf31e8ebc8`.

## Propagate each released named reader result before a relayed Invoke

Base `34ab1ecfdc5b2761d831cb9335add0ccad753e0c` on `main`. The verified tree accepts two separately owned batches with inline result propagation and a single batch with named propagation before an ordinary awaited Invoke relay. Using named propagation for both released results in the two-batch form reports DS2047. Each batch must use the immutable list from its own released reader. The first stage can refuse before the second acquisition, and both stages must complete before the relay forwards the original request. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#702](https://github.com/gajo357/dsharplang/pull/702)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing completed named batch proof at both ordered positions in the checked ordinary relay prefix. Each stage receives the Handle parameter and proves its own released result and list source. Require the second stage to end the prefix before applying the ordinary relay call checks.
2. Add generated ownership coverage to `tests/features/BatchWriterReleasedResultTests.cs`. Record the tested scope in `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
|---|---|
| Both released readers supply their own checked writer batches before the relay | Compare the exact base and candidate on inline two-batch, named single-batch and named two-batch controls. Execute the generated two-stage sequences and verify one awaited Invoke with the original request and exact reply. |
| Typed refusals and faults preserve release and acquisition ordering | Induce a first-stage reader or writer refusal and cleanup fault before a deliberately failing second acquisition. Check a second-stage refusal, empty batch and cleanup failure through generated execution. |
| Ownership remains checked across the relay | Require located DS2047 for either Result alias, first-list reuse as the second source, an actor wait inside a live scope, extra work, and a changed relay request. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, and `bash scripts/verify-runtime.sh` from byte-verified archives with SDK 11.0.100. Record exact CLI comparisons, focused generated tests and cleanup, complete compiler and runtime report identities, and actual isolated verification results. Production binding and service fixture migration depend on their separate scopes. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Relayed named batch verification

- Eighteen CLI probes ran on exact `main` and the candidate tree. Both compilers accepted the inline two-batch and named single-batch controls. Named results for both readers reported DS2047 on the base and compiled on the candidate, including the pure guarded form. Result aliases and reusing the first reader's list for the second batch reported DS2047.
- All 34 focused generated ownership cases passed. The new case executes four successful Invokes, six writer refusals, six reader or guard refusals, twenty resource faults and seven located negative checks. First-stage refusal and cleanup faults prevent a deliberately failing second acquisition. After both stages finish, Invoke awaits and forwards the original request and exact reply.
- Standalone compiler verification passed 18 baseline and 606 feature tests in partitions of 355 and 251. The reports retain all 605 prior feature identities. The added case passed three further runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 517 feature tests with all prior identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, 130 trusted automation tests, and `git diff --check` passed. The pinned MCR SDK pull returned Forbidden before local isolated compiler/runtime verification and before the isolated runtime pilot. The draft's hosted checks provide the isolated evidence.

## Propagate two named reader results before direct Invoke

Base `fb412fd36cc9a5c4958e2cd361f439256ea9933e`. Direct Handle accepts one named released reader and two inline released readers with separate writer loops. Naming both original results reports `DS2047` before direct Invoke, including when each result supplies an immutable guard. #703 established the two-batch proof for an ordinary relay. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#703](https://github.com/gajo357/dsharplang/pull/703)

1. Share the existing exact one-or-two named batch proof with the direct Handle validation in `src/DSharp.Compiler/Compiler.cs`. Each loop must use its own reader's original immutable list. Keep the existing single-batch checks for other callers, the direct Invoke argument check, and the relay proof and limits.
2. Add one generated execution regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the observed compiler behavior. Production wiring and legacy service fixture migration remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Complete each reader and writer batch before the next stage | Compare both inline controls and one named control with guarded and unguarded two-named forms. Execute successful direct invocation, empty second lists, and first-batch refusal before a deliberately faulty second acquisition. |
| Preserve await and cleanup ordering | Exercise first- and second-reader refusals and release faults, reader-derived typed guards, checked writer failure, and exact original request and reply forwarding. |
| Keep provenance and waiting limits | Reject result and list aliases, cross-sourced batches, a live actor wait and work beyond the second checked batch. Retain the existing relay coverage. |

Run exact base and candidate CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime with guarded identity comparison, bootstrap, trusted documentation and automation, whitespace, and exact-base isolation and failure and recovery pilot attempts in byte-verified external archives with SDK `11.0.100`.

### Two named reader direct Invoke verification

- Eighteen exact base and candidate CLI probes confirm that both compilers accept the two inline controls and the single named control. Guarded and unguarded two-named batches report `DS2047` on the base and pass on the candidate. Result aliases, a cross-sourced writer list and an actor wait with a live reader still report `DS2047`.
- All 35 focused generated ownership cases pass. The new case covers four continuing Invokes with the original request and exact reply, six writer refusals, six reader or guard refusals, twenty resource fault executions, and seven located rejections. It checks rejection of additional batch work and verifies that first-batch refusal or cleanup failure prevents a deliberately faulty second acquisition.
- Standalone compiler passes 18 baseline and 607 feature cases in partitions of 356 and 251. All 606 prior feature identities remain, and the added case passes three further runs with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links, and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution in Docker-visible scratch. The executed source revision is `7ef7edd7e484068a02e710a1a78fe5d381148869`.

## Compose inline and named reader results across two checked batches

Base `1496130822ed19fc4efdb54cb0951fffe3c96f59` on `main`. Exact-tree CLI probes accept the two inline and two named controls before direct Invoke and an ordinary awaited relay. Either order of mixed propagation reports DS2047. Naming one reader result should preserve which completed reader supplies each immutable list and which cleanup finishes before the next acquisition. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#704](https://github.com/gajo357/dsharplang/pull/704)

1. In `src/DSharp.Compiler/Compiler.cs`, recognize a result propagated immediately from a checked completed reader scope at either position of the two-batch named proof. Use the same guard, loop source and scope proof for each batch. Start each batch with the original allowed data and require its own reader result.
2. Add generated ownership coverage to `tests/features/BatchWriterReleasedResultTests.cs`. Record verified behavior in `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
|---|---|
| Both propagation orders compose before direct and relayed Invoke | Compare exact base and candidate against inline, named and mixed controls. Execute both orders on both Invoke paths with the original request and exact reply. |
| Reader and writer release precede the second acquisition or Invoke | Generate controlled first-stage refusal or cleanup fault with a deliberately failing second acquisition. Exercise second-stage refusal, empty batches and fault precedence. |
| Each writer uses its own released reader's data | Require located DS2047 for aliased results, cross-sourced and aliased lists, an unowned replacement for a reader, a live actor wait and trailing work. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` from byte-verified archives with SDK 11.0.100. Record exact CLI results, generated outcomes and fixture cleanup, full test identities and actual isolated verification. Production binding and fixture migration remain with the sequence's separate implementation tasks. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Mixed batch verification

- Twenty-four CLI probes compared exact `main` and the candidate. Both compilers accepted the four inline and named controls. All four mixed forms reported DS2047 on the base and compiled on the candidate. Both compilers rejected aliases, cross-sourced lists and a replacement without a second owned reader.
- All 36 focused generated ownership cases passed. The new case covers eight successful Invokes, twelve writer refusals, sixteen reader or guard refusals, forty resource faults and eight located rejections. A first-stage refusal or cleanup fault prevents a deliberately failing second acquisition. Both Invoke paths await the original request and forward the exact reply.
- Standalone compiler verification passed 18 baseline and 608 feature tests in partitions of 357 and 251, with all 607 prior feature identities retained. The added case passed three further runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 517 feature tests with all prior identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, all 130 trusted automation tests, and `git diff --check` passed. The pinned MCR SDK pull returned Forbidden before local isolated compiler/runtime verification and the runtime pilot. The draft's hosted checks exercise those paths.

## Guard inline reader batches before an ordinary Invoke relay

Base `346b8df507a0e34565243749e980995ee54fa950` on `main`. An actor can propagate an owned reader result inline after release and run a checked writer loop before an ordinary Invoke relay. The unguarded one- and two-batch forms pass. A pure typed guard using the reader's immutable output before the writer loop currently reports `DS2047` in either stage. The corresponding direct Invoke control and the named reader form already pass. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#705](https://github.com/gajo357/dsharplang/pull/705)

1. In `src/DSharp.Compiler/Compiler.cs`, allow the ordinary relay to use the existing checked batch body for one or two inline reader results. Validate each pure guard and each loop against its own released reader. Preserve the direct Handle's existing message-data check and the original relay request requirements.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record its tested behavior. Keep production wiring and legacy service fixture migration with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Evaluate the guard after its reader releases | Compare exact-base and candidate CLI checks for one guarded batch and guard placements in two batches. Execute first- and second-batch typed outcomes and release failures with deliberately faulty later acquisitions. |
| Preserve checked continuation and forwarding | Verify successful and empty batches and the original request and exact reply. Retain the guarded direct control including a message computed from released data. |
| Keep bounded ownership and relay rules | Reject list aliases, earlier lists, repeated or impure guards, a live actor wait, extra batch work and replaced relay input. Retain the existing unguarded and named checks. |

Run exact base and candidate CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime with guarded identity comparisons, bootstrap, trusted documentation and automation, whitespace, and exact-base isolation and failure and recovery pilot attempts in byte-verified external archives with SDK `11.0.100`.

### Inline reader relay guard verification

- Twenty-four exact base and candidate CLI probes pass their expected outcomes. The four inline guarded relay forms report `DS2047` on exact main and pass on the candidate. Both compilers accept the unguarded and direct controls, including the direct message derived from the released reader. Aliases, earlier list reuse, a live actor wait and extra batch work remain rejected.
- All 37 focused generated ownership cases pass. The new case covers eight continuing Invokes with exact request and reply forwarding, eleven writer refusals, twelve reader or guard refusals, 37 resource fault executions and seven located ownership rejections. Faults in first-batch release take precedence over a deliberately faulty second acquisition. The final reader releases before its guard can return.
- Standalone compiler passes 18 baseline and 609 feature cases in partitions of 358 and 251. The reports retain all 608 prior feature identities. The new case passes three further runs with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases and retains all prior identities.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links and all 130 trusted automation cases pass. The pinned MCR SDK image configuration returns `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution in Docker-visible scratch. The executed source revision is `fda3340afcbedb065c2ab77dada089988f1f741e`.

## Use completed named reader data in a direct Invoke request

Base `b2dfcbbbf9a01fdbeb753128a17ebe8d80bf3015` on `main`. Exact-tree probes accept a direct Invoke request computed from immutable inline reader data and accept named reader batches that forward the original request. Computing a request field from the equivalent propagated named data reports DS2047 for one named batch, both mixed orders and two named batches. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#706](https://github.com/gajo357/dsharplang/pull/706)

1. In `src/DSharp.Compiler/Compiler.cs`, retain the originally propagated immutable value and its checked tuple projections from each complete reader batch. Add those values to the direct Handle's request proof only after the entire one- or two-batch prefix succeeds. Each batch proves its writer source against its own reader and the original Handle input.
2. Add a generated request and cleanup test to `tests/features/BatchWriterReleasedResultTests.cs`. Record exact executable evidence in `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
|---|---|
| A direct Invoke can use proven immutable fields from released readers | Compare inline and original-request controls with four named variants on exact base and candidate. Execute generated calls with distinct request values, confirm the target sees the transformed field and other fields, and await the exact reply. |
| Refusals and cleanup faults precede the Invoke | Propagate a reader refusal after release and exercise a cleanup fault that supersedes that refusal. Check that neither reaches the dispatcher. |
| Ownership and request purity remain checked | Require DS2047 for aliased results and data, a writer list from another batch, a live actor wait, an effectful message expression, and a changed ordinary relay argument. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` from byte-verified archives with SDK 11.0.100. Record CLI and generated results, test identities, fixture cleanup and actual isolation outcomes. Production binding and old service fixture migration depend on their sequence tasks. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Direct request verification

- Twenty-four CLI probes compared exact `main` and the candidate. Both compilers accepted the inline derived-request and named original-request controls. The one named reader, both mixed orders and two named readers reported DS2047 for derived requests on the base and compiled on the candidate. Both compilers rejected aliases, a cross-sourced list, unproven request expressions, a live actor wait and a changed ordinary relay argument.
- All 38 focused generated ownership cases passed. The new case observes 14 requests across the four derived forms, four reader refusals, four cleanup faults and seven located ownership or purity rejections. The target receives the computed field and the other original fields in the same nominal message type. Invoke awaits and returns the exact reply.
- Standalone compiler verification passed 18 baseline and 610 feature tests in partitions of 359 and 251. All 609 previous feature identities passed. Three additional archived executions confirm cleanup of the new fixture directory. Standalone runtime verification passed 2 baseline and 517 feature tests with all prior identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, 130 trusted automation tests and `git diff --check` passed. The pinned SDK pull from MCR returned Forbidden before local isolated compiler/runtime verification and the runtime pilot. The draft's hosted checks exercise those paths.

## Choose a second reader using data from the released first batch

Base `29b4c4a44ff5f3c2a264f1394b777851d7be2ca7` on `main`. Two inline reader batches may use the first reader's immutable metadata to choose the second acquisition. Naming either reader result in the equivalent checked two-batch sequence currently reports `DS2047`. Independent named batches and the inline dependent controls pass. The second writer loop must still consume the list from its own reader. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#707](https://github.com/gajo357/dsharplang/pull/707)

1. In `src/DSharp.Compiler/Compiler.cs`, let the established batch proof use strictly checked immutable first-reader data when validating a second batch. Give the later batch its own materialized list proof and publish nothing to the request proof until both batches are checked. Keep the direct request and ordinary relay checks.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the tested behavior. Production wiring and legacy service fixture changes remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Use released data for a later independent acquisition | Compare inline and independent named controls with named and mixed dependent forms. Observe second acquisition selection even when the unselected divisor and its writer acquisition would fail. |
| Preserve release and typed outcome order | Execute first-reader and first-writer refusals and cleanup faults before a failing second acquisition, then a selected second-reader release fault and typed early return. Check original request and exact reply forwarding on continuing paths. |
| Preserve independent ownership and purity | Reject cross-sourced writer lists, aliases, an unchecked selector, a live actor wait, extra work and replaced ordinary relay input. |

Run exact base and candidate CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime with report identity comparisons, bootstrap, trusted documentation and automation, whitespace, and exact-base isolation and failure and recovery pilot attempts using byte-verified external archives and SDK `11.0.100`.

### Dependent reader acquisition verification

- Twenty-four exact base and candidate CLI probes match the expected outcomes. The dependent inline and independent named controls pass on both revisions. Each of the four dependent named or mixed forms reports `DS2047` on exact main and passes on the candidate. Cross-sourced lists, original-result aliases, impure choices and replaced relay input remain rejected.
- All 39 focused generated ownership cases pass. The added case covers eight continuing Invokes with exact request and reply forwarding, twelve writer refusals, twelve reader or guard refusals, forty fault executions and seven located ownership rejections. The selected second reader can release and produce its typed outcome even when the alternate divisor and subsequent writer acquisition would fail. First-batch faults or refusal prevent the second acquisition.
- Standalone compiler passes 18 baseline and 611 feature cases in partitions of 360 and 251. The reports retain all 610 prior feature identities. Three further runs of the new case pass with fixture cleanup. Standalone runtime passes 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, whitespace, trusted documentation for 260 files and 683 local links and all 130 trusted automation cases pass. Local isolated staging first ran out of space. After reclaiming a verified reproducible archive expansion, the unfinished checks resumed on the same exact snapshots. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The executed source revision is `963e4f91295c740ab5c196cf23c8babae331d439`.

## Use the first released named reader to select a helper's second batch

Base `d953601d41525f6d8ecd2ae00d987b348869c5d4` on `main`. Same-actor helpers can use a completed inline reader's immutable data to select a second batch and can use two named reader results when the batches are independent. Equivalent required and optional second stages that depend on the first named reader report DS2047. Direct Invoke and ordinary relays already support the released data handoff. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#708](https://github.com/gajo357/dsharplang/pull/708)

1. In `src/DSharp.Compiler/Compiler.cs`, give the existing helper second-stage proof the immutable values and tuple projections from the first complete named batch. The next acquisition may use those values and its writer loop still proves its own reader's list.
2. Add generated coverage in `tests/features/BatchWriterReleasedResultTests.cs` and record the result in `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
|---|---|
| A helper can consume only released data for the dependent second acquisition | Compare exact base and candidate on inline-first and independent named controls, plus required and optional second stages with inline and named propagation. |
| First-stage refusal and cleanup take precedence over the second stage | Run generated controls whose second acquisition would fail, an optional skipped acquisition, a selected second-reader refusal and a cleanup fault. Confirm the final Invoke receives the original request and forwards its exact reply. |
| Both batches keep their ownership proofs | Require located DS2047 for aliased results and writer sources, a prior batch's list, an effectful selector, a live actor wait, extra work after the second batch and changes to the helper or Invoke request. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` from byte-verified archives with SDK 11.0.100. Record actual CLI and generated results, full test identities, fixture cleanup and isolation outcomes. Production binding and old service fixture migration depend on their sequence tasks. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Dependent helper batch verification

- Twenty-four CLI probes compared exact `main` and the candidate. The three inline-first and independent named controls passed. All four dependent named-first forms reported DS2047 on the base and compiled on the candidate. Both compilers rejected aliases, a prior writer list, an effectful selector, a live actor wait and a changed helper request.
- All 40 focused generated ownership tests passed. The new case covers ten successful Invokes, twelve writer refusals, ten reader or guard refusals, thirty-eight faults and eight located rejections. An optional skip bypasses deliberately failing acquisition. First-batch release faults and refusals take precedence, and a checked second reader supplies its own writer list.
- Standalone compiler verification passed 18 baseline and 612 feature tests in partitions of 361 and 251. All 611 prior feature identities passed, and the new case passed three further runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 517 feature tests with all prior identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, 130 trusted automation tests and `git diff --check` passed. The pinned SDK pull from MCR returned Forbidden before local isolated compiler/runtime verification and the runtime pilot. The draft's hosted checks exercise those paths.

## Choose or skip a checked second batch before an ordinary Invoke relay

Base `5858090823d72974ba4241777a14586b1ea3cdcb` on `main`. An ordinary Invoke relay can follow two checked reader batches, and a same-actor helper can choose an optional second batch from the first reader's released metadata. The equivalent ordinary-relay form reports `DS2047` when the optional work is in either arm. A required second batch and the helper control already pass. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#709](https://github.com/gajo357/dsharplang/pull/709)

1. Reuse the pure conditional and checked reader-batch proofs in `src/DSharp.Compiler/Compiler.cs` for a terminal optional second batch on the ordinary relay path. Require one empty Unit arm and one complete independently sourced reader and writer batch. Keep direct request checking, same-actor helper behavior and relay input identity.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the tested behavior. Production registration and legacy service fixture changes remain with their owners. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

| #45 requirement | Planned evidence |
| --- | --- |
| Choose the second batch after releasing the first scope | Compare exact-base and candidate named, mixed and inline cases and both arm positions. Execute a skip with a deliberately failing second acquisition, and selected empty and nonempty cases. |
| Preserve release, failure and request ordering | Check first-reader and writer refusals and release faults before a failing second acquisition, the selected reader's typed outcome and release precedence, and exact original request and reply forwarding. |
| Preserve checked provenance and pure selection | Reject a nonempty skip arm, impure selection, a result or list alias, earlier list reuse, a live actor wait, extra work and replaced relay input. |

Run exact base and candidate CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime with guarded identity comparisons, bootstrap, trusted documentation and automation, whitespace and exact-base isolation and failure and recovery pilot attempts in byte-verified external archives with SDK `11.0.100`.

### Optional ordinary relay verification

- Twenty-four exact-base and candidate CLI probes passed. The helper, required relay and independent relay controls compile on both revisions. All four optional relay forms report `DS2047` on the base and compile on the candidate. Both revisions reject the impure condition, prior list, list alias, live wait and replaced relay input.
- All 41 focused generated ownership tests passed. The new case covers twelve successful Invokes, twelve writer refusals, twelve reader or guard refusals, forty fault executions and eight located ownership rejections. A skipped second batch bypasses a deliberately failing acquisition. When selected, the second reader releases before its writer loop or typed return. The continuing cases check original request and exact reply forwarding.
- Standalone compiler verification passed 18 baseline and 613 feature tests in partitions of 362 and 251, retaining all 612 prior feature identities. A Cloud reconnect interrupted the final partition. Only that partition and the three pending repetitions of the new test ran after reconnect, using the same verified archive. All repetitions passed and their fixtures were removed. Standalone runtime passed 2 baseline and 517 feature tests with all prior identities retained.
- Bootstrap, whitespace, documentation validation for 260 files and 683 local links and all 130 trusted automation tests passed. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The executed source revision is `28031889c9226ce05f5a3f8938d77e01374bcc8c`.

## Select or skip an optional second reader batch before direct Invoke

Base `3d33e3ef63f712a77b0922e86044531c9b36aff8` on `main`. Exact-tree probes accept optional second batches in a checked ordinary relay or same-actor helper, and a required second batch before direct Invoke. Equivalent optional direct forms report DS2047 for named, mixed and inline readers, including when the request uses immutable data from the first batch. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#710](https://github.com/gajo357/dsharplang/pull/710)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the final optional batch proof for checked direct Invoke. Only the first batch's proven data reaches the request across the optional branch. An active second branch proves its own writer list after its reader releases.
2. Add generated ownership coverage in `tests/features/BatchWriterReleasedResultTests.cs` and record verified behavior in `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
|---|---|
| Each checked direct form can select or skip the second batch | Compare exact base and candidate for named, mixed, inline and reversed branches. Execute both decisions through generated direct Invoke with the original request and exact reply. |
| Refusals and cleanup precede Invoke | Configure skipped acquisitions to fail, and check selected reader and writer refusal, empty lists and cleanup fault precedence. |
| Resource ownership and request data stay scoped | Prove the direct request can use first-reader data. Require located rejections for alias or prior list use, effectful selection, actor waits during ownership, extra work and active work in both branches. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` from byte-verified archives with SDK 11.0.100. Record exact CLI and generated results, fixture cleanup, full test identities and local isolation outcomes. Production binding and service fixture migration follow their separate sequence tasks. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Optional direct batch verification

- Twenty-eight CLI probes compared exact `main` and the candidate. Three controls passed on both trees. The four optional direct forms and the request derived from the first reader reported DS2047 on the base and compiled on the candidate. Both compilers rejected aliased and prior lists, effectful selection, live actor waits, active work in the skip arm, and work after the optional batch.
- All 42 focused generated ownership tests passed. The added case covers twelve successful Invokes, twelve writer refusals, twelve reader or guard refusals, forty release and operation faults, and nine located rejections. The optional skip bypasses deliberately failing acquisition. The request can use the first reader's immutable data, and the optional reader's bindings stay inside its arm.
- Standalone compiler verification passed 18 baseline and 614 feature tests in partitions of 363 and 251. All 613 prior feature identities passed, and the new case passed three further runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, 130 trusted automation tests and `git diff --check` passed. The pinned SDK pull from MCR returned Forbidden before local isolated compiler/runtime verification and the runtime pilot. The draft's hosted checks exercise those paths.

## Require a separate reader batch after an optional first batch before Invoke

Base `e3cf9dc5bd23caa12198a30f59b7d4eebe0426fe` on `main`. A same-actor helper can choose or skip a checked first batch while requiring a separately checked second batch. Direct Invoke and an ordinary relay already accept two required batches and an optional terminal second batch. On this base, both branch positions of the optional first batch report `DS2047` before either direct or relayed Invoke. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#711](https://github.com/gajo357/dsharplang/pull/711)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing pure selection proof at the start of the direct or ordinary relay batch prefix. Require the remaining statements to complete one independently checked reader and writer batch. The second reader supplies its own writer list. Only the required batch contributes released bindings to the direct request proof.
2. Add a generated regression to `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, the language syntax and the runtime ABI. Host binding and external provider verification remain scoped to their issues. [#58](https://github.com/gajo357/dsharplang/issues/58) [#244](https://github.com/gajo357/dsharplang/issues/244) [#245](https://github.com/gajo357/dsharplang/issues/245)

| #45 requirement | Planned evidence |
| --- | --- |
| The empty branch skips the optional acquisition | Compare exact base and candidate on required controls and both branch orders. Execute a skipped first acquisition that would fail if opened. |
| The separate required batch completes before Invoke | Execute first releases and typed refusals, then second acquisition, release and writer failure on skipped and selected paths. Continuing paths await one Invoke and forward the exact reply. |
| Preserve provenance and lexical scope | Reject absent or optional second work, aliases, fabricated or branch-local writer sources, live waits, effectful or nonempty skip arms and changed relay inputs. |

Run exact CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime verification with guarded identity comparisons, bootstrap, trusted documentation and automation, whitespace and exact-base isolation and failure and recovery pilot attempts in byte-verified external archives with SDK `11.0.100`.

### Optional first reader verification

- Twenty-six exact-base and candidate CLI probes matched the expected outcomes. Both required-first controls compile on both revisions. Exact main reports `DS2047` for both arm positions before direct or relayed Invoke. The candidate compiles all four and retains all seven CLI ownership rejections.
- All 43 focused generated ownership tests passed. The added case covers twelve successful Invokes, twelve writer refusals, twelve reader or guard refusals, forty-four faults and eleven located rejections. A skipped first acquisition would fault if started. Required-reader and writer errors still prevent Invoke, and continuing paths verify the original request and exact reply.
- Standalone compiler passed 18 baseline and 615 feature tests in guarded partitions of 364 and 251, retaining all 614 prior feature identities. Three additional runs of the new case passed and the generated fixtures were removed. Standalone runtime passed 2 baseline and 517 feature tests with the same identities as the base.
- Bootstrap, whitespace, documentation validation for 260 files and 683 local links and all 130 trusted automation cases passed. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `a4904216c51062db206710c3e03d3e2bf7eb8ad5`.

## Require a named second reader after an optional first helper batch

Base `3acd7fd491e46f487e4aad0c9cbb058432ada446` on `main`. A same-actor helper can skip its first batch and continue through a required inline reader. Exact-tree probes reject an equivalent required named reader result in both arm positions, after either a named or an inline optional reader. Direct Invoke and ordinary relays already check this ownership sequence. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#712](https://github.com/gajo357/dsharplang/pull/712)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing checked second-stage proof after an optional first helper batch and require the second stage to execute. Validate the named Result's original binding and the required writer loop's own list. Keep branch-local values within the optional arm.
2. Add generated coverage in `tests/features/BatchWriterReleasedResultTests.cs` and record verified behavior in `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
|---|---|
| The helper can skip the first batch and execute the required named reader and writers | Compare exact base and candidate on inline and required controls and four optional-first forms. Generate valid executions for both arm positions and both first-reader propagation styles. |
| Scoped release and acquisition order remain observable | Configure the skipped acquisition to fail, confirm the required reader still runs, and exercise its refusal and release failure. Verify first-stage reader and writer faults supersede later work. |
| The continuation keeps its ownership and request contracts | Require located rejections for two optional batches, a missing second batch, aliases, unrelated lists, impure selection, live waits and a changed Invoke or helper argument. Verify exact request and reply forwarding in the generated host. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh` from byte-verified archives with SDK 11.0.100. Record exact CLI and generated results, fixture cleanup, full identities and isolation outcomes. Production bindings and historical fixture migration follow their separate sequence tasks. [#58](https://github.com/gajo357/dsharplang/issues/58) [#240](https://github.com/gajo357/dsharplang/issues/240)

### Optional first helper verification

- Twenty-six CLI probes compared exact `main` and the candidate. The three required and inline controls passed on both trees. Four optional-first forms ending with a required named reader reported DS2047 on the base and compiled on the candidate. Both compilers rejected missing or twice-optional work, aliases, effectful selection, a live actor wait and a changed helper request.
- All 44 focused generated ownership tests passed. The added case covers twelve successful Invokes, twelve writer refusals, twelve reader or guard refusals, forty-four faults and ten located rejections. Both arm positions bypass a deliberately failing skipped acquisition and still run the required reader. The generated dispatcher receives the original request and forwards the exact reply.
- Standalone compiler verification passed 18 baseline and 616 feature tests in partitions of 365 and 251. All 615 prior identities passed, and the new case passed three further runs with fixture cleanup. Standalone runtime verification passed 2 baseline and 517 feature tests with all prior identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, 130 trusted automation tests and `git diff --check` passed. The pinned SDK pull from MCR returned Forbidden before local isolated compiler/runtime verification and the runtime pilot. The draft's hosted checks exercise those paths.

## Check a typed return guard after the optional first batch before direct or relayed Invoke

Base `93c74fb0be3af33b53aa3afdd73d9cf42ad6b69d` on `main`. A directly awaited same-actor helper can check a pure return guard after an optional first batch. Direct Invoke and an ordinary relay already accept an optional first batch before a separately required second reader. Both arm positions of these two forms report `DS2047` when the common path adds the equivalent pure typed return before the second acquisition. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#713](https://github.com/gajo357/dsharplang/pull/713)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse `PureActorReturnGuard` after proving the optional first batch. The guard uses the immutable outer request. Continue with the existing required second reader and its own writer list. Only released data from the second batch contributes to the direct request proof.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, the language syntax and the runtime ABI. Host binding and external provider verification remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#244](https://github.com/gajo357/dsharplang/issues/244) [#245](https://github.com/gajo357/dsharplang/issues/245)

| #45 requirement | Planned evidence |
| --- | --- |
| A typed return runs after the optional first scope releases | Execute the guard after the first batch is selected and skipped. Configure the second acquisition to fault if it starts. Verify first cleanup and refusal precedence. |
| A continuing path still requires the separate second batch | Compare base and candidate with both arm positions, named and inline propagation, and direct and relayed Invoke. Execute successes and faults. Verify the exact original request and reply. |
| Preserve purity, provenance and lexical scope | Reject effects or extra work in the guard, first-arm data escaping into the guard, absent second writers, aliases, changed relay inputs and live waits. |

Run exact CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime verification with guarded identity comparisons, bootstrap, trusted documentation and automation, whitespace and exact-base isolation and failure and recovery pilot attempts in byte-verified external archives with SDK `11.0.100`.

### Optional first batch guard verification

- Twenty-eight exact base and candidate CLI probes matched the expected outcomes. All four unguarded controls compile on both revisions. The guarded forms in either arm position report `DS2047` on exact main and compile on the candidate. Six rejected examples retain their located ownership or scope diagnostics.
- All 45 focused generated ownership tests passed. The added case covers twelve successful Invokes, twelve writer refusals, twelve reader or guard refusals, forty faults and ten located rejections. The typed guard bypasses a second acquisition configured to fault whether the first batch runs or is skipped. First-batch cleanup and typed refusal take precedence, and continuing paths await one Invoke and forward its exact reply.
- Standalone compiler passed 18 baseline and 617 feature tests in guarded partitions of 366 and 251, retaining all 616 prior identities. The added test passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature tests with the same identities as the base.
- Bootstrap, documentation validation for 260 files and 683 local links, all 130 trusted automation cases and whitespace passed. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `f553e10378294ba72d8282f1d5ab443a9a5ddd6b`.

## Check a typed return between required reader batches before direct or relayed Invoke

Base `c67311beb9e455eb1384055b60ce32663371e484` on `main`. Both an ordinary relay and direct Invoke already accept a checked first reader and writer loop followed by a separately required second reader and writer loop. Exact compiler probes report `DS2047` when the common path returns a typed refusal using immutable metadata from the first reader after those writers finish. Unguarded controls pass with named and inline second results. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#714](https://github.com/gajo357/dsharplang/pull/714)

1. Reuse the same pure typed return proof in `src/DSharp.Compiler/Compiler.cs` after the completed first writer loop and before the required second reader. Use only the original immutable request and the first reader's proven released values for the guard. The next loop still requires provenance from its own reader.
2. Add a generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the verified boundary in `docs/features/DSharp_Implementation_Status.md`. Preserve prior tests, binding scope, original-request relay restrictions and the existing runtime interface. Provider and host binding remain scoped to their own issues.

| #45 criterion | Planned evidence |
| --- | --- |
| Released data can drive a typed refusal | Exercise both guard polarities with direct Invoke and ordinary relay. Use a failing sentinel second acquisition to show the guard skips it and check that failures in the first batch take precedence. |
| Continuing paths keep their ownership proof | Compare exact base and candidate with named and inline second propagation, execute the exact original Invoke request and reply, and reject cross-batch list reuse, aliases and live waits. |
| Guard is a pure, bounded decision | Reject effectful conditions, duplicate guards, second-reader data outside its binding point, absent second writers and modified relay requests. |

Run `dsharp check` on exact archived controls, focused generated execution and three additional runs with fixture cleanup, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, verifier failure and recovery pilots where available, all prior test identities and whitespace checks in byte-verified SDK `11.0.100` archives.

### Required inter-batch guard verification

- Thirty-two exact base and candidate CLI probes matched their expected outcomes. All four unguarded controls pass on both revisions. The four guarded direct and relayed cases report `DS2047` on exact main and pass on the candidate. Eight negative probes preserve their located ownership or scope diagnostics.
- All 46 focused generated ownership cases passed. Across its four checked handlers the new case executes eight successful Invokes, twelve writer refusals, eight typed reader or guard refusals, thirty-six resource faults and ten located rejections. The guard skips a second acquisition configured to fault. First-reader and first-writer failures take precedence. Continuing paths forward the original request and exact reply.
- Standalone compiler passed 18 baseline and 618 feature tests in guarded partitions of 367 and 251, retaining all 617 prior identities. The new case passed three further runs and cleaned up its fixtures. Standalone runtime passed 2 baseline and 517 feature tests with all previous identities retained.
- Bootstrap, documentation validation for 260 files and 683 local links, 130 unchanged trusted automation cases and whitespace passed. The pinned MCR SDK image returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `f21565ef194d0704bb5302464d7c09602b040799`.

## Check released first-reader data before selecting the optional second Invoke batch

Base `6c37791dae31fc3fa6f7ffda35a5e7e8cfb7d020` on `main`. Direct Invoke and ordinary relays can check a pure typed return after two-batch work begins and before an independently required second reader. They can already conditionally skip that second batch. Exact-base probes report `DS2047` when the same pure guard precedes either arm position of the optional second batch. The first reader is released and its writers are complete before the guard uses its immutable metadata. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#715](https://github.com/gajo357/dsharplang/pull/715)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing checked return guard before validating the optional terminal second batch. Validate both arms with the existing pure selector and complete reader/writer proof. Only released data from the first batch contributes to the direct request outside that selection.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, the language syntax and the runtime ABI. Host and provider implementation remain separate. [#58](https://github.com/gajo357/dsharplang/issues/58) [#244](https://github.com/gajo357/dsharplang/issues/244) [#245](https://github.com/gajo357/dsharplang/issues/245)

| #45 requirement | Planned evidence |
| --- | --- |
| The guard uses released immutable data after first-batch cleanup | Exercise a request whose second acquisition would fault. Check the typed refusal, first-reader release and first-writer release order, and first-batch typed error precedence. |
| A continuing path preserves the optional second batch | Compare unguarded controls and guarded forms with both branch positions before direct and ordinary relayed Invoke. Execute selected and skipped cases and verify the exact request and reply. |
| Preserve pure selection and scoped provenance | Reject extra or effectful guards, result aliases, cross-batch lists, second-arm bindings in the guard and changed relay inputs. |

Run exact CLI probes, focused generated tests, three repeats with fixture cleanup, standalone compiler and runtime verification with guarded identity comparisons, bootstrap, trusted documentation and automation, whitespace and exact-base isolation and failure and recovery pilot attempts in byte-verified external archives with SDK `11.0.100`.

### Guard before an optional second batch verification

- Thirty exact base and candidate CLI probes matched the expected outcomes. The four unguarded controls compile on both revisions. Both guarded arm positions before direct and relayed Invoke report `DS2047` on exact main and compile on the candidate. Seven negative probes retain their located ownership or scope diagnostics.
- All 47 focused generated ownership tests passed. The new test covers twelve successful Invokes, twelve writer refusals, twenty reader or guard refusals, forty faults and ten located rejections. A typed return after the first reader and its writers bypasses a second acquisition configured to fail. First-batch cleanup and refusal retain precedence. Continuing cases verify the exact request and reply.
- Standalone compiler passed 18 baseline and 619 feature tests in guarded partitions of 368 and 251, retaining all 618 prior identities. The added case passed three further runs and its generated fixtures were removed. Standalone runtime passed 2 baseline and 517 feature tests with the same identities as the base.
- Bootstrap, documentation validation for 260 files and 683 local links, all 130 trusted automation cases and whitespace passed. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `704978d525f15d66059327192aaad897890c4ace`.

## Derive immutable guard and acquisition inputs between completed actor reader batches

Base `f281919179b1d5a5850e8613b6f3fde3599c00cb` on `main`. Direct Invoke and ordinary relay already accept an inline typed guard and reader settings derived from the first released reader after its checked writers finish. Exact CLI controls pass before required and optional second batches. All four report `DS2047` when the guard and acquisition calculations are bound to immutable names at the same point. A same-actor helper already checks such pure bindings between batches. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#716](https://github.com/gajo357/dsharplang/pull/716)

1. In `src/DSharp.Compiler/Compiler.cs`, share the helper's existing pure immutable binding proof with the direct and ordinary-relay two-batch proof after the required first batch completes. Check each new local against names available at that point before the existing guard and second stage. Keep the original request rules and require a fresh reader for the second writer list.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and document the verified boundary in `docs/features/DSharp_Implementation_Status.md`. Keep existing assertions and language/runtime contracts. Host binding, provider recovery and the separate obsolete fixture migration remain in their respective scopes.

| #45 criterion | Planned evidence |
| --- | --- |
| Release precedes the guard and any follow-up acquisition | Compare inline and named exact-base/candidate probes. Execute a typed refusal, an adjusted second acquisition and a skipped optional acquisition. Check precedence when first cleanup fails. |
| Continuing work proves independent second ownership | Execute required and selected second readers before direct or relayed Invoke, verify identity of the original request and reply, and reject reused first lists and aliases of the second Result. |
| Preserve pure immutable and lexical proof | Reject effectful derived locals, future or arm-local data, additional unproved owned work, aliases used to reuse a writer list and changed relay inputs. |

Run exact archived `dsharp check` controls and rejections, generated execution and three additional runs with cleanup, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, available failure/recovery pilots, all prior test identities and whitespace with the pinned SDK `11.0.100`.

### Immutable inter-batch inputs verification

- All 32 CLI probes matched their expected outcomes on the exact base and candidate. The four controls with inline calculations run on both revisions. Their named counterparts report `DS2047` on main and pass on the candidate. Eight negative probes retain their located diagnostics.
- All 48 focused generated cases passed. The added test executes fourteen continuing Invokes, twenty typed refusals, thirty-six faults and ten located rejections. It checks the second acquisition configured by released data, typed refusal and optional skip before that acquisition, first-batch release precedence and original request and exact reply forwarding.
- Standalone compiler passed 18 baseline and 620 feature cases in guarded partitions of 369 and 251, retaining all 619 prior identities. The new case passed three additional runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, documentation for 260 files and 683 local links, 130 unchanged trusted automation tests and whitespace passed. The pinned MCR SDK image returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `9433e3abf134187172d7130e78621fe8359cc201`.

## Bind guard and acquisition inputs after the optional first Invoke batch

Base `a25dd8cab7033f05b422328747aee60924f77c74` on `main`. A direct Invoke or ordinary relay already supports a pure inline guard after an optional first reader and writer batch, followed by a separate required second batch. Both arm positions report `DS2047` when the same guard and acquisition settings are bound to immutable names on that common path. The corresponding inline controls pass. A directly awaited helper already checks these common pure bindings. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#717](https://github.com/gajo357/dsharplang/pull/717)

1. Reuse `ConsumePureData` in `src/DSharp.Compiler/Compiler.cs` after proving the optional first batch and before checking the pure guard and required second reader. Check the common locals from the immutable outer request and the earlier common locals. Require the second writer loop's own reader result and retain the existing request proof.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, the language syntax and the runtime ABI. Host and provider work remain in their respective issues. [#58](https://github.com/gajo357/dsharplang/issues/58) [#244](https://github.com/gajo357/dsharplang/issues/244) [#245](https://github.com/gajo357/dsharplang/issues/245)

| #45 criterion | Planned evidence |
| --- | --- |
| Pure common bindings evaluate after optional first cleanup | Check early typed refusal on the selected and skipped paths with a second acquisition configured to fault. First-reader and first-writer faults still take precedence. |
| Continuing paths require an independent second reader | Compare exact base and candidate for both arm positions before direct or relayed Invoke. Execute a skipped first acquisition and adjusted second settings, then verify the original request and exact reply. |
| Preserve lexical scope and ownership | Reject an optional-arm binding in the common path, effectful locals, missing or aliased second work, fabricated writer lists, live waits and changed relay arguments. |

Run exact archived CLI controls and rejections, generated execution and three repeats with fixture cleanup, bootstrap, trusted verifier checks, standalone compiler and runtime suites, available isolation pilots, guarded prior test identity comparisons and whitespace. Use the pinned SDK `11.0.100` in byte-verified external archives.

### Optional first batch common inputs verification

- Thirty exact base and candidate CLI probes matched their expected outcomes. Four inline controls compile on both revisions. Both optional arm positions before direct or relayed Invoke report `DS2047` on exact main with the derived bindings and compile on the candidate. Seven negative probes retain their located ownership or scope diagnostics.
- All 49 focused generated tests passed. The added case covers twelve continuing Invokes, twelve writer refusals, sixteen reader or guard refusals, forty resource faults and ten located rejections. Both selected and skipped first-batch paths exercise the typed guard. A continuing skip proves the adjusted required acquisition, and an early return or first-batch failure skips it. Continuing paths verify the original request and exact reply.
- Standalone compiler verification passed 18 baseline and 621 feature tests in guarded partitions of 370 and 251. All 620 prior identities remained. The new case passed three further runs and its generated fixtures were removed. Standalone runtime passed 2 baseline and 517 feature tests with the same identities as the base.
- Bootstrap, documentation validation for 260 files and 683 local links, all 130 trusted automation cases and whitespace passed. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `46c554631e5934e06abe6410419420a664147839`.

## Bind writer settings from a released reader before its checked batch

Base `55112e1808d51c7e8dfde88d6f71d98937e716c1` on `main`. A checked required or optional second batch can use inline expressions from its released reader to return a typed refusal or set up the per-item writer. Exact CLI controls pass before direct Invoke and ordinary relay. Binding those same expressions to immutable names after the reader releases reports `DS2047` in all four cases. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#718](https://github.com/gajo357/dsharplang/pull/718)

1. Reuse the existing pure immutable local proof in `src/DSharp.Compiler/Compiler.cs`, after structural projections of a released reader and before that batch's existing guard and loop. Keep loop provenance tied to the original reader and its checked projections. The new locals can configure the current writers or produce a typed refusal.
2. Add a generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the verified boundary in `docs/features/DSharp_Implementation_Status.md`. Preserve existing assertions, reader and writer ownership, lexical scope, and the original Invoke request and reply.

| #45 criterion | Planned evidence |
| --- | --- |
| Release precedes writer acquisition or early return | Compare the exact named and inline controls. Execute adjusted writer acquisition, typed refusal with a failing writer sentinel, and cleanup failure from the reader before the guard. |
| Continuing work proves its own writer list | Run required and selected second batches before direct and relayed Invoke and reject copied, fabricated or previous reader lists. |
| Preserve lexical and effect restrictions | Reject effectful new bindings, named Result aliases, live actor waits, duplicate guards, and changed relay inputs. Prove selected-arm metadata stays in its arm. |

Run exact archived CLI controls and rejections, focused generated execution and three further runs with cleanup, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, available verifier failure and recovery pilots, all prior test identities and whitespace using the pinned SDK `11.0.100`.

### Checked writer settings verification

- All 32 exact CLI outcomes matched. Four controls with inline calculations pass on both revisions. Their named counterparts report `DS2047` on exact main and pass on the candidate. Eight rejected probes retain their located diagnostics.
- All 50 focused generated cases passed. The added test executes fourteen continuing Invokes, twenty typed refusals, thirty-six faults and ten located rejections. It verifies the adjusted writer acquisition, a typed refusal that skips a faulting writer, reader cleanup precedence, and the original request and exact Invoke reply.
- Standalone compiler passed 18 baseline and 622 feature cases in guarded partitions of 371 and 251, retaining all 621 prior identities. The new case passed three more runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities retained.
- Bootstrap, documentation for 260 files and 683 local links, all 130 trusted automation tests and whitespace passed. The pinned MCR SDK image returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `923701361b9aebf2292a306283cb307d84dfc932`.

## Bind writer settings after the released reader's typed guard

Base `9de4c316b4d5ef7d078ae39fe4177984d4b088e5` on `main`. A checked reader batch can derive immutable writer settings before its typed guard. Moving the same settings to the continuing path after that guard reports `DS2047` in a required or selected second batch, for both direct and ordinary-relay Invoke. The four controls that bind before the guard compile on this exact tree. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#719](https://github.com/gajo357/dsharplang/pull/719)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the pure-data proof on the continuing path after a checked reader-batch guard. Keep the writer loop sourced from the same reader. The settings participate in writer checking and stay separate from the proven materialized list names.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the behavior in `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, language and runtime contracts. Provider and host integration remain separately scoped. [#58](https://github.com/gajo357/dsharplang/issues/58) [#244](https://github.com/gajo357/dsharplang/issues/244) [#245](https://github.com/gajo357/dsharplang/issues/245)

| #45 criterion | Planned evidence |
| --- | --- |
| Release and typed refusal precede writer work | Execute a guard refusal with a writer that would fail, and exercise reader cleanup precedence. |
| A continuing path uses checked settings and the same reader's list | Compare before-guard and after-guard probes before direct and ordinary-relay Invoke. Execute both required and selected batches and verify the original request and exact reply. |
| Preserve lexical scope and ownership | Reject effects after the guard, settings referred to before their binding, invalid aliases, other reader lists, absent writer work and changed relay inputs. |

Run exact archived CLI probes, generated execution and three repeats with fixture cleanup, bootstrap, trusted verifier checks, standalone compiler and runtime suites, available isolation pilots, guarded prior test identity comparisons and whitespace. Use the pinned SDK `11.0.100` in byte-verified external archives.

### Post-guard writer settings verification

- Thirty exact base and candidate CLI probes matched their expected outcomes. Four before-guard controls compile on both revisions. Required and selected batches with pure settings on the continuing path report `DS2047` on exact main and compile on the candidate. Seven negative probes retain their located ownership or scope diagnostics.
- All 51 focused generated ownership tests passed. The added case covers fourteen continuing Invokes, twelve writer refusals, twelve reader or guard refusals, thirty-six faults and nine located rejections. A typed guard bypasses a writer configured to fail. Reader cleanup still takes precedence, and selected work uses its own reader list before forwarding the original request and exact reply.
- Standalone compiler verification passed 18 baseline and 623 feature tests in guarded partitions of 372 and 251. All 622 prior identities remained, and the added test passed three further runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature tests with the same identities as the base.
- Bootstrap, documentation validation for 260 files and 683 local links, all 130 trusted automation cases and whitespace passed. The pinned MCR SDK image configuration returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `c4c60621c376b4d1e74a8584101239707d782ffb`.

## Derive per-item settings before acquiring its checked writer

Base `f20175beb651059591599b89186732269c462d1f` on `main`. A checked writer loop over a released reader's list can compute an acquisition input inline from its current item. Exact inline controls pass with required and selected batches before direct Invoke or ordinary relay. Binding the same calculation within each iteration before acquiring its writer reports `DS2047` in all four forms. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#720](https://github.com/gajo357/dsharplang/pull/720)

1. In `src/DSharp.Compiler/Compiler.cs`, allow pure immutable data bindings at the start of an iteration whose list has been proven to come from its own released reader. Keep the first-owned-operation check for ordinary iteration, the final owned operation, propagation from original owned Results, and lexical iteration bindings.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` covering writer settings from the current item and immutable input, and record the boundary in `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, resource release ordering and the Invoke request and reply.

| #45 criterion | Planned evidence |
| --- | --- |
| Each item configures its own acquisition | Compare exact inline controls and derived variants in required and selected batches. Execute different acquisition settings across items and verify a skipped batch acquires nothing. |
| Refusal and cleanup preserve order | Make the first writer refuse before a later acquisition would fail. Check that a writer cleanup fault takes precedence over its typed refusal. |
| Maintain ownership and lexical checks | Reject calls or actor waits in settings, pure-only loop bodies, escaped iteration locals, copied lists, Result aliases and changed relay inputs. |

Run exact archived CLI probes, focused generated cases and three additional runs with cleanup, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, available verifier failure and recovery pilots, all prior test identities and whitespace with the pinned SDK `11.0.100`.

### Per-item writer inputs verification

- All 32 exact CLI outcomes matched. The four inline controls pass on both revisions. Binding the per-item calculation reports `DS2047` on exact main and passes on the candidate. Eight negative probes retain their located diagnostics.
- All 52 focused generated cases passed. The added test executes fourteen continuing Invokes, twelve typed writer refusals, thirty-two fault paths and ten located rejections. Different items use separate acquisition inputs. Earlier refusal prevents a later failing acquisition, and cleanup failure takes precedence. Continuing paths preserve the original Invoke request and exact reply. The targeted run also passed the existing projection test that rejects a pure prefix on an ordinary request-list loop.
- Standalone compiler passed 18 baseline and 624 feature cases in guarded partitions of 373 and 251, retaining all 623 earlier identities. The new case passed three additional runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, documentation validation for 260 files and 683 local links, all 130 trusted automation cases and whitespace passed. The pinned MCR SDK image returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `37bc4b3d3fe2ddd51c1471ed0e6e624bf4b66067`.

## Check a per-item typed refusal before acquiring its writer

Base `99a9765fa0c7672df5598e3118c7f4413b2a5a8d` on `main`. Direct Invoke and ordinary relay can bind pure per-item writer settings in a required or selected batch over the released reader's list. Those controls compile on this exact tree. A pure return guard in the same iteration before writer acquisition reports `DS2047` in all four forms. The guard would let an actor refuse an item before opening its writer and still require checked work on continuing paths. [#45](https://github.com/gajo357/dsharplang/issues/45) [#17](https://github.com/gajo357/dsharplang/issues/17) [#31](https://github.com/gajo357/dsharplang/issues/31) [#39](https://github.com/gajo357/dsharplang/issues/39) [#41](https://github.com/gajo357/dsharplang/issues/41) [#43](https://github.com/gajo357/dsharplang/issues/43) [#44](https://github.com/gajo357/dsharplang/issues/44) [#721](https://github.com/gajo357/dsharplang/pull/721)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse `PureActorReturnGuard` at the start of an iteration when its list is proven to come from the released reader. Keep the final writer requirement and the existing first-owned-operation proof for ordinary iteration.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the boundary in `docs/features/DSharp_Implementation_Status.md`. Preserve existing tests, language syntax and runtime APIs. Provider and host work stay in their respective issues. [#58](https://github.com/gajo357/dsharplang/issues/58) [#244](https://github.com/gajo357/dsharplang/issues/244) [#245](https://github.com/gajo357/dsharplang/issues/245)

| #45 criterion | Planned evidence |
| --- | --- |
| Refusal occurs before acquiring that item's writer | Execute a typed refusal on an item whose writer acquisition would fail. Check that reader release and earlier writer failure take precedence. |
| Continuing items still complete owned work | Compare exact archived controls with guarded required and selected batches before direct or relayed Invoke. Exercise continuing and skipped paths and verify the original request and exact reply. |
| Preserve scope, purity and materialized list provenance | Retain the existing ordinary request-list rejection. Reject unchecked calls or waits in guards, unowned or aliased lists and Results, missing writers, unbound names and changed relay inputs. |

Run exact archived CLI probes and generated cases with three focused repetitions and fixture cleanup. Run bootstrap, trusted verifier checks, standalone compiler and runtime suites, available isolation pilots, guarded prior test identity comparisons, and whitespace. Use SDK `11.0.100` and byte-verified external archives.

### Per-item refusal verification

- All 32 exact CLI outcomes matched. Four unguarded controls pass on both revisions. The four guarded forms report `DS2047` on exact main and pass on the candidate. Eight negative probes retain their diagnostics.
- All 53 focused generated cases passed. The added case tests typed refusal before a writer whose acquisition would fail for that item, prior reader release and writer failure precedence, the optional skip path, and retention of the original Invoke request and exact reply. It rejects unchecked calls or waits in guards, unproven and aliased lists, aliased Results, missing writer paths, changed relay requests, and unbound item inputs. The targeted run also passes the existing rejection of a pure prefix on an ordinary request-list loop.
- Standalone compiler passed 18 baseline and 625 feature cases in guarded partitions of 374 and 251, retaining all 624 earlier identities. The new case passed three additional runs with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, documentation for 260 files and 683 local links, all 130 trusted automation cases and whitespace passed. The pinned MCR SDK image returned `Forbidden` before local isolated compiler, exact-base runtime and runtime pilot execution. The tested source revision is `52dcaa0002c7084d7781375a47982a6dc96cf1a5`.

## Propagate an inline selected writer result after release

Base `ca0f5533a2bdd68fc4120ed65e02f259b19af9ad` on `main`. A checked per-item loop sourced from a released
reader can already name a Result from a conditional or exhaustive match of
owned writers and then apply `?`. The exact-main controls compile while the
four equivalent inline selections report `DS2047`, across required and
optional batches before direct Invoke or its ordinary relay. Extend the same
ownership proof to inline `Result<Unit, E>` propagation at the end of an
iteration. [#45](https://github.com/gajo357/dsharplang/issues/45) [#722](https://github.com/gajo357/dsharplang/pull/722)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the checked selection and
   finished-resource proof for the operand of terminal Unit propagation in
   the reader's proven own loop. Require an owned completed writer in every
   continuing arm and pure immutable conditions, scrutinees and guards.
2. Add one generated regression to `tests/features/BatchWriterReleasedResultTests.cs`
   and record the checked scope in `docs/features/DSharp_Implementation_Status.md`.
   Keep the existing assertions. No new interface or syntax decision is
   required. The lifecycle, Result, loop, async and interface prerequisites
   #17, #31, #39, #41, #43 and #44 are completed. Production resource binding
   and fixture migration retain their existing dependencies.

| #45 criterion | Planned verification |
| --- | --- |
| Propagate only after the chosen writer releases | Compile the four named controls and four equivalent inline selections. Execute both kinds of choice across required and selected optional batches. Inject typed refusal and cleanup faults so reader release, selected writer release and later work have observable precedence. |
| Keep the proven source, live-wait rules and lexical scope | Require the original released reader's list. Reject copied reader results and lists, effectful selection, fabricated arm results, a live Invoke within a writer, a changed relay argument and an iteration binding outside its scope. |
| Preserve the existing actor boundary | Continuing paths await the original Invoke with the same request and exact reply. The optional skip observes no acquisition. Retain all prior compiler and runtime test identities. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact CLI
matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times and confirm fixture cleanup. Attempt the trusted local
isolated verifiers and runtime failure and recovery pilot.

### Verification results

- Exact base `ca0f5533a2bdd68fc4120ed65e02f259b19af9ad` accepted the four named controls and rejected the four corresponding inline selections with `DS2047`. Candidate `0c437f80a93b4aca08deb30d7682bd7fdde9a7ef` (tree `3e616ab4294ee2d549b7caf0788cf0663540fd1e`) accepted all eight forms. The 32-row matrix retained all eight rejection probes on both versions, including the out-of-scope iteration binding.
- All 54 focused tests passed. The generated regression covers 10 continuing Invokes, 12 typed writer refusals, 28 fault paths and seven located ownership rejections. The selected writer's cleanup runs before propagation and takes precedence over a typed refusal. An optional skip avoids would-fail reader and writer acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 626 feature cases (375 and 251), retained all 625 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Sequence the inline selected writer before a separate per-item scope

Base `dfa8ec2e185fa54904b1d3ece7c08c1dc191750e` on `main`. The checked released-reader batch can inline a selected writer Result as the final loop action. A named selection can propagate and then acquire another writer for the same item. Equivalent inline propagation before that independent writer reports `DS2047` for conditional and exhaustive-match selections. The two-writer sequence can express a first completed write whose typed refusal or release fault prevents opening the second writer. [#45](https://github.com/gajo357/dsharplang/issues/45) [#723](https://github.com/gajo357/dsharplang/pull/723)

1. Reuse the existing selected owned Unit propagation check in `src/DSharp.Compiler/Compiler.cs` for both loop statements and the final loop result. Admit the preceding action only on the released reader's exact proven list and leave the last owned action and named-binding proof intact.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and document the boundary in `docs/features/DSharp_Implementation_Status.md`. Existing assertions and language contracts remain as adopted. The lifecycle, Result, iteration, async and interface prerequisites #17, #31, #39, #41, #43 and #44 are complete. Fixture migration and production binding remain in their own issues.

| #45 criterion | Planned verification |
| --- | --- |
| First release and typed propagation finish before acquiring the second writer | Compare named and inline variants, execute direct and ordinary-relay choices of both kinds, and use would-fail second acquisitions to distinguish successful first operations from first refusals and release faults. |
| Preserve source, purity, wait and continuation guards | Reject aliased or fabricated reader data, unchecked arm choices, live waits, a changed relay request, unbound locals and a continuation without the final owned action. |
| Preserve the existing actor boundary | A continuing item completes both resources before the next item or Invoke. A skipped selected batch performs neither acquisition. Invoke receives the exact original request and returns the exact dispatcher result. |

Use byte-verified archives and pinned SDK `11.0.100`. Run the exact CLI matrix, generated feature execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and whitespace checks. Compare prior test identities, repeat the new test three times with cleanup, and attempt trusted local isolation and the runtime failure and recovery pilot.

### Verification results

- Exact base `dfa8ec2e185fa54904b1d3ece7c08c1dc191750e` accepted the four named two-writer controls and rejected the four equivalent inline sequences with `DS2047`. Candidate `9c5a2c2a7acecc4185d6bc80c6157ea76cf981ef` (tree `f2e8b9f257d59717dd2d4d3f6ea9cedda2c0e42b`) accepts all eight. The 36-row matrix retained all ten rejection probes on both snapshots.
- All 55 focused cases passed. The selected first writer releases before a separate writer can acquire for the current item. First typed refusal and cleanup failure stop a would-fail second acquisition. The test also checks successful continuation, separate second acquisition failure and typed refusal, both choices, optional skip, and the exact original Invoke request and reply.
- Standalone compiler passed 18 baseline and 627 feature cases (376 and 251), retained all 626 prior feature identities, and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Propagate an inline writer result before the next writer

Base `70cddd563703e5dec95ea55d325b52cd8d6d5b69` on `main`. In a checked iteration sourced from the released
reader's own list, a named writer result can already propagate before a
second writer. The same sequence works with an inline result from a
conditional selection or exhaustive match. Applying `?` directly to one
completed writer scope still reports `DS2047` when there is a separately
checked writer afterward. Support that form in the same proven loop,
before direct Invoke or an ordinary relay. [#45](https://github.com/gajo357/dsharplang/issues/45) [#724](https://github.com/gajo357/dsharplang/pull/724)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing inline writer
   Result check for a single completed scope in the loop's statement list.
   Require the reader's proven source, an immutable typed result and scoped
   ownership, and keep the continuing iteration's final owned operation.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs`
   and record the tested contract in `docs/features/DSharp_Implementation_Status.md`.
   Preserve the existing assertions. The lifecycle, Result, sequential loop,
   async and interface prerequisites #17, #31, #39, #41, #43 and #44 are
   complete. The implementation uses the established syntax and .NET
   resource semantics and changes no public interface.

| #45 criterion | Planned verification |
| --- | --- |
| Release the first writer before propagation or continuation | Compare the four named controls and four inline forms on exact main and candidate. Execute first-writer typed refusal and cleanup-fault cases where the next acquisition would fail, and verify second-writer failures after the first succeeds. |
| Keep the proven source and ownership checks | Reject copied reader and writer results, copied or fabricated lists, effectful acquisition, a live Invoke inside the writer, a fabricated first result, missing second work and out-of-scope data. |
| Preserve the actor wait boundary | Execute continuing paths through direct Invoke and ordinary relay with the original request and exact reply. Verify an optional skip avoids would-fail reader and writer acquisition. Reject a changed relay argument. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact
CLI matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times with fixture cleanup. Attempt the unchanged trusted
local isolated verifiers and runtime failure and recovery pilot.

### Verification results

- Exact base `70cddd563703e5dec95ea55d325b52cd8d6d5b69` accepted the four named controls and rejected the four corresponding inline writer forms with `DS2047`. Candidate `67b58283b097c11d5f1996e9d9fd2e521ac1cac5` (tree `47a8b382455b7d6894d99a471eb0a11c98f30453`) accepted all eight forms. The 36-row matrix retained all ten rejection probes on both versions, including the out-of-scope iteration binding.
- All 56 focused tests passed. The generated regression covers 10 continuing Invokes, 20 typed writer refusals, 36 fault paths and eight located ownership rejections. First-writer cleanup precedes propagation and can supersede its typed refusal. A separately acquired second writer can also fail or refuse. An optional skip avoids would-fail reader and writer acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 628 feature cases (377 and 251), retained all 627 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Feed a writer with inline selected validation data after release

Base `cff21bbd6ba5d5b75307ead7824f653e61f4cfc8` on `main`. A released reader's checked loop accepts a named per-item validation scope Result, its propagation, and a separately acquired writer that uses the validated value. Equivalent inline propagation of the conditional or match-selected validator into an immutable binding reports `DS2047`. This scope checks the same two independently released operations while preserving which exact reader supplies the list. [#45](https://github.com/gajo357/dsharplang/issues/45) [#725](https://github.com/gajo357/dsharplang/pull/725)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing inline owned propagation proof to immutable iteration bindings on the released reader's proven list. Keep Unit requirements for expression statements and final actions. Register no alias or live resource as a completed Result, and continue to require the final checked writer.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the supported boundary in `docs/features/DSharp_Implementation_Status.md`. Preserve prior assertions and contracts. Lifecycle, Result, iteration, async and interface prerequisites #17, #31, #39, #41, #43 and #44 are complete. Fixture migration and production binding retain their independent gates.

| #45 criterion | Planned verification |
| --- | --- |
| The chosen validator releases before its immutable result feeds the writer | Compare named and inline forms across conditional and exhaustive-match selections and both actor entries. Check validator refusal and cleanup precedence against a would-fail writer acquisition, then observe that the next writer uses the returned value. |
| Keep exact reader provenance, lexical ownership and wait rules | Reject copied Results and lists, fabricated input or arm results, unchecked arm conditions, live Invoke, changed relay input, missing writer continuation and unbound data. |
| Preserve completion and exact Invoke behavior | Execute continuing items, failure paths and an optional skipped batch. Continuing paths await Invoke with the original request and return its exact result. Retain all prior test identities. |

Use byte-verified archives and pinned SDK `11.0.100`. Run the exact CLI matrix, generated feature execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace. Repeat the new test three times with fixture cleanup and attempt unchanged trusted isolation and its runtime failure and recovery pilot.

### Verification results

- Exact base `cff21bbd6ba5d5b75307ead7824f653e61f4cfc8` accepted the four named validation controls and rejected the four equivalent inline bindings with `DS2047`. Candidate `94f8febf00aa78bc86c319161bfee8c5d404d03b` (tree `930969d7da5d8c91025bcf79d2edbd70be3de45e`) accepted all eight. The 36-row matrix retained all ten rejection probes on both snapshots.
- All 57 focused cases passed. The generated regression verifies that the selected validator releases before its immutable result feeds a separate writer. A validator refusal or cleanup fault stops a would-fail writer acquisition. The test covers both selected values, optional skip and the exact original Invoke request and reply.
- Standalone compiler passed 18 baseline and 629 feature cases (378 and 251), retained all 628 prior feature identities and passed the new case three additional times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- The unchanged JSON allocation test passed on exact main. Three candidate runs from the first archive exceeded its 17,800,000-byte limit at 18,043,440 or 20,140,624 bytes. The complete unchanged runtime suite passed in a fresh byte-verified candidate archive.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Propagate a selected reader result before its writer batch

Base `18e62b39a6b7a00bc80c911337ad24ea95d9fa40` on `main`. A checked writer batch can use the original
immutable result of its selected reader after the scope releases. Naming
the Result before applying `?` works for required and optional second
batches. The equivalent inline form reports `DS2047` before direct Invoke
and its ordinary relay. Accept inline propagation from a conditional or
exhaustive match of owned readers at this same checked boundary.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#726](https://github.com/gajo357/dsharplang/pull/726)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing completed
   scope and selection proof to the operand of an inline reader Result.
   Keep immutable conditions and match guards and the proven reader's
   own list, including the existing record and tuple projection path.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs`
   and update `docs/features/DSharp_Implementation_Status.md`. Preserve
   the existing assertions. The lifecycle, Result, sequential loop, async
   and interface prerequisites #17, #31, #39, #41, #43 and #44 are complete.
   The slice requires no new syntax or runtime interface.

| #45 criterion | Planned verification |
| --- | --- |
| Release the selected reader before consuming its Result | Compare four named controls and four inline forms on exact main and candidate. Exercise both reader selections and an optional skip. A reader refusal or cleanup fault prevents its writers and Invoke. |
| Keep the proven scope, original list and lexical bindings | Reject copied Results or lists, fabricated arms or sources, effectful selection, a live Invoke within the reader, missing checked work and data used outside the selected batch. |
| Preserve the actor wait boundary | Execute required and optional second batches through direct Invoke and ordinary relay with the original request and exact reply. Reject a changed relay argument. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact
CLI matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times with fixture cleanup. Attempt the existing trusted local
isolated verifiers and runtime failure and recovery pilot.

### Verification results

- Exact base `18e62b39a6b7a00bc80c911337ad24ea95d9fa40` accepted the four named controls and rejected the four corresponding inline selected-reader forms with `DS2047`. Candidate `f3ca3069f3e0f5c927a5c07c78a03b6f3547aac9` (tree `028a3b1edad4a25384dabf04e8b5faa4ace8ca8d`) accepted all eight forms. The 36-row matrix retained all ten rejection probes on both versions, including the out-of-scope reader binding.
- All 58 focused tests passed. The generated regression covers 18 continuing Invokes, 16 typed reader or writer refusals, 40 fault paths and eight located ownership rejections. The selected reader releases before its result is propagated and can fault before a writer opens. An optional skip avoids would-fail reader and writer acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 630 feature cases (379 and 251), retained all 629 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold. An initial run reported 18,043,440 bytes in the unchanged JSON allocation case against its 17,800,000-byte limit. The complete fresh-archive retry passed at the original threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Use one inline selected reader batch before direct Invoke

Base `188ff287d2c4bc8f3d0f87f9b04d9a3784d7dda9` on `main`. A direct handler can already complete one named conditional or match-selected reader Result and write over its released list. The equivalent inline reader works through an ordinary relay. Direct Invoke reports `DS2047` for that same single inline selected batch. This slice checks the standalone selected batch without a preceding reader or writer. [#45](https://github.com/gajo357/dsharplang/issues/45) [#727](https://github.com/gajo357/dsharplang/pull/727)

1. In `src/DSharp.Compiler/Compiler.cs`, allow the existing completed-reader proof for a single direct inline batch when its reader is proven by a conditional or exhaustive match. Preserve existing ordinary reader behavior, exact source list, completed writer and lexical ownership.
2. Add one generated regression in `tests/features/BatchWriterReleasedResultTests.cs` and record the tested behavior in `docs/features/DSharp_Implementation_Status.md`. Keep prior assertions. The lifecycle, Result, iteration, async and interface prerequisites #17, #31, #39, #41, #43 and #44 are complete. No syntax or runtime interface decision is required.

| #45 criterion | Planned verification |
| --- | --- |
| The single selected reader releases before any writer or Invoke | Compare named direct and inline relay controls with the same inline selections before direct Invoke. Exercise both reader arms, a typed reader refusal, a failed acquisition and cleanup fault precedence. |
| Prove owned source and immutable selection | Reject copied Results or lists, fabricated ownership, an unchecked selector or match guard, an unbound writer input and a live Invoke in a reader. Retain the ordinary single inline reader control. |
| The checked writer uses the released items and preserves the actor wait boundary | Observe written items via their typed writer refusals and preserve the exact original Invoke request and reply on continuing paths. Reject the missing writer. |

Use byte-verified archives and pinned SDK `11.0.100`. Run the exact CLI matrix and generated feature execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Retain prior test identities, repeat the new test three times with fixture cleanup, and attempt the unchanged trusted isolation and runtime failure/recovery pilot.

### Verification results

- Exact base `188ff287d2c4bc8f3d0f87f9b04d9a3784d7dda9` passed five controls for named direct, inline relay and ordinary inline readers and reported `DS2047` for the two inline direct forms. Candidate `9d80d04e2184e573a6151dbb418b1c1c9b9565d4` (tree `4396820261262384240d777b6d692becc93cf8b7`) passed all seven. The 32-row matrix retained nine rejection probes on both snapshots.
- All 59 focused tests passed. The generated regression verifies one checked batch without preceding resource work before direct Invoke, both reader alternatives, typed reader refusal and cleanup-fault precedence, and the original request and exact reply.
- Standalone compiler passed 18 baseline and 631 feature cases (380 and 251), retained all 630 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- The first standalone runtime run measured 20,140,632 bytes in the unchanged JSON allocation test against its 17,800,000-byte limit. A second byte-verified expansion of the exact candidate passed the complete suite at the original threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Use one inline selected reader batch in an awaited actor helper

Base `a262233c5b82cf9b0912b447a47dc67af51a5240` on `main`. A directly awaited same-actor helper can propagate the original named Result of a conditional or exhaustive match-selected reader. Its equivalent inline `?` reports `DS2047` before the helper can run its writer batch. Direct Invoke and ordinary relay already check the inline selection. This slice covers one complete batch inside the helper. [#45](https://github.com/gajo357/dsharplang/issues/45) [#728](https://github.com/gajo357/dsharplang/pull/728)

The six prerequisite issues #17, #31, #39, #41, #43 and #44 are closed as completed. The implementation reuses the existing checked selection, propagation and owned writer loop proof in `src/DSharp.Compiler/Compiler.cs`. It applies only to a complete helper prefix starting with an inline conditional or match reader. The existing helper entry and original-request checks still apply. Add generated execution and diagnostic coverage in `tests/features/BatchWriterReleasedResultTests.cs` and record the tested boundary in the implementation status. Host registration, durable waits and migration of legacy fixtures remain assigned to their existing issues.

| #45 criterion | Planned verification |
| --- | --- |
| Propagate the selected reader only after release and iterate its own immutable list | Compare the original named helper, unselected inline helper and direct controls against both inline selected helper forms. Execute both selection arms, including empty data and separate checked writers. |
| End the helper before later work when acquisition, refusal or cleanup fails | Execute a typed refusal, failed reader acquisition and reader cleanup fault. Check that cleanup supersedes refusal before writer acquisition and that a writer failure prevents Invoke. |
| Keep helper requests, ownership and waits constrained | Reject fabricated reader arms, impure conditions and guards, Result and list aliases, unproven lists, empty writer loops, live waits and changed helper or Invoke arguments. A successful call submits the original request exactly once and returns the dispatcher reply. |

Run byte-verified archive CLI comparisons, focused generated compiler tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Compare prior test identities and repeat the added generated case with fixture cleanup. The scope leaves the adopted syntax and provider contracts unchanged.

### Verification results

- Exact base `a262233c5b82cf9b0912b447a47dc67af51a5240` passed five direct, named helper and unselected helper controls. Both inline selected helper forms reported `DS2047`. Candidate `58a42625cc4ffbc8991f552ece47654a2a4212a4` (tree `7254fa525e501277f1924af4cd1cca504d541870`) passed all seven. The 38-row matrix retained twelve negative probes on both revisions.
- All 60 focused cases passed. Generated tests exercised both reader choices in both entry forms, empty data, typed refusal, acquisition and writer faults, and release precedence. The runtime fixture required the exact original request and dispatcher reply. Eleven negative compiler cases retained the original scope and helper restrictions.
- Standalone compiler passed 18 baseline and 632 feature cases (381 and 251), retained all 631 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities. The unchanged JSON allocation test measured 20,141,152 bytes against its 17,800,000-byte limit on the first run. The complete runtime suite passed in a fresh byte-verified expansion at the original threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Propagate the selected second reader in an actor helper

Base `23daa13da3daf219dadd4e7f8831c97cc4ae7429` on `main`. A directly awaited same-actor helper can complete a
first reader batch, then propagate a named Result from a selected second reader.
The equivalent inline Result fails with `DS2047` for both required and
optional second batches. The exact-main named conditional and match controls
compile. Extend the existing proof for a completed inline reader selection to
that second batch without changing the helper call or Invoke request.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#729](https://github.com/gajo357/dsharplang/pull/729)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the existing inline selected
   reader proof for the required second stage and for an optional batch arm.
   Require the exact released reader's immutable list and checked writers.
   Preserve lexical scope, purity checks and the awaited helper's input proof.
2. In `tests/features/BatchWriterReleasedResultTests.cs`, add one generated
   regression. Record the checked forms in
   `docs/features/DSharp_Implementation_Status.md`. Keep prior assertions.
   Lifecycle, Result, iteration, async and interface prerequisites #17, #31,
   #39, #41, #43 and #44 are complete. This uses established syntax and the
   existing resource interface.

| #45 criterion | Planned verification |
| --- | --- |
| Release the selected second reader before its writers | Check four named controls and four inline forms on exact main and candidate. Execute both selections, typed refusal, cleanup precedence, and a second-batch skip after mandatory first work. |
| Keep ownership and provenance | Reject copied results and lists, the first reader's list in the second batch, a fabricated arm, effectful selection, live Invoke within the reader and missing writer work. Check that second-arm data stays lexical. |
| Retain actor boundary behavior | Execute the original request and exact dispatcher reply through the directly awaited helper. Reject a computed helper argument and a changed Invoke request. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact CLI
matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new case
three times and verify cleanup. Attempt the existing local trusted isolated
verifiers and runtime failure and recovery pilot.

### Verification results

- Exact base `23daa13da3daf219dadd4e7f8831c97cc4ae7429` accepted the four named controls and rejected the four corresponding inline second-reader forms with `DS2047`. Candidate `f9759074043c30e3eb93fc89bfe39533784db156` (tree `eff9f75886a83eb6b159d91adaf66d83f58725e0`) accepted all eight forms. The 38-row matrix retained all eleven rejection probes on both versions, including the out-of-scope reader binding.
- All 61 focused tests passed. The generated regression covers 18 continuing Invokes, 16 typed reader or writer refusals, 44 fault paths and ten located ownership rejections. The selected reader releases before its result is propagated and can fault before a writer opens. An optional skip avoids would-fail reader and writer acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 633 feature cases (382 and 251), retained all 632 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Continue an awaited helper after its first inline selected reader batch

Base `34ad2c8a4c36cfbfbdf0c7080a77c9bb20e3968d` on `main`. A directly awaited same-actor helper can finish an inline conditional or exhaustive match-selected reader as its only batch, or run it as the second batch. The same helper can start with a named selected reader before a required or optional second batch. Propagating that first selected reader inline currently reports `DS2047` for all four equivalent forms. [#45](https://github.com/gajo357/dsharplang/issues/45) [#730](https://github.com/gajo357/dsharplang/pull/730)

Reuse the existing batch proof in `src/DSharp.Compiler/Compiler.cs` and pass its end and verified immutable values through the existing second-stage proof. A second writer still uses its own released reader list. The original helper request, lexical bindings and live-wait rules continue to apply. Add generated execution and diagnostic coverage in `tests/features/BatchWriterReleasedResultTests.cs` and record the tested behavior in the implementation status. Prerequisites #17, #31, #39, #41, #43 and #44 are complete. The change uses existing syntax and the existing resource contract.

| #45 criterion | Planned verification |
| --- | --- |
| Release the selected first reader and finish its writers before the next stage | Compare four named controls with four corresponding inline helper forms. Execute both selection paths, first acquisition and writer failures, first typed refusal and release precedence. |
| Preserve independent second ownership | Exercise successful required and selected second batches and a skip after mandatory first work. Reject copied or reused lists, fabricated first reader work, unsafe guards and live invocation in the reader. |
| Preserve the helper entry boundary | Verify the original request and exact reply after continuation. Reject substituted requests and computed helper arguments. |

Run exact byte-verified archive CLI comparisons, focused generated compiler cases, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Compare prior test identities, repeat the new generated case three times and verify fixture cleanup. The scope needs no new dependency, syntax, registration or durability decision.

### Verification results

- Exact base `34ad2c8a4c36cfbfbdf0c7080a77c9bb20e3968d` passed four named first-reader controls. All four inline first-reader forms reported `DS2047`. Candidate `e1cd78b48312748c13d1b12278cc0d8ffec16b3f` (tree `52cf6d70953f9b827712532666c17dfcf892a039`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 62 focused cases passed. Generated tests exercised both selection branches, typed first reader and writer refusal, first acquisition and cleanup precedence, immutable first-reader metadata used for second acquisition, and an optional second skip after mandatory first work. The fixture verified the original request and exact dispatcher reply and rejected nine invalid variants.
- Standalone compiler passed 18 baseline and 634 feature cases (383 and 251), retained all 633 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- The draft generated fixture was corrected to use the compiler's existing checked acquisition inputs before final execution. The compiler baseline passed before a Cloud reconnect. The unfinished feature verification resumed on the same exact archive with the original complementary filters.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Propagate two selected reader results before direct Invoke

Base `7a2309618e41732c55f107fa24194ecca92f7e31` on `main`. Each independently selected reader can already
release and feed its own writer batch. Direct Invoke accepts the equivalent
named second Result and an ordinary relay accepts two inline selections.
Direct Invoke reports `DS2047` when both selected Results are propagated
inline. Accept the two proven inline selections before direct Invoke.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#731](https://github.com/gajo357/dsharplang/pull/731)

1. In `src/DSharp.Compiler/Compiler.cs`, extend the existing second-stage
   gate when both readers are inline selections. Reuse the complete scoped
   reader and writer-loop proof for each batch. Preserve the requirement
   that each loop uses its own reader's immutable data.
2. Add one generated case in `tests/features/BatchWriterReleasedResultTests.cs`
   and document the checked form in `docs/features/DSharp_Implementation_Status.md`.
   Keep prior assertions. Lifecycle, Result, sequential loop, async and
   interface prerequisites #17, #31, #39, #41, #43 and #44 are complete.
   This uses established syntax and the existing scoped ownership rules.

| #45 criterion | Planned verification |
| --- | --- |
| Release both selected readers before their writers | Compile the named and ordinary-relay controls and all four direct selection combinations on exact main and candidate. Execute both selections per batch and check acquisition, release, typed refusal and fault precedence. |
| Keep the source and scope for each batch | Reject copied results and lists, the first reader's list in the second loop, fabricated arms, effectful selectors, a live Invoke in a reader, and missing writer work. |
| Preserve Invoke behavior | Execute direct Invoke with the original request and exact dispatcher reply. Retain existing ordinary-relay request checks and preserve rejection of out-of-scope data. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact CLI
matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times and verify cleanup. Attempt the current local trusted
isolated verifiers and runtime failure and recovery pilot.

### Verification results

- Exact base `7a2309618e41732c55f107fa24194ecca92f7e31` accepted the four named or ordinary-relay controls and rejected the four corresponding two-inline-reader forms with `DS2047`. Candidate `4323652428aab12f2b539ce3b7f43ee8d81f35f4` (tree `cc2565bf32ab1bab1c3ef7f709bd7d38f936191a`) accepted all eight forms. The 40-row matrix retained all twelve rejection probes on both versions, including the out-of-scope iteration binding.
- All 63 focused tests passed. The generated regression covers 20 continuing Invokes, 24 typed reader or writer refusals, 48 fault paths and eleven located ownership rejections. Each reader releases before its result feeds its own writers. First-stage refusal or fault prevents second-stage acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 635 feature cases (384 and 251), retained all 634 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold. The first full runtime run hit the existing JSON allocation check at 20,140,616 bytes. The complete fresh-archive retry passed at the unchanged limit of 17,800,000 bytes.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Continue direct Invoke after a selected first reader and a fixed second reader

Base `24049da19f3239b36fabb84f21b9cac5315a709f` on `main`. A direct handler can finish two inline selected reader batches. It can also finish an inline selected first reader followed by a named fixed second reader. Referencing the fixed second reader's Result through inline `?` instead reports `DS2047`. This slice checks that fixed `using` after a completed conditional or exhaustive match-selected first batch. [#45](https://github.com/gajo357/dsharplang/issues/45) [#732](https://github.com/gajo357/dsharplang/pull/732)

Reuse the existing complete reader and writer-loop proof for both batches in `src/DSharp.Compiler/Compiler.cs`. The fixed second reader retains its own result and list even when its acquisition uses released first-reader metadata. Keep the existing ownership diagnostics for aliases, cross-sourced writers, live waits and the reverse fixed-first arrangement. Add generated execution and located diagnostic coverage in `tests/features/BatchWriterReleasedResultTests.cs` and record the tested scope in the implementation status. The six prerequisites #17, #31, #39, #41, #43 and #44 are merged. The slice uses existing syntax and resource contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Complete the selected first reader and writers before the fixed reader opens | Compare named and two-selected controls with both new inline cases. Execute both first selections, typed refusals, failure ordering and cleanup precedence. |
| Use the fixed reader's own data | Exercise immutable first-reader metadata in second acquisition and a second-reader empty list. Reject copied results and lists, a substituted list, unowned work and live Invoke within a scope. |
| Preserve the direct Invoke boundary | Verify the original request and exact dispatcher reply. Retain the fixed-first rejection and the existing ordinary-relay controls. |

Run the exact archive CLI matrix, focused generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Compare prior test identities, repeat the new case three times and verify fixture cleanup. This compiler slice needs no new dependency, host registration or durable provider decision.

### Verification results

- Exact base `24049da19f3239b36fabb84f21b9cac5315a709f` passed six named, two-selected direct and ordinary-relay controls. Both selected-first and fixed-second direct forms reported `DS2047`. Candidate `1d94f08ffffcefecf8305acc3987f354fc600917` (tree `cef57eea30e9083cadd947c7787c0112d7bc29b0`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 64 focused cases passed. Generated tests exercised both first-reader choices, an empty second reader result, refusal and fault precedence, and immutable first-reader metadata in the fixed acquisition. The fixture verified the original request, exact dispatcher reply and ten located ownership rejections.
- Standalone compiler passed 18 baseline and 636 feature cases (385 and 251), retained all 635 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities. The unchanged JSON allocation test measured 18,043,440 bytes against its 17,800,000-byte limit on the first run. The complete runtime suite passed in a fresh byte-verified expansion at the original threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Check the fixed second reader's per-item guard in a directly awaited helper

Base `2cb47c4307106e7a07123b8ad5ea16d20509a309` on `main`. The selected first reader releases before its own
writer loop. The fixed second reader already supports a typed per-item guard
before direct Invoke. The same helper with a named or selected second reader
also works. A directly awaited helper rejects the combination of a selected
first reader, a fixed inline second Result and a pure guard over that second
reader's list. Both conditional and match first-reader forms report `DS2047`.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#733](https://github.com/gajo357/dsharplang/pull/733)

1. In `src/DSharp.Compiler/Compiler.cs`, route the helper's second batch
   through the existing complete inline-reader proof after an independently
   checked inline first selection. The second loop remains tied to its own
   original reader data, and its continuing path must do checked owned work.
2. Add one case in `tests/features/BatchWriterReleasedResultTests.cs` for
   both first selections, and record verified behavior in
   `docs/features/DSharp_Implementation_Status.md`. Preserve prior tests,
   aliases, lexical scope, the original helper input and the live-wait rule.

The existing Result, sequential loop, lifetime, async and interface
prerequisites #17, #31, #39, #41, #43 and #44 are merged. The change uses
existing syntax and runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Release each reader before using its immutable results | Compile both guarded fixed inline forms and the direct, named and selected controls on exact main and candidate. Execute both branch forms and exercise reader and writer faults. |
| Preserve ownership through typed refusals | Show that the first refusal or fault prevents the second acquisition, the item's guard runs after the second read releases, and a typed refusal skips that writer, later items and Invoke. |
| Reject unsupported flows | Preserve the diagnostic for copied and cross-batch lists, fabricated or aliased Result values, effectful guards, live waits and changed helper inputs. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact CLI
matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times and verify cleanup. Attempt local trusted isolated
verifiers and the runtime failure and recovery pilot.

### Verification results

- Exact base `2cb47c4307106e7a07123b8ad5ea16d20509a309` accepted the six direct, named or selected controls and rejected the two corresponding helper forms with a fixed inline second reader with `DS2047`. Candidate `6d427af9c45f1fa94e2519ff51a177ff59a919ef` (tree `bb51e0b5988f56c4b98850eebdf97be08a46dabc`) accepted all eight forms. The 40-row matrix retained all twelve rejection probes on both versions, including the out-of-scope iteration binding.
- All 65 focused tests passed. The generated regression covers 8 continuing Invokes, 14 typed guard, reader or writer refusals, 26 fault paths and nine located ownership rejections. Each reader releases before its result feeds its own writers. First-stage refusal or fault prevents second-stage acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 637 feature cases (386 and 251), retained all 636 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Check item guards in an optional fixed second reader batch

Base `6b263eb28e1ad444ec6bd7bf1754fee2a98df18f` on `main`. A directly awaited same-actor helper can guard items from the fixed inline second reader after a selected first batch. The same checked fixed reader and per-item guard in either arm of an optional second batch reports `DS2047`. Named and selected second readers already support the optional arm. [#45](https://github.com/gajo357/dsharplang/issues/45) [#734](https://github.com/gajo357/dsharplang/pull/734)

Reuse the existing verified second reader proof for the optional arm in `src/DSharp.Compiler/Compiler.cs`. Keep the released reader as the source of its own writer list, an empty opposite arm, lexical data and the original helper request. Add generated execution and diagnosed rejection cases in `tests/features/BatchWriterReleasedResultTests.cs`, then record the tested boundary in the implementation status. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. No syntax, provider or host decision changes.

| #45 criterion | Planned verification |
| --- | --- |
| Complete the first batch before starting or skipping the second | Compare required, named and selected controls with inline fixed readers in both optional arm positions. Execute the skipped arm with failing second acquisition inputs, and fail the first writer on a skipped path. |
| Release the fixed reader before testing its own list items | Verify both first selections and both arm positions, reader refusal and cleanup fault precedence, guard refusal, and continuing writer work. Reject repeated or aliased ownership inputs, fabricated readers, effectful guards and live Invoke. |
| Preserve the exact invocation and lexical boundary | Check the original request and dispatcher reply. Reject changed helper input and reading the optional list outside its arm. |

Run the exact byte-verified archive CLI matrix, generated compiler tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Compare existing test identities, repeat the new generated case three times and verify fixture cleanup.

### Verification results

- Exact base `6b263eb28e1ad444ec6bd7bf1754fee2a98df18f` passed six required, optional named and optional selected controls. All four guarded optional fixed-reader forms reported `DS2047`. Candidate `385e06cce5e9ff0812284162924dd4a96f8df408` (tree `9e49446e2ac94f142846cd4bc2092b9239f124e6`) passed all ten. The 44-row matrix retained twelve negative probes on both revisions.
- All 66 focused cases passed. Generated tests exercised both first-reader choices and optional arm positions, mandatory first work when skipping, fixed-reader release precedence and typed per-item refusal. The fixture verified the original request, exact dispatcher reply and nine located ownership rejections.
- Standalone compiler passed 18 baseline and 638 feature cases (387 and 251), retained all 637 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Guard items in the required reader batch after an optional first batch

Base `84dc602d84446a1607d1b1d3197f964237a0b4d5` on `main`. An awaited actor helper can already complete or
skip an optional first reader batch before a required second reader.
Direct Invoke accepts a pure per-item guard over the fixed second reader's
inline Result. The equivalent helper reports `DS2047` in both optional
arm positions and with either conditional or match in the first reader,
even though its named and selected second-reader controls pass.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#735](https://github.com/gajo357/dsharplang/pull/735)

1. In `src/DSharp.Compiler/Compiler.cs`, allow the already checked
   optional first batch to supply the preceding-stage proof for the
   helper's required fixed inline second reader. Keep the second writer
   loop on its own released data and require the second batch.
2. Add an executed feature case in
   `tests/features/BatchWriterReleasedResultTests.cs`. Record verified
   behavior in `docs/features/DSharp_Implementation_Status.md`. Reuse
   existing syntax and runtime contracts. No public decision is needed.
3. Keep previous rejection assertions. The Result, lifetime, loop,
   async and interface prerequisites #17, #31, #39, #41, #43 and #44
   are merged.

| #45 criterion | Planned verification |
| --- | --- |
| Scope reader ownership across optional and required work | Compile both first-arm positions and both selectors with exact control and rejection probes. Execute runs and skips and show that a skipped first scope does not skip the required second batch. |
| Release before using immutable data or returning a typed refusal | Execute continuing Invoke, typed refusals, both stages' fault precedence and failures that must prevent later acquisition. Verify original Invoke request and reply. |
| Reject unsupported lifetimes and aliases | Reject first-arm locals outside their arm, aliases, fabricated Results, live waits, impure guards, changed helper input and two optional batches. |

Use byte-verified external archives and pinned SDK `11.0.100`. Run the
exact CLI matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times and verify cleanup. Attempt the trusted local isolated
checks and runtime failure and recovery pilot.

### Verification results

- Exact base `84dc602d84446a1607d1b1d3197f964237a0b4d5` accepted four direct, named or selected controls and rejected four guarded helper forms after an optional first batch with `DS2047`. Candidate `a987d69c81bf10aeeeb624e0cad1bce638a88df0` (tree `e283df086ee9bdefb791e0015b471c20c33a3059`) accepted all eight forms. The 40-row matrix retained all twelve rejection probes on both versions, including the out-of-scope iteration binding.
- All 67 focused tests passed. The generated regression covers 20 continuing Invokes, 28 typed guard, reader or writer refusals, 52 fault paths and nine located rejection cases. Each reader releases before its result feeds its own writers. First-stage refusal or fault prevents second-stage acquisition. Successful Invokes receive the original request and return the exact dispatcher reply.
- Standalone compiler passed 18 baseline and 639 feature cases (388 and 251), retained all 638 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Guard items in the optional fixed first reader batch

Base `3969cbb4be03a787d22b3ec4ce9a87973acf68c6` on `main`. A directly awaited actor helper can skip or complete its first reader batch before an independent required second batch. The landed compiler accepts an unguarded fixed inline first reader and guarded named and selected reader controls. It reports `DS2047` when either arm uses a fixed inline reader's released Result for a guarded first writer loop. [#45](https://github.com/gajo357/dsharplang/issues/45) [#736](https://github.com/gajo357/dsharplang/pull/736)

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the checked inline reader and writer loop proof for the optional first arm. Test that the fixed reader still finishes and releases before any loop guard or writer, and that its own immutable list supplies the loop.
2. Keep the opposite arm empty and require the separately checked second batch on every continuing path. Keep the same directly awaited helper signature and original Invoke request. The Result, lifetime, iteration, async and interface prerequisites #17, #31, #39, #41, #43 and #44 are merged. No public contract decision is needed.
3. Add one generated execution case with located rejections in `tests/features/BatchWriterReleasedResultTests.cs`. Record the verified boundary in `docs/features/DSharp_Implementation_Status.md` and retain existing test assertions.

| #45 criterion | Planned verification |
| --- | --- |
| Keep checked ownership per selected scope | Compare both fixed inline guarded arms to the unguarded, named and selected controls. Verify that skipping first work still executes separately required work and reject two optional batches. |
| Complete cleanup before using the released Result | Execute successful Invoke, typed guard or reader refusal, and acquisition or cleanup faults. Verify which outcome wins and that refusal or fault prevents later acquisition. |
| Limit data and waits to the proven scope | Reject fabricated Results, Result or list aliases, effects inside guards, live Invoke, missing writers, leaked first-arm bindings and a changed helper request. Verify original request and exact dispatcher reply. |

Use byte-verified external archives and pinned SDK `11.0.100`. Run the exact CLI matrix, generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and whitespace checks. Repeat the new test three times and verify fixture cleanup. Attempt the local isolated verifiers and runtime failure and recovery pilot.

### Verification results

- Exact base `3969cbb4be03a787d22b3ec4ce9a87973acf68c6` passed three unguarded, named and selected controls. Both guarded optional fixed first-reader forms reported `DS2047`. Candidate `f23e78ea9354c10f4b04be46f1c81d5ed87042ac` (tree `7d26e25bf898a0fd58cbfc8f936e2e4962fd4891`) passed all five. The 24-row matrix retained seven negative probes on both revisions.
- All 68 focused cases passed. Generated tests exercised both optional arm positions, mandatory second work when skipping, fixed-reader release precedence and typed per-item refusal. The fixture verified the original request, exact dispatcher reply and nine located ownership rejections.
- Standalone compiler passed 18 baseline and 640 feature cases (389 and 251), retained all 639 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare writer items from a single fixed inline reader in an awaited helper

Base `b847c75de7dd2444c39beae8cef0e32714dfcff5` on `main`. A directly awaited actor helper can propagate a
single fixed reader's Result inline before a writer loop with no item
preparation. Its named and selected reader forms also allow immutable
writer settings and pure typed guards. Both preparation forms report
`DS2047` after the otherwise equivalent fixed inline reader.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#737](https://github.com/gajo357/dsharplang/pull/737)

1. In `src/DSharp.Compiler/Compiler.cs`, apply the existing complete
   inline batch proof to one fixed reader before a directly awaited
   helper's final Invoke. The proof must cover the whole preparation
   and the writer loop must consume that reader's immutable data.
2. Add an executed feature case in
   `tests/features/BatchWriterReleasedResultTests.cs` and update
   `docs/features/DSharp_Implementation_Status.md` from observed results.
   Preserve prior behavior for optional and sequential batches, actor
   parameters, Result values, aliases and live waits.
3. The merged prerequisites are #17, #31, #39, #41, #43 and #44. The
   change uses existing syntax and runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Release before using the reader's immutable data | Compare fixed guard and settings forms with unprepared, named and selected controls on exact main and candidate. Execute guarded, prepared and combined paths. |
| Keep work scoped across early returns and faults | Check typed refusals before writers, acquisition and cleanup fault precedence, and exact original Invoke request and reply. |
| Preserve owned-list provenance and wait restrictions | Reject aliases, fabricated data, impure preparation, a live wait, missing writer work and an unsupported subsequent batch. |

Use byte-verified external archives and SDK `11.0.100`. Run exact CLI
probes, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
test three times and verify cleanup. Attempt local trusted isolated
checks and the runtime failure and recovery pilot.

### Verification results

- Exact base `b847c75de7dd2444c39beae8cef0e32714dfcff5` accepted five unprepared, named, selected or derived-request controls and rejected three prepared fixed inline helper forms with `DS2047`. Candidate `c458792d850f9ab7eeb27123789f5e9cdde32523` (tree `7199c1e842a4864221fdacb33c8611f84742351d`) accepted all eight forms. The 40-row matrix retained all twelve rejection probes on both versions, including the out-of-scope iteration binding.
- All 69 focused tests passed. The generated regression executes the guard, per-item settings and combined forms. It shows that reader release precedes item preparation, typed refusal skips writers, per-item settings affect acquisition, and the successful Invoke preserves the original request and reply. A compile control preserves the existing distinct typed Invoke request built from released reader data.
- Standalone compiler passed 18 baseline and 641 feature cases (390 and 251), retained all 640 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare items from a fixed second reader after a named first batch

Base `03f7d0be2d86b820b51e089ac4f4ed79e291a348` on `main`. A directly awaited actor helper can complete a reader batch through its original named Result and then run a required or optional checked second reader. The landed compiler accepts the unprepared, named and selected second-reader controls. It reports `DS2047` for guards and immutable writer settings after a fixed inline second reader in a required stage or either optional arm. [#45](https://github.com/gajo357/dsharplang/issues/45) [#738](https://github.com/gajo357/dsharplang/pull/738)

1. In `src/DSharp.Compiler/Compiler.cs`, retain the named first batch proof and let it qualify the second reader for the existing checked inline batch proof. Apply the proof to the whole second writer loop and keep the optional arm empty on the skipped path.
2. Add one executed case in `tests/features/BatchWriterReleasedResultTests.cs`. Keep separately released readers, each loop's own list, original Invoke request and existing assertions. Update `docs/features/DSharp_Implementation_Status.md` with the verified behavior.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. This work uses existing syntax and runtime contracts. No public contract decision is needed.

| #45 criterion | Planned verification |
| --- | --- |
| Release before per-item preparation | Compare fixed required and optional second readers with named, selected and unprepared controls. Execute prepared writes or refusal after release in each new path. |
| Keep the first batch required on every continuing path | Check first reader and writer failures, second-reader failure and release precedence, and a skipped second arm with its inputs configured to fault. Verify original Invoke request and reply. |
| Keep data within checked lifetimes | Reject aliases, cross-source loops, fabricated Results, effectful preparation, live Invoke and missing writers. Retain the earlier rejection for two fixed inline batches with unproven first-stage preparation. |

Use byte-verified external archives and pinned SDK `11.0.100`. Run the exact CLI comparisons, generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and whitespace checks. Repeat the generated case three times and verify cleanup. Attempt the local trusted isolation and runtime recovery pilot.

### Verification results

- Exact base `03f7d0be2d86b820b51e089ac4f4ed79e291a348` passed four unprepared, named or selected controls. All three prepared fixed second-reader forms reported `DS2047`. Candidate `495e315992f7f145247a995bc7a0715664c7dfb1` (tree `22e0b9d9aa8222cf88723f69c2da75fc381c15b3`) passed all seven. The 34-row matrix retained ten negative probes on both revisions.
- All 70 focused cases passed. Generated tests exercised required and optional second stages, mandatory first work when skipping, fixed-reader release precedence and typed per-item refusal. The fixture verified the original request, exact dispatcher reply and nine located ownership rejections.
- Standalone compiler passed 18 baseline and 642 feature cases (391 and 251), retained all 641 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Compute immutable acquisition settings before a checked helper reader batch

Base `a124be168617372a379ffb422ff57a264e7c5df5` on `main`. A directly awaited actor helper already passes
pure acquisition expressions inline to a fixed, named or selected reader.
Extracting those same expressions into immutable helper locals before the
reader reports `DS2047`, even though the helper still releases the owned
reader before its writer loop and final Invoke.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#739](https://github.com/gajo357/dsharplang/pull/739)

1. In `src/DSharp.Compiler/Compiler.cs`, let the same-actor helper bind
   leading pure data before one complete reader batch. Reuse the existing
   reader, writer-list and pure-expression checks, including original
   input and live-wait restrictions.
2. Add one generated feature case in
   `tests/features/BatchWriterReleasedResultTests.cs` and update
   `docs/features/DSharp_Implementation_Status.md` from actual evidence.
   Preserve existing tests, sequential and optional behavior, and lexical
   and ownership safeguards.
3. The existing Result, lifetime, loop, async and interface prerequisites
   #17, #31, #39, #41, #43 and #44 are merged. This uses existing syntax
   and runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Compute acquisition settings before entering a checked scope | Compare the fixed, named and selected forms against equivalent inline controls. Execute selected acquisition and cleanup settings, prove failed acquisition releases nothing, and preserve the existing restriction on checked arithmetic in these settings. |
| Preserve release and ownership through writer work and Invoke | Exercise typed refusal and failure order, immutable data, the owned list and exact original Invoke request and reply. |
| Preserve unsupported-boundary diagnostics | Reject effectful settings, out-of-scope items, aliases, a live wait, replacement input, fabricated data and preparation without one complete batch. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact CLI
matrix, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times and verify cleanup. Attempt local trusted isolated
checks and the runtime failure and recovery pilot.

### Verification results

- Exact base `a124be168617372a379ffb422ff57a264e7c5df5` accepted the three equivalent inline controls and rejected the three forms with leading immutable local settings with `DS2047`. Candidate `62484e97f58d399fba589a506a74da87d6b0ff06` (tree `6f0cfe198eb2e0e91d01033f5f993d1fba7be814`) accepted all six forms. The 40-row matrix retained all fourteen rejection probes on both versions, including the out-of-scope iteration binding.
- All 71 focused tests passed. The generated regression executes fixed, named and selected readers with leading settings. It checks evaluation before acquisition, cleanup before writers, typed refusal and the original Invoke request and reply.
- Standalone compiler passed 18 baseline and 643 feature cases (392 and 251), retained all 642 prior feature identities and passed the new case three more times with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare acquisition settings inside an optional helper batch

Base `befebc7fcccc4f985e5cb0f3f2e6221ef521aadb` on `main`. A directly awaited same-actor helper can pass acquisition settings inline in an optional reader batch. It can also name immutable settings before a single required batch. The exact landed compiler reports `DS2047` for four equivalent forms that bind those settings inside the optional arm before its reader and writers. [#45](https://github.com/gajo357/dsharplang/issues/45) [#740](https://github.com/gajo357/dsharplang/pull/740)

1. In `src/DSharp.Compiler/Compiler.cs`, check leading pure immutable bindings in the optional arm's own data set. Reuse the checked inline and named reader proofs for the complete remainder of the arm. The reader's own released list must still supply its writers.
2. Add one generated case in `tests/features/BatchWriterReleasedResultTests.cs` and record demonstrated behavior in `docs/features/DSharp_Implementation_Status.md`. Retain the other required batch, empty opposite arm, exact Invoke request, existing assertions and lexical limits.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. This work uses existing syntax and runtime contracts. No public contract decision is needed.

| #45 criterion | Planned verification |
| --- | --- |
| Bind immutable settings before acquisition within the arm | Compare fixed, named and selected forms against existing inline settings controls. Execute both arm positions, skips with faulty settings, and acquisition and cleanup fault precedence. |
| Complete the required work and use each released reader's own list | Exercise both stage orders, typed refusal and the exact original request and reply. Reject cross-source lists, aliases, fabricated data and missing writers. |
| Preserve lexical scope and actor wait restrictions | Reject arithmetic and effectful settings, references to settings outside their arm, live Invoke and changed actor input. Keep two optional batches and global preparation followed by two batches rejected. |

Use byte-verified external archives and SDK `11.0.100`. Run exact CLI probes, generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new case three times and verify cleanup. Attempt local trusted isolation and its runtime failure and recovery pilot.

### Verification results

- Exact base `befebc7fcccc4f985e5cb0f3f2e6221ef521aadb` passed four inline or single-batch controls. All four arm-local settings forms reported `DS2047`. Candidate `5375d07aab731ca702811fa4cee36f6abab548a7` (tree `a8e5c942b841b4c059638fd44b6a6ef95eb27ac1`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 72 focused cases passed. Generated tests exercised both optional batch positions and arm orders, mandatory work when skipping, acquisition and cleanup precedence, and typed reader refusal. The fixture verified the original request, exact dispatcher reply and eleven located rejections.
- Standalone compiler passed 18 baseline and 644 feature cases (393 and 251), retained all 643 prior feature identities and passed three additional replays with fixture cleanup. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare items from a reader that returns an immutable list directly

Base `036d8bb6a84fa5fa5a8464c7557cf6ab4d9914b5` on `main`. A directly awaited helper can materialize a
single reader's plain immutable list and use it in an owned writer loop
before Invoke. Pure item guards and writer settings work when that reader
returns a Result. The equivalent guard, settings and combined forms
report `DS2047` when the reader returns its immutable list directly.
[#45](https://github.com/gajo357/dsharplang/issues/45) [#741](https://github.com/gajo357/dsharplang/pull/741)

1. In `src/DSharp.Compiler/Compiler.cs`, use the existing per-item proof
   for a single fully checked reader that returns immutable data
   directly. Require its own materialized writer-list source and a
   checked writer on continuation.
2. Add generated execution and rejection cases in
   `tests/features/BatchWriterReleasedResultTests.cs` and update
   `docs/features/DSharp_Implementation_Status.md` from the evidence.
   Preserve the original same-type request, existing distinct typed
   request support, and the stage and ownership checks.
3. The merged prerequisites are #17, #31, #39, #41, #43 and #44. The
   change uses existing syntax and runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Release before using the reader's immutable data | Compare the plain and Result reader controls and execute guard, settings and combined forms. |
| Preserve scope, early return and failure order | Check faults and cleanup before Invoke, typed guards before writer acquisition, per-item writer settings and the original request and reply. |
| Preserve lifetime and list provenance | Reject copied or substituted lists, fabricated data, effectful preparation, a live wait, missing writer work and an unsupported subsequent batch. |

Use byte-verified external archives and SDK `11.0.100`. Run exact CLI
probes, generated execution, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new
case three times and verify cleanup. Attempt the trusted local isolated
checks and runtime failure and recovery pilot. Keep the existing TRX
size and discovery guards.

### Verification results

- Exact base `036d8bb6a84fa5fa5a8464c7557cf6ab4d9914b5` accepted five unprepared, typed-request or Result-reader controls and rejected three prepared plain-reader forms with `DS2047`. Candidate `8154c8ee02dae3da28a1d46c2823200b393091ff` (tree `1358accacd9abc169ac711de8f77f842997011ad`) accepted all eight forms. The 40-row matrix retained all twelve rejection probes on both versions, including the out-of-scope iteration binding.
- All 73 focused tests passed. The generated regression executes pure guards, writer settings and both together after the plain reader releases. It checks that typed refusal prevents a writer acquisition, verifies failure precedence and the original Invoke request and reply, and compiles a previously valid distinct typed request.
- Standalone compiler passed 18 baseline and 645 feature cases (394 and 251), retained all 644 prior feature identities and passed the new case three more times with fixture cleanup. The first feature report was 508867 bytes against the unchanged 512000-byte limit. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities in a fresh byte-verified archive with the original allocation threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare items from a plain reader in an optional helper arm

Base `321a8ec4ca3727ca73bb31ec20c1dde18a658b55` on `main`. A directly awaited helper can prepare items after a plain reader releases in a single required batch. A plain reader can also run in an optional arm when its loop immediately writes. The landed compiler reports `DS2047` for pure guards and writer settings in that optional loop, although the equivalent Result-reader and unprepared controls compile. [#45](https://github.com/gajo357/dsharplang/issues/45) [#742](https://github.com/gajo357/dsharplang/pull/742)

1. In `src/DSharp.Compiler/Compiler.cs`, let a completed plain reader prove its own list to the existing per-item checks in the optional arm. Keep the existing proof that the reader owns its loop input and each continuing iteration has checked writer work.
2. Add one generated case in `tests/features/BatchWriterReleasedResultTests.cs` and update `docs/features/DSharp_Implementation_Status.md` from observed results. Keep the required other batch, empty opposite arm, exact original Invoke request, and existing test assertions.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. This work uses existing syntax and runtime contracts. No public contract decision is needed.

| #45 criterion | Planned verification |
| --- | --- |
| Release before per-item guard or writer settings | Compare the fixed plain and Result-reader controls. Execute pure guards and immutable settings in either optional position before a checked writer. |
| Preserve mandatory work, refusal, and cleanup order | Execute skipped arms with failing optional inputs, mandatory-stage faults, typed guard refusal and release precedence. Check the exact original Invoke request and reply. |
| Keep data and waits within checked lifetimes | Reject aliases, fabricated and cross-source lists, impure preparation, live waits, missing writers, two optional batches and unsupported unselected sequences. Check lexical scope and unchanged helper input. |

Use byte-verified external archives and SDK `11.0.100`. Run the exact CLI matrix, generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new case three times and verify cleanup. Attempt trusted local isolation and its runtime failure and recovery pilot. Keep the existing report size and discovery safeguards.

### Verification results

- Exact base `321a8ec4ca3727ca73bb31ec20c1dde18a658b55` passed four unprepared, Result-reader or single-batch controls. All four prepared optional plain-reader forms reported `DS2047`. Candidate `f0bd221a5bc13abe45d8e672c568d8c58f3851c0` (tree `44dd99bdf852ab47267d04b519630ace1e8ef9c7`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 74 focused cases passed. Generated tests exercised both optional batch positions and arm orders, mandatory work when skipping, acquisition and cleanup precedence, and typed guard and writer refusal. The fixture verified the original request, exact dispatcher reply and eleven located rejections.
- Standalone compiler passed 18 baseline and 646 feature cases (395 and 251), retained all 645 prior feature identities and passed three additional replays with fixture cleanup. The first feature report was 510123 bytes against the unchanged 512000-byte limit. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Bind plain-reader acquisition settings inside an optional helper arm

Base b861ac2c40fbe88c296e5ff6128efd1d05af1d7e on main. A directly awaited
same-actor helper can bind immutable acquisition settings in a
Result-reader arm or use a plain reader with inline settings and
checked writer preparation. On exact main all four inline controls
compile, and moving those settings into immutable arm-local bindings
before a plain reader reports DS2047. [#45](https://github.com/gajo357/dsharplang/issues/45) [#741](https://github.com/gajo357/dsharplang/pull/741) [#743](https://github.com/gajo357/dsharplang/pull/743)

1. In src/DSharp.Compiler/Compiler.cs, let the checked optional arm
   locate its plain reader after leading pure immutable bindings.
   Require the completed reader and its own list before checking the
   following projections, guards and writer loop. Preserve the
   existing Result-reader paths and keep those locals inside the arm.
2. Add a generated regression in
   tests/features/BatchWriterReleasedResultTests.cs. Update
   docs/features/DSharp_Implementation_Status.md with observed
   behavior. Keep existing assertions, the required other batch and
   the original Invoke request.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. The syntax
   and public contracts are already established.

| #45 criterion | Planned verification |
| --- | --- |
| Validate pure settings before acquisition and release before writer preparation | Compare exact inline controls with explicit settings in both batch positions and arm orders. Execute acquire and release faults and observe typed refusal before writer acquisition. |
| Preserve ownership, scope and wait boundaries | Reject impure settings, aliases, substitute lists, live Invoke inside the reader, absent writers, two optional batches and escaped locals. |
| Preserve required work and exact Invoke | Skip optional acquisition with deliberately failing settings, verify mandatory work still runs, and check the original request and exact result. |

Run exact CLI probes, generated tests, bash .github/ai/bootstrap.sh,
bash .github/ai/verify.sh, bash scripts/verify-compiler.sh, bash
scripts/verify-runtime.sh and whitespace checks in byte-verified
archives with SDK 11.0.100. Repeat the added case three times and verify
fixture cleanup. Attempt trusted local isolation and the runtime failure
and recovery pilot. Preserve existing report limits and discovery.

### Verification results

- Exact base `b861ac2c40fbe88c296e5ff6128efd1d05af1d7e` passed all four inline-acquisition controls. All four explicitly bound plain-reader settings forms reported `DS2047`. Candidate `82ccf77abdcf4992925beea759bea95842ded4f5` (tree `11370944f91dbcfbae8bbc50f33ed33d38a1865b`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 75 focused cases passed. Generated tests exercised arm-local acquisition settings in both batch positions and in both arms, skipped acquisition, mandatory work, and reader cleanup before typed refusal and writer acquisition. The fixture verified the original request, exact dispatcher reply and located rejections.
- Standalone compiler passed 18 baseline and 647 feature cases (396 and 251), retained all 646 prior feature identities and passed three additional replays with fixture cleanup. The first feature report was 511316 bytes against the unchanged 512000-byte limit. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare acquisition settings before a single plain reader batch

Base `204d907716672845e6a454f0a616ada9b7b61699` on `main`. A directly awaited actor helper can use a plain reader with inline acquisition settings, and a Result reader with those settings bound to immutable locals. Extracting equivalent settings for a single required plain reader reports `DS2047` in the landed compiler. [#45](https://github.com/gajo357/dsharplang/issues/45) [#740](https://github.com/gajo357/dsharplang/pull/740) [#744](https://github.com/gajo357/dsharplang/pull/744)

1. In `src/DSharp.Compiler/Compiler.cs`, let the existing leading immutable setup proof recognize a single released plain reader. Reuse its owned-list writer-loop proof, including forwarding only allowed immutable data to Invoke.
2. Add an executed feature case in `tests/features/PlainReaderPreparationTests.cs`. Keep existing assertions and both report size and test discovery rules. Record actual behavior in `docs/features/DSharp_Implementation_Status.md`.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. No new syntax or public contract decision is needed.

| #45 criterion | Planned verification |
| --- | --- |
| Check immutable settings before acquisition and release before writer work | Compare equivalent inline and bound acquisition forms. Execute changed settings, failed acquisition and release before guarded writer work. |
| Retain checked list provenance, refusal and Invoke | Check empty data, a typed guard refusal before its writer, and exact original request and reply. Compile the existing distinct typed request shape using the released list. |
| Preserve ownership and purity limits | Reject aliases, fabricated and unrelated lists, impure and arithmetic settings, live waits, absent loop or writers, a subsequent batch, and a changed Invoke request. |

Use byte-verified external archives with SDK `11.0.100`. Run the exact CLI comparisons, generated execution, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and whitespace checks. Repeat the new test three times and verify cleanup. Attempt trusted local isolation and the runtime pilot. Verify both report sizes against the existing limit and compare all prior test identities.

### Verification results

- Exact base `204d907716672845e6a454f0a616ada9b7b61699` passed four inline, Result-reader or typed-request controls. All four leading plain-reader settings forms reported `DS2047`. Candidate `70ef758b3d44ac61652fa24faf70a2b494c453fd` (tree `6501d28f4d2e5014839d37dc90ef69eaa35170be`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 76 focused cases passed. Generated tests exercised acquisition settings, empty data, reader and writer release precedence and typed guard refusal. The fixture verified the original request, exact dispatcher reply and nine located rejections.
- Standalone compiler passed 18 baseline and 648 feature cases (396 and 252), retained all 647 prior feature identities and passed three additional replays with fixture cleanup. The feature reports were 511316 and 317451 bytes against the unchanged 512000-byte limit. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare items from a required second plain reader

Base f6b8464ed596c0088acbeb732190c27255ead185 on main. A directly awaited
same-actor helper can finish a first batch through its original named
Result and then complete a second reader whose checked writer loop uses
that second reader's own list. Exercise typed per-item refusal and
immutable writer settings with a required second reader that returns
data directly. [#45](https://github.com/gajo357/dsharplang/issues/45) [#739](https://github.com/gajo357/dsharplang/pull/739) [#745](https://github.com/gajo357/dsharplang/pull/745)

1. Extend the existing second-stage ownership proof in
   src/DSharp.Compiler/Compiler.cs so an already checked named first
   batch can precede per-item preparation from a directly completed
   second reader. Keep the first and second materialized lists distinct
   and require checked writer work on continuing iterations.
2. Add one generated regression in
   tests/features/PlainReaderPreparationTests.cs and update
   docs/features/DSharp_Implementation_Status.md from the evidence.
   Keep existing assertions, the same-type Invoke request, and the
   established immutable distinct-type request behavior.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. The
   change uses existing syntax, resource and public runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Release before checking a reader's own items | Compare exact unprepared, Result and typed-request controls with prepared plain second-reader forms. Distinguish first batch faults and second reader cleanup from writer and Invoke effects. |
| Preserve lifetime and checked continuations | Reject copied and substituted lists, impure settings, fabricated data, unbound locals, a live Invoke, missing writer work and an extra batch. |
| Preserve typed refusal and unchanged Invoke | Execute successful and empty inputs, typed refusal before acquisition, failed acquisition with no cleanup, and cleanup precedence. Confirm the original request and exact dispatcher reply. |

Run exact CLI probes, generated execution, bash .github/ai/bootstrap.sh,
bash .github/ai/verify.sh, bash scripts/verify-compiler.sh,
bash scripts/verify-runtime.sh and whitespace checks in byte-verified
archives with SDK 11.0.100. Repeat the new test three times and verify
fixture cleanup. Attempt trusted local isolation and runtime failure
and recovery. Keep existing report and discovery limits.

### Verification results

- Exact base `f6b8464ed596c0088acbeb732190c27255ead185` passed four unprepared, single-reader, typed-request or Result-reader controls. All four prepared second plain-reader forms reported `DS2047`. Candidate `d38b6fef8bfb2012976a0b0ea3d9d9e28a1707c2` (tree `d96aac1bf0c62400ec97818d0ee1de628f157230`) passed all eight. The 40-row matrix retained twelve negative probes on both revisions.
- All 77 focused cases passed. Generated execution verifies first-stage acquisition, writer and cleanup faults prevent later work, the second reader releases before guarded writer acquisition, and the original Invoke request and exact reply are preserved.
- Standalone compiler passed 18 baseline and 649 feature cases (396 and 253), retained all 648 prior feature identities and passed three additional replays with fixture cleanup. The feature reports were 511316 and 318647 bytes against the unchanged 512000-byte limit. Standalone runtime passed 2 baseline and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links) and all 130 unchanged trusted automation tests passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare the required plain-reader batch after an optional first batch

Base commit `51044d98057c1c6337448e177114b90426f27da6` contains the required
named-first work from #746 and the existing checked optional first batch.
Both optional-first branch positions already accept an unprepared second
plain reader. Preparing writer settings or a per-item guard from the
required plain reader's released list currently produces `DS2047`.
The equivalent required-first and named second-reader forms pass.

### Scope and implementation

- Reuse the helper's existing checked optional-first path and its separately
  checked plain second-reader scope. Pass the second reader's list proof
  into the existing per-item ownership check after the optional first batch.
- Keep the second batch required on the continuing path. Keep arm bindings
  lexical, require the second loop to use its own released reader's list,
  and preserve original request, live-wait and resource cleanup rules.
- Change the helper proof in `src/DSharp.Compiler/Compiler.cs` and add a
  generated-execution case in `tests/features/PlainReaderPreparationTests.cs`.
  Record measured results here and in the implementation status.

### Dependencies and acceptance

The lifecycle contract #17, async #41 and interface behavior #43 and #44
are merged. The compiler's checked optional-first and fixed second-reader
paths are present at the base above. The existing compiler contract covers
this proof. #240 owns the fixture migration.

- Pair base and candidate CLI checks for either optional-arm position
  and unprepared, named and typed-request forms. Keep alias, wrong list,
  missing reader/writer, effectful data, live-wait and changed-request
  diagnostics.
- Execute generated code with the first batch selected and skipped. Prove
  the required second reader still runs on continuation and releases
  before its item guard, typed early refusal stops writer acquisition and
  Invoke, and acquisition and release faults retain precedence. Exercise
  the original request and exact dispatcher reply.
- Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
  `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh`
  using verified isolated source archives. Retain all previous test
  identities and report limits and repeat the focused generated case.

### Verification results

- Exact base 51044d98057c1c6337448e177114b90426f27da6 passed four unprepared, required-first or Result-reader
  controls. All four prepared required plain-reader forms after optional
  first work reported DS2047. Candidate ed35a49daa9c058018af97a043a1e372d2df71e8 (tree e3dcad536a0887f7b0934572ff4a6478e5cd1b03)
  passed all eight. All twelve negative source probes retained their
  diagnostics on both revisions.
- All 78 focused cases passed. Generated code confirmed selected
  and skipped first work, required second acquisition, disposal before
  a typed item refusal, resource fault precedence and one awaited Invoke
  with the original request and exact reply.
- Standalone compiler passed 18 baseline and 650 feature cases (396 and
  254), retaining all 649 prior feature identities. The new case passed
  three additional replays with fixture cleanup. The feature reports
  measured 511316 and 319903 bytes against
  the existing 512000-byte limit. Standalone runtime passed 2 baseline
  and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links)
  and all 130 trusted automation cases passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare a required plain reader after a selected first batch

Base e0ad9f68a94d8c1b19169995c777315710fb6224 on main. A directly awaited
same-actor helper can select its first reader with a conditional or
exhaustive match and then finish a required second plain-reader batch.
Named or optional first batches already support checked preparation in
that second writer loop. Check the corresponding path when the selected
first reader propagates its Result inline. [#45](https://github.com/gajo357/dsharplang/issues/45) [#731](https://github.com/gajo357/dsharplang/pull/731) [#747](https://github.com/gajo357/dsharplang/pull/747)

1. In src/DSharp.Compiler/Compiler.cs, reuse the successful first-batch
   proof when checking the required second plain reader and its writer
   loop. Preserve the separate released list and first reader's
   immutable data after either selection.
2. Add one generated regression in tests/features/PlainReaderPreparationTests.cs
   and record the checked behavior in docs/features/DSharp_Implementation_Status.md.
   Preserve existing tests, exact same-type Invoke and established
   immutable distinct-type request support.
3. Prerequisites #17, #31, #39, #41, #43 and #44 are merged. The change
   uses the existing syntax, ownership and runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Release each reader before using its own data | Compare exact conditional and match controls with prepared second-reader forms. Execute each conditional selection and assert first-reader data can drive a checked second acquisition. |
| Preserve cleanup and typed refusal | Execute first-stage failures, second acquisition and cleanup faults, typed refusal before opening a writer, and unchanged Invoke request and reply. |
| Preserve checked provenance and continuations | Reject reused or copied lists, effectful selectors or settings, unbound locals, fabricated data, a live wait, absent writers and an extra batch. |

Run exact CLI probes, generated execution, bash .github/ai/bootstrap.sh,
bash .github/ai/verify.sh, bash scripts/verify-compiler.sh, bash
scripts/verify-runtime.sh and whitespace checks in byte-verified
archives with SDK 11.0.100. Repeat the new case three times and check
fixture cleanup. Attempt local trusted isolation and runtime failure
and recovery. Preserve report and discovery limits.

### Verification results

- Exact base e0ad9f68a94d8c1b19169995c777315710fb6224 passed four unprepared, named-first or Result-reader
  controls. Four prepared plain-reader forms after conditional or match
  selection reported DS2047. Candidate d90ee7b2e6ef85ae6609e382dbfc8e24f374ec5b (tree 94fafdbe677a797ce5035a6b3643577e0c00db5d)
  passed all eight. All twelve negative source probes retained their
  diagnostics on both revisions.
- All 79 focused cases passed. Generated code confirmed both conditional
  selections, first-reader data for checked second acquisition, disposal
  before typed item refusal, fault precedence and exact Invoke request and reply.
- Standalone compiler passed 18 baseline and 651 feature cases (396 and
  255), retaining all 650 prior feature identities. The new case passed
  three additional replays with fixture cleanup. The feature reports
  measured 511316 and 321126 bytes against
  the existing 512000-byte limit. Standalone runtime passed 2 baseline
  and 517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links)
  and all 130 trusted automation cases passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft. A local archive copy
  initially exhausted disk space. Verification resumed on the same exact
  tree after reclaiming reproducible scratch and retaining the sealed CLI
  and focused reports.

## Prepare writer items from the second of two plain readers

Base `ef2475a027156c864a323c8c496fd23972bc2cae` contains the checked
second reader after an inline selected first batch from #748. A directly
awaited helper already accepts two required plain reader scopes with
unprepared writer loops. Guarding or preparing items in the second loop
currently reports `DS2047` when the first reader returns a plain list
or record. Equivalent checked Result-reader forms pass.

### Scope and steps

- In `src/DSharp.Compiler/Compiler.cs`, carry the completed plain
  first batch into the existing second-stage proof. Permit per-item
  preparation only when the second scope and its materialized loop
  source already satisfy that proof.
- In `tests/features/PlainReaderPreparationTests.cs`, execute a helper
  whose first reader and writers finish before the separate second
  acquisition. Check data from the first reader, allow each loop only
  its own released list, and retain immutable Invoke inputs.
- Record measured scope and checks here and in the implementation status.

### Dependencies and acceptance

The lifecycle decision #17, async #41 and interface behavior #43 and #44
are merged. The existing DSharp ownership and cleanup contract supplies
the decisions for this proof. #240 owns the separate fixture migration.

- Pair exact base and candidate CLI checks for list and record first
  readers, guarded and derived second writer inputs, and distinct typed
  Invoke data. Retain rejection of aliases, reused lists, live waits,
  effectful inputs, additional stages, and changed same-type requests.
- Execute generated C# to verify that first acquisition, release and
  writer failures stop the second acquisition, immutable metadata can
  configure it, the second release precedes item refusal, and the
  original request and exact dispatcher reply cross the actor boundary.
- Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
  `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh`
  on byte-verified source archives. Compare prior test identities and
  report sizes, and repeat the new generated case with fixture cleanup.

### Verification results

- Exact base ef2475a027156c864a323c8c496fd23972bc2cae passed all four unprepared or existing Result and
  selection controls. All four second plain-reader preparation forms
  reported DS2047 on base and passed on candidate 5d76eb9feffed6bbb27e3a7365fce8d90fe0e0b3 (tree
  a3fe1b0b00567ffad6f7ff6b9e473b16c1e884af). All twelve negative probes retained their diagnostics
  in the paired 40-row matrix.
- All 80 focused cases passed. Generated code verifies first
  acquisition, release and writer faults stop the second acquisition,
  released metadata configures the second reader, cleanup precedes
  item refusal, and the helper sends the original request and forwards the exact reply.
- Standalone compiler passed 18 baseline and 652 feature cases (396
  and 256), retaining all 651 prior feature identities. The new case
  passed three additional replays with fixture cleanup. Feature reports
  were 511316 and 322343 bytes against the
  existing 512000-byte limit. Standalone runtime passed 2 baseline and
  517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare a second plain reader after a fixed reader Result

Base 16c0e80260faa436433c3ee42f5bdf9be0688828 on main. A directly awaited
same-actor helper can propagate a fixed first reader's Result inline,
complete the first writers, and run a second plain reader and its
unprepared writers. It reports DS2047 when the second loop adds pure
per-item guards or immutable writer settings, even though both readers
release before either loop consumes its own list. [#45](https://github.com/gajo357/dsharplang/issues/45) [#746](https://github.com/gajo357/dsharplang/pull/746) [#749](https://github.com/gajo357/dsharplang/pull/749)

1. In src/DSharp.Compiler/Compiler.cs, extend the existing checked
   fixed first-batch proof to the inline Result form when its first
   loop has completed. Reuse the existing second plain-reader proof,
   tying each loop to its own released data.
2. Add one generated regression in tests/features/PlainReaderPreparationTests.cs
   and record exact verified behavior in docs/features/DSharp_Implementation_Status.md.
   Preserve existing assertions, original same-type Invoke input, and
   the established immutable distinct-type request behavior.
3. The Result, lifetime, loop, async and interface prerequisites
   #17, #31, #39, #41, #43 and #44 are merged. This uses existing
   syntax, resource and runtime contracts.

| #45 criterion | Planned verification |
| --- | --- |
| Release before using immutable reader data | Compare exact plain and Result controls with prepared second-reader forms after the fixed inline Result. Execute first and second faults and verify cleanup precedes writers or refusal. |
| Preserve first Result refusal and required work | A typed refusal from the released first scope prevents first writers, second acquisition and Invoke. First writer faults prevent the second acquisition. |
| Keep each batch's checked ownership | Reject copied or substituted lists, effectful settings, unbound locals, fabricated data, live Invoke, missing writer work and a third batch. |

Run exact CLI probes, generated execution, bash .github/ai/bootstrap.sh,
bash .github/ai/verify.sh, bash scripts/verify-compiler.sh,
bash scripts/verify-runtime.sh and whitespace checks in byte-verified
archives with SDK 11.0.100. Repeat the added case three times and check
fixture cleanup. Attempt local trusted isolation and runtime failure
and recovery. Keep existing report and discovery limits.

### Verification results

- Exact base 16c0e80260faa436433c3ee42f5bdf9be0688828 passed all four unprepared, Result-reader, typed-request
  or already supported two-plain-reader controls. All four prepared
  second plain-reader forms after a fixed first Result
  reported DS2047 on base and passed on candidate d1880ab00427634a35b481bd2f52acb2e1028599 (tree
  ff157f56d8c0a2d7d69b84a0adfcebd40ec601c5). All twelve negative probes retained their diagnostics
  in the paired 40-row matrix.
- All 81 focused cases passed. Generated code verifies first
  acquisition, cleanup, typed refusal and writer faults stop later work.
  Released first-reader metadata can configure the second acquisition,
  and the helper keeps the original request and exact reply.
- Standalone compiler passed 18 baseline and 653 feature cases (396
  and 257), retaining all 652 prior feature identities. The new case
  passed three additional replays with fixture cleanup. Feature reports
  were 511316 and 323554 bytes against the
  existing 512000-byte limit. Standalone runtime passed 2 baseline and
  517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare first writer items before the next reader batch

Base `8a63ea3bc4993ff802d95280089724bade0a6a7e` includes the second
plain reader after a fixed Result reader from #750. A directly awaited
helper can prepare writer items in its lone fixed-reader batch or in
the second checked batch. Preparing the first batch's writer items
when a second batch follows currently produces `DS2047`.

The first trial also admitted two established early-return rejection
fixtures. Scope this change to immutable first-writer settings. A
loop-level early return from the first batch keeps its existing
diagnostic when a second batch follows.

### Scope and steps

- In `src/DSharp.Compiler/Compiler.cs`, use the completed fixed
  reader's list proof for immutable first-writer settings when the helper also checks
  a second batch. Continue to check the later reader and writer
  separately and require each loop's own materialized source.
- In `tests/features/PlainReaderPreparationTests.cs`, execute first
  writer preparation after both plain and inline propagated fixed
  reader forms, and verify disposal, second-item refusal and
  exact Invoke behavior. Record results in this plan and status.

### Dependencies and acceptance

The merged #17 lifecycle, #41 async, and #43 and #44 interface decisions
and the existing scoped ownership rules supply this behavior. #240
owns fixture migration.

- Pair exact base and candidate CLI checks for immutable first-writer
  settings in plain and inline Result forms. Include the existing
  immutable typed Invoke request. Retain checks for aliases, reused
  lists, live waits, effectful inputs, extra stages, early first-item returns and changed requests.
- Execute generated C# to verify first acquisition, cleanup and writer faults
  prevent the second reader, and a typed refusal stops a second writer.
  Check that first released metadata configures the next acquisition
  and the final Invoke awaits and forwards the exact reply.
- Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
  `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh`
  from byte-verified archives. Retain prior test identities and report
  limits, and repeat the new generated case with fixture cleanup.

### Verification results

- Exact base 8a63ea3bc4993ff802d95280089724bade0a6a7e passed four controls and reported DS2047 for all
  four first-writer settings forms. Candidate 93974fe89520942f3d150d1c973bd9b1f48a56e8 (tree
  6027f6b8f70fe69189e2da598bd3738b61c2ed8e) passed the eight positive probes and retained all
  twelve negative diagnostics in the paired 40-row matrix.
- All 82 focused cases passed. Generated execution exercised
  plain and inline Result first readers, verified first-fault ordering
  and released reader metadata, and checked second-item typed refusal,
  cleanup and the exact Invoke request and reply. The earlier two
  first-item return rejection cases passed with their original assertions.
- Standalone compiler passed 18 baseline and 654 feature cases (396
  and 258) and retained all 653 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 324753 bytes against the
  existing 512000-byte limit. Standalone runtime passed 2 baseline and
  517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned `Forbidden` before trusted local compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Share immutable settings before an optional first reader

Base 5de98c488019adea03264740d4a4222b2e8a132f includes #751. An
awaited helper can acquire one optional reader with settings inline
or bound inside its acquired arm and then run a required second
reader. The equivalent forms that bind pure shared settings before
the optional condition report DS2047 on this base. Sharing the
settings lets the helper reuse its checked selection and acquisition
inputs across the optional arm and the mandatory continuation.

### Scope and steps

- In the compiler binder, route an optional first stage after
  leading pure bindings through the existing optional-batch proof.
  A real owned batch occupies exactly one arm. Its writer loop uses
  the list from its own released reader. Reuse the required second
  stage check and the original same-actor helper and Invoke checks.
- Add a generated execution case to PlainReaderPreparationTests for
  both branch positions and for plain and inline Result reader
  bindings. Update the implementation status after verification.

### Dependencies and acceptance

Merged lifecycle #17, Result #31, iteration #39, await #41 and
interface decisions #43 and #44 underpin this scope. This is a
compiler slice of #45. It introduces no new public contract and
keeps existing tests, ownership rules and verifier limits.

| Acceptance | Executable evidence |
| --- | --- |
| Admit pure settings across the optional condition and required continuation | Compare exact base and candidate with four accepted controls and four rejected-then-accepted plain and inline Result forms. Execute both arm positions and verify the exact awaited Invoke result. |
| Preserve resource cleanup and refusal ordering | Run generated success and skip paths. A skipped reader would fail if acquired. A failure or typed refusal in the optional stage prevents a deliberately faulting subsequent acquisition or writer. A skipped first stage still reaches its required continuation. |
| Require each owned reader and its own list | Retain located rejections of aliases, fabricated lists, effectful settings or selectors, live waits, missing required or writer work, extra stages, both active arms and changed Invoke requests. Keep the established fixed-first early-return diagnostic. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh
from byte-verified archives. Compare all previous case identities.
Repeat the generated case three times and verify fixture cleanup.

### Verification results

- Exact base 5de98c488019adea03264740d4a4222b2e8a132f accepted all four arm-local or
  inline controls. It reported DS2047 for the four cases with common
  settings before the selection. Candidate aee1a808bd076e136a2cc1e7e49ea4715c9147a7
  (tree 6976a902a082c95851bc4cad13b89c1a1955e1df) accepted all eight. Both revisions retained
  twelve located ownership rejections in the 40-row CLI matrix.
- All 83 focused cases passed. Generated execution covered
  both arm positions, plain and inline Result bindings, an empty
  batch, a skip that bypasses a deliberately failing reader, and
  faults in either required scope. Typed refusal and release failure
  prevented later work. Continuing executions awaited one Invoke
  with the original request and forwarded the exact reply.
- Standalone compiler passed 18 baseline and 655 feature cases (396
  and 259), retaining all 654 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 325991 bytes against the unchanged
  512000-byte limit. Standalone runtime passed 2 baseline and 517
  feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links)
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Share immutable settings before a named first reader batch

Base `519e8acfbe2b7d6fd3c02896c3ee6f18d92ad8ae` includes shared settings
before optional first work from #752. A directly awaited helper can
already use leading settings for one named reader batch and use inline
settings for two batches. With two batches, moving immutable settings
before the named first reader currently reports `DS2047`.

### Scope and implementation

- In `src/DSharp.Compiler/Compiler.cs`, continue from the proven
  named first batch to the existing checked second stage when the
  helper binds shared immutable settings before the first reader.
  Require propagation from the original named Result and each loop's
  separately released list.
- In `tests/features/PlainReaderPreparationTests.cs`, run generated
  code with shared first and second acquisition settings, typed first
  reader refusal, and first and second acquisition and cleanup faults.
  Record measured behavior in this plan and the implementation status.

### Dependencies and acceptance

The #17 lifecycle contract, #41 async, and #43 and #44 interface work
are merged. The existing named Result and resource ownership contracts
cover these steps. #240 owns fixture migration.

- Pair exact base and candidate CLI checks for fixed and selected
  named readers with plain or Result second readers and an immutable
  typed Invoke request. Retain copied Result, copied or reused list,
  effectful preparation, an active wait, the fixed first-loop return
  restriction and same-type changed request diagnostics.
- Execute generated C# for the original named Result, independently
  scoped writers, fault and typed-refusal ordering, and the original
  Invoke request and exact awaited reply.
- Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
  `bash scripts/verify-compiler.sh` and `bash scripts/verify-runtime.sh`
  on byte-verified archives. Retain prior test identities, report
  limits and generated fixture cleanup across repeats.

### Verification results

- Exact base 519e8acfbe2b7d6fd3c02896c3ee6f18d92ad8ae passed four controls and reported DS2047 for four
  shared-settings forms. Candidate 84c346b797d2d47ff5382c60a354a0902fa4aa8d (tree 65c10d05859bd479829439f3cc03c25004bcb737) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix.
- All 84 focused cases passed. Generated execution verified that
  the original named Result is propagated after release, first faults
  and refusal prevent second acquisition, and immutable settings control
  the later reader before a single awaited Invoke.
- Standalone compiler passed 18 baseline and 656 feature cases (396
  and 260) and retained all 655 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 327220 bytes against the
  existing 512000-byte limit. Standalone runtime passed 2 baseline and
  517 feature cases with all prior identities. The first runtime run measured 18,043,440 bytes in the allocation case. The complete fresh-archive retry passed at the original 17,800,000-byte threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Share immutable settings before an inline selected first reader

Base cffd6c84977951ac7f565e0ac04c2d0176dd8a53 includes #753. A directly
awaited helper accepts common pure settings before its named first
reader and a checked second batch. It also accepts an inline selected
first reader when equivalent settings are written into the acquisitions.
Binding those settings before an inline conditional or exhaustive match,
with the second batch still required, reports DS2047.

### Scope and steps

- In the binder, let the existing inline selected reader proof reach the
  checked continuation after leading immutable settings. The first loop
  must use its own released list. An independent second reader must
  release before its list feeds its writers. Use the existing helper
  and Invoke request checks. Retain the limits on two fixed inline
  batches after common preparation.
- Add generated execution coverage in PlainReaderPreparationTests for a
  conditional first reader with a plain second reader and a match-selected
  first reader with an inline Result second reader. Record verified
  behavior in the implementation status.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply the lifetime, Result,
iteration, await and interface contracts. No public contract decision
is needed. The existing #45 scope and fixture ownership apply.

| Acceptance | Executable evidence |
| --- | --- |
| Share immutable settings before selecting the first owned reader | Pair four exact-base controls and four conditional or match forms with required plain or inline Result second readers. Include a separately typed immutable Invoke request. |
| Separate both resource lifetimes | Execute both selected readers and required continuations in generated C#. A first typed refusal, acquisition, operation or release fault stops later work. Read the selected branch's immutable data after release and verify the exact awaited request and reply. |
| Preserve ownership and earlier diagnostics | Keep twelve located rejections for unowned arms, effectful setup or selection, aliases, an earlier list, an active wait, absent writers, extra work, the previous fixed-first return restriction and altered Invoke arguments. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh
from byte-verified archives. Compare prior case identities and report
limits, repeat the new fixture three times and verify its cleanup.

### Verification results

- Exact base cffd6c84977951ac7f565e0ac04c2d0176dd8a53 passed four controls and reported DS2047 for four
  shared-settings forms. Candidate 04a53641443d0fc0233cc7eb0fc684e36329f39b (tree 4eeec23d56ffd319b738b5839cced616c5e3e7a7) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix. The typed Invoke request uses
  the first reader's proved immutable list.
- All 85 focused cases passed. Generated execution verified that
  the selected Result is propagated after release, first faults
  and refusal prevent second acquisition, and immutable settings control
  the later reader before a single awaited Invoke.
- Standalone compiler passed 18 baseline and 657 feature cases (396
  and 261) and retained all 656 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 328458 bytes against the
  existing 512000-byte limit. Standalone runtime passed 2 baseline and
  517 feature cases with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare a second reader after the common return guard

Base 7a1f6ac14298ccf1e76cd47c9ccecc173d8ab5bf includes #754. A directly
awaited actor helper can complete its first batch, check one typed return
guard and then run an independently owned second batch. Immutable
acquisition settings can already precede that guard. The continuation
should also admit the same pure bindings immediately after the guard
before opening the second reader.

### Scope and steps

- Reuse the existing pure-data proof after the single common guard.
  Keep the required second batch after an optional first, each loop's
  own released list and the existing Invoke argument checks.
- Add generated execution coverage in PlainReaderPreparationTests
  for an optional first batch, a common guard and a prepared second
  reader. Record the acceptance evidence in the implementation status.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply the lifetime, Result,
iteration, await and interface contracts. Apply the existing #45
compiler scope and preserve the separate fixture migration's assertions.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare the second acquisition after the guard | Pair four exact-base controls with post-guard settings after a named, selected or optional first batch. Check standard and separately typed immutable Invoke requests. |
| Preserve order and independent ownership | Execute the optional first batch in both arm choices. The common typed outcome must skip the second acquisition and Invoke. A first fault must win before the guard. On continuation, verify the second reader's fault behavior, its own writer list and the exact awaited Invoke. |
| Retain rejection boundaries | Keep diagnostics for an extra guard, effects in acquisition settings, aliases, cross-batch lists, live waits, an absent or optional required batch and altered same-type Invoke arguments. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh
from byte-verified archives. Retain prior case identities, enforce
existing report limits, repeat the new fixture and verify cleanup.

### Verification results

- Exact base 7a1f6ac14298ccf1e76cd47c9ccecc173d8ab5bf passed four controls and reported DS2047 for four
  post-guard forms. Candidate 309020b6a0137a791bedea44171949d3b5f42d5d (tree 7f3d3e92d6315399f2573d76083b5e88b3cf5669) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix. The separately typed request uses
  the first reader's proved immutable list.
- All 86 focused cases passed. Generated execution covered the
  optional first batch running or skipping, early typed refusal before
  second acquisition, resource fault precedence and the exact single
  awaited Invoke on successful continuation.
- Standalone compiler passed 18 baseline and 658 feature cases (396
  and 262) and retained all 657 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 329690 bytes against the
  existing 512000-byte limit.
- The standalone runtime verifier stopped at WideTreeDecodeAvoidsDuplicateArraySnapshot in the JSON partition. Exact main allocated 23,294,512 bytes. The candidate allocated 23,294,512 initially and 23,294,512, 18,043,440, and 20,141,152 on fresh retries. The existing limit is 17,800,000 bytes. Runtime sources, tests and verifier are identical to main. Keep the draft pending runtime verification.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare writer settings after a released reader guard

Base b3e74dc97b5ad0926f12ef085a64d4ae5a33816d includes #755. A directly
awaited helper already accepts a typed guard after a required plain
second reader releases. It accepts immutable writer settings before
that guard. Moving those same settings to the continuing path after
the guard currently reports DS2047.

### Scope and steps

- In Compiler.cs, admit the existing checked pure bindings after the
  one guard following the second reader's release. Keep the second
  loop tied to that reader's own materialized list. Retain the first
  batch proof, active-scope restrictions and Invoke checks.
- In PlainReaderPreparationTests.cs, execute generated code for an
  optional first batch and a required second reader. Verify that
  the required reader releases before refusal and that its immutable
  metadata supplies the continuing writers. Record the results in
  the implementation status.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply the lifetime, Result,
iteration, await and interface contracts. This is a compiler slice
of #45 and uses the existing grammar and runtime.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare pure settings only on the continuing path | Pair four exact-base controls with four post-guard forms after fixed, named, selected and optional first readers. Include an immutable differently typed Invoke request. |
| Preserve independent ownership and order | Execute the optional first branch and its skip, then the required reader, typed refusal and continuing writers. A reader cleanup fault wins before the guard. Refusal skips a would-fail writer. Verify the exact awaited Invoke request and reply. |
| Keep existing boundaries | Retain twelve located rejections for an alias, the earlier list, an effectful setting or guard, repeated guards, fabricated data, extra or missing work, a live actor wait, unbound item data and a changed same-type request. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh
from byte-verified archives. Compare prior case identities and report
limits, repeat the new fixture three times and verify cleanup.
Record the actual standalone runtime result at the original threshold.

### Verification results

- Exact base b3e74dc97b5ad0926f12ef085a64d4ae5a33816d passed four controls and reported DS2047 for four
  forms with writer settings after the guard. Candidate 3def77ac6d8bbf37a078c8c0c78b06f151189778 (tree 64e22b28b75880ac02f019fddf3874457eb65367) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix. The typed Invoke request uses
  the second reader's proved immutable list.
- All 87 focused cases passed. Generated execution verified that
  the second reader releases before its typed guard. Refusal or
  release failure prevents writers and Invoke. Continuing writers use
  prepared inputs and their own reader list before the exact awaited reply.
- Standalone compiler passed 18 baseline and 659 feature cases (396
  and 263) and retained all 658 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 330925 bytes against the
  existing 512000-byte limit.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare optional batch writers after their reader guard

Base fc36a1d83867ca15f5820193867cb9c33fd195c6 includes #756. A directly
awaited helper can prepare immutable writer settings after the required
plain reader releases and its typed guard continues. An optional batch
can also release its plain reader, check a typed guard and use the owned
list. Check the equivalent post-guard settings within the optional arm.

### Scope and steps

- Extend the compiler's existing checked optional-arm proof to consume
  pure locals on the continuing path after its single return guard.
  Keep the branch's own released list, the empty alternative, the
  required batch and existing Invoke argument checks.
- Add generated execution coverage in PlainReaderPreparationTests.
  Record acceptance in the implementation status. No syntax, runtime
  change or open contract decision is needed.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply the lifetime, Result,
iteration, await and interface contracts. Keep existing #45 ownership
and the separate fixture migration's assertions.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare writers after a checked guard inside an optional reader arm | Pair four exact-base controls and four post-guard settings cases for optional first and second batches, in either arm. Include a typed request from the required reader's immutable result. |
| Release order and typed outcome | Execute a fixed first batch and optional second batch in a generated helper. Show that selecting or skipping the optional stage preserves the exact awaited Invoke, a typed refusal prevents writers and Invoke, and cleanup failure takes precedence. |
| Preserve explicit limits | Check diagnostics for a second guard, effectful or unavailable inputs, aliases, reuse of the earlier list, a live wait, missing writers, invalid optional branches and changed Invoke arguments. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Compare identities and unchanged report limits.
Repeat the generated test and verify fixture cleanup.

### Verification results

- Exact base fc36a1d83867ca15f5820193867cb9c33fd195c6 passed four controls and reported DS2047 for four
  forms with writer settings after the guard. Candidate 9017e19c15e10628d3b2da1abe718be28eb29edc (tree 56b90584662c07c1780f8b8adc0858b0b53e757d) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix. The typed Invoke request uses
  the required first reader's proved immutable list.
- All 88 focused cases passed. Generated execution verified that
  the optional reader releases before its typed guard. Refusal or
  release failure prevents writers and Invoke. A skipped arm performs
  no optional acquisition. Continuing writers use their own reader list.
- Standalone compiler passed 18 baseline and 660 feature cases (396
  and 264) and retained all 659 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 332166 bytes against the
  existing 512000-byte limit.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities. The initial runtime run allocated 20,140,616 bytes in WideTreeDecodeAvoidsDuplicateArraySnapshot. The complete fresh-archive retry passed at the original 17,800,000-byte threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare first writers after the released reader guard

Base aea4dced17fbc3524e69547b0062f51b6ea18e5a includes #757. A directly
awaited helper already accepts a typed guard after the fixed first
reader releases, with immutable first-writer settings before the
guard. Moving those same settings after the guard reports DS2047.
The settings belong on the continuing path before the first writers.

### Scope and steps

- Use the existing pure binding proof after the first reader's return
  guard in Compiler.cs. Count all derived inputs when requiring a
  checked writer loop, and keep each batch's own released materialized
  list. Keep the first-loop early-return restriction, active-scope
  checks, second batch proof and Invoke argument checks.
- Add generated execution coverage in PlainReaderPreparationTests for
  both fixed plain and inline Result first readers. Verify the typed
  refusal path and the separate second acquisition. Record evidence
  in the implementation status.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply the lifetime, Result,
iteration, await and interface contracts. This is a compiler slice
of #45 with no new grammar, runtime changes or public contract decision.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare first writers on the continuing path | Pair four exact-base controls and four post-guard forms. Include fixed plain and inline Result readers, a named second reader and a separately typed immutable Invoke request. |
| Preserve independent ownership before Invoke | Execute both first reader forms. First reader cleanup takes precedence over refusal. Refusal prevents a would-fail writer or second reader. Continuing execution verifies first-writer inputs and the exact awaited Invoke request and reply. |
| Preserve checked boundaries | Retain twelve diagnostics for reused or aliased lists, effectful prep or guards, repeated guards, an active wait, fabricated data, absent or extra work, the earlier first-item guard restriction, unavailable iteration data and an altered same-type request. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh
from byte-verified archives. Compare all prior test identities and
report limits, repeat the new fixture three times and verify cleanup.

### Verification results

- Exact base aea4dced17fbc3524e69547b0062f51b6ea18e5a passed four controls and reported DS2047 for four
  forms with writer settings after the guard. Candidate 14816101ec773565fb3ac49e993983fd5a216821 (tree cca6041ad2d5b11f08e601eac81b29ecf3ff24f9) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix. The typed Invoke request uses
  the required second reader's proved immutable list.
- All 89 focused cases passed. Generated execution verified that
  the first reader releases before its typed guard. Refusal or
  release failure stops the first writers, the separate second reader
  and Invoke. Continuing writers use their own released lists.
- Standalone compiler passed 18 baseline and 661 feature cases (396
  and 265) and retained all 660 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 333398 bytes against the
  existing 512000-byte limit.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities. The initial runtime run allocated 20,140,616 bytes in WideTreeDecodeAvoidsDuplicateArraySnapshot. The complete fresh-archive retry passed at the original 17,800,000-byte threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare the next reader after the guard before direct or relayed Invoke

Base c7e199ac1d6e3a5bc62b09f648a0a86e2f443f6b includes #758. A
Handle body can complete an owned reader batch, return early at a typed
guard and then acquire a separate reader before direct Invoke or an
ordinary relay. Binding pure acquisition settings immediately after the
guard should compose with that proof just as settings before it do.

### Scope and steps

- In the compiler's existing reader-batch proof, consume immutable
  acquisition preparation after the one pure typed return guard.
  Apply the existing checks for required and optional batches, separately
  owned loop sources and the final Invoke request. Preserve the earlier
  and later scopes and their existing wait and alias rules.
- Exercise the generated Handle and ordinary relay in feature tests.
  Record exact acceptance in the implementation status. No syntax,
  runtime or public contract decision is needed.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply lifetime, Result,
iteration, await and interface contracts. Preserve #45 scope and
existing fixture assertions.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare the next acquisition on the guard's continuing path | Pair four before-guard controls with named or inline after-guard cases for direct and relayed Invoke, including optional first or second work. |
| Keep release and fault order | Execute generated direct and relayed callers. The guard skips later acquisition and Invoke. Earlier cleanup faults take precedence. Prove the selected or skipped first batch and one original awaited Invoke on continuation. |
| Preserve ownership and lexical boundaries | Retain diagnostics for aliases, reuse of a prior list, extra guards, effectful or unbound settings, a live wait, missing writers or required work and the changed relay request. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Compare case identities and unchanged report
limits. Repeat the generated test and verify fixture cleanup.

### Verification results

- Exact base c7e199ac1d6e3a5bc62b09f648a0a86e2f443f6b passed four controls and reported DS2047 for four
  forms with second-reader settings after the guard. Candidate 32b6c22730c3f7acd01246060daa601a99544e5b (tree e35b1ea622563e32f17ed24c8a00ad7b777e9de8) passed
  all eight positive probes and retained twelve negative diagnostics
  in the paired 40-row CLI matrix. The typed Invoke request uses
  the required first reader's proved immutable list.
- All 90 focused cases passed. Generated execution verified that
  the first reader and its writers finish before the typed guard.
  Refusal or earlier cleanup failure prevents later acquisition and
  Invoke. Direct and relayed continuations await the original request.
- Standalone compiler passed 18 baseline and 662 feature cases (396
  and 266) and retained all 661 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 334654 bytes against the
  existing 512000-byte limit.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities. The initial runtime run allocated 20,140,616 bytes in WideTreeDecodeAvoidsDuplicateArraySnapshot. The complete fresh-archive retry passed at the original 17,800,000-byte threshold.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare first-reader settings before direct or relayed Invoke

Base 5d1eb3282d488a3922a543530b5b8f3d2483f4e4 includes #759. A Handle can pass pure immutable expressions
directly to its first scoped reader. Four equivalent forms fail with
DS2047 when those expressions are bound to locals before acquisition.
The equivalent inline forms pass on the same revision.

### Scope and steps

- Use the existing pure immutable binding check to find the first reader
  in the Handle batch proof. Let an optional first batch and separately
  checked later work reference the same immutable inputs.
- Keep each writer loop tied to its own released reader list. Retain the
  checked direct request and the ordinary relay's original-input contract.
- Update src/DSharp.Compiler/Compiler.cs, add a generated regression to
  tests/features/PlainReaderPreparationTests.cs and record exact evidence
  in the plan and implementation status. Existing assertions stay intact.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply lifetime, Result,
iteration, await and interface contracts. The checked first-reader and
optional batch forms already exist on main. The existing #45 compiler
scope applies. No public contract decision is required.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare an acquisition from immutable inputs before either Handle path | Pair exact-base inline controls and local settings for named and selected readers, required and optional first stages, direct and ordinary relayed Invoke. |
| Keep scope and fault precedence | Execute generated direct and relayed callers. Check successful continuation, failed first acquisition, first release before any later work, optional skip, and one awaited original request and reply. |
| Preserve proven ownership and lexical limits | Retain located diagnostics for effectful, fallible or unavailable settings, changed relay input, a live wait, aliases, reuse of a different released list, missing writers or required work and two optional batches. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Compare case identities and report sizes at
their unchanged limits. Repeat the new generated test and check fixture
cleanup.

### Verification results

- Exact base 5d1eb3282d488a3922a543530b5b8f3d2483f4e4 passed four controls and reported DS2047 for four
  forms with leading first-reader settings. Candidate 35efbf3040d77c69d1815de4389aa45dd5fe4e02
  (tree 0bc44a88465e47c797a9b2525d492ab76ea45c2f) passed all eight positive probes and retained
  twelve negative diagnostics in the paired 40-row CLI matrix.
- All 91 focused cases passed. Generated execution verified
  first-acquisition faults, first-release precedence, optional skip and
  separate writer work before direct or relayed Invoke with the original
  request and reply.
- Standalone compiler passed 18 baseline and 663 feature cases (396
  and 267) and retained all 662 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 335904 bytes against the
  existing 512000-byte limit.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

### Hosted verification repair

The first three hosted CI attempts for this draft stopped in the
temporary trusted base checkout at the isolated compiler's 480-second
Docker deadline. Its baseline and first feature partition passed before
each timeout. The standalone compiler and all three provider jobs
passed on the same source.

Allow 600 seconds for each full isolated compiler run and 30 minutes
for the documentation and automation job to accommodate both passes
and their existing pilots. The first repair exposed historical
migration tests that expect the canonical verifier's exact bytes.
The full-suite driver now derives the timeout-only verifier in a
temporary sibling after automation passes. The exact-base CI
migration pins both checkout identities, canonical verifier bytes and
the old and new driver hashes. Future runs use the landed driver
normally. The pinned SDK, isolation, test partitions, report guards and
failure and recovery pilots retain their existing checks.

## Prepare an optional reader inside the selected Handle arm

Base 8648113369482e5519a46a3309fc4daf1a6383bb includes #760. A Handle
body can share immutable reader inputs before selecting an optional
checked batch. Inputs needed only by the selected arm should also be
available when bound within that arm before the same owned reader.

### Scope and steps

- Reuse immutable-data checking in the existing optional Result-batch
  proof. Make these leading inputs available only to the selected
  checked arm and leave its own released list, named Result identity,
  writer proof, and the final Invoke request rules in place.
- Add generated direct and ordinary-relay feature coverage and record
  acceptance in the implementation status. No syntax, runtime or open
  contract decision is needed.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply lifetime, Result,
iteration, await and interface contracts. Preserve the #45 scope and
existing fixture assertions.

| Acceptance | Executable evidence |
| --- | --- |
| Prepare immutable acquisition settings only in the selected arm | Pair exact controls and cases for both arm positions, optional first and second batches, and named or inline propagation. Include direct, relayed and separately typed Invoke. |
| Preserve cleanup and selected execution | Execute direct and relayed callers with selected and skipped optional work. Faults in the selected reader prevent writers and Invoke. The checked continuation uses the original request and awaits the exact reply. |
| Keep ownership and lexical boundaries | Retain diagnostics for effects and unavailable or escaping bindings, aliases, earlier lists, live waits, missing writers or required work and modified relay input. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Compare prior case identities and unchanged
report limits. Repeat the generated case and confirm fixture cleanup.

### Verification results

- Exact base 8648113369482e5519a46a3309fc4daf1a6383bb passed four controls and reported DS2047 for four
  forms with acquisition settings inside the optional reader arm. Candidate 173c5604d9a8fb9df501f929caee966048bb12a6
  (tree b4d28de26bdd416c9f83a18f13617679289f6762) passed all eight positive probes and retained
  twelve negative diagnostics in the paired 40-row CLI matrix.
- All 92 focused cases passed. Generated execution verified
  selected-arm acquisition and release faults, optional skip and separate
  writer work before direct or relayed Invoke with the original request
  and reply.
- Standalone compiler passed 18 baseline and 664 feature cases (396
  and 268) and retained all 663 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 337148 bytes against the
  existing 512000-byte limit.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

### Restore isolated CI after repeated runner timeouts

On the unchanged #761 revision, CI 50777707338 attempts 1 and 2
passed 18 acceptance cases and 396 first-partition cases, then Docker
reached the full compiler check's 600-second deadline. The first
partition took 4m34s and 4m50s. The exact standalone compiler ran the
396-case and 268-case partitions in 3m58s and 4m11s with all cases
passing. Landed-base CI 50772967747 also reached the full compiler
deadline on both attempts. The run times leave too little headroom
for the second partition on slower isolated runners.

Change the full isolated compiler budget in .github/ai/verify.sh to
720 seconds. The same CI job retains its 30-minute cap. The canonical
compiler verifier and small pilots retain their original 480-second
bound and all existing container limits, permissions, report guards,
commands and test cases. Keep both exact base and proposed full
verification runs.

Extend the existing .github/workflows/ci.yml migration only for base
8648113369482e5519a46a3309fc4daf1a6383bb. Require the live checkout
revisions, canonical verifier and driver hashes before changing the
temporary trusted checkout. Retain the prior exact migration and
exercise successful staging and fail-closed drift and symlink cases.
Verify the entire repaired head in GitHub Actions before readiness.

## Use plain readers in optional Handle batches

Base ca5430e546de7e9f38ef62730b31a852f789a3ee includes #761. The Handle proof checks an optional batch
when its released reader returns a Result. The same scope can return a
plain immutable list or record instead. Exact base reports DS2047 for
four plain-reader variants whose Result-reader controls compile.

### Scope and steps

- In src/DSharp.Compiler/Compiler.cs, check a directly completed reader
  scope returning plain immutable data inside the optional Handle arm.
  Use that reader's own result as the only proven writer list, including
  existing checked field and tuple projections.
- Keep the other batch independently required. Reuse the complete scope,
  wait and per-item writer checks. Preserve the direct request proof and
  the ordinary relay's original input.
- Add a generated case in tests/features/PlainReaderPreparationTests.cs
  and record evidence in this plan and the implementation status. Leave
  existing assertions intact.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply the lifetime, Result,
iteration, await and interface behavior. #761 checks optional arm-local
acquisition settings. This is a compiler slice of #45 using existing
syntax and resource contracts. No public contract decision is required.

| Acceptance | Executable evidence |
| --- | --- |
| Accept plain completed reader results | Compare four Result-reader controls against equivalent plain readers, in both stage and arm positions, before direct and relayed Invoke. |
| Preserve required work and fault precedence | Generate and execute direct and relayed Handle paths. Check successful selection and skip, release before writer work, typed writer refusal and the exact awaited Invoke request and reply. |
| Prove ownership and lexical boundaries | Retain located diagnostics for a fabricated reader, invalid result/list aliases, use of a different batch's list, effectful settings, arm-local escape, a live wait, changed relay input and absent required work. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Compare existing case identities and report
limits, repeat the added generated case and verify fixture cleanup.

### Verification results

- Exact base ca5430e546de7e9f38ef62730b31a852f789a3ee passed four controls and reported DS2047 for four
  forms with a plain reader inside an optional Handle batch. Candidate 0e9ef2901a9f96a08bda67dded5daf8477b9fec0
  (tree ae654af9136d289920fe8e235220244d65d1d723) passed all eight positive probes and retained
  twelve negative diagnostics in the paired 40-row CLI matrix.
- All 93 focused cases passed. Generated execution verified
  selected-arm acquisition and release faults, optional skip and separate
  writer work before direct or relayed Invoke with the original request
  and reply.
- Standalone compiler passed 18 baseline and 665 feature cases (396
  and 269) and retained all 664 prior feature identities. The new case
  passed three additional runs with fixture cleanup. Feature reports
  were 511316 and 338407 bytes against the
  existing 512000-byte limit.
  The local identity comparison initially used an older inventory count.
  It passed against the verified 664-case predecessor using the original
  reports. The generated case also passed three times in a fresh exact
  archive with fixture cleanup.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities.
- Bootstrap, whitespace, documentation (260 files and 683 local links),
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Prepare the required plain reader after optional Handle work

Base: `36059ce0f30634a480713ce069f13cacfdc7adea` (#762).
The merged batch proof accepts an optional first reader and requires a
separate second batch before direct or relayed Invoke. Today the proof
accepts a second reader that produces a propagated Result. Four exact-base
controls pass, while equivalent forms that bind the required reader's plain
immutable return report DS2047. The rejected forms cover either optional arm,
an inline Result or plain optional reader, and direct or ordinary-relayed
Invoke.

### Scope and dependencies

- Reuse the existing proof for a completed plain reader in a second, required
  batch after an optional first batch. Check the reader's own writer loop
  against the result of that reader after release.
- Keep the optional branch's bindings local. Preserve the existing restrictions
  on aliases, fabricated reader data, skipped required work, resource operations
  with live actor waits, and changed relayed requests.
- Dependency evidence includes merged #17, #41, #43/#44 and #762. The
  compiler ownership slice requires no provider binding, production
  dispatcher, runtime contract or new syntax. No unresolved decision is
  needed for this existing form.

### Steps and affected files

1. In `src/DSharp.Compiler/Compiler.cs`, reuse the plain-reader arm check
   for the required stage after optional first work. Use the existing
   materialized-list provenance and per-item ownership proof.
2. Add a feature test in `tests/features/PlainReaderPreparationTests.cs`.
   Execute generated direct and ordinary-relayed handlers with either
   optional arm polarity and prove invocation, refusal and cleanup ordering.
3. Record exact acceptance and verification evidence in this plan and update
   `docs/features/DSharp_Implementation_Status.md` for this shape.

| Acceptance | Evidence |
| --- | --- |
| Required reader can return plain immutable data | Exact-base and candidate CLI matrix for four previous controls and four affected forms. |
| Required work continues after an empty optional arm | Generated direct and relayed handlers with an optional fault that must be skipped. The required reader and writer still complete before one awaited call with the original request. |
| Preserve receiver-only ownership and cleanup precedence | Negative diagnostics for alias, prior and fabricated list, missing required work, live wait and changed relay. Generated failure checks exercise reader acquisition, release, writer and typed refusal without dispatch. |

Verification commands include `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`,
`bash scripts/verify-runtime.sh`, the isolated runtime failure/recovery pilot,
the paired CLI matrix and `git diff --check`. Run checks on byte-verified
archives with the pinned SDK, and compare the guarded report identities with
the previous verified run.

### Verification results

- Exact base 36059ce0f30634a480713ce069f13cacfdc7adea passed four controls and reported DS2047 for four
  required plain readers after optional first work. Candidate e4c49275b747dcfb479062a102f906587db506f9
  (tree 5b92091ae716c7d290bdd3d9d2d010fb273ffdc7) passed all eight positive probes and retained twelve
  negative diagnostics in the paired 40-row CLI matrix.
- All 94 focused cases passed. Generated direct and relayed
  handlers exercised the optional skip and required failure paths, cleanup
  precedence, typed refusal before and inside the required stage, and one
  awaited Invoke with the original request and exact reply on continuation.
- Standalone compiler passed 18 baseline and 666 feature cases (396 and
  270), retaining all 665 prior feature identities. The new case passed
  three additional runs with fixture cleanup. Feature reports were
  511316 and 339675 bytes under the unchanged
  512000-byte guard.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities. Earlier local runs measured 20,140,616 and 20,140,624 bytes at the unchanged allocation limit of less than 17,800,000. The exact landed base and the final fresh candidate run both passed the full runtime suite.
- Bootstrap, whitespace, documentation for 260 files and 683 local links,
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Use a required plain reader before optional Handle work

Base f7d6b2da067ae933d2dacb5ac3c5a3bff9f1648d includes #763. An independently required plain reader can
follow optional first work in a Handle. A plain immutable result from
the first released reader still reports DS2047 when the later batch
is optional, although the equivalent Result-reader controls compile.

### Scope and steps

- In src/DSharp.Compiler/Compiler.cs, reuse the plain reader proof when
  a required first batch precedes an independently checked optional
  second batch. Keep the existing first-reader rules for other shapes.
- Keep each loop tied to its own released list and preserve the scope
  and wait checks. The direct Invoke can use proven immutable request
  data from the required batch. The ordinary relay keeps its original
  request contract.
- Add one generated case in tests/features/PlainReaderPreparationTests.cs.
  Update the implementation status and record exact evidence here.
  Preserve existing assertions.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 supply lifetime, Result,
iteration, await and interface rules. #762 and #763 supply the bounded
plain reader proof. This compiler slice of #45 uses existing syntax
and runtime interfaces. No public contract decision is required.

| Acceptance | Executable evidence |
| --- | --- |
| Use the plain result before optional acquisition | Pair four exact-base Result controls with plain first-reader variants. Cover both optional arm choices, direct and ordinary relay and a typed direct request from the required list. |
| Finish required ownership on either optional path | Execute generated direct and relayed Handles. Confirm first-reader failure and cleanup precedence, optional branch skip and later faults, typed refusal and the exact awaited Invoke request and reply. |
| Preserve ownership and lexical rules | Retain diagnostics for fabricated data, aliases, a different batch's list, unbound data, changed relay input, live waits and missing required work. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Compare prior test identities and unchanged
report limits, repeat the added generated case and check fixture cleanup.

### Verification results

- Exact base f7d6b2da067ae933d2dacb5ac3c5a3bff9f1648d passed four controls and reported DS2047 for four
  required plain readers before optional second work. Candidate 9bfa8dff7f09f0c7f24ab03c8f70e76dee394d54
  (tree 47b7eb2a5eeeee8208a31361ed9594838eb55c45) passed all eight positive probes and retained twelve
  negative diagnostics in the paired 40-row CLI matrix.
- All 95 focused cases passed. Generated direct and relayed
  handlers exercised required work before the optional branch, skip,
  cleanup precedence, typed refusal and one awaited Invoke with
  the original request and exact reply on continuation.
- Standalone compiler passed 18 baseline and 667 feature cases (396 and
  271), retaining all 666 prior feature identities. The new case passed
  three additional runs with fixture cleanup. Feature reports were
  511316 and 340946 bytes under the unchanged
  512000-byte guard.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities.
- Bootstrap, whitespace, documentation for 260 files and 683 local links,
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.

## Select a plain owned reader inside an optional Handle batch

Base: `2a9c16df496474672679e7196faf08010f99780c` (#764).
An optional Handle batch can use the plain immutable return of a fixed
reader after release. On this base four fixed-reader controls pass and four
equivalent forms with a conditional or exhaustive match report DS2047.
The probes cover optional work in either stage and direct or relayed Invoke.

### Scope and dependencies

- Permit a pure conditional or exhaustive match to choose the plain reader
  inside a checked optional Handle batch. Require each selected path to
  complete an owned operation before its immutable value becomes available.
- Use the selected reader's released list for that stage's writer loop.
  Keep the other required batch and its own list independent. Preserve
  lexical scope, invalid aliases, original relay arguments and the existing
  live actor wait rejection.
- Merged prerequisites include #17, #41, #43/#44 and #762–#764. The existing
  ownership rule covers this compiler change. Provider binding and
  production actor startup remain separate issue scopes.

### Steps and affected files

1. Reuse the completed-owned-selection proof in the optional batch arm in
   `src/DSharp.Compiler/Compiler.cs`. Keep the required-stage reader check
   and the writer list provenance check as they are.
2. Add generated-code and diagnostic coverage in
   `tests/features/PlainReaderPreparationTests.cs`.
3. Record exact verification evidence here and update
   `docs/features/DSharp_Implementation_Status.md`.

| Acceptance | Evidence |
| --- | --- |
| Select one owned reader and await its release | Paired CLI with fixed controls and conditional/match cases. Generated handlers cover both selection outcomes and faults in a selected source. |
| Distinguish skipped optional work and required work | Generated direct and relayed handlers exercise either optional stage and one awaited Invoke with the original request. |
| Maintain lexical ownership and cleanup precedence | Negative diagnostics for fabricated branches, aliases or wrong list origin, live waits and changed relay. Generated faults and typed refusals stop before Invoke. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
the isolated runtime pilot, the paired CLI probes, and `git diff --check`.
Use byte-verified source archives and the pinned SDK. Confirm no previous
test identity is lost and retain the existing report size guard.

### Verification results

- Exact base 2a9c16df496474672679e7196faf08010f99780c passed the four fixed-reader controls and rejected four
  selected plain reader forms with DS2047. Candidate 1ab2bd315ca45826f277b5a5dc3f0b406f89542c (tree
  99e20df001f63b0fe733ef51de430e57f270210b) passed all eight positive probes and retained twelve
  diagnostics in the paired 40-row CLI matrix.
- All 96 focused cases passed. Generated handlers exercised both
  reader selections, the empty optional arm, selected-reader acquisition
  and release faults, typed refusal, and one awaited Invoke with the
  original request and exact reply.
- Standalone compiler passed 18 baseline and 668 feature cases (396 and
  272), retaining all 667 prior feature identities. The new case passed
  three more runs with fixture cleanup. Feature reports measured
  511316 and 342214 bytes, both under the
  existing 512000-byte guard.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities. The initial local run measured 20,140,616 bytes at the unchanged allocation limit of less than 17,800,000. The fresh exact candidate run passed the complete runtime suite.
- Bootstrap, whitespace, documentation for 260 files and 683 local links,
  and all 130 trusted automation checks passed. An overlay capacity retry moved generated application scratch to private RAM and all 130 unchanged automation tests passed. Local isolated verification stopped during staging with ENOSPC on the daemon-visible overlay. The RAM staging retry reached Docker and returned a missing bind source for the private mount. The isolated tests and runtime pilot await exact-head hosted execution.

## Select the required plain Handle reader after optional work

Base d1c03f2cb0138beeb00399018f2e5769eb735ca9 includes #765. An optional batch can select its plain
reader, and a fixed plain reader can run after an optional first
batch. Four equivalent Handle forms that select the required reader
after optional first work report DS2047 on the exact base.

### Scope and steps

- In src/DSharp.Compiler/Compiler.cs, use the existing checked selector
  proof for the required plain reader following an optional first batch.
  Every selected arm must finish its own owned reader scope, and the
  required loop must use the released list from that reader.
- Preserve independently required work on either optional path, existing
  wait and alias rules, and direct or ordinary relayed Invoke checks.
- Add a generated test to tests/features/PlainReaderPreparationTests.cs
  and record exact evidence in this plan and the implementation status.
  Preserve existing assertions.

### Dependencies and acceptance

Merged #17, #31, #39, #41, #43 and #44 establish lifetime, Result,
iteration, await and interface behavior. #763 supplies the fixed
required reader proof and #765 supplies the checked plain selector.
This #45 slice uses existing syntax and interfaces. No public
contract decision is required.

| Acceptance | Executable evidence |
| --- | --- |
| Select exactly one required owned reader after optional work | Pair four fixed-reader controls with equivalent conditional or exhaustive match variants before direct and relayed Invoke. |
| Await the selected release and keep required work | Execute generated direct and relayed Handles on both selector choices, including optional skip, selected acquisition/release faults, typed refusal and the exact awaited Invoke request and reply. |
| Retain ownership, lexical data and the required batch | Reject unchecked or fabricated arms, a changed relay, a live wait in either arm, invalid lists or aliases, unbound data, two optional batches and absence of required work. |

Run bash .github/ai/bootstrap.sh, bash .github/ai/verify.sh,
bash scripts/verify-compiler.sh and bash scripts/verify-runtime.sh in
byte-verified archives. Retain prior case identities and report limits.
Repeat the generated case and verify fixture cleanup.

### Verification results

- Exact base d1c03f2cb0138beeb00399018f2e5769eb735ca9 passed four controls and reported DS2047 for four
  selected plain readers after optional first work. Candidate 37c63b620c4b7c89a722aebc27184e6f4da2a281
  (tree f05c99607611d4b12af5257f84e9cfae8b47b91f) passed all eight positive probes and retained twelve
  negative diagnostics in the paired 40-row CLI matrix.
- All 97 focused cases passed. Generated direct and relayed
  handlers exercised optional skip, selection of either required reader,
  release precedence, typed refusal and one awaited Invoke with
  the original request and exact reply on continuation.
- Standalone compiler passed 18 baseline and 669 feature cases (396 and
  273), retaining all 668 prior feature identities. The new case passed
  three additional runs with fixture cleanup. Feature reports were
  511316 and 343491 bytes under the unchanged
  512000-byte guard.
- Standalone runtime passed 2 baseline and 517 feature cases at the original allocation threshold with all prior identities.
- Bootstrap, whitespace, documentation for 260 files and 683 local links,
  and all 130 trusted automation checks passed. The pinned SDK image configuration returned Forbidden before local trusted compiler and runtime isolation or the runtime failure and recovery pilot could execute. Exact-head hosted isolation will run on the draft.
