# Issue 66: public-target ordering plan

Base: `23354d014338ff43190b4ad704ee66d55096101b`.
Issue: [#66](https://github.com/gajo357/dsharplang/issues/66).

## Scope and dependencies

Plan FIFO, sequential/keyed ordering and concurrency across one public target's
default implementation and specializations, under the [actor handoff](../DSharp_Actor_Runtime_Instructions.md).
The owner closed #65 after planning, not retry implementation. Checked policy,
durable admission, claims, completion, retry, codec, registration and actual
host integration remain absent. This slice implements none of them and adopts
no key encoding, policy defaults, permit API or multi-host guarantee.

## Steps and affected paths

1. Map public target/key ownership, implementation constraints, delayed heads,
   suspended ancestors and descendant re-entry to the existing actor handoff.
   Separate claim order from completion order and worker capacity from permits.
2. Identify missing checked-policy and provider capability inputs and plan
   deterministic concurrency/restart evidence for actual integration.
3. Change only this plan and `issue-66-ordering-boundary.md`. Future code needs
   actual prerequisite integrations and approved source/test paths; no manifest,
   workflow, verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Shared public-target limits | Competing claims across default and specialized implementations obey approved target/key and tighter implementation limits; unsupported provider guarantees are rejected. |
| Ordered head and unrelated progress | A delayed or retried head retains its key through restart until the approved terminal/skip action, while independent keys and routes progress. |
| Await without releasing exclusive ownership | A suspended ancestor retains its promised permit without occupying a worker thread; a descendant needing that same exclusive permit receives the approved re-entry failure. |
| Real contention and concurrency | Real-store competing-claimer, restart and barrier tests measure actual simultaneous Handle counts, not merely FIFO claim order. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
and `git diff --check`; record actual results. Planning checks do not prove
ordering. Later integration needs approved runtime/SQLite checks, real-store
contention/restart and controlled-permit tests, plus exact-head trusted
failure/clean pilots without weakening tests or guards.

The verified external snapshot passed bootstrap, documentation (249 files,
606 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.
