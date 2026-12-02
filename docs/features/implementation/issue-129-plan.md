# Issue 129: Provider receiver partial-application boundary

## Plan before drafting

Base `1df1e4a0fbbcd086c846e67030707da2c7a94eec`. [#129](https://github.com/gajo357/dsharplang/issues/129) asks partial application to retain receiver dispatch and lifetime, including interface and default methods. The adopted [#43 contract](issue-43-contract.md) treats service/interface references as execution capabilities and rejects lambda capture; it explicitly defers method partials to #129. The [actor handoff](../DSharp_Actor_Runtime_Instructions.md) and open [#240](https://github.com/gajo357/dsharplang/issues/240) retire D# service declarations while retaining ordinary interfaces and explicit providers. Independently propose a reviewable receiver-lifetime boundary in `issue-129-provider-partial-proposal.md`; do not adopt a rule or claim method partials work. #129 remains open.

1. Distinguish adopted once-only receiver/prefix evaluation, saturated-call timing and dynamic/default dispatch from the unresolved permission to retain a capability. Compare keeping rejection, a narrowly bounded non-escaping receiver partial, and a longer-lived partial with an explicit provider lifetime. Mark all new choices as unadopted.
2. Address both sync and async calls, dispatch/default overrides, exceptions and cancellation, receiver/argument evaluation order, scope/ownership, alias and generic escape paths, and the difference between lexical exit and actual completion. No resource handle, builder or actor capability may silently gain escape permission. Do not assume service declarations survive #240 or invent provider binding.
3. Map #129 acceptance and safety to future generated-code, diagnostic and controlled async tests. Preserve current rejection tests, compiler and public contracts; no implicit await, runtime host, foreign-overload or new dependency is selected.
4. Run bootstrap and full verifier in the Git checkout, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and an exact-base isolated compiler attempt. Record commands, actual evidence and limitations; publish one draft without issue-closing keywords.

## Verification

- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the
  Git checkout passed documentation (162 files, 363 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. This is not an isolation pass.
- In a fresh short snapshot, `bash scripts/verify-runtime.sh` passed 2 baseline
  and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 432 feature tests in
  identity-checked 246/186 partitions (312,157 and 228,857-byte reports).
  Existing tests, per-report limits and trusted verifier were unchanged.
- The exact-base `node .github/ai/verify-compiler.mjs /tmp/5G8
  /tmp/dsharp439-isolated-reports` attempt at
  `1df1e4a0fbbcd086c846e67030707da2c7a94eec` restored, but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required. This proposal is not evidence of implemented method partials.

# Issue 129: partial application

## Async ordinary-function timing slice

Base: `281590c2d38f7a83ee4469e2e98deb7c48645ea2`. #129 requires an
async partial to capture supplied values once, start no body until saturation,
and return the declared Task on each invocation. #41 and the ordinary-function
prerequisites #30, #33, #34 and #35 are closed. Existing async acceptance tests
execute an awaited partial result, but do not directly observe the capture/body
ordering or independent suspended invocations. Add a separate generated-code
feature test with a host-controlled callback and gates; preserve existing tests,
behavior and all capability restrictions. This slice adopts no new syntax or
public API. Other #129 method and lifetime integrations remain open.

Affected paths: a new `tests/features/` test, implementation status and this
plan; change compiler sources only if the independently demonstrated in-scope
contract fails. Acceptance mapping: record one bound argument evaluation at
partial formation; record body entry only for each saturated call; hold two
calls on distinct Task gates, release them independently, and verify distinct
results and no extra evaluations. Include a faulted gate to verify the task
fault is propagated. Run focused execution, bootstrap, full verifier in the Git
checkout, guarded compiler, runtime and SQLite checks, and an exact-base
isolated compiler attempt. Record actual outcomes. This is a partial PR and
will not close #129.

## Verification results

The focused generated-code test passed: the bound argument was evaluated once
at formation, two saturated invocations entered independently and resumed on
separate controlled gates, and a faulted gate propagated its exception. Existing
tests and compiler behavior were unchanged. Bootstrap passed. Full-checkout
documentation verification passed 140 files and 318 links, and all 77 automation
checks passed. Guarded runtime passed 2 baseline and 393 feature tests (508866
byte feature report); SQLite passed 1 baseline and 56 feature tests. Guarded
compiler verification passed 18 baseline and 431 feature tests; complementary
identity-checked partitions contained 245 and 186 tests, with reports of 312869
and 230345 bytes.

The full verifier and an exact-base isolated compiler attempt restored, then the
pinned MCR image pull returned `Forbidden` before container execution. Neither
is an isolated clean or failure-pilot proof; hosted checks must provide that
evidence. The remaining #129 integrations and acceptance criteria stay open.
