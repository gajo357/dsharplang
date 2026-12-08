# Queue metric boundaries for #91

**Status: proposal for review, not adopted or implemented.** This refines the
[telemetry proposal](issue-91-telemetry-proposal.md)'s unresolved queue-depth
and retry vocabulary for [#91](https://github.com/gajo357/dsharplang/issues/91).
It proposes measurement semantics, not metric names, an instrumentation API,
wire format, exporter, labels, units, bucket boundaries or public schema. The
[plan](issue-91-queue-metrics-plan.md) records the scope and evidence. Even if
merged, this document does not approve the telemetry schema, waive #91's setup
and pinned-dependency gate, implement #61/#62/#63/#64/#65/#81/#132, or close #91.

## Population samples

Propose reporting separate populations for **waiting**, **running** and
**blocked** logical invocations where the selected store can support those
distinctions. A waiting population contains accepted, nonterminal work not
currently assigned to an attempt or separately blocked; it includes a delayed
retry, but an optional ready subset counts only work eligible at the sample's
stated time. A blocked population is not silently counted as ready, and an
expired lease is not assumed reclaimed merely because time passed. Running counts
recorded running states, including expired ownership until the store transitions
it; it does not prove a lease remains valid or that a worker or external effect
has stopped. Terminal outcomes are outside these populations. The owner of the concrete store
must define a consistent snapshot and classification of its own states; an
implementation must omit an unsupported sample, not report a fabricated zero.

Each reported sample needs a boundary, observation time and freshness/availability
semantics. A stale, failed or unavailable read is unknown, not a zero-depth queue.
If values are read separately without an atomic snapshot, mark their consistency
and do not assert their sum was true at one instant. A host-local sample cannot
be summed across hosts as a global population unless the owning store proves the
partitions are disjoint. Conversely, several observers of the same shared store
must not multiply one population. Sampling interval, staleness threshold,
clock interface, store query and aggregation ownership remain open.

For example, after one accepted invocation is delayed for retry, another is
currently owned by a running attempt and a third is blocked, a consistent
observation could report waiting 1, ready 0, running 1 and blocked 1. At the
delay boundary the ready subset may become 1 without a new admission. A
completed business `Result.Error` is terminal and is not a queued retry. These
are illustrative observations, not an assertion that current hosts expose them.

## Transition observations

Keep acceptance, attempt start, retry scheduling and terminal outcome distinct.
An accepted invocation is counted at the owning admission boundary only when
that boundary can establish acceptance; unknown acknowledgement is not a
rejection or a second acceptance. An attempt-start observation describes an
actually started attempt, while a retry-scheduled observation records a
successful reschedule transition. A delayed retry can be scheduled and later
cancelled without another start. A lease expiry and a later reclaimed attempt are
distinct facts; do not count an expiry as a started retry. Retry after a fault
keeps the logical invocation and selected implementation, but the new attempt
has its own identity. A normal business error is a completed result, not an
execution fault. Stale-owner operations rejected by the store do not become
successful completion or scheduling observations.

Propose counts be explicitly scoped to the observer and its lifetime, with a
declared temporality and reset behavior. They are diagnostic measurements, not
an exactly-once transaction ledger: crashes before observation, duplicate
delivery, retries of export, multiple observers and resets can lose or repeat
measurements. An exporter must not blindly add a repeated cumulative sample as
a new delta. A durable, reconciled count or exactly-once export requires a
separate owner and proof; it is not supplied by this proposal. Timeouts and
export failures do not modify admission or execution outcomes.

## Limits and ownership

Reuse the [existing proposal](issue-91-telemetry-proposal.md)'s bounded-dimension
and capture-time redaction requirements. Invocation, submission, attempt,
trace, tenant and user identifiers, arbitrary names and payloads are not metric
labels. Even queue/target categories require an explicitly bounded registry or
aggregate/overflow policy; a tenant filter is not authorization. Keep host
identity and access policy separate from untrusted caller fields. Exact
categories, label bounds, timestamp/clock semantics, aggregation, units,
temporality, sampling and retention are unresolved decisions, not defaults
chosen here. Logger output and fallback isolation remain #132; durable
admission, claims, outcome and retry policy remain #61/#62/#63/#65.

The internal `VolatileTargetedOwnership` model distinguishes eligible, running,
blocked and terminal states and an eligibility time. It is a useful reference
for examples, not a production provider, a metric API, or restart proof. The
owner's public registry, store schema and policy decisions may require a revised
mapping before implementation.

## Evidence needed before implementation claims

Use controlled clocks and barriers to observe waiting versus delayed/ready,
running and blocked work, accepted versus unknown acknowledgement, fault
rescheduling, cancellation before retry, lease expiry, stale completion and
business error. Assert no double counting at distinct boundaries and no
high-cardinality or sensitive fields in exported labels. Exercise unavailable
and stale samples, duplicate export, process restart/reset, and multiple hosts
observing shared versus disjoint stores. Use a real provider and crash/restart
controls for provider or recovery claims, and independently blocked/failing
exporters to establish business isolation. Exact enabled projects, dependencies
and trusted failure/clean commands require separately reviewed setup. These are
future #91 AC1/AC2/AC3 tests, not evidence that telemetry exists today.
