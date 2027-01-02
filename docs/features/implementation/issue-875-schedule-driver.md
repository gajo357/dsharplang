# Proposed observation contract for a checked SQLite schedule driver

[Issue #875](https://github.com/gajo357/dsharplang/issues/875) continues the
[recovery-to-live contract](issue-869-schedule-due-and-missed.md) under
[#70](https://github.com/gajo357/dsharplang/issues/70). The driver would use the
existing [checked binding](issue-855-schedule-binding.md) and
[conditional SQLite commit](issue-873-plan.md). Its input is one already active
schedule revision in an owning ready host and intake.

## Establish observation explicitly

One trusted embedding owns the driver and serializes its calls for that
application, schedule and store. It explicitly begins observation when it
can vouch for the binding and its continued responsibility for processing
that schedule. It signals loss before the next step when the host loses
readiness, ownership is released, or the embedding can no longer vouch for
continuity. Process restart always requires a new begin. Host readiness,
matching persisted data, a callback arrival and elapsed clock time are
insufficient to establish observation.

A wake just asks the driver to take a step. A delayed wake within the same
observation leaves the interval eligible for live evaluation. A wake after
loss leaves the driver inactive until the embedding begins again. The
embedding may end observation conservatively whenever its continuity signal
is uncertain. The driver does not infer a grace period or detect system
suspend from clock differences. The future integration that supplies wakes
must define its own reliable loss signals before enabling the driver.

## Sample time at interval boundaries

Under the same serialization, beginning observation samples the injected
UTC clock once and records that recovery cutoff in memory. Recovery starts
from current committed progress and applies the stored missed policy
through the cutoff. This cutoff stays fixed across scan steps and retries.
The driver enters live mode only after confirming the recovery commit or
observing that the same bound revision has already reached the cutoff.
A persisted boundary ahead of the reading stays ahead.

When live with no pending cutoff, a step samples that same clock and captures
a cutoff for the next interval. Use UTC instants, preserving the clock's
precision. Calendar matching uses the frozen rules. Every batch and retry
draining this interval uses the same sample. When the interval is fully
drained or already covered by committed progress, a subsequent step can
take a new sample. A repeated or backward reading admits no new work
while progress is at or ahead of the reading. It does not itself end
observation. The next forward interval begins strictly after committed
progress. A caller may supply work budgets and request a wake, but it
does not supply scheduler clock readings or stored invocation data.

## Step within explicit bounds

One step advances at most the supplied positive evaluation budget and
attempts at most one completed transaction. Live selection also has a
positive occurrence limit per transaction. An incomplete scan is retained
in memory for a later step and has no durable effect. A committed live
prefix may leave more work under the same cutoff. Report that another step
can continue without waiting for a new observation or clock reading.
Return control between steps, including after a stale or failed commit.
The caller decides when to invoke the next step. There is no internal timer
or loop that drains an unbounded backlog in a single call.

Start each new scan from the owning store's checked snapshot. A conditional
write that reports stale state requires discarding that scan and reading
committed state again. A failed or ambiguous commit also requires rereading
before continuing. Use the original cutoff and mode if the binding and
observation still hold. Committed progress is authoritative, so retry after
an ambiguous commit cannot recreate the committed prefix. A changed or
missing active binding ends this driver's use of that revision. Surface
the mismatch to the embedding so it can resolve the active revision before
beginning again.

Cancellation before commit leaves SQLite unchanged. Drop the incomplete or
cancelled scan and keep the pending cutoff only while the embedding still
holds observation. If cancellation accompanies shutdown or uncertain
continuity, end observation. Loss drops pending scans and cutoffs even with
remaining work. On a new begin, recover from the persisted boundary through
the newly sampled cutoff, so the missed policy can apply to work left
uncommitted under the previous observation.

## Serialize lifecycle transitions

The embedding orders steps, observation loss and lifecycle requests under
the same ownership. A loss or lifecycle request admitted first prevents
later commits from its superseded scan. A completed transaction that was
admitted first remains durable. This is local serialization with the
existing store fences. It does not coordinate competing owners.

For a continuously observed replacement, serialize a handoff through a
fixed boundary A sampled by the owner from the same clock. Finish the
observed old interval through A before activating the new revision. If an
already accepted cutoff or committed progress is later than the reading,
defer the handoff until a boundary covers it. Preserve A across the bounded
drain. If observation is lost before activation, abandon the pending live
drain and use the existing old-policy replacement path at a valid boundary.
If activation fails, the old revision and its committed prefix remain.
The old revision owns A. Start the new binding from its committed
activation boundary, with an explicit begin and recovery through the
current clock before its first live step. Deactivation uses the existing
abandonment transaction at a valid boundary and ends that revision's
observation upon success. In both cases, committed queue work is preserved.

## Acceptance examples

Use an injected fake clock, manual steps and controlled SQLite transaction
barriers. These cases describe the evidence required from implementation.

| Boundary | Expected result |
| --- | --- |
| Skip schedule, progress 10:00, begin at 10:03, next wake at 10:08 | Recovery through 10:03 discards three. With continuous observation, live processing creates 10:04 through 10:08 even if no wake arrived during those minutes. |
| Same readings, but explicit loss after recovery and a new begin at 10:08 | Recovery discards 10:04 through 10:08 under Skip. Wakes between loss and the new begin commit nothing. |
| Recover through 10:03 over several one-unit steps while the fake clock moves | Recovery remains fixed at 10:03 for Skip, RunOnce and bounded CatchUp. A live batch of size two captured at 10:08 first admits 10:04 and 10:05. Further steps drain 10:08 before sampling again. |
| Clock rolls back to 10:04 after progress reaches 10:05 | Neither a live step nor a new recovery at 10:04 moves progress back. The first eligible live match after forward time resumes is 10:06. |
| Lost response after committing a prefix, or stale state before writing | The next step reads persisted progress and uses the fixed cutoff if observation still holds. Reopening SQLite verifies that occurrence rows, queue submissions and progress describe the same prefix. |
| Cancel a scan or stop the process at a commit barrier | Cancellation before commit writes nothing. Restart begins a new observation. Only uncommitted intervals enter recovery, and ordinary retry retains the identity of committed queue work. |
| Replace after live draining, or lose observation during the drain | The old binding owns the boundary under the appropriate path. The new binding starts strictly after it. Force a failed activation and verify old progress remains. After deactivation a stale scan cannot admit work. |

This proposal covers the internal contract. Driver implementation, automatic
wakeup and host wiring, public registration, and distributed coordination
remain separate.
