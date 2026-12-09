# Host-owned Logger delivery boundary for #132

**Status: implementation planning only.** [#132](https://github.com/gajo357/dsharplang/issues/132)
owns the bounded transient Logger and output lifecycle; the
[plan](issue-132-plan.md) records dependencies and future evidence.

## Current evidence and missing integration

The [logging target](../DSharp_Pipes_and_Logging.md#9-startup-configuration-and-output-plugins)
describes desired host-owned delivery and initial limits. The owner-closed
[#131 event proposal](issue-131-logevent-proposal.md) does not implement or
adopt the public event/codec contract. The [#56 audit](issue-56-acceptance-audit.md)
records scoped executor evidence with substitute bindings, not a production
host or provider registry. #58's production registration/binding and an
approved Logger/output setup remain necessary. Existing compiler logging
examples and test callbacks do not establish a runtime Logger, output
lifecycle or durable delivery.

## Admission and per-output delivery

One Logger belongs to each host and uses the actor runtime's approved scheduling
infrastructure. Producers capture through the actual event contract and do
not wait for output I/O. No logging configuration selects the target's Info
and console behavior; an explicit output list replaces defaults and an empty
list disables delivery. Bootstrap diagnostics do not become a replay backlog.
Startup resolves and validates output resources before traffic; failures need
bounded cleanup through the host's actual lifecycle. This plan chooses no
public registration spelling, new package, serializer or provider mechanism.

The target specifies per-admission and per-output bounds by both event count
and canonical bytes; active batches count. Capture/event-size rules belong to
#131 and the supported codec, so a runtime count cannot silently assume an
unavailable representation. Overflow, terminal rejection, retries and shutdown
loss need distinct independent diagnostics. Per-output state and retry must
not block a healthy output or the producer, and no unbounded task/backlog may
substitute for bounded admission. Exact initial values in the target are
requirements for future implementation, not evidence of present behavior.

The output contract describes whole-batch acceptance under the configured
output's destination guarantee. A failed or ambiguous remote write can already
have effects; retries preserve event identity but may duplicate effects. Do not
infer partial acknowledgement, exactly-once delivery, durable audit or
cross-store atomicity. Database output and retention remain #133, not a hidden
prerequisite for console-only Logger.

## Deadline, quarantine and shutdown

Only one write may be in flight per output. A deadline or cancellation request
is not proof that a noncooperating write terminated. Until that operation
actually returns, quarantine that output and do not overlap a retry; its bounded
backlog and drop accounting still apply. A late success or failure is observed
under the approved lifecycle, not silently relabelled as an unambiguous remote
rollback. Failed outputs must not recursively log their own diagnostics through
Logger; independent rate-limited fallback diagnostics need their own bounded
and redacted path.

Drain producers before stopping new Logger admission, then attempt bounded
output drain under the host's remaining deadline. Report unsent/dropped work,
release output resources before a shared RuntimeStore and preserve failures
according to the approved host lifecycle. A bounded shutdown cannot promise a
noncooperating foreign write has stopped; provider resource safety and any
post-timeout quarantine must be proven by their actual owners. No actor queue
completion or durable producer receipt is claimed.

## Evidence handoff

- Start two isolated hosts with defaults, explicit outputs and an empty list;
  use a blocked fake output and barriers to show producer nonwaiting and
  independent healthy-output progress without a process-global locator.
- Check event/byte admission and each output backlog at exact boundaries,
  including active batches, overflow and dropped-event accounting. Use the
  approved canonical codec, not an invented byte-count approximation.
- Drive transient, terminal, thrown and timeout outcomes using a controlled
  clock. Hold a timed-out operation past its deadline and prove the same output
  never overlaps a retry before the original returns; stable IDs and possible
  remote duplication remain visible in the test oracle.
- Fail startup after partial acquisition and test cleanup. During shutdown hold
  producers and outputs separately to verify ordering, bounded deadline,
  independent fallback diagnostics, loss reporting and release order.
- Test reentrant or failed diagnostic paths defensively with benign fake
  outputs, ensuring fallback bypasses Logger and cannot recurse or leak secret
  fields; no exploit reproduction or provider-specific behavior is needed.

These are future tests against approved host/runtime setup. This planning slice
completes neither #132 nor its actual prerequisites.
