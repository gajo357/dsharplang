# Issue 243: awaited failure-chain plan

Base: `53073ea1c3e75a779d595adfe69548dd56bfe557`.
Issue: [#243](https://github.com/gajo357/dsharplang/issues/243).

## Scope and dependencies

Plan the durable diagnostic chain described in the [actor handoff](../DSharp_Actor_Runtime_Instructions.md#4-persisted-actor-stack-awaited-invocation-chain).
The owner closed #57 after a wait plan and #61–#65 after plans or bounded
slices, not durable admission, claims, execution, outcomes or retry. Actual
wait, codec, registration, authorization and retention boundaries remain
absent. This slice implements none of them and selects no status API, schema,
normalization algorithm or retention policy.

## Steps and affected paths

1. Trace the volatile parent-attempt and caller-supplied fault-origin seams and
   existing SQLite record shapes. Separate stored fields from authenticated
   origins, normalized propagation and real restart reconstruction.
2. Map awaited versus detached roots, retry/handled/rethrown faults, parent
   attempt identity, pre-execution rejection, sibling branches and safe
   retention to future real-store and generated-actor evidence.
3. Change only this plan and `issue-243-chain-boundary.md`. Future code needs
   actual prerequisite integrations and approved source/test paths; no manifest,
   workflow, verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Persist awaited ancestry before execution | Real-store acceptance records nullable parent invocation and owning parent attempt, requested/selected identities and contract metadata; a stale parent cannot create a child. |
| Preserve original failing actor | Retried leaf, unhandled propagation, catch/rethrow and successful caller cases retain the actual origin without duplicate frames; business errors remain normal values. |
| Separate roots and rejected intake | Targeted Dispatch and publication deliveries are independent roots; pre-execution rejection reports its requested target/stage without an executed actor frame. |
| Reconstruct safely after restart | Reopen SQLite for the specified three-actor chain, parent-attempt and sibling cases; authorize/redact the view and retain required ancestors without claiming restored continuations. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
and `git diff --check`; record actual results. Planning checks do not prove a
chain or durability. Later integration needs approved runtime/SQLite and
generated-actor checks, real-store restart/failure/retention tests, and
exact-head trusted failure/clean pilots without weakening tests or guards.

The verified external snapshot passed bootstrap, documentation (255 files,
628 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.
