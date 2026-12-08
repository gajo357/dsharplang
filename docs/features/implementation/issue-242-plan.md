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
