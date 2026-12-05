# Issue #241 — typed actor dispatcher surface

## Scoped slice: cancelled dispatcher awaitables

Base `5bde1ba4c8d9e9a3b916c634b03127872be381c6`. #241 owns generated
compiler dispatch and scoped recording-dispatcher evidence; #57/#61/#69 own
runtime waiting, durable acceptance and publication. Existing tests cover faults
and independent pending calls but not cancelled awaitables across all three
operations. Add a new feature test exercising direct and multi-module relay
entries for Invoke, targeted Dispatch and publication through independently
scoped recording hosts. Hold each result pending, cancel one with its own token,
assert its generated task remains cancelled rather than becoming a result or
receipt and that other calls remain pending; complete the other host normally.
Check once-only routing and identity. Test synchronous dispatcher exceptions
and asynchronous task failures separately if supported, preserving the original
exception rather than interpreting it as a business result. These checks prove
only generated async propagation, not cancellation policy, durability, retries
or receipt semantics of production hosts.

The applicable #9/#13/#14/#51 and #241 seam work is merged. Preserve every
existing test, resource-boundary rejection, trusted verifier and report guard.
Add only a feature test, this plan and precisely scoped status evidence. Map
#241's exact typed results and scoped host isolation to generated-host tests;
run focused test, bootstrap, full verifier in the Git checkout, guarded runtime,
SQLite and compiler suites and exact-base isolation. Record all results and
keep #241 open.

### Executed checks for cancelled dispatcher awaitables

- The focused `DispatcherCancellationTests` passed. Generated direct and
  qualified relay entries for all three operations preserve cancellation state
  and token provenance, independent pending host scopes, exact successful
  results/receipts, and synchronous or asynchronous fault identity; a recording
  fake proves routing and message identity. No production host behavior is claimed.
- Bootstrap and documentation passed (144 files, 326 links); full-checkout
  automation passed 77. The full verifier restored but the pinned MCR image pull
  returned `Forbidden` before isolated compiler execution.
- Guarded runtime passed 2 baseline and 393 feature tests (508,866-byte feature
  report); SQLite passed 1 baseline and 56 features. Guarded compiler passed
  18 baseline and 432 features in identity-checked 246/186 partitions (314,125
  and 230,345 bytes); no guard or existing test changed.
- The exact-base compiler verifier at `5bde1ba4c8d9e9a3b916c634b03127872be381c6`
  restored successfully but the pinned MCR image pull returned `Forbidden`
  before container execution. Hosted exact-head isolation remains required.

## Scoped slice: actor helper message argument position

Base `809387c093253ba980171e9dafcdad07b7a84af4` accepts literal
configuration after an unchanged Handle input for actor-owned Invoke helpers,
while ordinary async Invoke relays already allow that input in any argument
position. Remove this arbitrary difference: require exactly one unchanged
Handle input in any helper argument position and require all remaining
arguments to be primitive literals. Determine the helper's corresponding
message parameter by that position when preserving the same-type transformation
rejection. Keep all current purity, resource, dependency, capture, local and
direct-await restrictions and existing tests unchanged.

Update actor-helper validation and status, and add a new feature test. AC1/AC3:
execute both message-last and message-middle configured helpers through isolated
recording hosts, with route, values, pending results and fault identity. Reject
duplicated, omitted and computed inputs, nonliteral arguments and active
resources, including same-type transformations when the input is not first.
Prerequisites #9, #13, #14, #51, #267, #279 and #393–#398 are merged. Run
focused tests, bootstrap, full verifier and compiler verification with unchanged
guards. No public syntax or runtime contract changes; #241 remains open for
general helpers, receipts, closures and production dispatch.

### Executed checks

- Same-PR CI repair plan: hosted Compiler #522 passed 18 baseline and all 416
  features but rejected its oversized TRX. The separate trusted CI #529 passed.
  Partition the standalone compiler feature run using complementary VSTest
  fully-qualified-class-name filters for `DSharp.Tests.A` through `M` and all
  remaining tests. Validate both nonempty reports with the unchanged per-report
  512,000-byte guard, verify identity sets are disjoint and their reported
  method classes are in the expected partition even with custom display names,
  retain every test and both reports, and test failure, skip, missing, duplicate
  and wrong-partition rejection. Do not alter the trusted isolated verifier,
  pinned image, CI protections or the existing report guard. Compare the sum
  of real partition results with the 416-test unpartitioned baseline, and rerun
  hosted Compiler and CI on the exact repaired head.

### Same-PR CI repair evidence

- Hosted Compiler #522 ran all 18 baseline and 416 feature tests, then failed
  the unchanged size guard. CI #529's trusted isolated verifier and pilots
  passed without modification.
- A real unpartitioned rehearsal discovered 416 passing feature test IDs. The
  final complementary filters ran 234 and 182 feature cases in a fresh `/tmp/16`
  snapshot; the combined 416 IDs exactly matched the unpartitioned set with no
  missing, extra or duplicate IDs. The raw TRX files were 293,192 and 220,695
  bytes and each passed the unchanged 512,000-byte guard; all 18 baseline tests
  passed. The final checker also accepted those exact reports after its method
  identity checks were tightened.
- New automation controls pass for custom display names and reject failures,
  skips, missing reports, duplicated identities, wrong partitions, missing
  method information, oversized and symlinked reports. Bootstrap, docs (138
  files, 311 links) and all 66 automation tests passed. The local full verifier
  restored but the pinned MCR image pull returned `Forbidden`; hosted exact-head
  Compiler and trusted CI remain required.

