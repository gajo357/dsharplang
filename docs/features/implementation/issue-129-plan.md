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
