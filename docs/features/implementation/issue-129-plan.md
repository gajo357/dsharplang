# Issue 129: Provider receiver partial-application boundary

## Unique bare immutable extension values: plan before implementation

Base: `c8e8ae467a1b0f9c54bb9364155c90a624f0d79d`. #129 requires
supported extension callables to retain their receiver and defer execution.
Ordinary partials #135, contextual bare extensions #199, bare extension pipes
#211, and unique empty-prefix extension calls #521 are merged. The CLI currently
rejects `let add = 40.add` without a callable context (DS2016), although the
corresponding uniquely resolved `40.add()` is supported. #45's provider and
resource lifetime work remains open; this slice does not capture capabilities.

Infer a bare extension value only when exactly one visible extension has the
same supported immutable-data receiver. Preserve actual record-field and
intrinsic collection-method precedence, ambiguity, imports, unsupported
receivers, and contextual selection. Capture the receiver exactly once and do
not invoke the method until the resulting function is called. Change only the
extension value binding in `src/DSharp.Compiler/Compiler.cs`, add generated-code
and diagnostic tests under `tests/features/`, and update this plan and the
implementation status. Demonstrate the original rejection and exercise unique,
imported, nullable and async cases, receiver evaluation, invocation timing,
real-field and collection precedence, overload ambiguity, visibility and
capability rejection. Retain existing tests; change a conflicting expectation
only if it actually fails on this deliberately enabled case, keeping its other
assertions and meaningful rejection coverage.

Run the focused test, `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, and `bash scripts/verify-compiler.sh`; preserve
trusted verification and record exact results and any isolated-image limits.
Use an external source-matching snapshot where needed to preserve untracked
checkout data and report limits. Leave one draft and keep #129 open.

### Verification for unique bare immutable extension values

- At the base, `dsharp check` rejected an unannotated `let add = 40.add` with
  DS2016; the same check passed after the binder change. The new generated-code
  test passed for repeated calls, zero-argument and async methods, controlled
  receiver evaluation, a nullable receiver, direct imports and field
  precedence. It also checked hidden and ambiguous extensions, an intrinsic
  collection collision and a capability receiver remain rejected.
- The first focused legacy run demonstrated two old rejection inputs failing
  because they required the newly enabled unique case to be rejected. Each was
  changed only to an ambiguous overload; its rejection assertions and all other
  cases remain. The repaired four-test run, including the scoped-resource
  aggregate and existing extension-value suites, passed.
- Bootstrap passed. The full verifier passed documentation (195 files, 475
  links), all 127 automation tests and locked restore; the pinned MCR image pull
  then returned `Forbidden` before isolated execution. This is not an isolation
  pass; the exact-head hosted trusted checks and pilots are required.
- In a source-matched external snapshot, the unchanged compiler verifier passed
  18 baseline and 499 feature tests in 275/224 partitions (351,176 and 277,509
  byte reports). Comparison with the previous reports retained all 498 earlier
  test-name occurrences and added the one new test. Existing report limits and
  trusted verification were unchanged.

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

## Unique uncontextualized empty extension partial, before implementation

Base: `9121c1bf3032e579070ef71229b4532fe8465f13`. #129 requires an empty
positional prefix to capture a callable without invoking it, and annotations
when the choice remains ambiguous. Ordinary partials #135, immutable extension
partials #179, contextual empty extension partials #197, static extensions #47,
and their #30/#33/#34/#35 prerequisites are closed. Today a uniquely visible
immutable `int` extension such as `let p = 40.add()` reports DS2018 despite a
known callable shape; its typed equivalent is already supported.

Permit an empty positional prefix without expected callable, pipe or grouped
context only for one visible, exact immutable-data receiver extension with
remaining parameters, when an applicable full or real member has not already
won. Reuse the existing checked partial representation, capture the receiver
once and defer the body until saturation. Preserve full zero-argument calls,
callable-returning full calls, intrinsic/real-member precedence, import
visibility and existing capability/resource/builder restrictions. Overloaded,
unknown or ambiguous targets remain rejected without contextual selection;
provider/service/interface receiver lifetime #45 remains out of scope. No new
runtime API or issue closure is implied.

Change the extension-partial binder in `src/DSharp.Compiler/Compiler.cs` and add
an executed generated-code test under `tests/features/` for unique local and
imported receivers, deferred/repeated calls, capture order and async timing;
exercise full-call precedence, ambiguous/hidden targets and unsafe receiver
rejection. If an existing test explicitly requires the superseded unique
uncontextualized case to fail, first demonstrate that actual failure, then
change only that conflicting input to an unresolved ambiguous case, retaining
all other assertions and rejection coverage. Update implementation status and
this plan. Run focused and prior tests, bootstrap, full verifier and compiler
suite; preserve existing verification, report guards and unrelated behavior.
Record actual results and open one draft without closing #129.

### Verification for unique empty extension partials

- The original CLI probe of `let p = 40.add()` failed with DS2018 before the
  binder change and passed `dsharp check` afterwards. Focused generated-code
  execution passed for local and imported receivers, receiver capture, repeated
  calls, null receivers, full-call precedence and deferred asynchronous work;
  ambiguous, hidden and unsafe receiver cases remained rejected.
- Two historical rejection inputs expected unique uncontextualized extension
  partials to fail. The first focused legacy test and the full compiler run
  actually failed on those now-supported inputs. Only those two inputs were
  changed to unresolved overloads, retaining their rejection assertions and all
  other checks. The repaired focused run passed 3 tests including the full
  scoped-resource aggregate.
- Bootstrap passed. The final-source verifier passed documentation (190 files,
  470 links) and 121 automation tests, then its pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. Exact-base trusted compiler
  staging and locked restore also succeeded before the same image failure.
- `bash scripts/verify-compiler.sh` passed 18 baseline and 497 feature tests
  (274/223 partitions; 353,752/279,356 bytes). Reports retained all 496 prior
  feature identities and added one.
- The checkout runtime run executed 2 baseline and 397 feature tests but its
  unchanged 512,000-byte report guard rejected the 521,111-byte feature report.
  The unchanged runtime verifier passed 2+397 in a shorter source snapshot
  with the changed compiler and test inputs matched, at 509,995 bytes; all 397
  prior runtime identities were retained. Exact-head hosted trusted checks and
  real failure/clean pilots remain required.
