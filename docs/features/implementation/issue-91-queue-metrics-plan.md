# Issue 91: queue metric boundaries proposal

## Plan before drafting

Base `c8676996a611b221244171630f2fab90630aaf86`. Open
[#91](https://github.com/gajo357/dsharplang/issues/91) calls for bounded queue
depth and retry metrics and a reviewed telemetry contract. Its existing
[telemetry proposal](issue-91-telemetry-proposal.md) deliberately leaves metric
vocabulary and units open. This independent design slice proposes how to
distinguish a sampled queue population from transition counters and retry
attempts, without selecting a public schema, metric API, names, exporter or
production implementation. Review the actor handoff, #61/#62/#63/#65 and the
internal volatile model; explicitly distinguish reference behavior from durable
provider evidence.

Document collection boundaries and controlled examples for accepted,
delayed, running, blocked, completed, cancelled and expired work; prevent
samples and process-local counters from implying an exact durable ledger.
Address bounded dimensions, tenant isolation, stale data, duplicate export and
restart interpretation. Map #91 AC1/AC2 to later tests and leave setup, Logger
integration, access, transport, public spelling, recovery and #91 completion to
their owners. This is a proposal only, even if merged; #91's explicit setup,
pinned-dependency and approval gate and the actual #64/#81/#132 prerequisites
remain intact. No source, existing tests, dependencies, status or verifier changes.

Change only this plan, a new proposal and the existing issue plan. Run bootstrap,
full and compiler verification from a verified external source-matching snapshot
with external reports. Record actual checks and local isolation limits and leave
one unmerged draft.

## Verification

- Reviewed #61/#62/#63/#65 and #91/#132, the actor and logging targets, and
  the internal volatile ownership model. The proposal distinguishes
  population snapshots from transition observations and records the missing
  production/store/setup evidence; it does not implement telemetry.
- Bootstrap and docs passed (225 files, 542 local links). The full verifier
  passed 127 automation tests and locked restore, then the pinned MCR image
  pull returned `Forbidden` before isolated compiler execution. Exact-head
  hosted trusted checks and their failure/clean pilots remain required.
- The unchanged standalone compiler verifier exited 0: 18 baseline and 512
  feature tests (287/225), with all previous feature identities retained.
  Feature reports were 362762 and 275619 bytes. All builds and checks ran in a
  verified external source snapshot with external reports; no source, existing
  test or trusted verifier changed.
