# Issue #74 — Layered configuration snapshot

## Gate generated targeted dispatch on checked-host configuration

Base `bc816aa2e3f025bf610692403d62ddb53cb79649` on `main`. The
[#101 delivery queue](https://github.com/gajo357/dsharplang/issues/101)
places the [#74](https://github.com/gajo357/dsharplang/issues/74)
pre-admission proof after checked host startup. [#617](https://github.com/gajo357/dsharplang/pull/617)
used a test-owned startup gate. [#775](https://github.com/gajo357/dsharplang/pull/775)
landed the checked host and [#776](https://github.com/gajo357/dsharplang/pull/776)
landed its checked targeted dispatcher. Use those actual runtime paths and the
existing configuration registration and codecs from #74 and #78.

1. Add `tests/features/ConfigAdmissionTests.cs` with one generated D# actor,
   its typed provider declaration and a targeted `Dispatch` function. Start the
   existing checked host from the generated recipe and wire its real targeted
   dispatcher to a recording in-memory intake. Use only the existing managed
   compiler and test assembly boundary.
2. Use disposable base and profile JSON files, defaults and an explicitly
   captured allowlisted setting. Check what each source contributes to the
   provider's read-only snapshot and the result of the generated Handle. Try
   a malformed selected file, a missing required value and a rejected domain
   setting. Observe the exact safe error paths and verify the generated Dispatch
   receives host-unavailable before any intake or Handle on failed startup.
3. Record the verified behavior in the implementation status. Keep the
   evidence scoped to the embedded host and its checked targeted admission.

| #74 criterion | Planned evidence |
| --- | --- |
| AC1 | Defaults, base, selected profile and approved capture contribute distinct typed values. A competing value advances at each layer and an unrelated capture cannot override it. |
| AC2 | Malformed selected value, missing required field and domain rejection return their typed paths with the fixture paths, source values and capture keys absent from the errors. |
| AC3 | Failed startup opens no provider, runs no Handle and records no targeted submission. The ready control admits exactly one generated Dispatch, uses the immutable provider settings in Handle and releases its provider at shutdown. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
the focused generated fixture with guarded TRX discovery and
`git diff --check`. Repeat focused evidence and record actual local and
exact-head hosted checks. The embedding uses the adopted private registration
and immutable configuration snapshot. This slice needs no new syntax, package,
public host API or provider schema, and leaves broader public configuration
coverage tracked in #74.

### Checked-host verification

- Pinned SDK 11.0.100 passed bootstrap, locked solution restore and Release
  build. The new generated case passed three runs with one passing discovery
  in each guarded TRX.
- A malformed selected file, an absent required field, a domain rejection and
  an unapproved capture gave the exact expected redacted errors. Generated
  Dispatch returned host-unavailable after each failed startup and while the
  successful provider was opening. The ready control returned a receipt for
  one recorded submission, read back the original typed settings after a file
  edit and released its provider once.
- Documentation and whitespace validation passed. The draft records broader
  local and exact-head hosted verification separately.

## Reject malformed Unicode in approved captured configuration keys

Base `88439f72123af9901c4903d450ac0ecac42dfd77` on `main`. The process resolver checks that approved names are well-formed UTF-16 before acquisition. Its captured counterpart accepts an approved key with an unpaired code unit and can publish a matching override. When the malformed key is registered but unused, file acquisition can mask the invalid declaration. [#74](https://github.com/gajo357/dsharplang/issues/74) [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) [#572](https://github.com/gajo357/dsharplang/pull/572) [#574](https://github.com/gajo357/dsharplang/pull/574)

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, apply the existing well-formed text check to all approved source keys during binding preflight. Return the existing redacted `InvalidBinding` at the declared target. Keep exact ordinal matching for supplied captures and the existing additional process-key and platform matching rules.
2. Add focused runtime cases and update implementation status. The internal registration, environment resolver and codecs are merged. Production startup still requires the existing host-registration prerequisites. [#54](https://github.com/gajo357/dsharplang/issues/54) [#58](https://github.com/gajo357/dsharplang/issues/58) [#78](https://github.com/gajo357/dsharplang/issues/78)

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Well-formed composed and decomposed keys with supplementary characters retain distinct overrides, and an absent capture preserves the selected file value. |
| AC2 | Isolated high and low UTF-16 code units produce redacted `InvalidBinding` containing only the source layer and declared target path. |
| AC3 | Even an unused invalid binding stops file acquisition, capture iteration and domain validation and withholds the configuration snapshot. |

Compare the additive fixture on exact landed sources and the candidate. Run the focused resolver cases, repeat the new class three times with fixture cleanup, and run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives using SDK 11.0.100. Compare prior guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot.

### Captured key Unicode verification

- On exact landed sources with the additive fixture, a matching malformed key was accepted as an override, and an unused malformed declaration was masked by a missing selected file. The well-formed ordinal and file fallback control passed.
- The candidate reports redacted `InvalidBinding` at the declared target for isolated high and low UTF-16 code units, before file acquisition, capture iteration or domain validation. Valid composed and decomposed keys with supplementary characters select distinct overrides, and a missing capture keeps the lower file value. All 16 focused cases passed.
- Standalone runtime verification passed 2 baseline and 517 feature cases across guarded partitions of 290 and 227, retaining all 514 prior identities. The three new cases passed three repeats with fixture cleanup. Standalone compiler verification passed 18 baseline and 560 features with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 683 links, and all 130 automation cases passed. The trusted verifier, exact-base runtime isolation, and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolated execution. Hosted verification supplies remaining exact-head evidence.

## Diagnose configuration paths with a non-directory parent

Base `637bd5a1d7244de1aa430a944d880f817f52b9c9` on `main`. A configured file under an existing regular file raises the same missing-path exception as a genuinely absent directory on pinned Linux .NET. The current resolver suppresses both for optional files and calls both missing for required files. Explicit configuration must distinguish an invalid path from an absent optional source. [#74](https://github.com/gajo357/dsharplang/issues/74) [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) [#571](https://github.com/gajo357/dsharplang/pull/571) [#654](https://github.com/gajo357/dsharplang/pull/654)

1. In `src/DSharp.Runtime/ConfigurationFileResolver.cs`, check directory components only after a selected file reports missing. Use the same normalized path that the file read uses. A component that resolves to an existing non-directory yields a redacted invalid-path error on that layer. Retain optional and required behavior for actual absence, including an absent link target. Keep the existing cancellation and source order rules.
2. Add real-filesystem cases in `tests/runtime-features/ConfigurationFileParentTests.cs` and update implementation status. The internal file resolver, codec and runtime test setup are merged. Production startup registration remains outside this slice. [#253](https://github.com/gajo357/dsharplang/pull/253) [#54](https://github.com/gajo357/dsharplang/issues/54) [#58](https://github.com/gajo357/dsharplang/issues/58)

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Keep fallback for genuinely absent optional directories, report a genuinely missing required file, and load the same selected file after replacing its obstructing parent with a directory. |
| AC2 | A regular file used as a directory reports only the source layer and `InvalidPath`. On Linux, a link to a file behaves the same and a dangling directory link remains an absent path. |
| AC3 | Fail within the affected layer before process acquisition or domain validation and withhold the snapshot. |

Compare the same new fixture on the exact landed sources and candidate. Run the focused resolver cases, repeat the new class three times and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare all guarded identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot.

### Configuration parent path verification

- On exact landed sources with the additive fixture, an optional base or selected file below a regular file produced no file error. The same happened with a link to a file on Linux. The genuine absence control passed.
- The candidate passed all 18 focused tests. It returns the redacted source layer and `InvalidPath` for the obstructing component before process lookup or domain validation. Both optional and required selected files resolve once the parent is corrected. Valid directory links and dangling directory targets retained their existing behavior in the Linux fixture.
- Standalone runtime verification passed 2 baseline and 514 feature cases in guarded partitions of 290 and 224. All 510 prior identities remained. The four new cases passed three extra runs with fixture cleanup. Standalone compiler verification passed 18 baseline and 560 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 682 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolation. Exact-head hosted verification supplies the remaining evidence.

## Reject malformed Unicode in explicit configuration profile names

Base `151833aaf266ae451955a42016991cb320e9a79f` on `main`. The host supplies a configuration profile name and its declared source mapping. The landed resolver accepts a matching selection and declaration with an unpaired UTF-16 code unit, which can publish a snapshot. An unused malformed declaration can also reach acquisition of the selected file. Names must represent well-formed Unicode text before source selection. [#74](https://github.com/gajo357/dsharplang/issues/74) [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) [#596](https://github.com/gajo357/dsharplang/pull/596)

1. In `src/DSharp.Runtime/ConfigurationProfileResolver.cs`, reuse `JsonScalarCodec.IsValidUtf16` during the existing profile preflight. Return the existing redacted `InvalidSelection` or `InvalidDeclaration` before delegating to the file or environment resolver. Keep exact ordinal identity for all well-formed names.
2. Add three focused runtime cases and update implementation status. Use explicit process and captured values and real temporary JSON files. The checked internal registration, profile and codec prerequisites are merged. Production startup requires the existing host-registration prerequisites. [#54](https://github.com/gajo357/dsharplang/issues/54) [#58](https://github.com/gajo357/dsharplang/issues/58) [#78](https://github.com/gajo357/dsharplang/issues/78)

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Well-formed names with supplementary characters and distinct composed and decomposed spellings select their own files exactly. |
| AC2 | Isolated high or low UTF-16 code units produce the existing typed profile error without including the source name or path. |
| AC3 | Invalid selections and declarations stop before file acquisition, process lookup, capture iteration and domain validation, and withhold the snapshot. |

Run the additive fixture on exact landed sources and the candidate. Run focused profile and adjacent tests, repeat the new class three times, and verify fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot.

### Profile name Unicode verification

- On the exact landed sources with the additive fixture, a matching malformed selection accepted the configuration. An unused malformed declaration let the selected missing file supply the error. The well-formed ordinal-selection control passed.
- The candidate rejects isolated high and low UTF-16 code units in selections and declarations with redacted typed diagnostics before acquiring configuration. No snapshot or host callback is produced. Composed and decomposed names with supplementary characters still resolve their own real files. All 15 focused cases passed.
- Standalone runtime verification passed 2 baseline and 510 feature cases in guarded partitions of 290 and 220. All 507 prior identities remained. All three additions passed three extra runs with fixture cleanup. Standalone compiler verification passed 18 baseline and 560 feature cases with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 681 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolated execution. Hosted verification supplies remaining exact-head evidence.

## Reject directory-only spellings for explicit JSON filenames

Base `57835c1ced30177202a5635b43d47060bd012b39` on `main`. The adopted configuration resolver accepts explicitly selected absolute JSON filenames and distinguishes a missing optional file from an invalid declaration. On pinned .NET on Linux, a trailing separator after a regular file raises `DirectoryNotFoundException`, which the optional path treats as absence. A terminal `.` after a regular file can instead open that file after normalization. The selected path must name a file before defaults, any file reads, or process values are acquired. [#74](https://github.com/gajo357/dsharplang/issues/74) [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) [#571](https://github.com/gajo357/dsharplang/pull/571) [#610](https://github.com/gajo357/dsharplang/pull/610) [#625](https://github.com/gajo357/dsharplang/pull/625)

1. In `src/DSharp.Runtime/ConfigurationFileResolver.cs`, reject an empty filename component or terminal directory navigation in the existing selected-file declaration validation. Return the source layer and redacted `InvalidPath` before source acquisition. Preserve optional missing files, ordinary intermediate path segments and precedence.
2. Add exact configuration resolver regressions in `tests/runtime-features/ConfigurationExplicitFilenameTests.cs` and update implementation status. The internal resolver, JSON codecs and package-free runtime test setup are merged. Production startup registration remains gated by the actual host and registration implementation. [#253](https://github.com/gajo357/dsharplang/pull/253) [#54](https://github.com/gajo357/dsharplang/issues/54) [#58](https://github.com/gajo357/dsharplang/issues/58)

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A valid filename reached through ordinary intermediate directory segments still resolves. A genuinely absent optional source still falls back. |
| AC2 | A trailing separator, terminal `.` or terminal `..` reports only the affected layer and `InvalidPath`. |
| AC3 | Declared directory-only paths yield no validated snapshot or callbacks. Validation of the selected file precedes reading a missing required base file. |

Compare the new regression tests on the exact landed sources and candidate, run the focused resolver cases and repeat the new class three times with fixture cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded test identities and attempt exact-base runtime isolation and the candidate failure and recovery pilot.

### Explicit filename verification

- On Linux with the pinned SDK, the new regression fixture on the exact landed sources reproduced all three defects. The optional trailing separator and terminal dot both produced no file error. The terminal parent segment produced a missing-base error. The valid path control passed.
- The candidate returned the redacted source layer and `InvalidPath` for all three directory-only spellings. The invalid base path stopped process reads and domain validation, and validation of the selected path preceded a missing required base. The valid control resolved the intended file through intermediate navigation and skipped the missing optional base.
- Standalone runtime verification passed 2 baseline and 507 feature cases in guarded partitions of 290 and 217. All 503 prior identities remained. The four new cases passed three additional runs with fixture cleanup. Standalone compiler verification passed 18 baseline and 560 feature cases, with all prior identities retained.
- Bootstrap, whitespace, documentation checks for 260 files and 680 local links, and all 130 trusted automation cases passed. The trusted verifier, exact-base runtime isolation and candidate failure and recovery pilot received `Forbidden` during local pinned SDK image acquisition before isolation. Hosted verification supplies the remaining exact-head evidence.

## Validate literal environment conversion targets before acquisition

Base `1f7d74b985ebcc115eb3bdf63ac0dd7174a96735` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require checked conversion declarations and redacted startup errors. Literal Text produces a JSON string. The resolver currently lets a descriptor target a field that cannot decode any JSON string, so an absent key can publish defaults despite an invalid declaration. [#612](https://github.com/gajo357/dsharplang/pull/612) and [#613](https://github.com/gajo357/dsharplang/pull/613) check present process and captured values. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, validate the literal Text format against the terminal schema field while checking binding declarations. Accept string, nullable string, raw JSON field value and nullable raw JSON field value. Other shapes can use the existing JSON format. Return the existing redacted InvalidBinding with the declared field path before acquiring configuration.
2. Add `tests/runtime-features/ConfigurationLiteralBindingTests.cs` and update implementation status. Preserve approved key selection, absent-key fallback for valid bindings, nested target resolution and the distinction between literal text and typed JSON.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | All existing string-compatible targets retain literal text, including empty text and nested fields. A JSON binding still produces a typed integer. |
| AC2 | An integer bound to Text returns redacted InvalidBinding at its declared field path even when the process source would return no value. A nested incompatible binding identifies only its declared path. |
| AC3 | Invalid binding descriptors stop before file access, process lookup, supplied capture or domain validation. |

Run the additive fixture on exact main before the fix. Run the focused and existing configuration cases, three additional repetitions, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare all prior test identities and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot.

Production application registration and startup admission still require checked host integration.

### Literal conversion verification

- On exact main with only the additive fixture, an absent process key let an incompatible Text descriptor publish a snapshot. A missing required file masked the incompatible nested descriptor. The valid text and JSON control passed.
- The candidate returned redacted `InvalidBinding` at the declared integer paths before file acquisition, process lookup, capture iteration or domain validation. The full focused configuration run passed 77 cases.
- The control retained empty literal text, the literal word `null` for a nullable string, and string values for both raw field types. A JSON override still decoded an integer.
- Standalone runtime verification passed 2 baseline and 503 feature cases in guarded partitions of 290 and 213, retaining all 500 prior identities. The three new cases each passed three additional runs. The test-owned directory was removed.
- Standalone compiler verification passed 18 baseline and 533 feature cases in guarded partitions of 300 and 233, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 679 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime check and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted verification and genuine pilot evidence remain required.

## Reject malformed Unicode configuration file paths

Base `bd2a02c8f653164e2f3e945cffbfa75a0b5f05b0` on `main`. DEC-07 requires an explicit malformed source to fail resolution and keeps source details redacted. PR #610 checks selected file declarations before acquiring sources. On the pinned Linux SDK, an absolute optional path with an unpaired UTF-16 code unit passes declaration checking and produces a successful default snapshot. A path that cannot be represented faithfully must be diagnosed as an invalid declaration. The standalone runtime and file loader are already enabled. [#74](https://github.com/gajo357/dsharplang/issues/74) [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) [#610](https://github.com/gajo357/dsharplang/pull/610) [#253](https://github.com/gajo357/dsharplang/pull/253)

1. In `src/DSharp.Runtime/ConfigurationFileResolver.cs`, check that the selected base and profile paths are well-formed UTF-16 during existing declaration preflight. Reuse the internal character check in `JsonScalarCodec.cs`. Return the existing redacted `InvalidPath` with the declaring layer for either file policy. Preserve valid supplementary characters, optional missing-file behavior and selection of only the active profile.
2. Add `tests/runtime-features/ConfigurationUnicodePathTests.cs` and update implementation status. Exercise an isolated high and low surrogate, required and optional base declarations, a selected malformed profile before a missing required base file, and a real Unicode filename in the active profile. Use disposable fixtures and test-local callbacks.
3. Run the additive tests against the exact landed source, then run the candidate focused tests, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare guarded identities, repeat the three added cases, and attempt exact-base isolated verification and the failure and recovery pilot.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 — resolve selected files and defaults | Read a real file whose name contains a well-formed surrogate pair and an accented character. Check the decoded value and an unused malformed profile. |
| AC2 — typed redacted failures | An unpaired code unit in the base or selected profile path returns only the declaring layer and `InvalidPath`. |
| AC3 — malformed source prevents startup data | Return no snapshot and skip process reads and validation. Detect the malformed selected declaration before reporting a missing required base file. |

Production registration and admission still require checked host metadata and the production startup gate. [#54](https://github.com/gajo357/dsharplang/issues/54) [#58](https://github.com/gajo357/dsharplang/issues/58)

### Unicode file path verification

- On the exact landed source with only the additive tests, a malformed optional base path produced a snapshot, and a malformed selected path was masked by the missing required base file. The real Unicode filename passed on the base.
- The candidate returned the expected redacted `InvalidPath` for an isolated high or low code unit in required and optional base declarations, with no snapshot, process read or domain validation. For a malformed selected path it reported `EnvironmentJson` before the missing base file. The valid selected file bound `port` to `81` after a missing optional base file and an unused malformed profile were skipped. All seven focused tests passed.
- Standalone runtime verification passed 2 baseline and 500 feature cases in guarded partitions of 290 and 210. It retained all 497 prior feature identities. The three new tests each passed three additional runs and cleaned up their disposable fixtures.
- Standalone compiler verification passed 18 baseline and 533 feature cases in guarded partitions of 300 and 233. It retained all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 678 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Gate a generated actor test on resolved configuration

Base `1b83f449387d8aff76643fed0f9f797d898ed8db` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) requires typed settings before startup admission and evidence for a failed start. The [DEC-07 startup decision](DEC-07.md#proposed-dependency-graph-and-startup) requires completed configuration before dependent work. [#607](https://github.com/gajo357/dsharplang/pull/607) supplies immutable registered captures. The [#58 graph evidence](issue-58-plan.md#independent-graph-validation-slice-before-implementation) supplies the pattern for a generated actor and a test-owned gate. The current compiler and runtime can run a generated handler after a volatile claim. Checked application registration metadata and the production host remain open under #54 and #58.

1. Add `tests/features/ConfigurationStartupActorTests.cs` using the existing package-free generated test-host pattern and SDK 11.0.100. The fixture declares real base and profile files and an approved capture. Its startup gate resolves the configuration before admitting a submission to the volatile store. It passes the validated scalar fields as ordinary immutable data through the existing attempt catalog to a generated D# actor.
2. Verify that a malformed profile and a domain rejection leave neither a stored submission nor a constructed or invoked actor. The positive control must accept and execute once, using the values resolved across the sources. Update implementation status with the test-owned boundary.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A generated handler returns the calculation determined by a captured override and a lower-layer default. |
| AC2 | An invalid profile file and an out-of-domain value return distinct errors at the declared field path with input details redacted. |
| AC3 | A rejected configuration leaves the submission absent and starts no actor in the test host. A valid configuration reaches exactly one admitted attempt and one handler. |

Run the new generated test, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare guarded test identities and repeat the new test three times. Attempt the exact-base trusted runtime check and the candidate failure and recovery pilot. Require all exact-head hosted checks and genuine isolation evidence before merge.

### Generated actor configuration verification

- The invalid profile produced a redacted `TypeMismatch` at `factor` before capture or domain validation. The domain rejection also reported `factor`. The volatile store had neither rejected submission, and neither case constructed or called an actor.
- The valid profile and captured override admitted one submission, acquired its volatile claim and ran one generated D# handler. Its result was `44`, calculated from input `6`, captured factor `7` and default offset `2`.
- The first fixture build reported `CS8602` for a nullable diagnostic assertion in the generated test host. Binding the present error explicitly corrected the assertion, and the focused generated test passed.
- Standalone runtime verification passed 2 baseline and 497 feature cases with all prior identities retained.
- Standalone compiler verification passed 18 baseline and 526 feature cases in guarded partitions of 296 and 230. It retained all 525 prior feature identities. The new test passed three additional runs and left no fixture directory behind.
- Bootstrap, whitespace, documentation validation for 260 files and 677 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Preserve captured input errors during enumerator disposal

Base `c3e66d27c6b2532c64c28ff4f6dba6fd2125f674` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) requires invalid present configuration to return typed, redacted errors and withhold the snapshot. [#613](https://github.com/gajo357/dsharplang/pull/613) diagnoses an invalid captured value before advancing. Disposal can still throw and replace that diagnosis with a generic acquisition error. [#607](https://github.com/gajo357/dsharplang/pull/607) provides registered host captures. [#253](https://github.com/gajo357/dsharplang/pull/253) provides the runtime and its additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, retain the existing typed capture result before leaving the enumerator's disposal scope. If disposal fails after a valid capture, return the existing redacted acquisition error. Observe cancellation using the caller's token before returning a result, and preserve exactly-once disposal and the existing exception filter.
2. Add `tests/runtime-features/ConfigurationCaptureDisposalTests.cs` and update implementation status. Use the existing public diagnostics. Host admission and cleanup reporting at production startup remain open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Existing successful captured records and configuration layer precedence stay in the guarded suite. |
| AC2 | A schema binding error and a malformed value retain their original error kind and schema path when disposal also throws. The input and disposal exception payload stay redacted. Existing disposal-only failure still returns a redacted acquisition error. |
| AC3 | Rejections return no snapshot, skip later entries and domain validation, and dispose once. If failing disposal also cancels the caller, the original caller token is observed. |

Reproduce the rejected diagnostic on exact main with only the additive test cases overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior test identities, repeat the focused cases three times, and attempt exact-base isolated runtime verification and the candidate runtime pilot. Require all five exact-head hosted checks and genuine isolated pilot outcomes before merge.

### Capture disposal verification

- On exact main with only the additive test file, a disposal exception replaced both the typed port error and the malformed-value error with the root `ReadFailed` diagnostic. The cancellation control passed.
- The candidate kept the original redacted kind and path in both cases, stopped after one captured entry, disposed once, and withheld the snapshot and domain validation. Cancellation triggered by the throwing disposal raised with the caller's original token. Existing disposal-only failure coverage passed.
- Standalone runtime verification passed 2 baseline and 497 feature cases in guarded partitions of 290 and 207. It retained all 494 prior feature identities. All three new cases passed three additional runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 675 local links, and all 130 trusted automation checks passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot evidence remain required.

## Observe cancellation during uncapped configuration file reads

Base `aacd6bc1c3d87ae54ade5e0af8b723082d6c8df3` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 startup decision](DEC-07.md#proposed-dependency-graph-and-startup) require cancellation to stop further acquisition before a snapshot can be published. [#604](https://github.com/gajo357/dsharplang/pull/604) checks cancellation around bounded read chunks, and [#614](https://github.com/gajo357/dsharplang/pull/614) checks it between configuration sources. A file without a byte limit still uses one `File.ReadAllBytes` call, so cancellation during an uncapped read is observed only after it finishes. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the runtime and additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationFileResolver.cs`, reuse the cancellable chunk-reading loop for uncapped files when the supplied token can cancel. Keep EOF probing for capped files. Uncapped files with a noncancelable token can use the existing direct read. Preserve file disposal, redacted source errors and UTF-8 preamble handling. A synchronous OS read may finish before the next checkpoint.
2. Add `tests/runtime-features/ConfigurationUncappedReadTests.cs` for controlled stream and registered-file evidence, and update implementation status. Production host admission remains open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A registered, uncapped, multi-chunk UTF-8 file resolves to its declared immutable values with an active cancellable token. |
| AC2 | Existing byte-limit, EOF-probe, preamble and redacted access cases stay in the guarded runtime suite. |
| AC3 | Cancellation during a data read or during the read that returns EOF raises with the original token and prevents returning file bytes. A data-read cancellation prevents any further read. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior identities, repeat the focused tests three times, and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot. Require five exact-head hosted checks and genuine isolated pilots before merge.

### Uncapped read cancellation verification

- A controlled stream canceled as the first data read returned. The resolver observed the caller's token after one 4,096-byte read and before asking for further bytes. A second fixture canceled as the read reached EOF and also raised with the caller's token. Neither performed a separate EOF probe or returned bytes.
- A real uncapped file spanning multiple chunks resolved its marked UTF-8 settings with an active cancellable token. Domain validation ran once, and the test removed its disposable directory.
- Standalone runtime verification passed 2 baseline and 494 feature cases in guarded partitions of 290 and 204, retaining all 491 prior feature identities. All three new cases passed three additional runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 675 local links, and all 130 trusted automation cases passed. The full verifier, exact-base isolated runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Validate each configuration layer before acquiring the next

Base `6d2604cd7f3b8d3155e81e2c1964ea3aebec7525` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require approved layer precedence and rejection of any invalid present source. [#569](https://github.com/gajo357/dsharplang/pull/569) applies defaults, base JSON, profile JSON and mapped environment values in order. [#610](https://github.com/gajo357/dsharplang/pull/610) checks declarations before acquisition, and [#613](https://github.com/gajo357/dsharplang/pull/613) checks environment values as they arrive. The current registration still acquires the environment before reading files, and reads both files before validating lower content. A later acquisition can therefore mask an earlier error and consume sources that cannot produce a usable snapshot. [#253](https://github.com/gajo357/dsharplang/pull/253) supplies the managed runtime and additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationLayerResolver.cs`, reuse the existing overlay in a per-resolution accumulator. Validate and apply each present source as it is acquired. Check required fields against the complete merged record.
2. In `src/DSharp.Runtime/ConfigurationFileResolver.cs` and `ConfigurationEnvironmentResolver.cs`, keep selected declaration and key checks before acquisition. Apply defaults, then read and apply the base and selected files. Acquire and apply the approved environment values only after those layers pass. Return the typed redacted error for the first failing layer and observe cancellation between stages. Run domain callbacks only on a complete snapshot. Production host admission remains open.
3. Add `tests/runtime-features/ConfigurationSourceOrderTests.cs` and update implementation status.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Four valid layers merge partial nested records and apply the environment override. Required fields may arrive from later layers. |
| AC2 | Malformed defaults, malformed base JSON and a missing selected required file retain their redacted layer and problem. |
| AC3 | A failed lower layer stops later file or environment acquisition and domain validation. The existing cancellation and descriptor checks remain covered. |

Run the regression cases on exact main with only the new tests overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior test identities, repeat the focused cases three times and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot. Require all five exact-head hosted checks and genuine isolated pilots before merge.

### Ordered source verification

- With only the additive tests on exact main, the missing base file masked malformed defaults. A later environment acquisition failure masked both an invalid base value and a missing selected required profile. The control with four valid layers passed.
- The candidate reported each earlier error with its layer and redacted path or failure kind. It skipped a later capture or process callback when file resolution failed. The four-layer control retained the default region, combined required nested fields from both files, and applied the highest-precedence port before domain validation.
- Standalone runtime verification passed 2 baseline and 491 feature cases in guarded partitions of 290 and 201. All 487 prior feature identities remained. Each of the four new cases passed three additional runs, and all disposable test directories were removed.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior test identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 674 local links, and all 130 trusted automation checks passed. The full verifier, exact-base runtime verifier and candidate runtime pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and both actual pilot outcomes remain required.

## Validate typed captured overrides before advancing the source

Base `dd64a68831b9fd19c47280415cf733b7e250f3ba` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require typed redacted errors for invalid present values. [#607](https://github.com/gajo357/dsharplang/pull/607) supplies registered host captures, and [#612](https://github.com/gajo357/dsharplang/pull/612) supplies the per-value schema overlay for process inputs. A supplied enumerator can still advance after a typed-invalid first value, and an unrelated subsequent failure can replace its schema diagnostic. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the managed runtime and additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, apply the existing schema overlay to each captured value before requesting another entry. Preserve redacted source failures, enumerator disposal, caller cancellation, and complete-record validation after layer resolution.
2. Add `tests/runtime-features/ConfigurationCapturedOverrideTests.cs` and update implementation status. Exercise registered captures. Production host registration and admission remain open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A valid captured partial record merges with the required sibling from defaults and a later valid key applies. |
| AC2 | A wrong scalar type and unknown nested member return their binding error and redacted path. A later enumerator advance designed to throw stays uncalled. |
| AC3 | Invalid input fails without a snapshot or domain validation and disposes its enumerator once. If disposal cancels the caller token, the resolver observes that token before returning. |

Run the two invalid cases on exact main with only the new test file overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior guarded identities, repeat all focused cases three times and attempt the exact-base isolated runtime verifier and candidate failure and recovery pilot. Require all five exact-head hosted jobs and genuine isolated pilot evidence before merge.

### Captured override verification

- Exact main with the two additive invalid-value cases returned `ReadFailed` from a later advance in both tests. The candidate returned the initial type or unknown-member error with its redacted path, called disposal once, and skipped any later advance or validation.
- Cancellation during disposal raised with the caller's token. A valid partial captured record retained its required sibling from defaults and merged with the next captured key.
- Standalone runtime verification passed 2 baseline and 487 feature cases in guarded partitions of 290 and 197, retaining all 483 prior feature identities. The four new cases passed three additional runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 673 local links, and all 130 trusted automation cases passed. The full verifier, exact-base runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Validate typed process overrides before reading the next approved key

Base `2fdd6605bf97d446cf70d42fe126529bc6867c19` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require invalid present values to fail with typed redacted diagnostics. [#611](https://github.com/gajo357/dsharplang/pull/611) checks the environment value's format before the next process read, while [#569](https://github.com/gajo357/dsharplang/pull/569) checks schema compatibility during layer resolution. A syntactically valid override with an invalid field type, numeric range, or member can still trigger a later process read that masks the original schema error. [#595](https://github.com/gajo357/dsharplang/pull/595) provides declared nested targets and [#253](https://github.com/gajo357/dsharplang/pull/253) enables package-free runtime and additive tests on .NET SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, retain the containing schema for each checked target. Read process keys from the existing validated snapshot and validate each decoded value with the layer overlay before requesting the next key. Return the existing environment layer binding error at its redacted schema path. Keep supplied captures on their existing path and preserve cancellation.
2. In `src/DSharp.Runtime/ConfigurationLayerResolver.cs`, reuse the current overlay rules for a single declared override. Validate only supplied members of a record; evaluate required fields against the final layered snapshot. Production host registration and startup admission remain open.
3. Add `tests/runtime-features/ConfigurationProcessOverrideTests.cs` and update implementation status.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A partial record override merges with required fields from defaults, and a later valid key still applies. |
| AC2 | A top-level type mismatch, nested numeric range error and unknown nested member retain their binding code and redacted schema path. |
| AC3 | Each invalid override stops later source lookup and domain validation and returns no snapshot. Existing supplied capture, source precedence and cancellation coverage stays in the guarded suite. |

Run the three regression cases on exact main with only the new tests overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior identities, repeat all focused cases three times, and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot. Require all five exact-head hosted jobs and genuine isolated pilot evidence before merge.

### Process override verification

- On exact main with only the new tests added, the later lookup's `ReadFailed` masked the earlier type mismatch, nested integer overflow, and unknown record member. The valid partial-record control passed.
- The candidate returned the earlier binding code and schema path for each of the three invalid values. It skipped the later lookup and domain validation and returned no snapshot. The valid override retained a required string from defaults and applied the next approved key.
- The existing mutation regression passed with the validated binding snapshot. Changes to the caller's array during a reader callback did not change the approved lookup set.
- Standalone runtime verification passed 2 baseline and 483 feature cases in guarded partitions of 290 and 193. All 479 prior feature identities remained. Each of the four new cases passed three additional runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior test identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 672 local links, and all 130 trusted automation checks passed. The full verifier, exact-base isolated runtime verifier and candidate runtime pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and both actual pilot outcomes remain required.

## Decode each approved process value before reading the next

Base `bdc71034e251f510daf069a660e5e9823907a106` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require invalid present values to fail with redacted diagnostics. The merged [approved process lookup](https://github.com/gajo357/dsharplang/pull/574) collects all raw values before decoding them. A later process read can mask an earlier malformed JSON or text value. The merged [declaration preflight](https://github.com/gajo357/dsharplang/pull/610) checks the selected file descriptors and binding declarations before source reads. [#253](https://github.com/gajo357/dsharplang/pull/253) enables managed runtime and additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, decode each present process value as it is read and stop at a decoding failure. Reuse the captured-input conversion and staging logic. Preserve redacted reader failures, including the bound field path, and observe caller cancellation before returning.
2. Add `tests/runtime-features/ConfigurationProcessValueDecodingTests.cs` and update implementation status. File and typed layer resolution still follow environment acquisition, with schema compatibility and domain validation applied to the staged values. Production host admission remains open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | An absent approved key leaves its default in place while a later valid key overrides its field. |
| AC2 | Malformed JSON and invalid UTF-16 in literal text identify the first field with the redacted `InvalidValue` result. A later callback designed to throw remains uncalled. |
| AC3 | Neither invalid case returns a snapshot or runs validation. Existing capture, declaration, cancellation and precedence tests remain in the guarded suite. |

Run the two invalid cases on exact main with only the additive test file overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior guarded identities, repeat all focused tests three times and attempt exact-base isolated runtime verification and the candidate failure and recovery pilot. Require exact-head hosted isolation and genuine pilot evidence at review.

### Process value decoding verification

- Exact main with only the additive tests returned `ReadFailed` for the later approved key in both malformed-value cases. The absent-key success control passed.
- The candidate returned redacted `InvalidValue` at the earlier approved field for malformed JSON and invalid literal text. Both failures skipped the next reader call and domain validation and returned no snapshot. The absent-key case retained its default and applied the next valid override.
- Standalone runtime verification passed 2 baseline and 479 feature cases in guarded partitions of 290 and 189. All 476 prior identities remained, and the three new cases passed three further runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 671 local links, and all 130 trusted automation checks passed. The full verifier, isolated exact-base runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Validate selected file declarations before reading configuration sources

Base `6fde6a66ec095daaf0769ab8a5d1debe61cd3b8a` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require explicit permitted file descriptors and redacted failures. The merged [file resolver](https://github.com/gajo357/dsharplang/pull/571), [file limits](https://github.com/gajo357/dsharplang/pull/599), and [registered captures](https://github.com/gajo357/dsharplang/pull/607) supply the existing paths. Process lookup and supplied enumeration currently run before either file declaration is checked. A malformed selected declaration can therefore trigger unnecessary source access or have its error masked by acquisition failure.

1. Extract shared declaration validation in `src/DSharp.Runtime/ConfigurationFileResolver.cs`. Check the selected base and profile descriptors in order before attempting to open either file. Report existing typed path and limit errors with the corresponding layer. Check relative or blank paths and embedded nulls without opening a path. File access and content failures continue to be diagnosed while reading each valid descriptor.
2. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, perform the same check after profile and binding selection and before process lookup or supplied enumeration. Preserve cancellation and the precedence of successfully acquired layers. Validate only the chosen profile's file descriptor. Host registration and production startup admission remain open.
3. Add `tests/runtime-features/ConfigurationFileDeclarationTests.cs` and update implementation status. [#253](https://github.com/gajo357/dsharplang/pull/253) supplies the package-free runtime and additive test suite on .NET SDK 11.0.100.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A resolvable selected profile uses its approved process value and ignores file descriptors of other profiles. Existing tests verify the four-layer precedence. |
| AC2 | An invalid base limit, selected relative path or absolute path containing a null retains its redacted layer and error category. |
| AC3 | Invalid selected metadata prevents process lookup, capture enumeration, opening other files and validation. A declaration error takes precedence over source acquisition errors. |

Run the failing regression cases on exact main with only the new test file overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior guarded test identities, repeat the focused tests three times, and attempt the exact-base isolated runtime verifier and candidate failure and recovery pilot. Require all five exact-head hosted jobs and genuine isolated pilot evidence before merge.

### File declaration verification

- Exact main with only the new tests returned environment acquisition errors for invalid file limits in both acquisition modes. Direct resolution stopped at a missing base file before checking the invalid selected profile declaration. The valid selection control passed.
- The candidate returned the existing file declaration errors before invoking a process reader or acquiring a supplied enumerator. A malformed absolute path with an embedded null and a relative selected path reported only their layer and error kind. The valid profile still used its approved override when a different profile had an unusable file declaration.
- Standalone runtime verification passed 2 baseline and 476 feature cases in guarded partitions of 290 and 186. All 472 prior feature identities remained. Each of the four new cases passed three additional runs, and the disposable file fixtures were removed.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 670 local links, and all 130 trusted automation checks passed. The full verifier, exact-base isolated runtime verifier and candidate runtime pilot received `Forbidden` pulling the pinned SDK image before isolated tests. Exact-head hosted isolation and both real pilot outcomes remain required.

## Read UTF-8 configuration files with a leading byte order mark

Base `bd949cf84c1168200f511394d5b88831abf8d1ea` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require explicit JSON file sources and redacted failures. The merged [file resolver](https://github.com/gajo357/dsharplang/pull/571) forwards the entire file to the strict JSON codec, so valid settings written with a UTF-8 byte order mark fail at the file boundary. [RFC 8259 §8.1](https://www.rfc-editor.org/rfc/rfc8259#section-8.1) permits readers to ignore a leading mark for interoperability. The merged [file limit](https://github.com/gajo357/dsharplang/pull/599) applies to all on-disk bytes. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests on SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationFileResolver.cs`, skip one complete leading UTF-8 mark after the file read and existing byte-limit check. Apply this to explicit base and profile file sources. Keep the unmodified shared JSON codec for the remaining bytes and for non-file inputs. Preserve cancellation, redaction and missing-source handling.
2. Add `tests/runtime-features/ConfigurationFilePreambleTests.cs` with real files in disposable directories and update implementation status. Production host registration and startup admission remain open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Resolve marked base and profile files through a registration. The base contributes its own field, the selected profile overrides a conflicting field, and the raw file byte limit accepts an exact-length file. |
| AC2 | Count the mark toward the byte limit. Reject a second or misplaced mark, an incomplete prefix, and a UTF-16 file with redacted JSON errors. |
| AC3 | An invalid present optional file prevents a snapshot and domain validation. Marked caller-supplied JSON defaults and environment values preserve their strict decoding behavior. |

Run the positive test on the exact base with only the additive tests overlaid. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Preserve prior guarded test identities and repeat the focused cases three times. Attempt the isolated exact-base runtime verifier and candidate failure and recovery pilot. Require exact-head hosted isolation and both real pilot outcomes before merge.

### Configuration file preamble verification

- The positive test on exact main with only the additive fixture returned `BaseJson` and `InvalidJson` at `$`. The candidate resolved both marked files, with the selected profile overriding the port and the base supplying the UTF-8 region value.
- The exact raw byte limit accepted the selected file. A smaller limit returned `SizeLimitExceeded` before validation. A second or misplaced mark, incomplete prefix and UTF-16 file returned redacted JSON failures before any snapshot or validation. Marked defaults and mapped environment JSON returned the existing strict `InvalidJson` result.
- Standalone runtime passed 2 baseline and 472 feature cases in guarded partitions of 290 and 182, retaining all 469 prior feature identities. Each new test passed three additional runs. The fixture directories were removed. Standalone compiler passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, retaining all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 669 local links, and all 130 trusted automation checks passed. The full verifier, isolated exact-base runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and both real pilot outcomes remain required.

## Resolve captured environment values through a registered profile

Base `453db42978ce62f8d129e77b946bd065c135f571` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require explicit source selection, typed precedence, and redacted failures. [Registered profiles](https://github.com/gajo357/dsharplang/pull/596), [immutable registration](https://github.com/gajo357/dsharplang/pull/597), and [redacted explicit captures](https://github.com/gajo357/dsharplang/pull/606) are merged. The registration currently accepts only process-based acquisition even when its host already has the captured values. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests on SDK 11.0.100.

1. Add an internal captured-input entry point to `src/DSharp.Runtime/ConfigurationRegistration.cs`. Use the same profile-validation and selection logic in `ConfigurationProfileResolver.cs` for both entry points. Resolve supplied keys through `ConfigurationEnvironmentResolver.cs` with the existing exact key matching, declared conversions, redaction, and layer precedence.
2. Pass through the caller's cancellation token. Observe it before opening the capture, around enumeration and after disposal, then pass it to the existing file and typed resolver. Dispose the enumerator before returning. Preserve the redacted failure for unrelated enumerator exceptions.
3. Add `tests/runtime-features/ConfigurationRegisteredCaptureTests.cs` and update implementation status. Production host registration and startup admission remain outside this slice.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Resolve an explicit profile through real base and selected JSON files plus a caller capture. An absent capture key leaves the selected file value intact even if the process defines that key. |
| AC2 | An unknown profile performs no capture acquisition. An unapproved captured key returns its redacted environment error without a snapshot or validation. |
| AC3 | Cancel during capture advancement and verify no current-value read, one disposal, the original caller token, and no domain validation. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare guarded report identities and repeat the focused tests three times. Attempt the trusted exact-base runtime verifier and the proposed failure and recovery pilot. Require exact-head hosted isolation and real pilot outcomes before merge.

### Registered environment capture verification

- Real base and selected profile files supplied settings beneath caller-captured values. When the capture omitted an approved key, the selected file supplied its value even though the process defined the same key.
- Unknown profiles acquired no enumerator. Unknown captured keys returned the redacted environment error without running validation. Cancellation during capture advancement skipped value access and validation, disposed once, and raised with the original caller token even when disposal threw.
- Standalone runtime verification passed 2 baseline and 468 feature cases in guarded partitions of 290 and 178. All 465 prior identities remained. Each of the three new cases passed three more runs, and their fixture directories were removed.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior identities remained.
- Bootstrap, whitespace and documentation validation passed for 260 files and 667 local links. One inventory child timed out during the full verifier. All 130 unchanged exact-base automation tests passed on rerun with `node --test --test-concurrency=2`. The exact-base isolated compiler and runtime checks and candidate failure and recovery pilot all received `Forbidden` pulling the pinned SDK image before isolation. Exact-head hosted isolation and both real pilot outcomes remain required.

## Redact failures from an explicitly captured environment

Base `52fe84916e9b6ca8fb34977810bc3e73508fa8c4` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) require redacted source failures and publication only after successful binding. The merged [captured environment resolver](https://github.com/gajo357/dsharplang/pull/572) accepts a caller-supplied sequence. Its enumerator can throw during acquisition, iteration, value access or disposal. The merged [process environment resolver](https://github.com/gajo357/dsharplang/pull/574) already defines a redacted acquisition error. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the runtime and additive tests with SDK 11.0.100.

1. In `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`, apply the existing environment acquisition error to exceptions from supplied captures. Use the root path because a failing enumerator may not identify a known schema field. Keep validation of the binding declarations ahead of capture and preserve the existing process-reader and source precedence behavior.
2. Add controlled enumerators to `tests/runtime-features/ConfigurationCaptureFailureTests.cs` and update implementation status. Keep host registration and production startup admission outside this slice.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | The existing full runtime suite keeps covered precedence, exact source keys and approved process reads. |
| AC2 | Exceptions from enumerator acquisition, advancement, current-value access and disposal yield the environment layer, `ReadFailed` and `$` with values and exception text redacted. |
| AC3 | Even after a valid captured value, a failing source returns no snapshot, runs no domain callback and calls disposal on its acquired enumerator. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare prior guarded test identities and repeat all four focused cases three times. Attempt the trusted exact-base runtime verifier and the candidate runtime failure and recovery pilot. Require all five exact-head hosted checks and actual isolated pilot evidence before merge.

### Captured environment failure verification

- On the exact base with only the four new tests added, all four failed with the controlled raw `IOException`. The tests exercised enumerator acquisition, advancement after a valid value, current-value access and disposal after a valid value.
- The candidate returned only the environment layer, `ReadFailed` and the root path in all four cases. It returned no snapshot even with valid fallback settings, ran no domain validation, and called disposal once for each acquired enumerator.
- Standalone runtime verification passed 2 baseline and 465 feature cases in guarded partitions of 290 and 175. All 461 prior feature identities remained. Each of the four new cases passed three further runs.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior test identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 666 local links, and all 130 trusted automation checks passed. The full verifier, exact-base isolated runtime verifier and candidate runtime pilot received `Forbidden` while pulling the pinned SDK image before isolation. Exact-head hosted isolation and both actual pilot outcomes remain required.

## Observe cancellation during bounded configuration file reads

Base `c96f65b7ac395e29d09b69ceb1f79ed2e6b86e99` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and the [DEC-07 startup decision](DEC-07.md#proposed-dependency-graph-and-startup) require cancellation to stop further acquisition before a validated configuration snapshot can be published. The merged [configuration checkpoints](https://github.com/gajo357/dsharplang/pull/598) observe the token between sources. The merged [file read limit](https://github.com/gajo357/dsharplang/pull/599) introduced multiple synchronous reads inside a source and a separate EOF probe. [#253](https://github.com/gajo357/dsharplang/pull/253) supplies the package-free runtime and its additive test suite on SDK 11.0.100.

1. Pass the existing caller token through the file resolver to the bounded read. Observe cancellation before opening the selected file and around each read and EOF probe. The resolver owns and disposes its file handle. A synchronous read can run until the operating system returns it.
2. Preserve the byte limit, single EOF probe, typed redacted file failures, and default read behavior for a descriptor without a limit. Keep production host admission and registration outside this slice.
3. Add controlled stream cases to `tests/runtime-features/ConfigurationFileCancellationTests.cs` and update the implementation status. Keep real-file limit, precedence, and publication tests in the full suite.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Cancellation during a chunk raises with the caller's token and stops any later chunk. |
| AC2 | Cancellation as the limit is reached skips the EOF probe. Cancellation during the probe raises with the caller's token before its result can be returned. |
| AC3 | Existing real-file exact-limit, overflow, optional-file, and redaction behavior stays covered. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives. Compare all prior guarded test identities, repeat the three focused cases three times, and attempt the exact-base isolated runtime verifier and the candidate runtime failure and recovery pilot. Require all five exact-head hosted jobs and actual isolated pilot evidence before merge.

### Bounded read cancellation verification

- Controlled streams recorded one chunk and no later read when cancellation arrived with a nonfinal chunk, and no probe when cancellation arrived with the last permitted chunk. Cancellation inside the single EOF probe raised before bytes could return. Each case observed the original caller token.
- Standalone runtime verification passed 2 baseline and 461 feature cases in guarded partitions of 290 and 171. All 458 prior identities were retained. The three new cases passed three additional runs. Existing real-file exact UTF-8 boundary, overflow, optional-file, and redaction cases passed in the full suite.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior identities were retained.
- Bootstrap, whitespace, documentation validation for 260 files and 664 local links, and all 130 automation checks passed. The full verifier, exact-base runtime verifier and candidate failure and recovery pilot received `Forbidden` pulling the pinned SDK image before isolated tests. Exact-head hosted isolation and both actual pilot outcomes remain required.

## Bound selected configuration file reads

Base `a4a18db9a40a815f61c3a4637d414bd7ba8bec22` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) require explicit file sources, typed redacted failures and a validated snapshot. [File loading](https://github.com/gajo357/dsharplang/pull/571), [profile selection](https://github.com/gajo357/dsharplang/pull/596) and [cancellation checkpoints](https://github.com/gajo357/dsharplang/pull/598) are merged. The source descriptor currently reads an entire file before checking its contents. A caller can opt into a size limit in the existing file descriptor. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests on SDK 11.0.100.

1. Add optional `MaximumBytes` on the internal `ConfigurationJsonFile` descriptor in `src/DSharp.Runtime/ConfigurationFileResolver.cs`. Reject a nonpositive declared limit. Keep existing read behavior when the caller omits the limit.
2. On the bounded path, read up to the positive limit with a single EOF probe to distinguish exact-fit and oversized input. Preserve missing optional files, required-source errors, cancellation checkpoints and redacted diagnostics. Leave production host admission and any public declaration syntax open.
3. Add real-file tests under `tests/runtime-features/ConfigurationFileLimitTests.cs` and update implementation status.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Resolve an explicitly selected UTF-8 file at its exact byte limit across multiple reads and bind its typed value. |
| AC2 | An oversized base file or selected optional file fails with only its layer and error kind. A nonpositive limit returns a typed declaration failure. |
| AC3 | A present oversized optional source yields no snapshot and does not run domain validation. After removing it, the same registration resolves its lower layers. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Retain all prior test identities, repeat the focused cases three times, and attempt the trusted exact-base runtime verifier and candidate failure and recovery pilot. Require exact-head hosted isolation and both real pilot outcomes before merge.

### Configuration file limit verification

- A selected UTF-8 file spanning more than one read resolved at its exact byte limit. The same file reported a base-JSON size error at its shorter character count.
- An oversized optional source returned an environment-JSON size error before parsing or domain validation. After that file was removed, the same registration resolved its defaults. Zero and negative limits returned a typed base-JSON declaration error.
- Standalone runtime verification passed 2 baseline and 458 feature cases in guarded partitions. All 455 prior feature identities were retained. The three new cases passed three additional runs and left no fixture directories.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions, retaining all prior test identities.
- Bootstrap, whitespace, documentation validation for 260 files and 660 local links, and all 130 automation checks passed. The full verifier, exact-base runtime verifier and proposed failure and recovery pilot received `Forbidden` while pulling the pinned SDK image before isolated tests. Exact-head hosted isolation and both real pilot outcomes remain required.

## Observe cancellation before publishing a configuration snapshot

Base `4aadc0cacb54845b3f9f9b7ca7db95efb6f69516` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) requires validated configuration before startup admission. The [adopted DEC-07 startup rules](DEC-07.md#proposed-dependency-graph-and-startup) stop dependent initialization after startup cancellation and wait for acquired work to return. The merged [configuration registration](https://github.com/gajo357/dsharplang/pull/597), [profile selector](https://github.com/gajo357/dsharplang/pull/596), [approved process reads](https://github.com/gajo357/dsharplang/pull/574) and [domain validation](https://github.com/gajo357/dsharplang/pull/573) provide the internal resolution path. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the runtime and its tests.

1. Thread an optional caller cancellation token through `ConfigurationRegistration.ResolveProcess`, the profile and process resolvers, and `ConfigurationFileResolver.Resolve`. Check it before source acquisition, between approved process reads and file acquisitions, around typed binding and after domain validation. When the caller token is canceled, raise its standard cancellation exception before returning a snapshot.
2. Preserve existing source order, caller-supplied captured-value behavior and redacted failure diagnostics. A reader or validator exception remains a redacted failure if the caller token is active. Cancellation can be observed when synchronous operations return. In-flight kernel I/O and caller callbacks continue until they return.
3. Add `tests/runtime-features/ConfigurationCancellationTests.cs` and update implementation status. Use controlled delegates and test-owned files. Host registration, admission and application lifecycle integration remain open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A fresh resolution on a previously canceled registration still returns the typed effective snapshot. |
| AC2 | An `OperationCanceledException` from a reader or validator while the caller token still permits work retains the existing redacted failure and schema path. |
| AC3 | Cancellation before resolution prevents callbacks. Cancellation during an approved read stops later reads, and cancellation during validation prevents snapshot publication. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare prior guarded test identities and repeat the focused cases three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the exact trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate. Require exact-head hosted isolation and genuine failure and recovery outcomes before merge.

### Configuration cancellation verification

- A canceled caller token prevented source callbacks and domain validation. Cancellation during the first approved read stopped the second read, whether the callback returned a value or threw. The returned cancellation exception carried the caller's token and omitted callback contents.
- A real selected profile reached domain validation, where cancellation prevented the resolver from returning a snapshot. A fresh resolution returned the expected typed settings. Unrelated reader and validator exceptions retained the existing redacted diagnostics.
- Runtime passed 2 baseline and 455 feature cases in guarded partitions of 290 and 165. All 452 prior feature identities remained. The three focused cases passed three further runs, and no fixture directory remained.
- Compiler passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior test identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 659 local links, and all 130 automation checks passed. The full verifier, exact-base runtime verifier and candidate failure and recovery pilot reached the pinned SDK image pull and received `Forbidden` before isolation. Hosted exact-head isolation and both real pilot outcomes remain required.

## Capture immutable configuration registrations

Base `6abb9ca2548fc140493c3e817ede1f0283ee5b72` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) and [DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) require code-based configuration registration and an immutable typed snapshot. The merged [nested environment bindings](https://github.com/gajo357/dsharplang/pull/595) and [profile selection](https://github.com/gajo357/dsharplang/pull/596) already resolve caller-provided inputs. Those inputs must stay fixed between registration and resolution, even if the caller later reuses its declaration arrays or defaults buffer. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests on SDK 11.0.100.

1. Add an internal configuration registration under `src/DSharp.Runtime/` that takes ownership of the schema, base-file descriptor and validator reference, and copies the profile and approved-key descriptors and optional default bytes. Creating a registration does not read or validate sources.
2. Resolve an explicit profile on demand with the existing environment/file pipeline. Keep profile, source and validator error types and redaction. The caller supplies the process reader at resolution time.
3. Add focused tests in `tests/runtime-features/ConfigurationRegistrationTests.cs` and update implementation status. Host-owned registries that consume configuration and production startup admission remain separate.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Resolve a captured registration through real base and profile files and a controlled process reader. Check that changes to the original declarations and defaults cannot alter the effective settings. |
| AC2 | Missing required and invalid present default inputs propagate the existing typed, redacted errors and return no snapshot. |
| AC3 | Create two independent registrations around reused input buffers. Verify that registrations take a snapshot without reading sources and keep their own defaults and source policies. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare prior test identities, repeat the focused tests three times, and exercise the trusted exact-base runtime verifier and candidate failure and recovery pilot. Require exact-head hosted checks and real isolated pilot evidence before merge.

### Configuration registration verification

- A registration captured its declared profile file, approved process key, defaults and validator before source resolution. Reusing and clearing the original declaration arrays and overwriting both default buffers did not change the two registrations. Their eventual resolutions returned independent settings from their own inputs.
- The existing typed resolver rejected a missing required profile file and explicitly empty default bytes without a snapshot. Absent defaults remained distinguishable from an empty present source.
- Standalone runtime verification passed 2 baseline and 452 feature cases in guarded partitions. All 450 prior feature identities were retained. Both new tests passed three additional runs and left no fixture directories.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions, preserving all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 658 local links, and all 130 automation tests passed. The local full verifier, exact-base runtime verifier and candidate failure and recovery pilot received `Forbidden` while pulling the pinned SDK image before isolated tests. Exact-head hosted isolation and real failure and recovery evidence remain required.

## Select a declared configuration profile before reading sources

Base `a1228c5a2594cebbc4331f1b0c79bdc8ea22732f` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) requires explicit typed source selection and redacted failures. The [adopted DEC-07 configuration rules](DEC-07.md#proposed-configuration-and-secret-resolution) make the environment name and permitted file locations caller inputs. The merged [explicit file resolver](https://github.com/gajo357/dsharplang/pull/571), [approved process reads](https://github.com/gajo357/dsharplang/pull/574), and [nested environment bindings](https://github.com/gajo357/dsharplang/pull/595) supply the actual resolution path. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the runtime and additive test files.

1. Add `src/DSharp.Runtime/ConfigurationProfileResolver.cs`. Accept an explicit profile name and caller-declared pairing of names with optional environment JSON file descriptors. Check the entire set for invalid and duplicate names before any acquisition. Select one descriptor by exact name, then delegate to the existing file, process key and domain resolvers. The name never determines a filesystem path.
2. Extend the internal `ConfigurationResolutionError` in `src/DSharp.Runtime/ConfigurationFileResolver.cs` with typed profile failures. Report invalid or unknown selections and invalid or duplicate declarations without retaining names, paths or values. Keep current file, binding and domain diagnostics and source precedence.
3. Add `tests/runtime-features/ConfigurationProfileTests.cs` and update implementation status. Use only real files in temporary fixture directories and an explicit test process reader. Leave production profile registration and startup admission open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | A named profile chooses only its declared environment file. Defaults, base JSON, that file and approved process keys produce the expected typed snapshot. |
| AC2 | Unknown, invalid and ambiguous profile inputs produce typed, redacted failures. Selected file and domain errors retain their existing diagnostics. |
| AC3 | Rejected registration performs no source reads or domain validation. A missing optional file falls through, while a missing required file or invalid present file returns no snapshot. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare prior test identities and repeat the focused cases three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the exact trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate. Require exact-head hosted isolation and real failure and recovery evidence before merge.

### Configuration profile verification

- The selected profile used its declared JSON file and retained the base-only region. The approved process key overrode the port, and the domain validator saw the final typed snapshot. A domain rejection returned the existing schema path. The unused profile's malformed file did not affect resolution.
- Seven invalid or ambiguous selections and declarations returned typed failures before any source read or domain validation. Selecting no file or a missing optional file preserved defaults. A missing required file and malformed present optional file each returned a redacted layer error and no snapshot.
- Standalone runtime verification passed 2 baseline and 450 feature cases in guarded partitions of 290 and 160. All 447 prior feature identities were retained. The three new cases passed three focused repeats, and no fixture directories remained.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 657 local links, and all 130 automation checks passed. The local full verifier, exact-base runtime verifier and proposed failure and recovery pilot received `Forbidden` at the pinned SDK image pull before isolated execution. Exact-head hosted isolation and both real pilot outcomes remain required.

## Bind approved environment keys to nested configuration fields

Base `7e47c4b5b4ebf130cba58d7da72c724959174671` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) requires explicitly typed sources and redacted diagnostics. The [adopted DEC-07 configuration rules](DEC-07.md#proposed-configuration-and-secret-resolution) specify recursive settings merges and reject ambiguous bindings. The merged [environment mapper](https://github.com/gajo357/dsharplang/pull/572), [approved process reads](https://github.com/gajo357/dsharplang/pull/574) and [nested domain diagnostics](https://github.com/gajo357/dsharplang/pull/594) provide the existing internal entry points. [#253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and additive tests.

1. Extend `ConfigurationEnvironmentBinding` in `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs` with immutable child schema indices. Validate the complete field path before reading any approved process key. Traverse declared records and nullable records. Keep existing top-level bindings, whole-collection values and exact process key semantics.
2. Reject duplicate targets, duplicate source keys and bindings to both a record and its descendant. Render diagnostics from declared schema names, and reject invalid selectors at the root. Build a nested environment layer from present inputs and use the existing typed merge and domain validation. Apply the existing JSON depth limit to the complete layer, including objects added along a binding path.
3. Add `tests/runtime-features/ConfigurationNestedEnvironmentTests.cs` and update implementation status. Cover both supplied-value and process entry points through controlled inputs. Leave public configuration names, collection-element selectors, production host registration and startup admission open.

| #74 acceptance | Planned evidence |
| --- | --- |
| AC1 | Two approved keys independently override sibling nested fields, while an absent key preserves the lower-layer field. A nested domain validator sees the effective values. |
| AC2 | Invalid values and duplicate captures report only a declared path. Unknown selectors and keys return root diagnostics. |
| AC3 | Invalid and overlapping registrations fail before process reads. Malformed typed values and values beyond the existing JSON depth limit return no snapshot. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare prior test identities and repeat the focused tests three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the exact trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate. Require exact-head hosted isolation and real failure and recovery evidence before merge.

### Nested environment binding verification

- Two approved process keys overrode sibling fields in a nested nullable record. The absent third key preserved the environment-specific JSON value. The resolver preserved the base JSON value in a neighboring field and ran domain validation once on the final snapshot.
- Ten invalid or overlapping registration examples produced redacted diagnostics before any process reads. Malformed values, a type mismatch, duplicate input and a process read failure exposed only known schema paths. An unknown source key produced a root diagnostic. A value that reached 64 containers after adding its declared path decoded successfully, while one more container produced a redacted value error.
- Standalone runtime verification passed 2 baseline and 447 feature cases in guarded partitions of 290 and 157. All 444 prior feature identities were retained. The three new cases passed three additional focused runs, with no fixture directories remaining.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities.
- Bootstrap, whitespace checks, documentation validation for 260 files and 656 local links, and all 130 automation checks passed. The local full verifier, exact-base runtime verifier and proposed failure and recovery pilot reached the pinned SDK image pull and got `Forbidden` before isolated execution. Hosted exact-head isolation and both real pilot outcomes remain required.

## Report nested paths for configuration domain validation

Base `4b92d461510e5615b3f3571b15892cb18dad050a` on `main`. [#74](https://github.com/gajo357/dsharplang/issues/74) requires paths for invalid settings and redaction of values. The adopted [DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) covers nested validation errors. The merged [typed layers](https://github.com/gajo357/dsharplang/pull/569) and [domain validator](https://github.com/gajo357/dsharplang/pull/573) bind nested records and validate their effective values, but the callback can currently identify only the root or a top-level field. [#253](https://github.com/gajo357/dsharplang/pull/253) supplies the package-free runtime and additive test paths on SDK 11.0.100.

1. Extend the internal `ConfigurationDomainRejection` in `src/DSharp.Runtime/ConfigurationFileResolver.cs` with immutable child field indices. Render each component from the existing schema path formatter and descend only through declared record or nullable record fields. Root-only and top-level rejections keep their existing meaning. Invalid paths return the existing generic validator failure at the root, with no partial path or settings values.
2. Add `tests/runtime-features/ConfigurationNestedDomainTests.cs` for an effective-value rejection from layered settings, a successful validation that still returns the snapshot, and invalid paths that stay redacted. This advances AC1 through validation of merged nested values, AC2 through a precise redacted diagnostic, and AC3 through rejection without snapshot publication. Update the implementation status.
3. Retain explicit source selection, precedence and all pre-validation behavior. Collection element selectors, public registration, production host admission and startup effects remain separate work. Leave #74 open.

Use byte-verified external archives and the pinned SDK for `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Preserve all prior tests, compare guarded report identities and repeat the focused cases three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate, retaining exact-head hosted checks and real failure and recovery evidence before merge.

### Nested domain validation verification

- Standalone runtime verification passed 2/2 baseline and 444/444 features in guarded partitions of 290 and 154, preserving all 442 prior feature identities. Both new identities passed three additional focused runs.
- The nested validator used the combined defaults and environment values. An invalid range returned only the declared leaf path. A valid range returned the complete effective snapshot. Seven invalid selectors, including a scalar or record array traversal, returned only the generic root failure.
- Standalone compiler verification passed 18/18 baseline and 525/525 feature tests in guarded partitions of 295 and 230. All prior identities were retained. The final draft changes only plan and status documentation after the tested archives.
- Bootstrap and full-verifier documentation validation passed for 260 files and 655 local links, along with all 130 automation checks. The full verifier, exact-base runtime verifier and candidate runtime pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before isolated tests. The pilot produced no success evidence. Exact-head hosted verification remains required.

## Approved process environment reads

This slice starts at `5ce4505ded931429b133b14de5c1c403a8538f27` on `main`. The [adopted DEC-07 decision](DEC-07.md#proposed-configuration-and-secret-resolution) calls for explicit approved source keys and redacted validation. The merged [environment mapper](https://github.com/gajo357/dsharplang/pull/572) and [cross-field validator](https://github.com/gajo357/dsharplang/pull/573) supply typed precedence and validation. [SET-02 #253](https://github.com/gajo357/dsharplang/pull/253) enables `src/DSharp.Runtime/` and `tests/runtime-features/` on SDK `11.0.100`, `net11.0` and the existing locked test packages listed below.

1. Add an internal process-source entry point in `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`. Validate and retain the complete binding set before acquisition, including invalid process names and aliases under platform key matching. Read each approved key once, preserve empty values, and let absent values fall through to lower layers. Report acquisition failures by layer, category and schema-owned path. Reuse typed value mapping, file precedence and cross-field validation.
2. Add `tests/runtime-features/ConfigurationProcessEnvironmentTests.cs`. Exercise a real process key and verify the fixed approved read set and empty/missing behavior for AC1, redacted source failures for AC2, and rejection of invalid or ambiguous definitions before acquisition or domain validation for AC3. Update implementation status with this tested boundary.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused `ConfigurationProcessEnvironmentTests` and `git diff --check` in byte-verified external archives. Validate prior test identities and preserve trusted verification.

Callers choose approved keys and source files. Production application registration and startup admission remain open.

### Process source verification

Standalone runtime verification passed two baseline and 428 feature cases with zero skips. The feature partitions passed 290 and 138 cases, and their reports measured 383,522 and 183,030 bytes. The results parser confirmed all 425 prior feature identities and matched the three additions to the focused `ConfigurationProcessEnvironmentTests` run.

Standalone compiler verification passed 18 baseline and all 518 feature cases in 293-case and 225-case partitions with zero skips. Verification matched all 536 prior compiler test identities.

Bootstrap passed. The full trusted verifier passed documentation validation for 259 files and 643 local links and all 130 automation checks. The pinned Microsoft Container Registry image configuration failed to download with `Forbidden` before local isolated execution. Hosted checks provide isolated verification.

## Cross-field snapshot validation

This slice starts at `1d1802864e105971acd75d12d0d89a17a91697de` on `main`. The [adopted DEC-07 decision](DEC-07.md#proposed-configuration-and-secret-resolution) requires whole-record and cross-field validation before snapshot publication. [Typed layers](https://github.com/gajo357/dsharplang/pull/569), [file acquisition](https://github.com/gajo357/dsharplang/pull/571) and [supplied environment mapping](https://github.com/gajo357/dsharplang/pull/572) are merged. [SET-02 #253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and `tests/runtime-features/` on SDK `11.0.100`, `net11.0` and the existing locked test packages listed below.

1. In `src/DSharp.Runtime/ConfigurationFileResolver.cs`, let a caller supply an internal domain validator that sees the complete immutable record once after successful typed binding. Forward it through `ConfigurationEnvironmentResolver`. Return the accepted snapshot or a typed, redacted diagnostic with a schema-owned field path or the record root. A throwing validator or invalid diagnostic index yields a generic failure without the callback's exception or input data.
2. Add `tests/runtime-features/ConfigurationDomainTests.cs`. Prove the validator sees effective file and mapped environment values for AC1. Verify cross-field rejection and redaction for AC2, plus acceptance, failed resolution and callback failure without snapshot publication for AC3. Update implementation status with the tested boundary.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused `ConfigurationDomainTests` and `git diff --check` with byte-verified external archives. Preserve all prior tests and identities.

The validator is supplied by trusted caller code and the diagnostic vocabulary is internal. Process environment capture, production registration and startup integration remain open.

### Cross-field verification

Standalone runtime verification passed two baseline and 425 feature cases across 290-case and 135-case partitions with zero skips. Reports measured 387,582 and 180,900 bytes. Validation retained all 422 prior identities, and all three focused domain tests passed.

Standalone compiler verification passed 18 baseline and 518 feature cases in the 293-case and 225-case partitions with zero skips. All prior compiler test identities were retained.

Bootstrap passed. The full verifier passed documentation validation for 259 files and 642 local links and all 130 automation checks. The pinned Microsoft Container Registry image pull returned `Forbidden` before local isolated execution. Hosted isolated checks and pilots run on the draft.

## Explicit environment key mapping

This slice starts at `9fbbb2ca1ec4507b2d000423a2e1d8a24d277a9b` on `main`. The [adopted DEC-07 decision](DEC-07.md#proposed-configuration-and-secret-resolution) requires approved source keys, explicit invariant conversions and redacted failures. The [explicit file resolver](https://github.com/gajo357/dsharplang/pull/571) and [merged typed layer resolver](https://github.com/gajo357/dsharplang/pull/569) already handle file acquisition and immutable precedence. [SET-02 #253](https://github.com/gajo357/dsharplang/pull/253) enables `src/DSharp.Runtime/` and `tests/runtime-features/` with SDK `11.0.100`, `net11.0` and the locked test package versions listed below.

1. Add an internal resolver in `src/DSharp.Runtime/ConfigurationEnvironmentResolver.cs`. It maps an explicitly captured set of environment key/value pairs to registered top-level schema fields by exact key. A binding chooses literal text or the existing invariant JSON decoder. Absent source keys leave lower layers intact. Reject invalid descriptors, repeated source keys, repeated targets, unknown input keys, duplicate input keys and failed conversions. Return a typed environment-layer diagnostic containing only a category and, when known, a schema-owned path.
2. Feed valid mapped values through `ConfigurationFileResolver` and `ConfigurationLayerResolver` to preserve existing precedence and typed validation. Add the environment diagnostic to the internal `ConfigurationResolutionError` in `src/DSharp.Runtime/ConfigurationFileResolver.cs`. Add `tests/runtime-features/ConfigurationEnvironmentTests.cs` to exercise higher precedence and missing-source fallback for AC1, redacted malformed and invalid values for AC2, and deterministic rejection of ambiguous mappings and invalid input for AC3. Update the implementation status with the tested boundary.
3. Verify external byte-checked archives with `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused `ConfigurationEnvironmentTests` and `git diff --check`. Preserve prior test identities and verifier protections.

Callers select the captured keys. Process environment enumeration, public naming rules, production startup effects and cross-field domain validation remain open under #74. The typed record schema continues to decide which effective fields are required.

### Environment mapping verification

Standalone runtime verification passed two baseline and 422 feature cases, with zero skips. The feature partitions passed 290 and 132 cases, and their reports measured 393,382 and 179,628 bytes. The trusted results parser confirmed all 419 feature identities from the landed base in the candidate. The three new identities match the focused `ConfigurationEnvironmentTests` result.

Standalone compiler verification passed 18 baseline and 518 feature cases, with zero skips. The feature partitions passed 293 and 225 cases.

Bootstrap passed. The unchanged trusted verifier passed document validation for 259 files and 641 local links and all 130 automation checks. Its isolated compiler phase stopped before execution when the pinned Microsoft Container Registry image configuration failed to download with `Forbidden`. The hosted workflow supplies isolated verification.

## Explicit JSON file sources

This slice starts at `2d78354406a656d9024127baa713f9d895bdbece` on `main`. The [adopted DEC-07 configuration decision](DEC-07.md#proposed-configuration-and-secret-resolution) distinguishes absent optional sources from missing required, unreadable and malformed ones. The [merged layer resolver](https://github.com/gajo357/dsharplang/pull/569) already constructs typed snapshots from caller-supplied sources. [SET-02 #253](https://github.com/gajo357/dsharplang/pull/253) enables the package-free runtime and its `tests/runtime-features/` suite on SDK `11.0.100` and `net11.0`, with the existing locked test package versions listed below.

1. Add `src/DSharp.Runtime/ConfigurationFileResolver.cs` as an internal entry point that reads explicitly selected absolute base and environment-specific JSON filenames. A missing optional file leaves that layer absent. Missing required files, denied access, invalid paths and other read failures return the source role and a typed diagnostic. Pass successfully read bytes to the existing resolver and preserve its redacted errors.
2. Add `tests/runtime-features/ConfigurationFileTests.cs` with real temporary files. Exercise file precedence and snapshot independence from later writes for AC1, missing/malformed/unreadable sources and redacted errors for AC2, and competing sources and the absence of a snapshot on failure for AC3. Update implementation status with the tested scope.
3. Verify in byte-matched external archives using `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused `ConfigurationFileTests` and `git diff --check`. Preserve all prior test identities.

Callers own source selection, permitted locations and environment-key mapping. Production host registration, startup effects, secret acquisition and live refresh remain outside this slice. The issue remains open.

### Explicit file verification

Standalone runtime verification passed two baseline and 419 feature cases across the 290-case and 129-case partitions. Reports measured 388,162 and 173,232 bytes. The current validator accepted all 416 prior runtime feature identities and all three focused file-source tests passed. No cases were skipped.

Standalone compiler verification passed 18 baseline and all 518 feature cases in the 293-case and 225-case partitions. All 518 prior feature identities were retained. No cases were skipped.

Bootstrap passed. The full verifier passed documentation validation for 259 files and 640 local links and all 130 automation checks. The pinned Microsoft Container Registry image pull returned `Forbidden` before local isolated execution. Hosted isolated checks and pilots run on the draft.

## Layered binding from caller-supplied bytes

This slice starts at `408d93cd827d06bd217e01e92d82afeafa63f39f` on `main`. [Issue #74](https://github.com/gajo357/dsharplang/issues/74) was open without an existing branch or PR for this slice.

### Scope and prerequisites

[DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) was adopted in [#162](https://github.com/gajo357/dsharplang/pull/162). Its precedence and immutable snapshot rules support a standalone, internal resolver for explicit record descriptors and caller-supplied JSON bytes. The input slots are defaults, base JSON, environment-specific JSON and environment values that a caller has already mapped to JSON. No public syntax, host registration, source discovery or environment-variable naming is selected.

[SET-02 #253](https://github.com/gajo357/dsharplang/pull/253) enables `src/DSharp.Runtime/` and `tests/runtime-features/` with .NET SDK `11.0.100` and `net11.0`. Tests use `tests/DSharp.Runtime.Tests/DSharp.Runtime.Tests.csproj` with locked pins for `Microsoft.NET.Test.Sdk` `17.14.1`, `xunit` `2.9.3` and `xunit.runner.visualstudio` `3.1.5`. [#58's topology slice](https://github.com/gajo357/dsharplang/pull/556) supplies graph validation. Complete host admission and startup registration are still outside this slice. [#78's nested records](https://github.com/gajo357/dsharplang/pull/318) and [typed scalar arrays](https://github.com/gajo357/dsharplang/pull/320) supply explicit descriptors and redacted error paths. The resolution path uses the existing runtime package set. The full durable prerequisites of #69 and #71 are still pending.

### Steps and paths

1. Add `src/DSharp.Runtime/ConfigurationLayerResolver.cs`. Decode supplied layers using the existing immutable JSON field tree. Apply precedence only to present fields, recursively merge declared record fields, and replace array and other field values as a whole. Reject malformed, duplicate, unknown and invalid present values at their layer, even when a later layer would replace them. The existing decoder validates the complete merged record and enforces required-field presence.
2. Add runtime feature tests under `tests/runtime-features/` for precedence, nested records, whole-array replacement, omitted values, immutable snapshots and redacted errors. Update `docs/features/DSharp_Implementation_Status.md` with the tested boundary.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` from verified external archives. Record actual results and the known local image-pull limitation if it recurs.

### Acceptance evidence

| Criterion | Evidence for this slice |
| --- | --- |
| AC1 | Demonstrate four-layer precedence, nested record field merge, explicit presence, immutable typed output and whole-array replacement. |
| AC2 | Check typed missing and invalid values, unknown and duplicate keys and malformed input. Errors carry a typed category and safe path, with the source supplied for a rejected input layer. |
| AC3 | Run deterministic conflicting-source and invalid-source cases. Production startup is pending. |

Field-to-environment mapping, file access, domain conversion, secret references, host snapshot publication and startup failure integration need their own reviewed scope. This slice leaves #74 open.

### Verification results

Standalone runtime verification passed 2 baseline and 416 feature cases with zero skips. The 290-case and 126-case reports measured 386,422 and 168,546 bytes. The current validator accepted all 413 feature identities from the verified base and all three focused layer tests passed.

Standalone compiler verification passed 18 baseline and 517 feature cases with zero skips in the existing 292-case and 225-case partitions.

Bootstrap passed. The full verifier passed documentation validation for 259 files and 639 local links and all 130 automation checks. Its pinned Microsoft Container Registry image pull returned `Forbidden` before isolated compiler and runtime tests could run locally. Hosted isolated checks and pilots provide their evidence after the draft is published.
