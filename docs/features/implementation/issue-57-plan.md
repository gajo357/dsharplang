# Issue 57: typed Invoke wait plan

Base: `73185c5ef3ec9bd7a49801d136d0ca2590cb355b`.
Issue: [#57](https://github.com/gajo357/dsharplang/issues/57).

## Scope and dependencies

Plan the caller-facing asynchronous wait for the declared Handle result under
the [actor handoff](../DSharp_Actor_Runtime_Instructions.md). The owner closed
#61, #64, #66 and #67 after planning rather than durable admission, execution,
ordering or cancellation implementation. Checked registration, policy, codec,
provider binding and outcome persistence remain actual gates. This slice
implements none of them and adopts no wait API, timeout, fault or permit protocol.

## Steps and affected paths

1. Separate the typed dispatcher and volatile parent-ownership seams from a
   durable accepted invocation, live execution and terminal result observation.
2. Map values/business errors versus runtime faults, asynchronous suspension,
   exclusive permit ancestry, timeout/cancellation races and late outcomes to
   future controlled real-store and generated-actor evidence.
3. Change only this plan and `issue-57-wait-boundary.md`. Future code needs
   actual prerequisite integration and approved runtime/test paths; no manifest,
   workflow, verifier or public-protocol change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Await the typed result through the shared route | Real-store generated actors produce a value, `Unit`, business error and normalized execution fault using the same registered public target/pinned selection as targeted Dispatch. |
| Suspend asynchronously and preserve ownership | Controlled barriers show the caller waits without consuming a worker thread and retains its promised target/key permit; conflicting descendant re-entry fails explicitly. |
| Distinguish timeout, explicit cancellation and late outcome | Controlled time and races show timeout alone does not cancel; stable identity supports authorized inspection and late completion remains attributable. |
| Preserve progress and fault attribution | Distinct selected implementations and unrelated routes progress under barriers; #243 owns end-to-end original-fault chain verification. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
and `git diff --check`; record actual results. Planning checks do not prove
waiting or durability. Later integration needs approved runtime/SQLite and
generated-actor checks, real-store restart and controlled-time/permit tests,
plus exact-head trusted failure/clean pilots without weakening tests or guards.

The verified external snapshot passed bootstrap, documentation (253 files,
619 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.
