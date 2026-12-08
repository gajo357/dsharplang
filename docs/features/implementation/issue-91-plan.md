# Issue 91: telemetry schema proposal

## Plan before drafting

Base: `0d796e24f205ed945f60a3dd1ee54b7a6d262de0`. [#91](https://github.com/gajo357/dsharplang/issues/91)
requires a small telemetry schema, propagation, cardinality and redaction design
before instrumentation/export implementation. Draft an independently reviewable,
unadopted proposal; do not finalize a public schema, add instrumentation, choose
an exporter, or close #91. #131 owns the LogEvent contract and #132 owns Logger
delivery; #91 extends rather than replaces those contracts. Their implementation,
#10 setup, #64 durable execution and #81 HTTP hosting remain open implementation
prerequisites. Do not imply a proposal implements or adopts any of them.

Draft `issue-91-telemetry-proposal.md` against the pipes/logging specification,
#239 actor handoff and #91/#131/#132. Propose a small semantic lifecycle/outcome
and metric inventory, distinguish runtime metadata from user event fields,
correlate request, actor invocation, message and attempt without treating a
correlation link as an awaited parent, and preserve separate business, fault and
acceptance outcomes. Address bounded metric labels, omitted versus null, timing,
redaction, sampled or lost data and independent nonrecursive exporter failure.
Map each #91 acceptance criterion to later tests with fake exporters, host isolation,
controlled failures and real restart evidence where a durable claim is made.
List unresolved schema/adapter decisions and #131/#132 integration explicitly;
no package, name, endpoint, public API or production guarantee is adopted.

Only this plan and the proposal change. No source, tests, dependencies, verifier,
implementation status or public contract changes; #91 remains open. Run bootstrap,
the full verifier in the actual Git checkout, guarded compiler/runtime/SQLite
checks in a fresh short snapshot, and an exact-base isolated compiler attempt.
Record actual results and limitations.

## Verification

- Bootstrap and documentation checks passed (150 files, 333 local links).
  The full verifier ran in the Git checkout and all 77 automation tests passed;
  its isolated compiler restored but the pinned MCR pull returned `Forbidden`
  before container execution. This is not an isolated-test pass.
- Guarded runtime passed 2 baseline and 393 features (508,866-byte feature
  report); SQLite passed 1 baseline and 56 features. Guarded compiler passed
  18 baseline and all 432 features in identity-checked 246/186 partitions
  (314,125 and 230,345 bytes). No existing test or guard was changed.
- The exact-base compiler verifier from `0d796e24f205ed945f60a3dd1ee54b7a6d262de0`
  restored, then the pinned MCR image pull returned `Forbidden` before container
  execution. Hosted exact-head isolation remains required.

This proposal does not adopt a schema, implement telemetry or Logger, close
#91, or satisfy its implementation prerequisites.

## Queue metric boundaries proposal

The separate [plan](issue-91-queue-metrics-plan.md) and
[proposal](issue-91-queue-metrics-proposal.md) distinguish sampled populations
from admission, attempt and retry transition observations. They are not schema
approval, implementation or evidence of a durable provider, and do not waive
#91's setup and dependency gates even if merged.
