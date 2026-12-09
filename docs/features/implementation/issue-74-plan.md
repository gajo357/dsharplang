# Issue #74 — Layered configuration snapshot

This slice starts at `408d93cd827d06bd217e01e92d82afeafa63f39f` on `main`. [Issue #74](https://github.com/gajo357/dsharplang/issues/74) was open without an existing branch or PR for this slice.

## Scope and prerequisites

[DEC-07](DEC-07.md#proposed-configuration-and-secret-resolution) was adopted in [#162](https://github.com/gajo357/dsharplang/pull/162). Its precedence and immutable snapshot rules support a standalone, internal resolver for explicit record descriptors and caller-supplied JSON bytes. The input slots are defaults, base JSON, environment-specific JSON and environment values that a caller has already mapped to JSON. No public syntax, host registration, source discovery or environment-variable naming is selected.

[SET-02 #253](https://github.com/gajo357/dsharplang/pull/253) enables `src/DSharp.Runtime/` and `tests/runtime-features/` with .NET SDK `11.0.100` and `net11.0`. Tests use `tests/DSharp.Runtime.Tests/DSharp.Runtime.Tests.csproj` with locked pins for `Microsoft.NET.Test.Sdk` `17.14.1`, `xunit` `2.9.3` and `xunit.runner.visualstudio` `3.1.5`. [#58's topology slice](https://github.com/gajo357/dsharplang/pull/556) supplies graph validation. Complete host admission and startup registration are still outside this slice. [#78's nested records](https://github.com/gajo357/dsharplang/pull/318) and [typed scalar arrays](https://github.com/gajo357/dsharplang/pull/320) supply explicit descriptors and redacted error paths. The resolution path uses the existing runtime package set. The full durable prerequisites of #69 and #71 are still pending.

## Steps and paths

1. Add `src/DSharp.Runtime/ConfigurationLayerResolver.cs`. Decode supplied layers using the existing immutable JSON field tree. Apply precedence only to present fields, recursively merge declared record fields, and replace array and other field values as a whole. Reject malformed, duplicate, unknown and invalid present values at their layer, even when a later layer would replace them. The existing decoder validates the complete merged record and enforces required-field presence.
2. Add runtime feature tests under `tests/runtime-features/` for precedence, nested records, whole-array replacement, omitted values, immutable snapshots and redacted errors. Update `docs/features/DSharp_Implementation_Status.md` with the tested boundary.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` from verified external archives. Record actual results and the known local image-pull limitation if it recurs.

## Acceptance evidence

| Criterion | Evidence for this slice |
| --- | --- |
| AC1 | Demonstrate four-layer precedence, nested record field merge, explicit presence, immutable typed output and whole-array replacement. |
| AC2 | Check typed missing and invalid values, unknown and duplicate keys and malformed input. Errors carry a typed category and safe path, with the source supplied for a rejected input layer. |
| AC3 | Run deterministic conflicting-source and invalid-source cases. Production startup is pending. |

Field-to-environment mapping, file access, domain conversion, secret references, host snapshot publication and startup failure integration need their own reviewed scope. This slice leaves #74 open.

## Verification results

Standalone runtime verification passed 2 baseline and 416 feature cases with zero skips. The 290-case and 126-case reports measured 386,422 and 168,546 bytes. The current validator accepted all 413 feature identities from the verified base and all three focused layer tests passed.

Standalone compiler verification passed 18 baseline and 517 feature cases with zero skips in the existing 292-case and 225-case partitions.

Bootstrap passed. The full verifier passed documentation validation for 259 files and 639 local links and all 130 automation checks. Its pinned Microsoft Container Registry image pull returned `Forbidden` before isolated compiler and runtime tests could run locally. Hosted isolated checks and pilots provide their evidence after the draft is published.