- Seven focused actor helper, Invoke relay and resource-boundary tests passed.
  The new feature test executes middle- and last-position inputs with scoped
  host isolation and CLI check/compile. It rejects duplicate, computed and
  nonliteral arguments, live resource scopes, and same-type transformations
  both within one module and across imports. Existing feature files are unchanged.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (138 files, 311 links) and 65 automation tests; the pinned MCR
  image pull returned `Forbidden` before the offline compiler container ran.
  Hosted exact-head isolation remains required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/15` passed all 18 baseline
  and 416 feature tests, but its 512,421-byte TRX exceeded the unchanged guard.
  A fresh `/tmp/,` run using the existing hosted one-character checkout and
  temporary short-output/assembly layout passed all 18 and 416 tests and the
  unchanged guard accepted 511,589 bytes. Hosted exact-head checks must confirm
  this result on their runner; no guard, test or verifier was weakened.

## Scoped slice: literal configuration for actor helper Invoke

Base `4016493c4cfbee27360d6fbb8537d7cbdab95a9b` permits a resource-free
Handle to directly await an actor-owned helper which invokes a target, but only
when the helper takes the unchanged message as its sole argument. Ordinary async
Invoke relays already accept literal configuration arguments. Extend the same
bounded facility to actor helpers: the first helper argument must be the Handle
input exactly once, and any further arguments must be primitive literals. Permit
the helper's already-checked pure-data target message to use those parameters.
Keep helper locals, other arguments, duplicated input, dependencies, resource
scopes, captures, unawaited effects and same-type transformations rejected.

Update compiler actor-helper validation, the existing generated-host/CLI
feature suite and implementation status. AC1/AC3: execute a configured helper
on independent recording hosts, checking route, data, pending result and fault
identity; reject nonliteral and repeated input, effects and resources. Preserve
all existing assertions. Prerequisites #9, #13, #14, #51, #267, #279 and
#393–#397 are merged. Run focused actor tests, bootstrap, full verifier and
compiler verification in a fresh short snapshot. #241 remains open for general
helpers, receipts, closures and production dispatch.

### Executed checks

- The initial generated-host/CLI helper transformation test also executed
  literal integer, string and bool configuration through independent scoped
  dispatchers, verifying target route, message, pending result and original
  fault. It rejects effectful, field-derived or duplicate message arguments
  and active resource scopes. All previous assertions remain. Five focused
  helper, relay and resource-boundary feature tests passed.
- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` passed
  documentation (138 files, 311 links) and 65 automation tests; the pinned MCR
  image pull returned `Forbidden` before the offline compiler container ran.
  Hosted exact-head isolated verification remains required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/13` with the existing hosted
  temporary short-output and test-assembly settings passed all 18 baseline and
  414 feature tests; the unchanged guard accepted the 510,306-byte feature TRX.

### Same-PR review correction

AGENTS requires existing tests to remain immutable and code edits to have new
feature tests. Move this slice's generated-host and rejection coverage to a new
feature test file, restore the prior test exactly and preserve its assertions.
Repeat the focused checks and all required verification on this branch; hosted
verification of the new exact head remains required.

The original feature file matches base byte-for-byte; the separate new feature
test preserves its generated-host, CLI and rejection evidence. Six focused tests
passed. Bootstrap, documentation (138 files, 311 links) and 65 automation tests
passed; the full local verifier restored but the pinned MCR pull returned
`Forbidden` before container execution. Fresh `/tmp/14` compiler verification
passed 18 baseline and 415 feature tests, and the unchanged report guard
accepted 511,362 bytes using the existing hosted short-output settings.

## Scoped slice: pure message transformations in actor helpers

Base `616e47a1471f9c9a741eedc06122bd7058c41e9f` supports a resource-free
Handle directly awaiting a same-actor async helper that directly invokes a
target, but the helper must pass its input unchanged. Permit its target message
to adapt its input into a distinct target message type using the existing
recursively checked pure-data subset (records, union cases, fields, literals
and proven pure boolean or conditional expressions). Same-type copied messages
remain outside this slice. The Handle must still directly forward its own
input; helper and Handle locals, calls, dependencies, resource scopes, captures,
unawaited effects and receipt forwarding remain rejected.

Change the helper's bound-message validation and resolved dispatcher relay;
add a generated-host feature test; update this plan and implementation status.
AC1/AC3: transform distinct actor input/output record types, interleave two
recording hosts, verify target route, values, pending results and fault identity,
and reject effects nested in the message, unsupported helper shapes and active
resources. Preserve every existing feature test and diagnostic, including the
current same-type transformation rejection. Trusted verifier and report guards
remain intact.
Prerequisites #9, #13, #14, #51, #267, #279, #394, #395 and #396 are merged.
Run focused tests, bootstrap, full verifier and compiler in a fresh short
snapshot. #241 remains open for general helpers, receipts, closures and production
dispatch.


### Same-PR CI repair plan

After the initial repair, Compiler #516 passed 18 baseline and 414 feature
tests but its feature TRX still exceeded the unchanged guard on the hosted
runner. Shorten only the temporary compiler test assembly name in the existing
hosted short-output targets, leaving the project, test names and assertions
unchanged. Re-run the complete compiler suite and retain both report validation
and the hosted exact-head check.

Hosted CI #522 built and passed all 18 baseline and 414 feature tests, then the
trusted compiler verifier rejected its report as oversized; later pilot artifact
steps consequently had no files. Apply the existing hosted Compiler workflow's
short, depth-preserving test-output layout within the isolated compiler verifier,
generated by the trusted verifier itself. Preserve the SDK pin, sandbox flags,
all tests, evidence checks and unchanged 512,000-byte guard. For exact base
`616e47a1471f9c9a741eedc06122bd7058c41e9f` only, use a hash-pinned, symlink-safe migration in the temporary trusted
checkout before base verification. It changes the verifier output path and the
prior mount-migration test fixture required to validate its original pinned
verifier; all four prior checks remain. Test exact migration, altered verifier
or fixture and symlink rejection, and workflow pinning; verify the hosted base,
proposed verifier and failure/clean pilots at the repaired exact head.

### Same-PR CI repair evidence

- Compiler #516 passed all 18 baseline and 414 feature tests but rejected its oversized TRX. With only the temporary hosted compiler test assembly shortened to `T`, a fresh `/tmp/12` run passed all 18 baseline and 414 feature tests and the unchanged guard accepted the 510,306-byte report. The project, test names and assertions were unchanged; hosted exact-head proof remains required.
- CI #522 built and ran all 18 baseline and 414 feature tests, then the trusted base compiler verifier rejected the feature TRX as oversized; its 512,000-byte guard remains unchanged.
- Four new output-migration tests and all four prior mount-migration tests pass, covering exact reviewed base/verifier, changed trusted or candidate bytes, symlinked files/parents and workflow pins. The prior test fixture reconstructs its exact earlier verifier so its existing checks remain meaningful. A fresh archive of exact base `616e47a1471f9c9a741eedc06122bd7058c41e9f` migrated the verifier and prior fixture to bytes identical to the candidate, with no other archive differences; tampered base bytes failed closed without partial writes.
- Bootstrap and documentation passed (138 files, 311 links), and all 65 automation tests passed. Full local verification reached the known pinned MCR pull `Forbidden` before container execution.
- The exact-base migrated isolated verifier restored its dependencies, then hit the same pinned MCR `Forbidden` before container execution. Hosted exact-head trusted base and compiler/runtime failure/clean pilots remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/11` with the existing hosted short-output layout passed 18 baseline and 414 feature tests; the unchanged report guard accepted 511,970 bytes. No feature test, guard or sandbox restriction was removed.

### Executed checks for this slice

- The new `ActorHelperTransformTests` passed generated-host and CLI checks for adapting distinct input/output records through two isolated recording hosts, with exact route, values, pending results and fault identity. Nine focused new/prior actor, Invoke and resource-boundary tests passed together. An exploratory broader same-type copy conflicted with an existing negative assertion; the final distinct-type adapter leaves that assertion and every existing feature test unchanged.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/=`: documentation passed (138 files, 311 links) and automation passed (61); the pinned MCR SDK image pull returned `Forbidden` before the offline compiler container ran. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/=` with the existing hosted short-output layout passed 18 baseline and 414 feature tests; the unchanged guard accepted the 511,142-byte feature TRX. No existing feature test or guard was modified.

## Scoped slice: Unit and business-error actor-helper results

Base `a0ef58dd7c787565c918c3b7ede67b94fb6f27ee` supports a narrow
resource-free Handle -> same-actor async helper -> targeted Invoke path; its
execution evidence currently covers only an integer result. Issue #241 AC1
requires exact Unit and business Result.Error propagation after one await. Verify
those result shapes on this newly supported helper path, including independent
host contexts and pending results, without claiming durable execution. If a
real defect is found, fix only that scoped path on this branch.

Add a generated-host feature test under `tests/features/`; update this plan
and implementation status only for observed behavior. Map AC1 to Unit, business
error and exact route execution; retain previous integer, wrong-target, resource,
capture and dispatcher-isolation rejection coverage unchanged. Prerequisites #9,
#13, #14, #51, #267, #279, #393, #394 and #395 are merged. Run the focused
checks, bootstrap, full verifier and compiler with unchanged guards in a fresh
short snapshot. Keep #241 open for general actor helpers, receipts, closures,
unrestricted bodies and production dispatch.


### Executed checks for this slice

- `ActorHelperResultTests` passed generated-host execution for Unit and business Result.Error through separate actor helpers and independent recording hosts. Five focused new/prior helper, Invoke and resource-boundary tests passed together; existing feature tests were unchanged.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/+`: documentation passed (138 files, 311 links) and automation passed (61); the pinned MCR SDK image pull returned `Forbidden` before offline compiler execution. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/+`, using the existing hosted Compiler workflow's temporary `CustomBeforeMicrosoftCommonTargets` short-output layout: 18 baseline and 413 feature cases passed and the unchanged report guard accepted the 510,045-byte feature TRX. No old feature test or guard was modified.

## Scoped slice: literal arguments for ordinary actor Invoke relays

Base `9dab04059a59c546d7985c641de1b931cab7b506` supports a resource-free
Handle directly awaiting an ordinary async Invoke chain only when it passes its
input as the sole argument. Allow that ordinary async entry to take additional
primitive literals, with the Handle input referenced exactly once among its
arguments. Continue to reject altered input, arbitrary argument expressions,
locals, captures, active resource scopes, dependencies and receipt forwarding.
Keep the separate same-actor helper case restricted to its single input.

Change resolved dispatcher-call validation, add a generated-host feature test,
and update status and this plan. AC1/AC3 and scoped isolation: exercise a
Handle -> two-argument ordinary async chain -> targeted Invoke with a literal
configuration and input-derived target message, interleave two recording hosts,
check exact route, transformed values, independent result/fault identity and
CLI behavior. Reject effectful/nonliteral argument expressions, duplicated or
missing input, unsupported helper shapes, dependencies, active resources and
captures. Keep existing feature tests unchanged. Prerequisites #9, #13, #14,
#51, #267, #279, #393 and #394 are merged. Run focused tests, bootstrap, full
verifier and compiler with the unchanged guards using a fresh short snapshot.
#241 remains open for general helper arguments, closures, receipts and production
dispatch.


