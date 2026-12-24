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

## First generated SQLite execution slice

Base `e6863811dedaa786ce4c48ebd2c436bbf769a5a3` on `main`.
Follow the December 24 [#64 decision](https://github.com/gajo357/dsharplang/issues/64),
[queue](https://github.com/gajo357/dsharplang/issues/101) and [DEC-04](DEC-04.md).
The #56 scoped executor and #78 typed codecs are present. [#775](https://github.com/gajo357/dsharplang/pull/775)
freezes the checked #54 default recipe and typed resource binding in a ready
host. [#776](https://github.com/gajo357/dsharplang/pull/776),
[#777](https://github.com/gajo357/dsharplang/pull/777) and
[#778](https://github.com/gajo357/dsharplang/pull/778) supply targeted intake,
SQLite ownership and fenced exits. The embedding host supplies a bounded lease
period and an exact invocation to process.

1. Pair the frozen generated recipe with the exact intake route bound to the
   ready host and SQLite application store. Match requested target, selected
   implementation ID and the complete stored input and result contract bytes.
   Decode Unit and flat records through the existing bounded JSON decoder.
2. Claim or reconcile one invocation through SQLite. Run the matching Handle
   with a fresh scoped actor and the host provider, await attempt cleanup and
   persist a completed answer or normalized fault through #63. Never hold a
   transaction during decoding, execution, cleanup or result encoding. Use the
   exact exit readback if committing returns an uncertain acknowledgement.
3. Use the existing unavailable/incompatible blocked states under the same
   lease fence. Keep the selected identity and block reason inspectable. A
   compatible host can explicitly release the observed block without reselection.

| First-slice acceptance | Planned evidence |
| --- | --- |
| Pinned default generated execution after restart | Real SQLite acceptance, reopen, claim and generated Handle execution. Compare stored identity and exact typed result on readback. |
| Compatibility and no fallback | Replace the ready recipe with a different ID or mismatched schemas. See a durable block and zero alternate calls. Reopen with the same ID and exact schemas and explicitly release the observed block. |
| Typed answers, redaction and cleanup | Verify scalar, Unit and business error outcomes. Use a redacted malformed payload and an independently failing Handle beside healthy work. Count resource acquisitions/releases and retain cleanup faults separately. |
| Fencing and host lifetime | Hold a Handle across expiry/takeover, reject its stale outcome and confirm the winning exit. Verify one fresh scope per attempt and shutdown drain. |

Change only the runtime checked host, targeted contract adapters, SQLite
execution/ownership, feature tests and this issue's evidence. Keep existing
project definitions, dependencies, schema, trusted verification and tests.
The first checked host freezes one recipe. Reordered specialization candidates
await #54/#58/#242. Public waits, automatic retry and provider-specific
resource effects remain with #57, #65 and their provider issues. Use `Refs #64`.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`,
`bash scripts/verify-sqlite.sh` and `git diff --check`. Record actual results and
exact-head hosted verification.

### First-slice verification

- `bash .github/ai/bootstrap.sh` passed with the pinned SDK 11.0.100. Locked
  Release builds succeeded without compiler or runtime warnings.
- All six focused SQLite execution tests passed, including a separate process
  that executes the generated recipe after reopening an accepted invocation.
  The remaining cases exercise missing and incompatible registrations, explicit
  block recovery, malformed input, fault isolation, stale completion, typed
  scalar/Unit results and acceptance attributed to an owned parent.
- Both focused runtime codec tests and the focused compiler recipe test passed.
  The SQLite suite uses the generated C# from a clean compiler build of this
  base. The compiler fixture checks the current source's dispatch signature and
  generated startup delegates. The tests keep the trusted compiler and SQLite
  projects independent.
- The SQLite harness uses the existing provider reflection boundary for core
  internals. The full runtime suite identified a test-only friend declaration
  that the repository disallows. The same branch removed that declaration and
  preserved the existing access test. All six SQLite execution tests and the
  existing committed-claim process restart test passed together after the repair.
- The local Docker pull of the unchanged pinned MCR SDK image returned
  `Forbidden`. The draft records the full pinned-SDK and hosted verifier results.
