# Issue 132: Logger delivery lifecycle plan

Base: `56d3ad8225e3c5f82bf9cfee879437a31d570f89`.
Issue: [#132](https://github.com/gajo357/dsharplang/issues/132).

## Scope and dependencies

Plan the host-owned transient Logger and output lifecycle in the
[logging target](../DSharp_Pipes_and_Logging.md#9-startup-configuration-and-output-plugins).
The owner closed #131 after event/template proposals, not a checked LogEvent,
Logger or codec implementation. #56 supplies bounded internal execution evidence;
#58's host registry/binding is not implemented. Actual typed events, actor/host
lifecycle, output setup and scoped provider integration remain gates. This
slice implements none of them and does not approve a public schema, package,
provider protocol or new policy default.

## Steps and affected paths

1. Trace the target's host/startup, bounded admission, per-output delivery,
   timeout quarantine and shutdown expectations. Separate it from the
   event/template proposal and downstream database output and instrumentation.
2. Map blocked/noncooperating output, bounded memory, independent healthy output,
   fault classification, retry, startup and shutdown cases to future controlled
   host/runtime tests; state unresolved setup and API boundaries explicitly.
3. Change only this plan and `issue-132-delivery-boundary.md`. Implementation
   needs approved event/codec, registration, output resources, exact setup paths
   and trusted tests; no manifest, workflow or verifier change is authorized here.

## Acceptance-to-evidence plan

| Requirement | Future evidence when prerequisites exist |
| --- | --- |
| Host ownership and nonwaiting admission | Two real host instances and blocked output barriers show isolated Logger state and producer calls do not wait for output I/O; defaults and explicit empty configuration follow the approved target. |
| Bounded independent delivery | Controlled clocks/outputs verify both event and byte bounds including active batches, healthy-output progress, stable retry identities, drops and distinct output faults. |
| No overlap after timeout | A write held past its deadline remains quarantined; no retry overlaps until the original actually returns, even during shutdown. |
| Startup and shutdown ownership | Failed startup releases acquired outputs, producer drain precedes bounded Logger drain, and outputs release before shared RuntimeStore; unflushed events are reported without a durability claim. |

## Verification commands

From a verified external source-matching snapshot run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
and `git diff --check`; record actual results. Planning checks do not prove
Logger behavior. Later implementation needs approved runtime/host setup and
controlled fake-output tests, plus exact-head trusted failure/clean pilots,
without weakening tests or guards.

The verified external snapshot passed bootstrap, documentation (257 files,
633 local links), all 127 automation checks and the unchanged compiler
verifier (18 baseline and 517 feature tests, partitions 292/225); both
feature partitions retained all prior test identities. Full verification
restored and reached isolated compiler execution, where the known MCR image
pull returned `Forbidden`. No isolated local success is claimed. Exact-head
hosted trusted checks and real failure/clean pilots remain necessary before
merge.