### Same-PR CI repair plan

Hosted CI #517 built successfully and passed 18 baseline and 412 feature tests,
but the trusted base compiler verifier rejected the resulting TRX as oversized;
subsequent pilot artifact steps had no files. Shorten only the isolated compiler
container mount from `/work` to `/w`, retaining offline execution, all guard
limits, trusted tests, security flags and evidence. For this exact base only,
apply a hash-checked, symlink-safe path migration to the temporary trusted
checkout before base verification; refuse changed content and leave other bases
untouched. Add focused migration tests for reviewed content, tampering and unsafe
paths, and exercise the existing compiler/runtime negative and clean pilots in
hosted CI at the repaired exact head. No test, check or report guard is removed.

### Same-PR CI repair evidence

- CI #517 built and ran all 18 baseline and 412 feature tests successfully, then the trusted base verifier rejected the feature TRX as oversized; its 512,000-byte guard remains unchanged.
- Four focused migration tests pass: exact reviewed base and verifier only, changed trusted/candidate bytes rejected, symlinked files/parents rejected, and workflow pin verified. A fresh archive of exact base `9dab04059a59c546d7985c641de1b931cab7b506` migrated to bytes identical to the candidate verifier with no other archive differences; a tampered base failed closed unchanged.
- Bootstrap and documentation passed (138 files, 311 links), and all 61 automation tests passed. The full local verifier reached the known pinned MCR pull `Forbidden` before container execution.
- The exact-base migrated isolated verifier restored its dependencies, then hit the same pinned MCR `Forbidden` before container execution. Hosted exact-head trusted base and compiler/runtime failure/clean pilots remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/!` with the existing hosted short-output layout passed 18 baseline and 412 feature tests; the unchanged report guard accepted 508,867 bytes.

### Executed checks for this slice

- `ActorRelayArgumentTests` passed generated-host and CLI checks, including a literal before the actor input, separate transformed target messages, independent pending results and fault identity. Eight focused new/prior actor, Invoke and resource-boundary tests passed together; existing feature tests were unchanged.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/-`: documentation passed (138 files, 311 links) and automation passed (57); the pinned MCR SDK image pull returned `Forbidden` before the offline compiler container ran. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/-`, using the existing hosted Compiler workflow's temporary `CustomBeforeMicrosoftCommonTargets` short-output layout: 18 baseline and 412 feature cases passed and the unchanged report guard accepted the 508,867-byte feature TRX. No old feature test or guard was modified.

## Scoped slice: directly awaited actor-helper Invoke

Base `348eb4943959aa3c4c4327e69dedc00b33cf56a8` forwards the scoped
dispatcher through ordinary async relays, but still rejects an actor's own async
helper that directly invokes a target. Allow only a resource-free Handle whose
whole body directly awaits one same-actor async helper with its single input
forwarded unchanged, and a helper whose whole body directly awaits a targeted
Invoke with its single parameter unchanged. Preserve the dispatcher fixed point,
internal actor body visibility, exact route and result, and current lifetime
checks. Reject unused helpers containing Invoke, dependencies, live resources,
locals, indirect calls, lambdas, altered input and receipt forwarding.

Change actor binding and resolved dispatcher-call validation in
`src/DSharp.Compiler/Compiler.cs`, add a new generated-host feature test, and
update status and this plan. AC1/AC3 and scoped isolation: execute two concurrent
recording hosts, verify exact route and message identity, independent pending
results and fault identity, plus CLI check/compile. Reject unsupported helper
shapes, direct construction/capture and resource crossings without changing old
tests. Prerequisites #9, #13, #14, #51, #267, #279 and #393 are merged. Run
focused tests, bootstrap, full verifier and compiler in a fresh short snapshot,
retaining verification guards. #241 remains open for general actor helpers,
closures, receipts, unrestricted bodies and production dispatch.


### Executed checks for this slice

- `ActorHelperInvokeTests` passed generated-host and CLI checks. Seven focused new/prior actor, Invoke, pure-local and resource-boundary tests passed together; existing feature tests were unchanged.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/@`: documentation passed (138 files, 311 links) and automation passed (57); the pinned MCR SDK image pull returned `Forbidden` before the offline compiler container ran. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/@`: all 18 baseline and 411 feature cases passed, but the unchanged 512,000-byte guard rejected the 512,678-byte feature TRX. Repeated the full command in fresh `/tmp/~` using exactly the existing hosted Compiler workflow's temporary `CustomBeforeMicrosoftCommonTargets` short-output layout: 18 baseline and 411 feature cases passed and the unchanged guard accepted the 507,746-byte feature TRX. No old feature test or guard was modified.

## Scoped slice: actor Handle forwarding through ordinary async functions

Base `447b4628dc230c951badc07bb230d93c1a026c15` threads the scoped
`IActorDispatcher` through ordinary directly awaited async Invoke chains, and
supports a resource-free actor Handle that directly invokes a target, but rejects
an actor that directly awaits an existing ordinary async Invoke chain. Permit
only a resource-free Handle whose entire body directly awaits a value-returning
ordinary async function with its single input forwarded unchanged. Require the
resolved call to be directly awaited outside a lambda and preserve the existing
fixed-point dispatcher propagation and resource ownership checks. Continue to
reject actor dependencies, owned scopes, expression transformations, actor helpers,
closures, unawaited/indirect calls and opaque receipt forwarding in this slice.

Change resolved dispatcher-call validation, add a generated-host feature test,
and update status and this plan. AC1/AC3 and scoped isolation: interleave two
host dispatchers through a Handle -> ordinary async function -> target chain,
verify route, exact message and independent pending values/faults; reject active
resource scopes, dependencies, non-input arguments, non-direct awaits and
captures. Preserve all previous actor feature tests and rejection diagnostics.
Prerequisites #9, #13, #14, #51, #267, #269, #275, #279 and #392 are merged.
Run focused tests, bootstrap, full verifier and compiler in a fresh short
snapshot with unchanged guards. #241 remains open for actor helpers, closures,
general actor bodies, receipts and production dispatch.


### Executed checks for this slice

- Focused `ActorInvokeRelayTests` passed after rebuilding the solution so the CLI used the updated compiler. The generated program interleaves two independent hosts through a two-function async chain, verifies exact routing and input identity, preserves pending values and fault identity, and exercises CLI check/compile. Four focused current/prior actor, Invoke and resource-boundary tests passed together; negative cases preserve dependency, live-resource, non-input, statement and capture rejection.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/_`: documentation passed (138 files, 311 links) and automation passed (57); the pinned MCR SDK image pull returned `Forbidden` before the offline compiler container ran. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/_`: passed 18 baseline and 410 feature tests; unchanged report validation accepted the 511,572-byte feature TRX. No old feature test or guard was modified.

## Scoped slice: pure union message construction

Base `e4d9f51e409399c4cf0d820859a1da5160bd47bc` allows immutable record,
boolean and conditional actor-message transformations, but rejects construction
of declared union alternatives even when every payload is pure. Support only
bound constructors of declared data unions whose payloads recursively satisfy
the existing pure-data predicate. Keep calls, resource scopes, actor helpers,
mutable or effectful payloads, and unsupported body shapes rejected. Preserve
typed target resolution, single evaluation and application-scoped dispatcher.

Change the compiler purity whitelist, add a new generated-host execution test,
and update status and this plan. AC1/AC3: send distinct tagged union alternatives
and payloads from independently scoped recording hosts, observing exact route,
message values and returned results. Reject effectful payload expressions,
wrong target/input, and an active resource scope, preserving existing tests.
Prerequisites #9, #13, #14, #51, #267, #279, #283, #284, #390 and #391 are
merged. Run focused tests, bootstrap, full verifier and compiler in a fresh short
snapshot with unchanged guards. #241 remains open: actor helpers, closures,
general bodies and production dispatch are outside this bounded slice.


### Executed checks for this slice

- The focused `ActorUnionMessageTests` test passed; five focused current/prior actor tests passed together. Generated C# sends distinct union cases and payloads through two independent recording hosts and rejects effectful payloads, including nested conditional and short-circuit expressions. Existing target, input and resource-boundary tests remain unchanged.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/10`: documentation passed (138 files, 311 links) and automation passed (57); the pinned MCR SDK image pull returned `Forbidden` before the offline compiler container ran. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/10`: passed 18 baseline and 409 feature tests; unchanged report validation accepted the 511,272-byte feature TRX. No old feature test or guard was modified.

## Scoped slice: pure conditional actor messages

Base `e11b466943de449888223e78c569b48edd233f61` supports pure boolean
message transformations but rejects a pure conditional expression in an
otherwise supported resource-free Handle that directly awaits targeted Invoke.
Allow a bound `if` only when its condition and both branch results satisfy
the existing pure-data predicate, and both branch blocks have no statements or
locals and complete normally. Keep calls, returns, resource scopes, nested
statements and unsupported body shapes rejected, even in an unreachable-looking
branch. Preserve evaluation, scoped routing and existing statement rejection.

Change the compiler whitelist, add one new generated-host feature test, and
update implementation status and this plan. AC1/AC3: execute true and false
inputs with two independent scoped recording dispatchers, conditional message
construction and branch selection; retain wrong-target/type, resource and
effectful-operand rejections and add tests for effectful condition and either
branch, including syntactically unreachable expressions. Prerequisites #9, #13,
#14, #51, #267, #279, #283, #284 and #390 are merged. Check focused features,
bootstrap, full verifier and compiler in fresh short snapshots, preserving all
existing tests and report guards. #241 remains open; general actor bodies,
helpers, closures, side effects and production dispatch remain outside scope.


### Executed checks for this slice

- Focused `dotnet test tests/DSharp.Compiler.Tests --configuration Release -p:DSharpTestGroup=Features --filter FullyQualifiedName~ActorConditionalMessageTests`: passed (1); four focused current/prior actor message and pure-local tests passed together. The new test runs generated code through independently scoped hosts for both conditional branches and rejects calls in the condition or either branch, including an unreachable-looking branch, and branch-local statements.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/9`: documentation passed (138 files, 311 links) and automation passed (57); the pinned MCR SDK image pull returned `Forbidden` before the offline compiler container ran. Hosted exact-head isolated checks remain required.
- `bash scripts/verify-compiler.sh` in fresh `/tmp/9`: passed 18 baseline and 408 feature tests; unchanged report validation accepted the 509,261-byte feature TRX. No old feature test or guard was modified.

