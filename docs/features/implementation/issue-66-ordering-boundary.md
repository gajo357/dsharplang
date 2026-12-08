# Public-target ordering boundary for #66

**Status: implementation planning only.** [#66](https://github.com/gajo357/dsharplang/issues/66)
addresses shared ordering and concurrency for a public target, not a separate
queue per selected implementation. The [plan](issue-66-plan.md) records scope,
dependencies and the future evidence map.

## Existing boundaries and missing integration

The [actor handoff](../DSharp_Actor_Runtime_Instructions.md#execution-guarantees)
assigns FIFO, ordering, per-key concurrency and admission limits to the public
target across specializations; an implementation-specific constraint may only
further constrain it. The runtime store's provisional volatile ownership model
serializes transitions within one object but does not establish a production
scheduler, per-target permits, durable order or multi-host coordination. Its
stored key is not itself an ordering guarantee.

The owner-closed [#65 plan](issue-65-retry-boundary.md) does not implement retry,
and the [#53 policy proposal](issue-53-policy-proposal.md) is not checked
production policy metadata. Durable acceptance, claims, outcomes, execution,
registration and provider integration also remain absent. An isolated FIFO
claim query or a caller-supplied fixture cannot prove the public-target rule.

## Ownership, progress and awaited descendants

When an approved policy requires exclusive ordering, the logical head for a
public target/key must remain protected through a delayed retry or pending
wait until completion or an approved skip/abandonment. Merely claiming in FIFO
order is insufficient if later work can finish or perform effects before that
head. The precise order identity, key representation, skip operation and
provider transaction contract remain with their owners; this note does not
adopt a public API, schema or new ordering mode.

Default and specialized actors compete under the same public target/key and
its applicable budget. A stricter implementation limit is additional, never a
way to loosen the public rule. A blocked head for one key must not globally
serialize independent keys or unrelated routes. Capacity/active execution and
logical ordering ownership are distinct: releasing a worker during a delayed
retry or asynchronous wait must not silently release an exclusive ordering
promise. Host, deployment and key scopes must be advertised only where the
provider can actually enforce them; initial SQLite guarantees are single-host.

An awaiting ancestor retains any exclusive target/key ownership promised by
its route without occupying a worker thread. Before a descendant requiring the
same exclusive permit can wait indefinitely, the actual ancestry/permit check
used by #57 must reject that re-entry under its approved fault contract. Other
scheduling cycles need bounded waits; this is not complete deadlock detection
or restored continuations after restart. Cancellation, explicit abandonment,
retry policy and operator controls stay with #67, #65 and #71 respectively.

## Integrated evidence handoff

- Use real committed work, separate claimers and barriers to run distinct
  selected implementations for the same public target/key. Measure actual
  overlapping Handles and effects, not just claim order; show the approved
  public and tighter implementation limits both hold.
- Hold or delay a head across a retry and restart; assert a later item for the
  same key cannot overtake the promised boundary while another key and another
  route continue. Test an approved skip/abandon action only through its owner.
- Suspend an ancestor in an actual asynchronous Invoke, confirm its exclusive
  permit remains reserved without a worker thread, and exercise a descendant
  requiring that permit. Verify the approved explicit re-entry result, plus
  progress of unrelated routes; test other cycles only under bounded waits.
- Race multiple claimers and restart using the same public target/key across
  specializations. Inspect durable state and maximum simultaneous executions;
  test provider capability rejection instead of reporting unsupported
  deployment-wide or multi-host guarantees from single-host SQLite.
- Exercise failure, cancellation and stale attempt interactions through their
  real owning contracts. A lease expiry alone does not stop a stale handler or
  undo an external effect, and the ordering test must not assume it does.

Real-store integration and controlled barriers are needed for these claims.
This planning slice completes neither #66 nor its actual prerequisites.
