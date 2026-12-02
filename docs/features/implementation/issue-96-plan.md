# Issue 96: Current actor diagnostic baseline

## Plan before drafting

Base `4c420ef543c9e6cfc3d2de751b863abec9d08224`. [#96](https://github.com/gajo357/dsharplang/issues/96) seeks consistent located diagnostics and a distinction between malformed implemented syntax and unsupported draft syntax. Its explicit implementation dependency [#52](https://github.com/gajo357/dsharplang/issues/52) remains open. This independently scoped evidence audit examines only current CLI behavior for the merged #51 actor and #256 queue contract slices; it does not implement #96, waive #52, adopt new diagnostic codes, or change compiler behavior. Keep #96 open.

1. Build the existing CLI at the exact base. Reproduce small, self-contained source examples for a valid queue/Handle contract, missing Handle, mismatched queue input, unknown dispatcher target, malformed queue syntax and policy-shaped input. Capture exit status, displayed path/line/column, code and message exactly, and identify the output's source without generalizing code stability or syntax support.
2. Add `issue-96-actor-diagnostic-audit.md` with those reproducible examples, observed results, links to relevant existing feature tests, a truthful AC-to-evidence and remaining-gap map, and the explicit #52/#53 implementation boundaries. Record that the generic parser error does not distinguish malformed supported syntax from an unsupported policy-shaped form.
3. Preserve compiler, existing feature tests, diagnostic identifiers, public APIs, dependencies, status and trusted verification. This audit is not a new public error contract, a code change, a fixture migration, or evidence of production registration, policies or runtime behavior.
4. Run bootstrap and full verifier in the actual Git checkout, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and an exact-base isolated compiler attempt. Record actual commands, outputs and limitations. Publish one draft PR without issue-closing keywords.

## Verification

- `dotnet build src/DSharp.Cli/DSharp.Cli.csproj --no-restore --configuration
  Release --nologo` passed with the pinned SDK. Running `dsharp check` on the six
  documented files at the base produced the exact recorded messages and locations:
  five invalid inputs exited 1 with one stderr line and no stdout; the valid
  control exited 0 with neither. This is bounded CLI evidence, not an API or
  runtime test and not evidence that the broader #96 acceptance is complete.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the
  Git checkout passed documentation (161 files, 357 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. This is not an isolation pass.
- In a fresh short snapshot, `bash scripts/verify-runtime.sh` passed 2 baseline
  and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 432 feature tests in
  identity-checked 246/186 partitions (312,157 and 228,857-byte reports).
  Existing tests, per-report limits and trusted verifier were unchanged.
- The exact-base `node .github/ai/verify-compiler.mjs /tmp/hDu
  /tmp/dsharp438-isolated-reports` attempt at
  `4c420ef543c9e6cfc3d2de751b863abec9d08224` restored, but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required.
