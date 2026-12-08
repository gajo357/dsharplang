# Issue 58: host registry and startup graph plan

Base: `c416520380ec51cebadea22ea503542fedcd790e`.
Issue: [#58](https://github.com/gajo357/dsharplang/issues/58).

## Initial scope and dependencies

Plan the host-owned validation and startup graph in #58 without treating
proposal-only #54 closure as implemented registration metadata. #9 enables
the runtime and trusted test paths; #17 supplies the adopted startup lifecycle;
#239 supplies the actor handoff. #54's checked configuration receiver and recipe
emission are not present on this base. Production provider binding, policy
metadata, selection and Logger lifecycle belong to their respective owners.
This planning slice neither starts a host nor selects a public runtime API.

## Steps and affected paths

1. Review #58's actual acceptance criteria, DEC-07, the #54 registration
   decision and the existing internal selected-attempt catalog. Record a
   reviewable startup-graph design and distinguish already adopted lifecycle
   requirements from implementation choices that remain open.
2. Map validation, concurrent initialization, cancellation/rollback, frozen
   registry isolation and shutdown to deterministic tests, explicitly recording
   the missing checked metadata and provider interfaces as implementation gates.
   Do not invoke a handler or acquire resources to inspect metadata.
3. Planning changes are limited to this file and
   `docs/features/implementation/issue-58-startup-graph-design.md`. Future
   runtime code would belong under `src/DSharp.Runtime/**/*.cs` and new
   `tests/runtime-features/**/*.cs`, with generated-host feature coverage under
   `tests/features/**/*.cs` when checked metadata and adapters exist. These
   paths are not authorization to modify manifests or trusted verification.

## Acceptance-to-evidence plan

| #58 criterion | Future evidence required |
| --- | --- |
| Dynamic validation before work | Invalid identity, duplicate route/candidate/subscription, contract, binding, graph-cycle and unsupported-policy cases fail before any acquisition, handler or admission. |
| Concurrent startup and cleanup | Controlled gates prove independent readiness, prerequisite ordering, no dependent launch after failure, termination of in-flight starts and exactly-once reverse-dependency cleanup, including cleanup faults. |
| Host-local frozen registry | Competing hosts use distinct registries and resources; late mutation fails; public target and explicit subscription rules do not imply discovery or standalone specialization routes. |
| Lifecycle and isolation | Test failed initialization and shutdown, independent routes and concurrent dispatch under actually supported policy; keep #132 logging shutdown and #64 ownership/fencing evidence with their owners. |

The exact checked metadata representation, stable identities, provider binding
and host-facing API remain unresolved by this plan. A controlled test graph
would be evidence for an internal algorithm only, not the missing source-to-host
integration. Keep #58 open and do not bypass its actual prerequisites.

## Verification commands

In a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh` and `bash scripts/verify-compiler.sh`; record actual
results, check documentation and `git diff --check`. These planning checks do not
prove a host or startup behavior. Future runtime implementation additionally
requires `bash scripts/verify-runtime.sh`, focused controlled-barrier tests and
hosted exact-base trusted verification and real failure/clean pilots.

## Results for this planning slice

- Bootstrap passed from a verified external source-matching snapshot.
  Documentation checks passed for 235 files and 573 local links; all 127
  automation checks passed. Full verification then reached isolated compiler
  verification, where the pinned MCR image pull returned `Forbidden`; no
  isolated success is claimed.
- The unchanged compiler verifier passed 18 baseline and 516 feature tests in
  291/225 partitions, with all previous feature identities retained. Reports
  were 368,054 and 275,619 bytes. Exact-head hosted trusted-base and real
  failure/clean pilots remain required. No source, tests, dependencies or
  trusted guards changed. These checks do not establish #58 host behavior.
