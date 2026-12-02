# Proposed runtime telemetry boundary for #91

**Status: proposal for review, not adopted or implemented.**
[#91](https://github.com/gajo357/dsharplang/issues/91) asks for a small schema,
correlation, cardinality and redaction decision before its instrumentation and
export adapters. This document proposes semantic requirements and evidence, not
public field names, wire formats, endpoints, packages, exporter configuration or
an implementation. The [plan](issue-91-plan.md) records this scope. #91 remains
open. The [pipes and logging target](../DSharp_Pipes_and_Logging.md#8-scopes-and-correlation)
and [actor handoff](../DSharp_Actor_Runtime_Instructions.md#4-runtime-failure-chain-propagation)
are targets; the proposal is not evidence of a working host, scheduler or
Logger.

## Ownership and separation

#131 owns the LogEvent envelope, fields, source category and capture semantics;
#132 owns the runtime Logger and output lifecycle. Instrumentation in #91 should
extend the reviewed LogEvent contract rather than define a second logger, send
through a process-global locator, or require database output. The precise mapping
to that envelope cannot be finalized until #131 is reviewed. #133/#134 own
optional database log retention and search, not core instrumentation. #10 owns
optional project/dependency setup, #64 durable execution and #81 HTTP hosting.
Those remain implementation prerequisites; this proposal does not make them
complete or fix their APIs. #243 owns persisted failure ancestry and #71 its typed
inspection. Telemetry may refer to those records but is not their durable source
of truth or an authorization mechanism.

## Proposed semantic observations

The following are categories for later mapping, not an adopted event list or
schema. Emit only observations whose owning runtime boundary can establish them.

| Boundary | Useful observation | Important distinction |
| --- | --- | --- |
| HTTP request | Request start and completion or failure, elapsed time and a bounded route category where available | A request's failure, timeout or cancellation is not proof that accepted actor work stopped or rolled back. Do not record request bodies, credentials or raw query strings by default. |
| Submission | Requested public target or publication contract, acceptance, rejection or unknown acknowledgement where known | A durable receipt denotes committed responsibility, not completed handling. A pre-execution rejection has a submission stage and no invented executed actor. |
| Attempt | Logical invocation and selected implementation, attempt start/end, normal outcome or execution fault and duration | A business `Result.Error` is a normal result, not automatically a retryable fault. Retry attempts keep the recorded selection; missing or incompatible selection remains an explicit state. |
| Queue and host | Bounded queue depth, retry count and lifecycle/shutdown outcomes | A sampled depth is not an exact transaction history; incomplete shutdown is not reported as clean completion. Metrics/exporter availability cannot redefine business outcomes. |

Use an event identifier and UTC capture time as required by the eventual #131
contract. Carry runtime metadata separately from user fields so a caller cannot
overwrite runtime identities. Missing metadata is omitted; an explicitly present
null user value is not silently made equivalent to an omitted field. Use a
monotonic elapsed-time source for durations when available; wall-clock timestamps
and elapsed durations have different meanings. Exact clock interfaces, event
versions, representations and mapping to LogEvent remain decisions for their
owners. Do not emit live resources, payloads, locals or raw exception details by
default. Diagnostic data is not proof of acceptance, completion or persistence.

## Correlation and boundaries

A request may carry an approved trace context into an actor submission. A
message identity remains stable across retries; invocation and attempt identities
identify their distinct logical execution and individual attempt as defined by
the owning runtime. Only an awaited `Invoke` establishes an awaited-parent edge.
Targeted `Dispatch` and each publication delivery start independent roots;
correlation may link their records for search but must not imply a parent wait or
propagate later faults to the publisher. Preserve a failure's actual origin across
propagation without duplicating frames, and retain a caught child failure separately
from a successful caller. A runtime submission failure before execution has no
actor execution frame. These are semantic requirements from #239/#243, not a claim
that transient telemetry replaces the persisted failure chain.

Within supported awaited calls, the Logger scope is an immutable snapshot scoped
to one logical invocation/host. Explicit adapters copy only configured, permitted
correlation fields at queue or HTTP boundaries; no live scope, ambient resource,
credential or blanket copy of user fields crosses a queue. Reconstruct context
for each attempt from accepted metadata when the owning contract supports it.
Two concurrently running hosts must not share mutable context. Exact trace/span
format, cross-process propagation, context allowlist and retention need separate
review, and a trace or tenant identifier is never authorization evidence.

## Cardinality, privacy and failure isolation

Metrics must use an explicitly reviewed finite set of dimensions with bounded
values or an aggregate/overflow category. Invocation, message, attempt, trace,
user and tenant identifiers; free-form exception text; raw URLs; and arbitrary
user fields are never metric labels. Even route, actor or queue names require a
bounded registry or aggregation policy before use as dimensions; static-looking
names alone do not prove bounded cardinality. Event/trace correlation IDs may be
high-cardinality diagnostic fields only under explicit access, size, retention
and redaction rules. Never treat a caller-selected label or tenant filter as
access control.

Apply allowlist and redaction at capture, before logging, export, fallback
reporting or storage. Secrets, authorization headers, connection strings,
message bodies and unrestricted exception content are excluded by default;
truncation, dropped events and redaction must not leak the rejected value.
Document limits, unknown-field handling and safe failure without promising that
unbounded application text can be sanitized after export. Exact classifications,
limits, metric units/buckets and access/retention policy are not selected here.

Logger admission and each output remain bounded and nonwaiting for producers as
specified by #132. A blocked, failing or unavailable exporter cannot block actor
business work or cause recursive Logger delivery. Use an independent,
rate-limited fallback path with bounded diagnostic content; avoid infinite
retries, overlapping noncooperating writes or unbounded memory. Drops and exporter
failure must be observable without claiming complete logs, durable audit or
exactly-once delivery. Controlled shutdown follows the host/Logger ownership
order and reports incomplete work honestly. Export implementations and their
transport/security choices remain separate work.

## Acceptance-to-evidence handoff

| #91 criterion | Evidence required before implementation is claimed |
| --- | --- |
| Schema, propagation, limits and redaction | Review mapping against #131 and #239; use two hosts and awaited/detached/publication paths to test identity, scope snapshots, configured queue fields, omitted versus null, stable retry IDs and distinct outcomes. Verify bounded dimensions and rejected high-cardinality or sensitive values never appear in events, metrics, fallback or export. |
| Lifecycle, duration and metrics | Use controlled time and barriers to test start/end, normal, business-error, fault, cancellation, rejection and unknown outcomes, elapsed duration, queue depth and retry counters. Demonstrate what each metric measures and its bounded label set; do not infer a durable outcome from a log. |
| Isolation and recovery | Use failing, blocked and late exporters to test independent bounded fallback, no recursion or business-outcome changes, per-host isolation and shutdown. Use real-provider crash/restart evidence only for claims owned by durable runtime issues. |
| Trusted setup | A separately reviewed #10 setup must define exact projects, pinned dependencies, paths and commands, detect a deliberate failure, and pass clean verification. Preserve compiler-only/background-only builds and existing trusted checks. |

Before implementation, review event/metric vocabulary and versioning with #131,
label bounds, data classification, trace propagation, sampling, loss accounting,
exporter failure policy, units and retention with their owners. The table is a
future test plan, not present evidence. Merging this proposal does not adopt the
schema, implement Logger/telemetry, satisfy #10/#64/#81/#131/#132, or close #91.