## Scoped slice: pure boolean message expressions

Base `c0a8007b75284fbc2c751a96b417b485c4c2b009` accepts input-derived
immutable locals and record construction in a resource-free actor Handle ending
in a direct targeted Invoke, but rejects boolean `!`, `&&` and `||` even when
their operands are already proven pure immutable data. Permit only those bound,
type-checked logical operators recursively under the existing pure-data check.
Keep calls, arithmetic, resources, lambdas, actor helpers and unsupported body
forms rejected, including effectful expressions behind short-circuit operands.
Preserve scoped dispatcher routing, evaluation and short-circuit semantics.

Change `src/DSharp.Compiler/Compiler.cs`, add a new `tests/features/` execution
test, update implementation status and this plan. Exercise generated C# against
two recording hosts with true/false inputs, derived locals and nested logical
message fields; assert correct target, one dispatch and independent results.
Reject effectful operands, numeric operators and resource scopes (AC1/AC3 and
scope isolation), including unreachable-looking effectful operands. Merged #9,
#13, #14, #51, #267, #279, #283 and #284 provide prerequisites. Run focused
tests, bootstrap, full verifier, compiler and runtime regression in fresh short
snapshots with unchanged guards; record results. Keep #241 open: broader actor
bodies, helpers, closures and production dispatch remain outside this slice.

### Executed checks for this slice

- Focused `dotnet test tests/DSharp.Compiler.Tests --configuration Release -p:DSharpTestGroup=Features --filter FullyQualifiedName~ActorBooleanMessageTests`: passed (1). It executes generated code with two independent scoped hosts and rejects calls inside both short-circuit operands and unsupported numeric expressions. Existing actor resource-scope rejection coverage remains unchanged.
- `bash .github/ai/bootstrap.sh`: passed. `bash .github/ai/verify.sh /tmp/8`: documentation passed (138 files, 311 links) and automation passed (57); the pinned SDK image pull returned `Forbidden` before offline compiler container execution.
- `bash scripts/verify-compiler.sh` in fresh snapshot `/tmp/8`: passed 18 baseline and 407 feature tests; unchanged report validation accepted the 508,050-byte feature TRX.
- `bash scripts/verify-runtime.sh` in the same fresh snapshot: all 2 baseline and 386 feature cases passed, but unchanged report validation rejected the 512,549-byte feature TRX as oversized. This reproduces the previously recorded local short-snapshot limitation; hosted trusted isolated verification remains required before merge. No test or guard was relaxed.

Issue: https://github.com/gajo357/dsharplang/issues/241
Base: `00a87107e66b4775213f2383398592a549f8546d` (`origin/main`).

## This slice and dependency reconciliation

This is a planning slice. It does not implement the three operations or close
#241. The #52 parent remains open until its own codec and dispatcher integration
criteria are proven. The handoff #239, decisions #13/#14, runtime setup #9,
checked actors #51 and trigger children #256/#258/#260/#262/#264 are merged.
The #52 plan identifies #241 as independent of the remaining #52 work and as
the owner of its targeted operation evidence. #53 and #54 remain downstream.

The #241 issue says to use the approved runtime interface from #9. The merged
`issue-9-plan.md` explicitly chose **no public runtime protocol**, and
`src/DSharp.Runtime/RuntimeAssembly.cs` is only an internal marker. It provides
neither a dispatcher nor receipts, and generated projects currently do not
reference that assembly. Treat #9 as enabling the runtime project and verifier,
not as evidence that an ABI exists. DEC-03 sets the operation semantics while
leaving receipt, fault and lookup spelling illustrative. #61, #57 and #69 own
durable acceptance, final waits and publication, respectively; a recording
dispatcher proves compiler lowering, not any of those runtime properties.

## Required contract

- A targeted Invoke and targeted Dispatch resolve the same explicit public
  actor identity and check their single argument against that actor's resolved
  Handle input. One await of Invoke yields the exact Handle result, including
  Unit and a business `Result.Error` unchanged. One await of targeted Dispatch
  yields an invocation-acceptance receipt, not the result.
- Untargeted Dispatch derives a message contract from its argument and yields a
  publication-acceptance receipt, regardless of whether zero, one or several
  subscribers exist. It must never infer a target. No registration creates an
  implicit subscription. Argument evaluation occurs once before submission.
- Reject invalid targets, incompatible or ambiguous message identities,
  targetless Invoke, discarded/unobserved awaitables and existing direct actor
  construction, injection, Handle calls and method groups. Preserve current
  async, resource-lifetime and lexical/name-resolution rules. Trigger bindings
  do not change whether an actor can be explicitly targeted.
- Both operations use the application and invocation's scoped dispatcher;
  neither may use a mutable process-global instance, reflectively invoke
  Handle, construct an actor or bypass the public route for a co-located actor.
  Faults and uncertain acceptance are not converted to business errors.

## Proposed integration boundary and implementation order

1. First implement a bounded typed compiler/runtime seam within #241's own
   scoped child, adding only the necessary runtime source and new runtime
   feature tests under the paths enabled by #9. Define typed route descriptors
   carrying a host-scoped public target identity with input/result type parameters;
   both targeted operations consume the same descriptor. The recording seam
   returns `Task<TResult>` for Invoke, distinct typed invocation and publication
   receipt awaitables for Dispatch, and receives the actual message exactly
   once. Publication uses a typed message contract without an actor target.
   Receipt values in a recording test are tokens only: no durability, public
   wire format, receipt lookup or production implementation is implied.
   Coordinate target/message identities with #54/#58 and #78 without claiming
   a cross-deployment durable identity or their runtime implementations.
2. Lower the three contextual forms using the resolved #51 actor model and
   existing Task/await machinery. Establish an explicit host-supplied scoped
   dispatcher at a generated entry boundary and thread it through all callable
   paths that can execute dispatch, including actor helpers, ordinary async
   functions and closures. Preserve separate application/invocation contexts
   across interleaved awaits and existing generated entry points. If a path
   cannot preserve the scope, reject that path explicitly until implemented;
   do not substitute a process-global value or silently capture another host.
   Generic descriptors must work with generated nominal types and Unit without
   caller-supplied result types, reflection, casts or fabricated actor objects.
   Define and test how contextual `Invoke` and `Dispatch` forms interact with
   ordinary functions of the same name; do not silently capture existing calls.
