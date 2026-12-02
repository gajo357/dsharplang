# Issue 42: Task-valued collection boundary proposal

## Plan before drafting

Base `d84b16ccac1a2f24e7f769f4afa389544725ec72`. [#42](https://github.com/gajo357/dsharplang/issues/42) AC3 conditionally asks ordinary map to return tasks where types permit, without implicit await or a parallel-map API. Its merged plan records that current immutable collections reject `Task<T>` and requires a separately approved execution-collection boundary before claiming map-of-tasks. Draft a reviewable alternatives document in `issue-42-task-collection-proposal.md`, not a new language rule or implementation. #42 stays open.

1. Compare the existing async-lambda, Task, immutable-data and resource-capture boundaries with DEC-01 and the syntax reference. Explain the exact acceptance gap and alternatives, including preserving rejection, scoped task-bearing values, and a separate execution collection. Do not claim an alternative satisfies ordinary `List.map` unless it actually does.
2. Provide a bounded candidate and explicit open choices on eager callback invocation, task observation, faults/cancellation, ownership/escape, ordering, resource lifetimes, host boundaries and non-durable data. Distinguish already-adopted behavior from proposals; do not assume leaving a lexical scope stops an asynchronous operation.
3. Map the acceptance and safety questions to future generated-code, diagnostics and controlled suspension/fault tests. Preserve all existing rejection tests, compiler behavior, dependencies and trusted verification. No change to #130 Result storage, production runtime, implicit awaiting or parallel scheduling is authorized.
4. Run bootstrap and the full verifier in the Git checkout, guarded compiler/runtime/SQLite checks in a fresh short snapshot, and an exact-base isolated compiler attempt. Record actual evidence and limits; publish one draft without issue-closing keywords.

## Verification

- `bash .github/ai/bootstrap.sh` passed. `bash .github/ai/verify.sh` in the
  Git checkout passed documentation (159 files, 353 local links) and all 77
  automation tests. Locked restore passed, but the pinned MCR image pull returned
  `Forbidden` before isolated compiler execution. This is not an isolation pass.
- In a fresh short snapshot, `bash scripts/verify-runtime.sh` passed 2 baseline
  and 393 feature tests (505,722-byte feature report), and
  `bash scripts/verify-sqlite.sh` passed 1 baseline and 56 feature tests.
  `bash scripts/verify-compiler.sh` passed 18 baseline and 432 feature tests in
  identity-checked 246/186 partitions (312,157 and 228,857-byte reports).
  Existing tests, per-report limits and trusted verifier were unchanged.
- The exact-base `node .github/ai/verify-compiler.mjs /tmp/kl4
  /tmp/dsharp437-isolated-reports` attempt at
  `d84b16ccac1a2f24e7f769f4afa389544725ec72` restored, but the pinned MCR pull
  returned `Forbidden` before the container ran. Hosted exact-head isolation
  remains required. This proposal is not evidence of implemented task storage.

# Issue 42: Async lambdas

## Scoped resource-capture acceptance evidence, before changes

Base: `b2040ac1030ab594e00b695d70b20e0d42f1f9ea`. #42 AC2 requires
async lambdas to retain resource-capture restrictions. Existing async-lambda
coverage rejects mutable-builder captures, and existing resource tests reject a
synchronous closure capturing a handle, but neither directly exercises an
async closure retaining a scoped resource. Add one separate compiler feature
test without changing existing tests or compiler behavior.

Check escaping, immediately invoked and nested async capture attempts with
source diagnostics. As a positive control, execute generated D# that reads an
immutable value while a resource is live, returns an async closure over only
that value, then resumes it after the resource has been released; observe the
release and suspension through a controlled test host. This distinguishes safe
data capture from a resource capability escaping its scope. Update this plan
and implementation status only with demonstrated behavior. #41 and #34 are
closed; #42 stays open for its separately documented task-valued collection
boundary. No language rule, public API, dependency or old test is changed.

Run focused generated-code/diagnostic tests, bootstrap, full verifier, guarded
compiler and applicable runtime checks, and attempt exact-base isolated compiler
verification. Record actual results and publish one partial draft.

### Resource-capture verification

- The focused async-lambda, scoped-resource and new acceptance tests passed
  (three tests). The new case rejects direct escaping, immediately invoked and
  nested async resource captures, with source paths; generated C# proves an
  immutable value read before cleanup survives a later suspended async closure,
  and observes release exactly once before the closure runs.
- Bootstrap, documentation checks (139 files, 318 links) and all 77 automation
  tests passed. Standalone runtime passed 2 baseline and 393 feature tests with
  its unchanged report guard (505,722-byte feature report); SQLite passed 1
  baseline and 56 features. Guarded compiler verification passed 18 baseline
  and 423 features in two reports of 304,756 and 225,173 bytes.
- Full and exact-base isolated compiler attempts restored, but the pinned MCR
  image pull returned `Forbidden` before container start. No local isolated
  success is claimed; exact-head hosted verification is still required.

**Base:** `6bc164926dda9ea0278b0ab275aeb875cf12519b` (merged #41).
**Dependencies:** async functions and Task #41; immutable closures #34; builder
non-escape #40. DEC-02 adopts the async lambda grammar; syntax reference §9.5
specifies explicit async and task-valued results.

## Scope and open boundary

Implement explicit `async` lambdas as function values returning `Task<R>`, with
typed/contextual parameters, immutable captures, actual suspension, and local
`return` and Result `?` boundaries. Do not allow builders to be captured; builders
created inside the lambda remain local to that invocation. Async functions,
ordinary lambdas and APIs retain their existing behavior.

The #41 compiler rejects task values in immutable lists and other immutable data.
The #42 map criterion is conditional on types permitting `List<Task<T>>`; no
approved relaxation of the existing immutable-data boundary is made here. Test
that ordinary `map` does not implicitly await or silently store tasks, and record
the conditional gap. Do not claim that map-of-tasks executes until a separately
approved execution-collection representation exists. Async parallel operators,
resource implementations and durable function payloads are out of scope.

## Steps

1. Parse the adopted explicit forms (`async x => ...`, `async (...) => ...`)
   and retain async metadata across source and bound lambda nodes and resolvers.
2. Check contextual `(parameters) -> Task<R>` against the lambda body as `R`,
   including generics, nullable types, omitted parameter annotations and nested
   lambdas. Infer a logical result only when supported by the adopted rules; do
   not add implicit task flattening or implicit await.
3. Lower async lambdas to Task-returning delegates with proper closure state and
   nonblocking awaits; ensure helper lowering, lambda return and `?` boundaries
   work across suspension. Preserve sync lambda and enclosing function behavior.
4. Add executable D# examples and generated-code feature tests; update status.

## Acceptance-to-test map

- AC1: typed and contextually inferred parameters, expression and block forms,
  Task-valued callback signatures, generic/nullable values, suspension and
  diagnostics for mismatched contexts or illegal await.
- AC2: early return and Result propagation stay inside the lambda, nested sync
  and async lambda boundaries are respected, mutable builder capture is rejected,
  and an invocation-local builder can survive its own await.
- AC3: run awaited closures with genuinely incomplete, failed and cancelled
  tasks. Check ordinary map's async-callback rejection under the current
  immutable-data type rule, with no implicit await. List-of-tasks execution is
  contingent on a future supported execution-collection type boundary.

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash scripts/verify-compiler.sh`, and
`bash .github/ai/verify.sh`; check, compile and execute the D# example. Record
actual results. If CI fails, repair this same PR branch.

## Verification results

- `bash .github/ai/bootstrap.sh` passed with the pinned SDK and writable caches.
- `bash scripts/verify-compiler.sh` passed 18 compiler tests and 373 feature
  tests. After adding delayed lambda-local Result/return and nullable generic
  capture cases, the focused async-lambda test passed again.
- `bash .github/ai/verify.sh` passed documentation and 25 automation tests; its
  isolated compiler stage could not download the pinned SDK image locally because
  the registry returned `Forbidden`. GitHub CI must run that isolated stage.
- The CLI checked and compiled `examples/async-lambdas.ds`, and its generated
  `Demo.answer()` returned 42. Acceptance tests execute controlled suspension,
  failure/cancellation, local early return and Result propagation, captures,
  nested tasks, generic/nullability and invocation-local builders; illegal
  captures, sync-lambda await and task-valued immutable-list mapping are rejected.

The local commands used the pinned 11.0.100 SDK on `PATH`,
`XDG_RUNTIME_DIR=/tmp/dsharp-xdg-verify`,
`DOTNET_CLI_HOME=/tmp/dsharp-dotnet11-home`,
`NUGET_PACKAGES=/tmp/dsharp-dotnet11-packages`, and
`npm_config_cache=/tmp/dsharp-npm-cache` for sandbox-writable caches.
