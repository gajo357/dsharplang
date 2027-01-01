# Proposed schedule calendar and missed-occurrence contract

[Issue #841](https://github.com/gajo357/dsharplang/issues/841) scopes the next
review for [durable cron occurrence creation](https://github.com/gajo357/dsharplang/issues/70).
The [numeric cron contract](issue-70-scheduling-boundary.md) and
[UTC predicate](issue-839-plan.md) stay in force. The proposed behavior below
extends them to a versioned civil calendar and a pure recovery calculation.
This proposal needs review before dependent implementation.

## Pin the rules for each revision

- A definition without an explicit zone uses intrinsic UTC. UTC matching uses
  the existing whole-minute predicate, independent of host settings or
  installed timezone files.
- An explicit IANA name resolves against one immutable loaded rule snapshot.
  Look up the exact, case-sensitive name and any aliases carried by that
  snapshot. Freeze the resolved rule identity when the definition is checked.
  Reject unknown names. An invalid explicit zone is a validation error.
- Bind a revision to the resolved zone and the identity of the actual rule data.
  Require a source-issued ID that identifies the release and the exact rule
  artifact, including any different builds of one release. Expose that identity
  for diagnostics. A value copied from configuration without checking the
  loaded data cannot establish agreement. Reject a missing or mismatched
  snapshot before evaluating that revision or starting scheduled work.
- A snapshot defines its coverage, including any transition rules it supports
  beyond the last explicit transition. Fail an evaluation if any part of the
  requested interval or any required disambiguation falls outside that
  coverage. A rule upgrade creates a new revision. Keep the previous data
  available through its last evaluation and activate the replacement at a
  coordinated UTC boundary. If either rule snapshot is unavailable, leave the
  handoff pending and keep progress at the last committed boundary.

The later adapter must identify its exact IANA artifact, prove stable identity and
transition interpretation across supported hosts, and use the repository's setup
review if it needs a dependency. No package, platform timezone API, or public
registration signature is selected here.

## Resolve scheduled wall minutes

Apply the reviewed field masks to whole Gregorian minutes on the zone's local
clock. Resolve each matching wall minute under the pinned rules. A wall minute
in a gap has no occurrence. A repeated minute has one occurrence at its first
UTC instant. Choose the first mapping before filtering against the UTC evaluation
interval. Starting after the first mapping cannot make a later mapping eligible.

One implementation can walk constant-offset segments of the requested UTC
interval in chronological order. Within a segment, examine its mapped local
minutes and resolve each match. Keep only the earliest mapping, provided it
belongs to the segment and lies within the interval. Use inclusive segment starts
and exclusive segment ends at transitions so neighboring segments cannot emit the
same instant. Evaluate offsets from the snapshot at full available precision,
including changes smaller than an hour. The UTC instant associated with a whole
wall minute need not itself be a whole UTC minute for historical rules with
sub-minute offsets.

The resulting instants are in UTC. The later store uses application identity,
schedule name, revision and the exact scheduled UTC instant as the stable
occurrence identity, as proposed in [DEC-08](DEC-08.md#1-proposed-scheduling-contract).
Receipt time, the evaluator's identity and the alias used to look up a zone do
not participate.

## Bound a recovery evaluation

Take persisted progress P and a fixed cutoff C, both UTC instants. Treat them
as supplied values. Evaluate exactly `(P, C]` rather than rounding either
endpoint. When C is at or before P, return an empty selection with progress P.
A revision begins with P equal to its activation instant, so it has no
historical catch-up.

| Missed-occurrence policy | Complete nonempty interval |
| --- | --- |
| Skip | Select none and count all matching occurrences as discarded. |
| RunOnce | Keep the latest matching occurrence, if any. Count earlier matches as discarded. |
| CatchUp | Require positive finite maximum count and age. Keep the newest matches within the age bound, return them in chronological order, and count excluded matches as discarded. |

For CatchUp, measure age against the same fixed C throughout, including matches
where `C - scheduledInstant` equals the age limit. Validate limits before
evaluation and keep retained memory bounded by the permitted count. Count
discarded occurrences as all distinct eligible calendar matches in the interval
minus those selected. This includes matches too old for CatchUp. A complete
evaluation with an empty selection can still advance through C. These policies
select **missed** occurrences. Ordinary due polling can use the same interval
matcher. A later driver must specify when to invoke recovery and when to admit
a live due occurrence, so Skip does not suppress scheduled work during normal
operation.

A long interval can require several bounded evaluation steps. Charge the step
budget for examining calendar candidates and advancing rule segments, even when
there are no matches. Keep a scan cursor, total match count, and at most the
policy's retained instants for this one evaluation. On continuation, reuse the
same revision, rules, P and C. A step ending early returns only continuation
state, with no authority to enqueue, discard, or advance progress. Cancellation
or a changed base discards the continuation. A restarted process can recompute
from the last committed P. The later store rechecks the active revision and P
and atomically commits the selected occurrences, discard count and proposed
progress after a complete evaluation. A conflict forces a fresh evaluation from
the committed boundary. No work budget or default catch-up limit is chosen here.

## Acceptance examples and handoff

| Fixture | Expected result |
| --- | --- |
| Intrinsic UTC, `* * * * *`, P=10:00:30 and C=10:05:00 | Five matching instants. Skip selects none and discards five. RunOnce selects 10:05 and discards four. CatchUp with count 2 and age three minutes selects 10:04 and 10:05 and discards three. With count 5 and the same age, it also selects 10:02 and 10:03. |
| P equals or exceeds C, then resume with C after P | First evaluation selects and discards nothing and preserves P. Only instants after P are eligible on resume. |
| `30 2 * * *` in pinned Europe/Berlin rules on 2026-03-29 and 2026-10-25 | No occurrence for the March gap. The October fold produces 00:30 UTC only. A scan from 01:00 to 02:00 UTC on that October day selects nothing for the repeated time. |
| Synthetic backward transition at 01:00 UTC from UTC+02:00 to UTC+01:30, `45 2 * * *` | The repeated 02:45 wall minute maps to 00:45 and 01:15 UTC. Emit only 00:45 UTC. |
| Incompatible snapshot, unknown zone or unavailable rule coverage | Reject evaluation before returning a batch or advancing progress. Repeat with the correct snapshot and get the same outcome as an uninterrupted run on that snapshot. |
| Identical fixed interval evaluated with different step budgets | Return the same chronological selection and discard count. Cancelling an unfinished scan exposes no partial batch. |
| Upgrade at boundary A with a valid old batch | Evaluate the old rules through A, with only the new revision eligible strictly after A. A mismatch or failed insertion preserves the old committed state and prevents the handoff. |

After review, implement reproducible rule binding and civil matching in the
existing runtime harness, then the pure recovery selector. Real SQLite tests must
prove atomic advancement, restart and revision handoff in the store slice.
Checked host registration, public policy spelling, and background wakeups
remain separate work.
