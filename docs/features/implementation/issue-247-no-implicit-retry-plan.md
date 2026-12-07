# Issue 247: no implicit status-attempt retry

## Plan before implementation

Base `28b867d9757b81390c6a24a508816465f95f44b6`. Open
[#247](https://github.com/gajo357/dsharplang/issues/247) requires bounded HTTP
attempts and no automatic retry by default. The reviewed
[#80 decision](issue-80-decision.md) establishes that boundary and #246 setup is
merged. The existing internal status-only seam is not the public actor resource,
host binding, body integration or production adapter. Those remain open. Known
private-token cancellation and stream-ownership findings are unchanged and no
failed experiment branch will be modified.

Add one feature test, without changing existing tests or production code, that
uses both started generic and web fixture hosts with the existing named-client
registration and a deterministic handler. On an initial transient 503 response
or controlled transport exception, assert exactly one send and one factory
acquisition and observe the actual first outcome; only a separately invoked
second operation may cause a second send and succeed. Verify distinct owned
requests and disposed clients/responses where applicable. This proves only the
existing internal GET status seam under these controlled responses; it does not
claim a configured retry policy, actor retry behavior, write idempotency,
reconciliation, body ownership or a completed #247.

Run the focused feature, bootstrap, full verification, unchanged HTTP and
compiler verifiers, documentation and diff checks. Preserve the exact trusted
verification inputs, all prior tests and untracked user files. Record real local
isolation limits and leave one draft for independent review.

## Verification

- All four focused combinations passed: web/generic host crossed with first
  503/controlled transport fault. Each saw one send and acquired client on the
  first operation, the expected first outcome and a second send only after an
  explicit second operation. Requests and acquired clients were disposed;
  completed responses were disposed. This is internal GET status evidence only.
- Bootstrap, documentation (205 files and 492 local links) and all 127
  automation tests passed. The full verifier restored packages but the pinned
  MCR image pull returned `Forbidden` before isolated execution.
- The unchanged HTTP verifier passed 2 baseline and 47 feature cases. An
  exact-base run passed 2 and 43; comparison preserved all 43 prior feature
  identities and found precisely the four new cases. A trusted-base isolated
  HTTP attempt staged and restored but the same image pull was forbidden before
  a container ran; its subsequent report collection had no results directory.
  Exact-head hosted HTTP base and real failure/clean pilots remain required.
- The unchanged compiler verifier passed in an exact-source short archive:
  18 baseline and 500 features (276/224), all previous feature identities
  retained, with 348536/274373-byte feature reports. No production source,
  existing test, trusted verifier or coverage guard was changed.
