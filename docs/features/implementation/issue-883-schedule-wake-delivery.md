# Proposed wake delivery for an observed SQLite schedule

[Issue #883](https://github.com/gajo357/dsharplang/issues/883) continues the
[observation contract](issue-875-schedule-driver.md) under
[#70](https://github.com/gajo357/dsharplang/issues/70). The proposal covers
one active checked revision in its owning ready host and SQLite intake.

## Give each observation a lifetime

The trusted embedding explicitly begins observation through the owning
host and keeps a distinct identity for that lifetime. Register the wake
source against that identity. Its callback only requests a turn for that
observation. It does not call the driver, supply a cutoff, access SQLite
or run a handler. A callback arriving before begin has completed cannot
admit a step. Begin requests an initial recovery turn even if the wake
source is silent.

The embedding vouches for continuity and revokes it before another step
when continuity is uncertain. Platform loss signals and the wake source
are separate inputs. The driver still samples its injected UTC clock
and owns the cutoffs. Neither timing jitter nor a gap between callbacks
changes observation by itself. Process restart always starts with no
active observation.

## Bound each turn

The owning embedding admits at most one driver or lifecycle operation at
a time. For the active observation, use one pending turn request and
coalesce duplicate wakes while it is pending. Taking that request clears
the pending state before invoking the driver, so a wake during the step
can request a subsequent turn. Checking the observation identity and
consuming the request are part of the same admission decision. A stale
callback cannot clear a request belonging to the current observation.

An admitted turn takes at most one driver step with a configured positive
evaluation budget. The driver retains its positive live batch cap.
A `Continue` outcome requests another turn for that same observation
after returning control to the owner. Coalesce it with a concurrent wake.
Once an interval completes, take a new step only for a pending wake or
an explicit owner request. For a pending replacement, a drained interval
lets the owner attempt activation under its fixed boundary.

Surface `Retry` and failures to the owner. A pending wake or continuation
cannot immediately retry a failed step without the owner admitting another
attempt. The owner can rearm processing after a controlled retry signal
while continuity still holds, or revoke observation. A retry uses the
driver's existing reread and fixed-cutoff behavior. Retry delay and failure
classification are outside this proposal.

## Fence loss and lifecycle changes

Revocation closes admission and invalidates pending requests for that
observation. An already admitted operation settles before the owner ends
observation. Its committed SQLite effects remain durable. Once revoked,
late wake callbacks and continuations from the old lifetime are ignored,
including callbacks a source could not withdraw. The next successful
begin uses a fresh lifetime and recovers from durable progress.

Serialize host shutdown, replacement and deactivation with driver steps.
Shutdown closes admission before waiting for the current step and ends
observation before releasing the owning resources. No queued turn may
begin while the owner is finalizing a lifecycle operation. A continuously
observed replacement may take bounded drain turns through its fixed
boundary. Ownership then ends for the old revision when activation
succeeds, or when reconciliation finds it was replaced after an ambiguous
result. Use a fresh observation for the new binding. Successful deactivation
ends the old observation and preserves queued work. When the operation fails
and the old binding remains, admit further work only under the driver's
existing reconciliation rules.

## Acceptance examples

| Controlled input | Result in the later implementation |
| --- | --- |
| Begin at 10:03 with a Skip schedule committed through 10:00 and no callback | The initial turn begins recovery and advances through 10:03 under Skip. |
| Duplicate wakes during an incomplete scan and a wake during the final step | Only one pending turn is retained. The wake during the final step can start another interval. No callback runs a step directly. |
| Minute schedule with a five-minute live interval and batch cap two | Consecutive bounded turns drain the same cutoff with at most one commit per turn. The owner can revoke observation between turns. |
| Revoke after progress reaches 10:05 and begin at 10:08 | The missed policy applies through 10:08. Invoking retained old callbacks before or after the new begin cannot advance either interval or consume the new wake. |
| Cancel before commit, or lose the response after commit, then revoke | Reopening SQLite shows either no batch or the entire committed batch. A fresh begin resumes at committed progress and preserves queue identities. |
| Stop, activate a replacement, or deactivate while a turn is queued | The admitted operation order determines permitted writes. Once the old observation ends, its queued turn cannot admit more old work. |

Verify these cases with a manual wake source, controlled clock and SQLite
commit barriers. Choose no timer, platform continuity detector or public
registration surface in this proposal.