3. Implement the typed route and receipt seam with runtime feature tests in a
   bounded child, followed by its compiler binding and emission consumer in a
   separate child. Before starting either, search live issues and branches for
   an existing owner and document the concrete C# signatures, generated-project
   reference and host entry mechanism in its plan. Verify emitted type
   visibility, including generated Unit, and how D# recognizes distinct opaque
   receipts without exposing constructors or fixing a storage-ID format. Do not close #241
   until all criteria below and #101 checks 1 and 19 have executed evidence.
   #54 handles registration, #61/#69 actual acceptance and #57 public waits.

These are proposed integration constraints, not a claim of an already shipped
runtime API. They make the missing #9 interface an explicit implementation item
under #241 rather than a new requirement for user sign-off. Choose exact names
and visibility in the implementation plan after inspecting the generated
project boundary; preserve the typed and scoped properties above.

## Acceptance-to-test map for implementation

| Requirement | Evidence to add in new tests |
| --- | --- |
| Exact Invoke result | Execute generated C# with a recording dispatcher for value, Unit and business `Result.Error`; one await yields precisely each value and the same target route used by targeted Dispatch. |
| Both Dispatch forms | Targeted receipt and targetless publication receipt are distinct typed results; publication remains publication with zero, one and multiple simulated subscribers, without waiting for their results. |
| Correct typing and isolation | Wrong actor/message, targetless Invoke, ambiguity, unobserved awaits, actor construction/injection and direct Handle rejected with locations. Exercise single/multiple modules, typed Queue/Event/HTTP trigger actors and CLI check/compile. |
| Scoped evaluation | Record once-only argument evaluation and route identity; interleave separate host/invocation contexts across awaits, ordinary functions, helpers and supported closures. Observe no global leakage or direct actor invocation. |
| Runtime limits | New runtime feature tests cover the selected typed seam and test doubles. No assertion substitutes a recording receipt for real durable acceptance, subscriber isolation, waiting or fault recovery. |

## Files and verification for this planning slice

