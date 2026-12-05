# Issue 487: optional verifier preparation

Base: `05ad6b5405343105932c4e4024b3df2c48165b13` (merged #486). Parent: #10. HTTP setup #246 and SQLite setup are already on main; no public API, dependency or package decision is required.

## Scope and approach

Change only the HTTP and SQLite preparation steps in `.github/workflows/ci.yml`, add `.github/ai/tests/optional-ci-preparation.test.mjs`, and record the tested status. Use the existing PostgreSQL job's trusted-base preparation pattern: trusted SDK and bootstrap, identical regular base/candidate SDK and npm manifests, no candidate npm configuration or existing modules, and script-disabled candidate install. Preserve checkout/action pins, verifier and pilot steps, report guards, checks, permissions and all other jobs.

## Acceptance and checks

- Invariant tests inspect each job's trusted SDK and its ordering, and execute the preparation shell against benign matching inputs and unsafe/mismatched configuration fixtures; they do not reproduce an exploit.
- Verify workflow changes are limited to the two authorized steps; run focused Node tests, bootstrap, the full verifier in the Git checkout and `bash scripts/verify-compiler.sh`; record real counts and any isolated-image limitation. Hosted exact-head HTTP and SQLite base verifiers, real failure/clean pilots and all other checks remain required.
- No issue closure is claimed in this draft until independent exact-head hosted verification and review. No unresolved public design choice is adopted.

## Local evidence

- `node .github/ai/tests/optional-ci-preparation.test.mjs`: 20/20 configuration and benign preparation checks passed. The HTTP and SQLite base, candidate and failure/clean pilot steps remain unchanged in the workflow diff.
- `bash .github/ai/bootstrap.sh`: passed using the pinned local SDK. The full checkout `bash .github/ai/verify.sh` under the managed network passed documentation (184 files/430 links) and all 121 automation tests; it then stopped at the familiar pinned SDK image pull `Forbidden` before isolated compiler execution. An initial restricted-sandbox run could not execute several existing temporary test binaries; the managed rerun resolved those failures.
- `bash scripts/verify-compiler.sh` from fresh short snapshot `/tmp/g487.4DK` of the exact base compiler inputs passed with exit 0: baseline 18/18 and features 267/267 + 187/187, no skips. The two guarded feature reports were 340786 and 231936 bytes, and all 454 prior feature identities match the baseline reports.
- Exact-head hosted HTTP and SQLite trusted-base and real failure/clean pilots, and all other required checks, remain necessary. No local isolated result is claimed from the image-pull failure.
