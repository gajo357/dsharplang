# Issue 242: specialization selection plan

Base: `7f79d16daeb3348cf0b55e22f550f209d518886f`.
Issue: [#242](https://github.com/gajo357/dsharplang/issues/242).

## Scope and prerequisites

Plan the checked predicate, ordered selection and pinned handoff required by
the adopted [actor instructions](../DSharp_Actor_Runtime_Instructions.md).
#51 supplies checked actor contracts; #9 supplies trusted runtime paths. The
owner closed #54 and #58 after bounded slices, but the checked registration
recipes and frozen production host registry required by this issue are not yet
implemented. This plan does not waive those actual gates or claim selection,
durable admission, publication or host behavior.

## Steps and affected paths

1. Review #242 against #239, the #54 registration decision and the actual
   compiler/runtime seams. Record a bounded selection and purity test handoff in
   `issue-242-selection-boundary.md`, distinguishing adopted semantics from
   choices requiring later decisions.
2. Map static signatures and predicate effects, host validation, ordered
   routing and per-subscription selection to tests. Preserve source identity,
   admission and execution ownership boundaries and identify the missing
   checked metadata and host registry as integration gates.
3. This planning slice changes only these two documents. Future compiler work
   belongs under `src/DSharp.Compiler/**/*.cs` with new `tests/features/**/*.cs`;
   future runtime work uses `src/DSharp.Runtime/**/*.cs` and new
   `tests/runtime-features/**/*.cs` under #9's trusted harness. Neither path
   grants authority to change manifests, existing tests or trusted verifiers.

## Acceptance-to-evidence plan

| Requirement | Future evidence |
| --- | --- |
| Compatible signatures and valid host-local routes | Cross-module nominal input/result matches and rejections, missing or wrong `canHandle`, duplicates/nesting, frozen host isolation and explicit standalone registration. |
| Deterministic, side-effect-free predicate subset | Positive immutable-input cases and rejection of direct and transitive resource, dispatch, ambient, mutable and unsupported helper effects, including recursion or unresolved calls where applicable. |
| First match and pinned execution | Counters show short-circuit order, all-false fallback, a throwing predicate rejecting routing, exactly one selected execution, and no fallback after a selected failure. |
| Explicit subscriptions and later durable paths | Independent per-subscription selection and host isolation; #61/#64/#65/#69 integration proves pinning, retry and fan-out with real stores when their prerequisites exist. |

Exact metadata identities, accepted pure helper subset, dynamic host validation
shape and public diagnostics remain unresolved here. A controlled local list
is evidence for an algorithm only, not a frozen registry or durable selection.
Leave #242 open and do not silently adopt a new syntax or runtime protocol.

## Verification commands

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh` from a verified external source-matching
snapshot, then check documentation and `git diff --check`. These checks do not
prove selection or purity behavior. Later runtime implementation requires
`bash scripts/verify-runtime.sh`, focused feature tests, trusted exact-base
verification and real failure/clean pilots; generated-host and real-store
integration depend on their actual owning prerequisites.

## Results for this planning slice

- Bootstrap passed in a verified external source-matching snapshot.
  Documentation checks passed for 237 files and 579 local links; all 127
  automation checks passed. Full verification then reached isolated compiler
  verification, where the pinned MCR image pull returned `Forbidden`; no
  isolated success is claimed.
- The unchanged compiler verifier passed 18 baseline and 517 feature tests in
  292/225 partitions, preserving all previous feature identities. Reports were
  369,264 and 275,619 bytes. Exact-head hosted trusted-base and real
  failure/clean pilots remain required. No source, tests, dependencies or
  trusted guards changed. These checks do not establish #242 selection or
  predicate-purity behavior.

## Check and select the first targeted specialization

Base `646841189ead9f5fd9ee2ff4d20bdcf5415be5cb` on `main`. The
[#101 delivery order](https://github.com/gajo357/dsharplang/issues/101)
and [#242 decision](https://github.com/gajo357/dsharplang/issues/242)
authorize this slice after the checked flat recipes in
[#781](https://github.com/gajo357/dsharplang/pull/781) and their frozen
host-local bindings in [#782](https://github.com/gajo357/dsharplang/pull/782).
Reuse the reviewed #557 plan, #51 actor contracts, and #9 verification.

1. Check each registered `canHandle` after ordinary type binding. Admit
   Boolean literals and composition, immutable message field reads and
   comparisons over supported non-null scalar operands. Reject unproven
   operations and all helper calls. Keep the exact signature validation and
   report a purity error at the predicate declaration.
2. Emit a typed, message-only predicate on each generated candidate recipe.
   Reuse the checked expression and the ordinary emitter. Startup describes
   and freezes the ordered predicates with candidate bindings without
   evaluating them or constructing actors.
3. Select from a ready host's frozen route, evaluating each visited predicate
   once. Return the requested target and the selected nominal and typed
   Handle contract metadata. Use the fallback only after all candidates
   return false. A predicate fault returns a routing refusal before any
   actor attempt. The existing default-only intake remains closed to
   specialized routes until #61 uses the selector and persists its decision.

Affected code is `src/DSharp.Compiler/StartupRecipes.cs`,
`src/DSharp.Compiler/Compiler.cs` and `src/DSharp.Runtime/CheckedApplicationHost.cs`.
Add compiler and runtime feature coverage in `tests/features` and
`tests/runtime-features` and update implementation status. #61 owns
stable embedding identifiers, durable submission and retention. #64/#65
own executing and retrying retained selections. Subscription selection and
publication remain in #242/#69. There are no new syntax, public API or
storage decisions in this slice.

| Slice acceptance | Planned verification |
| --- | --- |
| Exact, pure predicates | Compiler features accept immutable field comparisons and Boolean composition and reject resource reads, helper calls, dispatch, mutation and comparisons outside the admitted scalar subset. The existing signature checks remain covered. |
| Ordered, isolated selection | Execute the generated predicates on real frozen host recipes with two matches, all false and different host-local candidate orders. Check the requested and selected identities and Handle types. |
| Faults and lifecycle | Runtime counters prove single evaluation and first-match short-circuit. A throwing predicate refuses routing without visiting later candidates. Check unready, stopped and standalone candidate routes and that no actor or provider method runs during selection. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
focused compiler/runtime tests, documentation validation and `git diff --check`.
Record any local execution limits and the exact-head hosted trusted checks.
Use `Refs #242` because durable intake and subscriptions remain outstanding.

The focused compiler check reproduced the former #58 fixture's resource
predicate rejection at `canHandle` (`DS2049`). The fixture now uses a Boolean
literal while keeping its provider-dependent Handle and every binding and
lifecycle assertion. The new predicate tests assert rejection of a resource
read in the registered `canHandle` body.

### Local verification

The pinned .NET SDK 11.0.100 passed bootstrap, locked restore and the Release
solution build with zero warnings or errors. The focused compiler filter passed
29 tests with strict TRX validation, including the generated selector and both
earlier generated recipe fixtures. Documentation validation checked 260 files
and 710 links. The local pinned MCR Docker pull returned `Forbidden`. The draft
PR records the full compiler and runtime checks and the exact-head hosted
trusted verification.
