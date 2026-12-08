# Issue 64: durable execution handoff plan

Base: `c7f20b40b37b5f3ea14ceb0eb25b80fa0acc54f1`.
Issue: [#64](https://github.com/gajo357/dsharplang/issues/64).

## Scope and dependencies

Plan the join from persisted selected work through an owned actor attempt to a
fenced typed outcome, under the [actor handoff](../DSharp_Actor_Runtime_Instructions.md).
The owner closed #53 and #63 after planning and #56 after bounded internal
execution evidence. Checked production policies/registry and durable
admission, claims, completion, codec and provider binding are not established
by those closures. This slice supplies no durable executor, host API, policy,
codec, schema, registry or production behavior.

## Steps and affected paths

1. Trace the pinned SQLite work reader, volatile claim snapshot, caller-supplied
   execution catalog and scoped observation through the #56 audit. Separate
   present evidence from actual registration, compatibility and live ownership.
2. Map the required resolution, malformed input, no-fallback, owned completion,
   cleanup and failure-isolation tests across a real restart. Leave identity
   mapping, contract compatibility, fault normalization and blocked-state
   operations to their approved owners.
3. Change only this plan and `issue-64-execution-boundary.md`. Implementation
   needs the actual prerequisite integration and approved source/test paths;
   no manifest, workflow, verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Resolve pinned code and schemas | Real-store accept/restart/execute with a changed registry uses the stored implementation and validates the approved input and result contracts. |
| Make incompatible work actionable without fallback | Missing or incompatible code is explicitly blocked/failed under its approved contract; a compatible update can run, with no alternate candidate on any failure. |
| Persist owned typed outcomes and clean up | Values, `Unit` and business errors complete normally; execution faults remain separate, every exit cleans acquired resources and stale finalization cannot commit. |
| Isolate failures and maintain admission/wait boundaries | Malformed input and a failed handler do not prevent unrelated healthy work; targeted Dispatch acknowledges admission and Invoke waiting remains #57. |

## Verification commands

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh` and
`bash scripts/verify-compiler.sh` in a verified external source-matching
snapshot, plus documentation and `git diff --check`; record actual results.
Planning checks do not prove execution. Later integration requires trusted
runtime and SQLite checks, real-store restart and fencing cases, and exact-head
failure/clean pilots without weakening existing tests or guards.

The verified external snapshot passed bootstrap, documentation (245 files,
596 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.