Only this plan is changed. Review it against #241, #52, #9, DEC-03, the actor
handoff, current compiler and runtime, and the live issue/PR states. Run
`bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and
`git diff --check`. Record results and any environmental limitation below.
Documentation checks do not establish runtime or compiler behavior.

## Results

- Bootstrap succeeded. Documentation validation passed (121 files and 308
  local links), and all 31 automation tests passed. The full local verifier
  could not pull the pinned MCR SDK image layers (`Forbidden`), so its isolated
  compiler and runtime stages need exact-head hosted evidence.
- The unchanged compiler verifier passed 18 baseline and 396 feature tests
  without skips, and the runtime verifier passed 2 baseline and 1 feature test.
  These ran from a byte-checked short source snapshot; the feature TRX was
  509,900 bytes, below the unchanged 512,000-byte guard. The final plan wording
  was updated after the snapshot; no compiler or runtime source changed.

## Scoped slice: pure int comparison messages

Base `d78b91230fe8c16df8fdce4af70ab13bac3f3d88`. #13, #14, #51 and #9 are merged and #241's scoped dispatcher seam already accepts pure boolean message construction. Its checker currently rejects even comparisons between already-proven pure `int` operands, preventing a directly awaiting actor from deriving a boolean message without a host call. Permit only the built-in `int` equality and ordered comparisons, with both operand trees recursively subject to the existing purity check. Preserve the established rejection of arithmetic, arbitrary calls, effects, resource capture, and active owned scopes; no other types, operations or dispatch forms are newly adopted.

Affected files are the purity checker in `src/DSharp.Compiler/Compiler.cs`, one new generated-host feature test, the implementation status, and this plan. AC-to-test mapping: execute each of the six comparisons in messages on independent dispatcher contexts, with true and false outcomes and pending/result checks; reject effectful call or arithmetic operands with existing diagnostics and keep the existing actor boolean rejection test unchanged. Run the focused regression, bootstrap, full Git-checkout verifier, guarded compiler/runtime/SQLite checks in a fresh short snapshot, documentation validation, and record results. This partial slice does not close #241 or implement admission/durability.

### Verification

- The focused generated-host test and the unchanged boolean-message and pure-local
  regression tests passed (3 tests). It checks all six comparisons for less/equal/
  greater inputs, two independently pending scoped dispatchers and exact results;
  five negatives retain rejection of effectful calls, arithmetic operands and an
  unsupported long comparison with `DS2047` at the expected path.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 links) and all 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before isolated compiler execution;
  this is not an isolated verification pass.
- A fresh short-snapshot compiler verifier passed 18 baseline and 439 feature
  tests across guarded 252/187 partitions (321,103/231,188-byte reports). Test-ID
  comparison against the source-equivalent prior snapshot found no missing IDs
  and exactly one added test. Runtime passed 2 baseline and 393 feature tests
  (508,080-byte feature report); SQLite passed 1 baseline and 56 feature tests.
  Candidate compiler and test files were byte-checked against that snapshot.
  Existing tests, report guards and trusted verification remain unchanged.

## Scoped slice: pure nullable int fallback messages

Base `d157383e1fb1fef872e99069fe841cf4da59813d`. Merged #241 slices already check pure actor messages; the adopted nullable fallback operator can read immutable actor input but is not accepted inside those message expressions. Allow `int? ?? int` only when both operand trees pass the existing recursive purity check. This permits nested fallbacks over pure data while leaving other nullable types, arbitrary calls, arithmetic, resource capture and live owned scopes outside this slice. No new public runtime or data representation is adopted; #241 remains open.

Modify only the actor pure-data checker in `src/DSharp.Compiler/Compiler.cs`, add a new generated-host feature test, and update this plan and implementation status. Acceptance evidence: invoke a typed target with present, zero, nested and absent optional values across independent pending host contexts and assert the exact message/results; separately reject effectful left or fallback expressions, arithmetic fallback and other nullable types. Preserve all existing tests and safety restrictions. Run focused new and existing actor regressions, bootstrap, full Git-checkout verifier, guarded compiler/runtime/SQLite in a fresh short snapshot, and documentation validation; record actual results and local isolation limits.

### Verification

- The generated-host fallback test and unchanged int-comparison, boolean-message
  and pure-local regression tests passed (4 tests). Four independently pending
  dispatchers cover present, zero, nested and absent inputs and exact results;
  four negative expressions retain `DS2047` at the expected path for effectful
  operands, arithmetic fallback and unsupported nullable long.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 links) and all 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before isolated compiler execution;
  this is not an isolated verification pass.
- A fresh short-snapshot compiler verifier passed 18 baseline and 440 feature
  tests across guarded 253/187 partitions (322,390/231,188-byte reports). Test-ID
  comparison against the source-equivalent prior snapshot found no missing IDs
  and exactly one added test. Runtime passed 2 baseline and 393 feature tests
  (508,080-byte feature report); SQLite passed 1 baseline and 56 feature tests.
  Candidate compiler and test files were byte-checked against that snapshot.
  Existing tests, report guards and trusted verification remain unchanged.

## Scoped slice: pure nullable text and boolean fallback

Base `974f62cf4e37ea09cf25c92843c224c0d9252965`. The merged #241 integer fallback slice proves recursively pure `int? ?? int` message construction. Ordinary nullable text and boolean fallback are also already adopted, but are rejected in that actor path. Extend only `string? ?? string` and `bool? ?? bool` while keeping both operands subject to the same recursive purity test. No resource, effectful call, arithmetic, other nullable type, runtime contract or durable behavior is added; #241 remains open.

Modify the actor pure-data checker in `src/DSharp.Compiler/Compiler.cs`, add a generated-host feature test and update this plan and the implementation status. Cover present, null, empty text and false values across separate pending dispatcher contexts, plus negative effectful fallback and unsupported long cases. Retain existing integer fallback and actor safety tests unchanged. Run focused regressions, bootstrap, the full Git-checkout verifier, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and documentation validation; record results and isolation limitations.

### Verification

- The generated-host value-fallback test and unchanged int-fallback,
  boolean-message and pure-local regression tests passed (4 tests). Four
  independently pending dispatchers distinguish null from empty text and false;
  four negative expressions retain `DS2047` at the expected path for effectful
  operands and unsupported nullable long.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 links) and all 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before isolated compiler execution;
  this is not an isolated verification pass.
- A fresh short-snapshot compiler verifier passed 18 baseline and 441 feature
  tests across guarded 254/187 partitions (323,680/231,188-byte reports). Test-ID
  comparison against the source-equivalent prior snapshot found no missing IDs
  and exactly one added test. Runtime passed 2 baseline and 393 feature tests
  (508,080-byte feature report); SQLite passed 1 baseline and 56 feature tests.
  Candidate compiler and test files were byte-checked against that snapshot.
  Existing tests, report guards and trusted verification remain unchanged.

## Scoped slice: nullable primitive message values

Base `71f6f10b2b191bb00d28aac5a9f956f88ff8e7f9`. #241's checked actor message construction can read nullable data, but its pure-data predicate currently rejects explicit null and implicit nullable lifts even for immutable `int?`, `bool?` and `string?` fields. Allow only typed null for these primitive nullable types, and their non-null lifts only when the underlying expression recursively passes the existing purity check. Keep other nullable types, effects, resources, unsupported arithmetic and active owned-scope boundaries unchanged. This is compiler message construction only, not a wire-format or runtime contract, and #241 remains open.

Modify the actor pure-data checker in `src/DSharp.Compiler/Compiler.cs`, add a new generated-host feature test and update this plan and implementation status. Acceptance evidence: execute explicit null, lifted zero/false/empty text and conditional nullable construction across isolated pending hosts and assert exact values; reject effectful lifted operands and a typed nullable-long null, preserving all existing actor tests. Run focused regressions, bootstrap, full Git-checkout verifier, guarded compiler/runtime/SQLite in a fresh short snapshot, and documentation validation; record actual results and local isolation limits.

### Verification

- The generated-host nullable-value test and unchanged int-fallback, text/bool
  fallback and pure-local regression tests passed (4 tests). Four independently
  pending dispatchers distinguish typed null from lifted zero, false and empty
  text through direct and conditional construction. Four negative expressions
  retain `DS2047` at the expected paths for effectful lifts and a typed
  nullable-long null. Non-null long literal behavior is not changed by this slice.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 links) and all 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before isolated compiler execution;
  this is not an isolated verification pass.
- A fresh short-snapshot compiler verifier passed 18 baseline and 442 feature
  tests across guarded 255/187 partitions (324,976/231,188-byte reports). Test-ID
  comparison against the source-equivalent prior snapshot found no missing IDs
  and exactly one added test. Runtime passed 2 baseline and 393 feature tests
  (508,080-byte feature report); SQLite passed 1 baseline and 56 feature tests.
  Candidate compiler and test files were byte-checked against that snapshot.
  Existing tests, report guards and trusted verification remain unchanged.

## Scoped slice: pure immutable list message construction

Base `8c7562c141e37824c37290e102c7b7a767718944`. #9/#13/#14/#51 and the immutable-list implementation #37 are merged. Actor messages can forward immutable list data, but their pure-data predicate rejects even literal lists of already-proven pure elements. Allow existing `List` literals only when their full type passes the existing immutable-data check and each element recursively passes the actor purity check. Nested and empty literals use the existing immutable list implementation. Effectful elements, arithmetic, capabilities, builders, task values and active owned scopes remain outside this slice. No codec, wire format or runtime contract is adopted; #241 remains open.

Modify the actor pure-data checker in `src/DSharp.Compiler/Compiler.cs`, add a generated-host feature test, and update this plan and implementation status. Acceptance evidence: execute a typed target with distinct nonempty, nested and empty list messages across independent pending dispatcher contexts and check exact element values; reject effectful and arithmetic elements, including nested lists. Preserve existing actor/resource tests unchanged. Run focused regressions, bootstrap, full Git-checkout verifier, guarded compiler/runtime/SQLite in a fresh short snapshot, and documentation validation; record actual results and local isolation limits.

### Verification

- The generated-host list-message test and unchanged nullable-value, union-message
  and pure-local regression tests passed (4 tests). Two independently pending
  hosts check exact nonempty, nested, nullable-element and empty lists and results.
  Five unsafe element expressions retain `DS2047` at the expected paths; a
  capability-list message declaration remains rejected.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 links) and all 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before isolated compiler execution;
  this is not an isolated verification pass.
- A fresh short-snapshot compiler verifier passed 18 baseline and 443 feature
  tests across guarded 256/187 partitions (326,188/231,188-byte reports). Test-ID
  comparison against the source-equivalent prior snapshot found no missing IDs
  and exactly one added test. Runtime passed 2 baseline and 393 feature tests
  (508,080-byte feature report); SQLite passed 1 baseline and 56 feature tests.
  Candidate compiler and test files were byte-checked against that snapshot.
  Existing tests, report guards and trusted verification remain unchanged.

## Scoped slice: pure immutable tuple message construction

Base `9cadba68547952deff9919b2c9170524100d42ae`. #9/#13/#14/#51 and immutable-tuple implementation #36 are merged. Actor messages can forward immutable tuple data but the pure-data predicate rejects tuple construction even when each element is already proven pure. Allow existing tuple literals only when their full type passes the existing immutable-data check and each element recursively passes actor purity. Composition with previously supported pure lists, nullable primitives and nested tuples remains data-only. Effects, arithmetic, capabilities, builders, task values and active owned scopes remain outside this slice. No codec, wire format or runtime contract is adopted; #241 remains open.

Modify the actor pure-data checker in `src/DSharp.Compiler/Compiler.cs`, add a generated-host feature test, and update this plan and implementation status. Acceptance evidence: execute typed messages with nested tuples, tuple/list composition and nullable elements across independent pending dispatcher contexts and check exact values; reject effectful and arithmetic elements, including nested tuples, and a capability-bearing tuple. Preserve existing actor/resource tests. Run focused regressions, bootstrap, full Git-checkout verifier, guarded compiler/runtime/SQLite in a fresh short snapshot, and documentation validation; record actual results and isolation limits.

### Verification

- The generated-host tuple-message test and unchanged list-message, nullable-value
  and pure-local regression tests passed (4 tests). Two independently pending
  hosts check exact nested tuples, tuple/list composition, nullable elements and
  results. Four unsafe element expressions retain `DS2047` at expected paths;
  a capability-bearing tuple message declaration remains rejected.
- Bootstrap passed. The full Git-checkout verifier passed documentation (172
  files/404 links) and all 77 automation tests. Locked restore passed, but the
  pinned MCR image pull returned `Forbidden` before isolated compiler execution;
  this is not an isolated verification pass.
- A fresh short-snapshot compiler verifier passed 18 baseline and 444 feature
  tests across guarded 257/187 partitions (327,406/231,188-byte reports). Test-ID
  comparison against the source-equivalent prior snapshot found no missing IDs
  and exactly one added test. Runtime passed 2 baseline and 393 feature tests
  (508,080-byte feature report); SQLite passed 1 baseline and 56 feature tests.
  Candidate compiler and test files were byte-checked against that snapshot.
  Existing tests, report guards and trusted verification remain unchanged.
## Scoped slice: pure tuple destructuring before actor Invoke

Base `2c328e28c1bd8257b4ea3d945f5c364ff5e1519b`. Immutable tuple construction is now supported for actor messages, but a resource-free `Handle` cannot destructure a pure tuple into local names before its directly awaited `Invoke`. Permit the existing tuple binding syntax only when the complete bound initializer and each projected local are proven immutable data. Reuse the binder's existing once-evaluated hidden temporary; reject arbitrary effectful initializers, arithmetic, capabilities, unsupported statements and live owned scopes; retain the existing completed owned-resource read checks. This adds no actor runtime or wire contract and does not complete #241.

Update the actor syntax gate and recursive pure-data validation in `src/DSharp.Compiler/Compiler.cs`, add one separate generated-host feature test, and record the precisely tested status here and in `docs/features/DSharp_Implementation_Status.md`. Exercise flat and nested destructuring, exact projected messages and independent pending dispatcher contexts; reject effectful and arithmetic initializers and unsafe nested elements. Preserve existing tests and checks. Run focused actor regressions, bootstrap and the full checkout verifier, plus guarded compiler, runtime and SQLite checks in a fresh short snapshot. Record actual results and isolation limitations.

Actual verification:
- The new generated-host test and three unchanged tuple, list and pure-local actor regressions passed (4). The new test checks flat and nested projected values across independently pending hosts and rejects effectful, arithmetic and nested effectful initializers.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- In a fresh short snapshot matching the compiler and new feature-test bytes, guarded compiler reports independently validated 18 baseline and 445 feature tests (258/187 partitions, 329173/231562 bytes). Comparing test IDs with the previous 444-test snapshot found zero missing and one added. The original retry's command stream disconnected, so its shell exit is unavailable; the saved reports were independently validated with the unchanged validators. An earlier restore attempt encountered a read-only NuGet HTTP cache; the retry used a temporary writable cache.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features, 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). No report guard or existing test changed.
## Scoped slice: pure immutable Map and Set factories in actor messages

Base `2517ce59643b6d63f3632c8f75f668128e219c53`. Merged #38 supplies immutable Map and Set values and their existing `Map.empty`, `Set.empty`, and `Set.from` factories, but the actor pure-data gate rejects those factory expressions even when their contents are already pure. Permit only these bound factories for immutable data types, recursively checking all arguments. Preserve the existing exclusions for effectful or arithmetic inputs, arbitrary calls, map/set operations and active owned scopes. The slice adds no wire, transport or durability contract and does not complete #241.

Modify the pure-data predicate in `src/DSharp.Compiler/Compiler.cs`; add a separate generated-host feature test and update this plan and `docs/features/DSharp_Implementation_Status.md`. Verify empty maps and sets and nonempty sets from pure actor data across independent pending dispatcher contexts; reject effectful and arithmetic inputs, unsupported operations and capability-bearing collections. Preserve existing tests and guards. Run focused regressions, bootstrap, full checkout verifier, and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits.

Actual verification:
- The new generated-host test and three unchanged tuple, destructuring and list actor regressions passed (4). The new test checks empty Map and Set values, a deduplicated Set.from result, exact values and separate pending hosts; it rejects effectful/arithmetic inputs, a chained operation and a capability-bearing collection.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching the compiler and new test bytes passed `scripts/verify-compiler.sh`: 18 baseline and 446 feature tests (259/187 identity-checked partitions; 330402/231562-byte reports). Comparing IDs with the prior 445-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: pure scalar interpolation in actor messages

Base `6cc5d7b931a5fc6cde0796ced4e822e8f8f76bc1`. Existing scalar string interpolation supports non-nullable scalar holes, but the actor pure-data gate rejects even interpolation whose holes are already proven pure. Permit the existing bound interpolation only if every hole recursively passes that gate; text segments are data. Retain rejection of effectful and arithmetic holes, unsupported nullable/composite rendering, arbitrary calls and active owned scopes. The slice changes no formatting, transport or durability contract and does not complete #241 or #50.

Update only the actor pure-data predicate in `src/DSharp.Compiler/Compiler.cs`, add a separate generated-host feature test, and update this plan and the implementation status. Verify literal, scalar and nested pure interpolation values across independent pending dispatcher contexts; reject effectful and arithmetic holes, including nested cases, while preserving all existing tests and guards. Run focused actor regressions, bootstrap, full checkout verifier, and guarded compiler/runtime/SQLite checks in a fresh short snapshot; record actual results and isolation limits.

Actual verification:
- The generated-host interpolation test and three unchanged Map/Set, tuple-destructuring and tuple-message regressions passed (4). The new test checks literal, Unicode and nested scalar interpolation across independent pending hosts; effectful, arithmetic, nested effectful and nullable holes remain rejected.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching the compiler and new test bytes passed `scripts/verify-compiler.sh`: 18 baseline and 447 feature tests (260/187 identity-checked partitions; 331631/231562-byte reports). Comparing test IDs with the prior 446-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: pure pattern matching in actor messages

Base `9365155645c73574543056eb7d833ae2526fb7c1`. Existing exhaustive pattern matching and guards can select immutable data, but the actor pure-data gate rejects matches in directly awaited Invoke messages. Permit the existing bound match only when its scrutinee and result are immutable data, its patterns introduce only data bindings scoped to their arms, and every guard and arm value recursively passes the existing purity check. Keep arbitrary calls, effectful or arithmetic expressions, unsupported statements and active owned scopes excluded. This adds no pattern syntax, transport or durability contract and does not complete #241.

Update the actor pure-data predicate in `src/DSharp.Compiler/Compiler.cs`, add a separate generated-host feature test, and update this plan and the implementation status. Verify union payload binding, guarded and fallback arms and independent pending dispatcher contexts; reject effectful scrutinees, guards and arm values, arithmetic expressions and unsafe nested cases. Preserve existing tests and guards. Run focused actor regressions, bootstrap, the full checkout verifier, and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits.

Actual verification:
- The generated-host match test and three unchanged interpolation, conditional and union actor regressions passed (4). The new test checks union and nullable bindings, guards, fallback and nested matches across independent pending hosts; effectful scrutinees, guards, arms, nested effects and arithmetic remain rejected.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching compiler and new test bytes passed `scripts/verify-compiler.sh`: 18 baseline and 448 feature tests (261/187 identity-checked partitions; 332851/231562-byte reports). Comparing test IDs with the prior 447-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: pure immutable record updates in actor messages

Base `eda185be6564b40fd6cb922654dd74de92d5a028`. Merged #25 provides immutable record copy updates, but the actor pure-data gate rejects a copy update even when its receiver and replacement fields are already proven pure. Permit the existing bound update only for an immutable data record and only if its receiver and all replacement values recursively pass actor purity. Preserve the existing rejection of effectful receivers or fields, arithmetic, capabilities, arbitrary calls and active owned scopes. This introduces no record syntax, transport or durability contract and does not complete #241.

Update the actor pure-data predicate in `src/DSharp.Compiler/Compiler.cs`, add a separate generated-host feature test, and update this plan and the implementation status. Execute nested updates and check both original and edited values across independent pending dispatcher contexts; reject effectful receivers and fields, arithmetic and nested effectful updates. Preserve existing tests and guards. Run focused actor regressions, bootstrap, full checkout verifier, and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits.

Actual verification:
- The generated-host record-update test and three unchanged match, interpolation and tuple actor regressions passed (4). The new test checks nested copies and unchanged originals across independent pending hosts; effectful receivers and fields, nested effects and arithmetic remain rejected.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching compiler and new test bytes passed `scripts/verify-compiler.sh`: 18 baseline and 449 feature tests (262/187 identity-checked partitions; 334071/231562-byte reports). Comparing test IDs with the prior 448-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: pure conditional record fields in actor messages

Base `aea88d5fe9484601b6615eec1d8af1d4f041974d`. Merged #29 supports conditional record field access, but the actor pure-data gate rejects it even when the nullable receiver is already immutable data. Permit the existing bound conditional field access only for a data-record receiver and data result when the receiver recursively passes actor purity. Retain rejection of effectful receivers and fallbacks, conditional calls, unsupported expressions and active owned scopes. This introduces no nullable syntax, transport or durability contract and does not complete #241.

Update the actor pure-data predicate in `src/DSharp.Compiler/Compiler.cs`, add a separate generated-host feature test, and update this plan and implementation status. Verify present and null receivers, exact nullable fields and fallback values across independently pending dispatcher contexts; reject effectful receivers, conditions and fallbacks. Preserve existing tests and guards. Run focused actor regressions, bootstrap, full checkout verifier, and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits.

Actual verification:
- The generated-host conditional-field test and three unchanged record-update, match and nullable-fallback actor regressions passed (4). The new test checks present and null receivers, exact nullable fields and fallback values across independent pending hosts; effectful receivers, conditions and fallbacks remain rejected.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching compiler and new test bytes passed `scripts/verify-compiler.sh`: 18 baseline and 450 feature tests (263/187 identity-checked partitions; 335315/231562-byte reports). Comparing test IDs with the prior 449-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: pure data equality in actor messages

Base `8a33a424efd4526a5b8b7b1d7d04fb9452a0166a`. Existing equality handles scalar and structural immutable data, but the actor pure-data gate accepts only `int` equality. Permit the existing `==` and `!=` operations when their complete operand type is data and both operands recursively pass actor purity. Preserve the existing restrictions on effectful or arithmetic operands, ordered comparisons outside the supported `int` case, capabilities, arbitrary calls and active owned scopes. This changes no equality, transport or durability contract and does not complete #241.

Update the actor pure-data predicate in `src/DSharp.Compiler/Compiler.cs`, add a separate generated-host feature test, and update this plan and implementation status. Verify equal and unequal scalar, nullable and structural data across independently pending dispatcher contexts; reject effectful and arithmetic operands and unsafe nested values. Preserve existing tests and guards. Run focused actor regressions, bootstrap, full checkout verifier, and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits.

Actual verification:
- The generated-host equality test and four unchanged integer-comparison, boolean, record-update and conditional-field actor regressions passed (5). The new test checks scalar, nullable, record, tuple and list equality across independently pending hosts; effectful and arithmetic operands and nested effects remain rejected.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching compiler and new test bytes passed `scripts/verify-compiler.sh` with exit 0: 18 baseline and 451 feature tests (264/187 identity-checked partitions; 336538/231562-byte reports). Comparing test IDs with the prior 450-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: pure nullable record fallback in actor messages

Base `118f32090603302cbfe7c351b87df5c4766b7d24`. Existing nullable operators support immutable record fallback, but the actor pure-data gate rejects it in a directly awaited Invoke. Permit the existing coalesce operation only when its contained type is a declared immutable data record and both operands recursively pass actor purity. Keep effectful receivers or fallbacks, capabilities, arithmetic, unsupported nullable scalar types and active owned scopes rejected. This changes no nullable, transport or durability contract and does not complete #241.

Update the actor pure-data predicate in `src/DSharp.Compiler/Compiler.cs`, add a separate generated-host feature test, and update this plan and implementation status. Verify present and absent records, nested fallback and source-value preservation across independently pending dispatcher contexts; reject effectful and unsafe nested operands. Preserve all existing tests and guards. Run focused regressions, bootstrap, full checkout verifier and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits. Prerequisites #9, #13, #14, #25, #29 and #51 are closed.
Actual verification:
- The generated-host record-fallback test and three unchanged conditional-field and nullable-fallback actor regressions passed (4). The new test checks present and null records, nested fallback, names and original values across independent pending hosts; effectful and arithmetic operands remain rejected.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching compiler and new test bytes passed `scripts/verify-compiler.sh` with exit 0: 18 baseline and 452 feature tests (265/187 identity-checked partitions; 337773/231562-byte reports). Comparing test IDs with the prior 451-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Existing tests and guards remain unchanged.
## Scoped slice: dispatcher rejection diagnostics in CLI paths

Base `027e3c1a26ad4854efe66f48975c29628e20d96a`. #241 explicitly requires statically invalid actor targets, wrong messages, targetless Invoke and discarded dispatcher awaitables to be rejected, with normal CLI check/compile coverage. Existing feature tests exercise these rejections through the compiler API and happy-path CLI calls, but the exact API-to-CLI failure parity for this dispatcher matrix is not yet covered. Add a separate feature regression that invokes both CLI paths for these existing diagnostics, checking exact code, location, message, exit status and no generated output. Preserve the existing tests and compiler behavior; do not claim #241 completion or runtime delivery semantics.

Add `tests/features/ActorDispatcherCliDiagnosticsTests.cs`, update this plan and implementation-status evidence. Cover missing targeted Invoke actor, incompatible message, targetless Invoke and unawaited targeted Dispatch, plus an accepted dispatcher check/compile control. The already merged #9/#13/#14/#51 contracts provide this scoped compiler seam. Run focused regressions, bootstrap, full checkout verifier and guarded compiler, runtime and SQLite checks in a fresh short snapshot. Record actual results and isolation limits; do not change verifier guards, old tests, syntax or public contracts.
Actual verification:
- The new dispatcher CLI parity test and the unchanged actor-diagnostic parity test passed (2) against a freshly built CLI. Four invalid cases matched the API's exact code, span and message in `check` and `compile`, returned failure and created no output directory. A valid Invoke passed both CLI paths with the pinned runtime ABI.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching the new test bytes passed `scripts/verify-compiler.sh` with exit 0: 18 baseline and 453 feature tests (266/187 identity-checked partitions; 339017/231562-byte reports). Comparing test IDs with the prior 452-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Compiler behavior, existing tests and guards remain unchanged.
## Scoped slice: actor bypass rejection diagnostics in CLI paths

Base `082ef9a1ce7e1ea534bf7fc8183acd8a6d775c7e`. #241 explicitly requires direct cross-actor `Handle` calls, actor construction and injection to be rejected. Existing compiler API tests exercise those safety restrictions; the exact normal CLI check/compile diagnostics and no-output behavior have not been verified for these cases. Add a separate feature regression comparing the existing compiler API with both CLI paths for actor construction, actor injection, direct cross-actor `Handle` and direct self-`Handle` calls. Preserve compiler behavior and all existing tests; this does not close #241 or claim runtime delivery semantics.

Add `tests/features/ActorBypassCliDiagnosticsTests.cs`, update this plan and implementation-status evidence. Assert exact diagnostic code, source span and message, failure status and no output directory, plus a valid actor check/compile control. Closed #9/#13/#14/#51 provide the scoped compiler seam. Run focused regressions, bootstrap, full checkout verifier, and guarded compiler, runtime and SQLite checks in a fresh short snapshot; record actual results and isolation limits. No verifier guard, public contract or existing test changes.
Actual verification:
- The new actor-bypass CLI parity test and five unchanged dispatcher/actor-contract tests passed (6) against a freshly built CLI. Four invalid cases matched the API's exact code, span and message in `check` and `compile`, returned failure and created no output directory. A valid Invoke passed both CLI paths with the pinned runtime ABI.
- `bash .github/ai/bootstrap.sh` passed. Full checkout `bash .github/ai/verify.sh` passed documentation (172 files / 404 links) and automation (77 tests), then stopped before isolated execution because the pinned MCR image pull returned `Forbidden`.
- A fresh short snapshot matching the new test bytes passed `scripts/verify-compiler.sh` with exit 0: 18 baseline and 454 feature tests (267/187 identity-checked partitions; 340252/231562-byte reports). Comparing test IDs with the prior 453-test snapshot found zero missing and one added.
- The same snapshot passed `scripts/verify-runtime.sh` (2 baseline / 393 features; 508866-byte feature report) and `scripts/verify-sqlite.sh` (1 baseline / 56 features). Compiler behavior, existing tests and guards remain unchanged.

## Nullable union fallback slice

Base `ad94f542d5f2eaa4d229134d54d68431857c2475`. Extend the existing pure actor-message fallback seam to the already-supported nullable declared immutable union values; do not expand effects, capability capture, syntax, dispatch contracts or runtime behavior. The reviewed #9/#13/#14/#26/#29/#51 prerequisites remain merged. Keep #241 open and all existing tests and trusted verification unchanged.

Change `src/DSharp.Compiler/Compiler.cs` to recognize a nullable union coalesce only when its contained union is immutable data and both recursively checked operands are pure. Add `tests/features/ActorPureUnionFallbackTests.cs` with actual generated-host present/null/nested cases across independent dispatcher hosts, preserving the selected union and original nullable value. Reject effectful receiver, effectful fallback, nested effect, and arithmetic inside a union case. Update `docs/features/DSharp_Implementation_Status.md` only with the precisely tested seam.

Run the focused generated-host test, bootstrap, full checkout verifier, and guarded compiler check on a fresh short candidate snapshot; record results, test identities and any isolated image limitation. Hosted exact-head required checks and real failure/clean proofs remain required before merge. No public contracts, dependencies, verifier, existing test or durability claims change.

### Nullable union fallback evidence

- The focused `ActorPureUnionFallbackTests` generated and executed two independent dispatcher hosts with present, null and nested fallbacks; it preserved the original nullable union and rejected effectful receivers, fallback calls, nested effects and arithmetic payloads. The managed-network retry was needed because the test runner's local listener was denied in the default sandbox.
- Bootstrap passed. Full checkout verification passed documentation 184/431 and automation 121/121 before the previously known pinned MCR image pull returned `Forbidden`, preventing local isolated compiler execution. Exact-head hosted checks and trusted failure/clean pilots remain required.
- `bash scripts/verify-compiler.sh` exited 0 in fresh short candidate snapshot `/tmp/u241.cXV`: baseline 18/18 and 455/455 features in guarded 268/187 partitions, no skips. All 454 prior feature result identities were preserved and one new result was added; the feature reports measured 342017 and 231936 bytes. No existing test, dependency, trusted verifier or runtime protocol changed.
