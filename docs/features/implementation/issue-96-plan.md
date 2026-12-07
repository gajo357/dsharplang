# Issue 96: CLI and API actor diagnostic parity evidence

## Plan before implementation

Base `eba628f287386bf53606466460dc20313d58441a`. The [#96 baseline audit](issue-96-actor-diagnostic-audit.md) measured CLI output for existing actor/queue behavior but did not execute programmatic/CLI parity. #96 AC1 asks for codes, source ranges and expected signatures from the shared semantic model. Add a bounded acceptance test for already-merged actor #51, queue #256 and targeted Dispatch #271 slices. #52 remains an explicit open implementation prerequisite and #53 owns policy spelling; this evidence does not waive either or implement/close #96.

1. Add a separate feature test under `tests/features/` that creates controlled source files and compares programmatic compiler diagnostics with the actual CLI `check` and rejected `compile` outputs for missing Handle, queue/Handle input mismatch and unknown targeted Dispatch. Assert path, line, column, code and message, expected Handle signature where applicable, failure status, and absence of generated output on failure.
2. Include a multi-file queue mismatch using actual source paths, plus a valid check-only control. Preserve every existing diagnostic, parser, feature assertion and trusted verifier; do not claim end-to-end queue admission or policy support.
3. Record precisely the tested evidence in implementation status and this plan. Keep unsupported-draft classification, stable public code policy, exact full ranges beyond the checked starts, remaining #52/#53 behavior and all of #96's other acceptance work open. Make no compiler, API, dependency or verifier edits.
4. Run the focused test, bootstrap and full verifier in the actual Git checkout, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and an exact-base isolated compiler attempt. Record commands, actual evidence and limitations; publish one draft without issue-closing keywords.

## Verification

- The focused `ActorDiagnosticParityTests` test passed. It compares actual CLI
  `check` and rejected `compile` output with compiler API diagnostics, including
  token spans and the computed Handle declaration location; rejected compilation
  produced no output directory. The valid control passed both paths.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the Git
  checkout passed documentation (162 files, 364 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before the isolated compiler container ran; this is not an
  isolation pass.
- In fresh short snapshot `/tmp/XdT`, `bash scripts/verify-runtime.sh` passed 2
  baseline and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 433 feature tests in
  identity-checked 247/186 partitions (313,381 and 228,857-byte reports), under
  the unchanged report limits. Existing tests and trusted verifier are unchanged.
- The base-anchored `node .github/ai/verify-compiler.mjs /tmp/XdT
  /tmp/dsharp440-isolated-reports` attempt, using the verifier from
  `eba628f287386bf53606466460dc20313d58441a`, restored but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required. #52, #53 and #96 remain open.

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

## Diagnostic compatibility proposal

The separately scoped [plan](issue-96-diagnostic-compatibility-plan.md) and
[decision](issue-96-diagnostic-compatibility-decision.md) propose an AC1
compatibility boundary for current source diagnostics. The decision takes effect
only after review and merge, changes no implementation, and leaves the remaining
#96 acceptance and unimplemented policy/HTTP work open.

## Event and Cron diagnostic parity

The separately scoped [plan](issue-96-event-cron-parity-plan.md) records
cross-file CLI/API parity coverage for existing Event and Cron descriptor
mismatches and duplicates. It does not implement runtime subscriptions or
scheduling, HTTP/policy grammar or complete #96.
