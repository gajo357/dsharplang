# Proposed handoff from SQLite schedule recovery to live processing

[Issue #869](https://github.com/gajo357/dsharplang/issues/869) scopes the next
review for [durable cron occurrence creation](https://github.com/gajo357/dsharplang/issues/70).
The existing [missed-occurrence selector](issue-841-schedule-calendar-policy.md)
and [checked binding](issue-855-schedule-binding.md) remain the basis for
recovery and enrollment. The proposal covers one trusted driver for a checked
schedule in its owning ready host and SQLite store.

## Move from recovery to live processing

Persisted progress P is the evaluated UTC boundary. The driver captures a UTC
cutoff C when it begins observing the schedule after startup or a loss of
continuous observation. Complete recovery of (P, C] under the stored policy
before admitting live work. Reuse that C across scan steps and retries while
observation is continuous. If C is at or before P, recovery leaves P unchanged.
The first live interval begins strictly after the committed progress, including
when that progress is already ahead of C.

The driver owns the decision that observation has been continuous since C.
While recovery runs, the driver may retain that observation for later live
evaluation. If it cannot establish continuity across any part of that time,
it must recover through a new cutoff before resuming live work. A ready host,
a matching binding, a saved progress row, or the length of a clock gap alone
does not establish continuity. Ordinary wakeup delay while the driver has
continuous observation is included in live work. The later driver review must
define how it establishes observation, distinguishes a delayed wake from a
loss of observation, and obtains its UTC cutoffs. No time tolerance is implied.

Continue from the committed lower bound, with no unevaluated gap before a live
interval. Each live cutoff is fixed for its evaluation and must be within the
observed interval. A cutoff at or before P admits no work and preserves P.
Resume only after the clock reaches a point strictly after P. While a running
driver retains continuous observation, failed writes and stale scans retry the
uncommitted interval in the same mode. On restart or loss of observation,
discard outstanding scans before taking a new recovery cutoff. Recovery can
apply the missed policy to formerly observed but uncommitted work. Committed
queue work and progress survive independently of the driver's observation.

## Bound live work and preserve the transaction

Use the pinned calendar to select every match in (P, C] during live processing.
Skip, RunOnce and CatchUp apply only to the missed interval. Live batches use a
positive explicit size bound and the same bounded candidate and rule-segment
evaluation model as recovery. Take the earliest matches in chronological
order. Upon reaching the batch limit, complete the prefix through its last
match. If the scan exhausts the interval first, complete it through C, even
with no matches. Start the next batch strictly after the committed prefix
boundary and reuse C until that cutoff is drained. Changing the evaluation step
budget does not change a completed prefix. Cancelling an incomplete prefix
exposes no work or progress.

Commit each completed prefix through the existing same-store occurrence
transaction pattern. Compare the expected application, active definition,
binding, progress and discards before inserting. Insert all selected queue
requests and occurrence identities and advance progress atomically. Live work
leaves the discard total unchanged. Continue to pin the exact route, encoded
payload, queue policy and scheduled UTC instant. Queue execution, eligibility
and retry use the ordinary queue contract. A stale scan commits nothing.
Reread the bound state before retrying and continue live only while the same
revision and observation cover the remaining interval. A different active
revision requires a fresh binding and handoff.

Serialize recovery, live scans and lifecycle transitions for a schedule under
one trusted driver. The store's conditional transaction guards stale writes
and duplicate occurrence identities. Choosing the correct mode when independent
drivers disagree requires a separate coordination contract.

## Keep revision boundaries intact

For a continuously observed replacement, drain the old live interval through
activation instant A, then activate at A with no unmaterialized old interval.
If observation was lost, the existing replacement transaction instead
finalizes the old unmaterialized interval under its stored recovery policy.
The old revision owns A, and the replacement starts at A and owns only later
instants. A failed activation leaves the old revision and previously committed
batches intact. Deactivation still abandons its unmaterialized interval at the
supplied boundary. A removed revision's scan cannot admit work, and already
queued work survives both lifecycle operations.

## Acceptance examples

All examples use a controlled clock and fixed UTC instants. The runtime slice
can verify bounded calendar selection. The SQLite slice must verify the commit
and reopen behavior with the owning host and real queue.

| Input or boundary | Required evidence |
| --- | --- |
| Minute schedule, P=10:00, C=10:03, then continuous observation through 10:05 | Skip discards three, RunOnce selects 10:03 and discards two, and CatchUp with count 2 and age 1 minute selects 10:02 and 10:03 and discards one. All three then select 10:04 and 10:05 as live. The discard count is unchanged by live work. |
| Live minute schedule, P=10:03, C=10:08, batch limit 2 | Commit 10:04–10:05, 10:06–10:07, then 10:08. Repeating through 10:08 inserts nothing. A completed interval with no match advances only to its supplied cutoff. |
| Clock reads 10:04 after progress has reached 10:05 | No new work or progress change. With observation intact, 10:06 is the next eligible live minute. |
| Observation lost after committing through 10:05, restart at 10:08 | Recover (10:05, 10:08] under the missed policy. Shift back into live processing strictly after 10:08. Keep all previously committed queue work. |
| Pinned civil rules with a gap and a fold | Live and recovery use the same calendar. The gap adds no occurrence. A repeated wall minute maps only to its first UTC instant, even when later processing starts between the two mappings. |
| Process exit before or after a live batch commit | Reopen and verify either the old boundary with no batch or the new boundary with every invocation. The next recovery starts from that committed boundary and never duplicates an already enqueued instant. |
| Cancellation, failed insertion or stale definition, binding or progress | An incomplete scan advances nothing. A failed transaction leaves the entire batch uncommitted. A stale scan cannot advance or insert against changed state. |
| Live and missed replacement through A, then deactivation | The old binding alone owns A. Exercise a live drain and an old-policy finalization separately. The replacement first admits an instant after A. Deactivation rejects stale scans and retains queued work. |
| Queue attempt fails for a live occurrence after reopen | The ordinary retry uses the committed invocation and original scheduled instant with no additional schedule occurrence. |

## Follow-up scope

Review the classification and commit boundaries here before implementing them.
A pure live selector and a bound SQLite commit are separate implementation
slices. A later driver review owns the observation mechanism and its clock and
wakeup behavior. Compiler-emitted registration, public method and policy
spelling, production IANA loading, distributed drivers, and background polling
stay outside this proposal.
