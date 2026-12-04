# Issue #246: outbound HTTP setup boundary

## Plan before drafting

Base `0b285ad7d33ae17f6fa77c434c4996c20872fe91`. The reviewed #80 outbound
HTTP contract landed in [#472](https://github.com/gajo357/dsharplang/pull/472),
and runtime setup #9 is closed. [#10](https://github.com/gajo357/dsharplang/issues/10)
requires exact project paths, dependency pins and trusted commands before an
optional subsystem is dispatched; [#246](https://github.com/gajo357/dsharplang/issues/246)
currently names the subsystem but does not freeze those details. This is a
planning-only draft of that missing boundary, not setup implementation or
completion of #246. The implementation must begin from the reviewed merged
boundary and independently recheck its exact base. #80 remains open through
#246/#247; host binding #58, ownership #45 and adapter #247 remain their owners.

Write `issue-246-setup-boundary.md` with proposed exact optional project/test,
lockfile, script, trusted verifier and CI paths; compatible exact package pins;
core/background isolation; a strict trusted bootstrap/failure-clean path; and
acceptance-to-test mapping. Review the existing #9/#10 SQLite precedent and #80
contract, and use a disposable local probe to check direct package availability,
locked restore and a common factory registration in generic and ASP.NET host
construction. Probe evidence is not an isolated test, a completed host lifecycle,
secret-redaction proof or a production adapter. Do not change projects, packages,
tests, workflows, runtime or verifier code in this draft.

Run `bash .github/ai/bootstrap.sh`, the full checkout `bash .github/ai/verify.sh`,
guarded `scripts/verify-compiler.sh`, `scripts/verify-runtime.sh` and
`scripts/verify-sqlite.sh` in a fresh short snapshot, documentation validation
and `git diff --check`. Record actual outcomes, probe limits and local isolation
limitations. No closing keyword; #246 remains open.

## Verification evidence

- Reviewed the live #10 and #246 acceptance, the merged #80 boundary, closed #9 prerequisite, and the existing SQLite setup and trusted-verifier precedent. This document proposes the paths, pins, bootstrap and failure/clean proof for review; implementation remains pending.
- Disposable .NET 11.0.100 generic and web host prototypes restored the proposed 11.0.0 dependencies with locked mode and resolved an `IHttpClientFactory` using a controlled in-memory handler. They did not start a host, exercise isolation, or establish production redaction. The default package cache was read-only, so the successful probe used a temporary package cache. The default HTTP logger emitted a path and redacted the synthetic query; `RemoveAllLoggers()` suppressed that logging in the probe. This is not a general redaction proof.
- Bootstrap passed. The full verifier in the actual checkout passed documentation checks (178 files, 424 links) and all 77 automation tests, then could not pull its pinned MCR image (`Forbidden`); isolated execution was not reached.
- In a fresh short snapshot with both proposal files copied and checked against the checkout, the compiler verifier exited 0: 18 baseline and 454 feature tests, with 267/187 feature partitions (340252/231562 bytes). All 454 previous feature identities were preserved.
- The same snapshot passed runtime verification (2 baseline, 393 feature; feature report 508866 bytes) and SQLite verification (1 baseline, 56 feature; feature report 77307 bytes). Existing report guards were unchanged.

## Setup implementation plan

Implementation base `d22cd0753bcd071d3a6badfd3a42b83982e5e7ef`, incorporating the reviewed setup boundary. Add only the optional HTTP project, locked generic/web probe hosts with one shared registration and controlled handlers, separately discovered baseline/feature tests, and the HTTP-specific verification script, base-trusted verifier, pilot, tests and CI job listed in the boundary. Keep the core solution and existing tests and checks intact. Exercise both hosts through actual start/stop, isolated routing, fake secret-bearing requests, and logger suppression; make no adapter or public D# API claim.

Use the SQLite verifier's immutable trust/staging and offline, non-root, resource-limited execution model; stage the reviewed HTTP project/host/test manifests and baseline from trusted base, overlay only HTTP source and new feature files, fail closed on missing or modified trusted content and require newly discovered tests when source changes. The exact first-setup base is the commit above; CI may use the candidate verifier only for that base with absent, non-symlinked new paths. Preserve test reports and the 512000-byte guards, execute a real named failure and clean pilot, and add focused staging/rejection tests. Run bootstrap, full checkout verifier, compiler, runtime, SQLite, HTTP local script and Node verifier tests, plus the real HTTP isolated verifier/pilot where the pinned image is available; record actual results and local limitations. #246 stays open unless all criteria and verified evidence support completion.

## Setup implementation results

- `bash scripts/verify-http.sh` passed locked restore/build and separate HTTP baseline 2/2 and feature 1/1 (4754/2726-byte reports). The feature overlaps two started hosts' substitute handlers, checks their routing and captures rendered and structured logs and exceptions for synthetic credential, header, body and query values. This is setup evidence only, not a general redaction or adapter guarantee. The generic host's resolved assets contain no ASP.NET framework reference.
- `node --test .github/ai/tests/http-staging.test.mjs .github/ai/tests/http-pilot.test.mjs` passed the focused trusted-staging and pilot-orchestration checks, including tampering, deleted features, symlinks, infrastructure failure, a wrong or unsafe failure report and failed clean rerun. Fake pilot tests are not a real isolated failure/clean proof.
- `bash .github/ai/bootstrap.sh` passed. The full verifier in the checkout passed documentation 178/424 and automation 79, then the pinned MCR image pull failed `Forbidden` before isolated compiler execution. The automation run preceded the final HTTP pilot-test and feature-test refinements; both HTTP Node test files were rerun after their final changes and documentation was rechecked. A direct `node .github/ai/verify-http.mjs <candidate> <reports>` attempt likewise restored the trusted lockfile but failed at the same image pull before container execution; no real HTTP failure/clean pilot has been proved locally. Hosted exact-head verification and its real pilot remain necessary.
- A fresh short snapshot passed `bash scripts/verify-compiler.sh`: exit 0, baseline 18/18 and feature 454/454 in 267/187 guarded partitions (342388/233058 bytes), with all 454 prior feature identities retained. The snapshot preceded only HTTP-specific final test and verifier refinements; compiler inputs were unchanged.
- The runtime baseline 2/2 and feature 393/393 tests first passed in `/tmp/h246-hRtppK`, but its feature TRX was 512010 bytes and the unchanged 512000-byte guard rejected it. In the fresh shorter `/tmp/ySCu` snapshot, `bash scripts/verify-runtime.sh` passed 2+393 with a 506508-byte feature report, and `bash scripts/verify-sqlite.sh` passed 1+56 with a 76971-byte feature report. No guard was changed.

## Same-PR CI repair

Hosted CI run `47333179468` on head `d020f63922c5cf752bfe8fdb0aa5f81ad0a8e3d9` failed the candidate automation because the two new HTTP staging tests resolved fixtures from the process working directory, which is the parent of the candidate checkout on GitHub. The HTTP job on that exact head passed its exact-base bootstrap, isolated baseline 2/2 and feature 1/1, and real named-failure rejection followed by a clean run. This old-head success does not replace verification of the updated head.

Resolve the staging fixture root relative to the test module, without changing the verifier, report guards, rejection assertions or other checks. Run both HTTP Node test files from the checkout and from its parent to reproduce the GitHub working-directory layout, then rerun the full checkout verifier and exact-head hosted checks. Both targeted runs passed; the updated-head hosted results remain required.

The repaired full verifier, invoked from the checkout's parent to match GitHub, passed documentation 178/424 and automation 86/86, then stopped before isolated compiler execution because the pinned MCR image pull again returned `Forbidden`. Bootstrap and both targeted parent/checkout runs passed; the compiler implementation and tests are unchanged from the previously recorded guarded 18+454 local run. Hosted verification of this repaired head is still required.
