# Proposed host health and drain boundary for #93

**Status: proposal for review, not adopted or implemented.**
[#93](https://github.com/gajo357/dsharplang/issues/93) requires a health/status
contract before implementing bounded graceful draining. This document proposes
observable distinctions and evidence; it selects no endpoint, public status type,
HTTP response mapping, deployment platform, timeout default or production API.
The [plan](issue-93-plan.md) records this slice. #93 remains open. Adopted
[DEC-07](DEC-07.md#proposed-dependency-graph-and-startup) and the
[actor handoff](../DSharp_Actor_Runtime_Instructions.md) define target lifecycle
and ownership boundaries, not evidence that the current runtime supplies a host.

## Owners and states

#58 owns registry validation, dependency startup and host lifecycle; #67 owns
admission limits and explicit cooperative cancellation; #81 owns the optional
HTTP host; #132 owns Logger delivery and its bounded drain; #10 or a scoped child
owns optional setup and trusted commands. #93 consumes their reviewed interfaces
and must not create an alternative admission or execution path. Those issues remain
open implementation prerequisites. Lease/fence and restart semantics belong to
the relevant durable store/claim/execution owners, not a health endpoint.

The DEC-07 lifecycle `Created → Starting → Ready → Stopping → Stopped`, with
failed startup ending in `Failed` after cleanup, is conceptual rather than public
D# syntax. A future status contract must make clear which host and observation
time it describes. It must not report `Ready` merely because a process exists, a
port opened or a recipe was registered. Required eager dependencies, configured
outputs, registry validation and admission must all be ready according to their
owners before work is accepted. An unstarted optional/lazy recipe is not by itself
proof of failure; the required dependency policy must be explicit. A failed start
must not become ready while its acquired or partially acquired resources are being
cleaned. Redact secrets and internal dependency data from any exposed reason.

## Liveness, readiness and admission

**Liveness** concerns whether the selected host process can make the defined
minimum progress. **Readiness** concerns whether this host can currently accept
new work under its declared requirements and admission state. The exact progress
probe, dependency policy and transport mapping require review with their owners;
a downstream outage or full queue must not automatically be treated as proof
that a healthy process is dead. Conversely, an alive host may be starting,
stopping, unavailable or unable to admit work. A health read is observational: it
must not initialize lazy resources, execute a handler, bypass authorization or
mutate the queue merely to answer a probe.

A readiness observation is a point-in-time signal, not a reservation or a
promise that the next request will be accepted. A later admission call must
independently enforce the real gate and capacity atomically. When shutdown starts,
readiness must reflect the closed admission state before reporting successful
drain; a request racing that transition is either accepted under the owning
admission contract or rejected, never acknowledged without the corresponding
responsibility. Existing work, accepted work and a client's wait are distinct.
A caller timeout alone does not cancel an invocation, and rejecting a new request
does not cancel work already durably accepted. The queue's existing selection,
lease, fencing and retry policies remain authoritative.

A safe public/operational surface should distinguish at least starting, ready,
not-ready/stopping, stopped or failed, unknown/unavailable observation, and
incomplete shutdown. Those are conceptual categories for review, not adopted
serialized values. Details exposed to an operator versus an external probe must
be authorized and redacted by the applicable #85 and host contracts; no endpoint
or permission name is defined here. A stale cached observation must be identifiable
and cannot authorize a state transition.

## Proposed drain sequence

DEC-07 requires an explicitly configured host deadline measured with a monotonic
clock. A later implementation should make these milestones observable without
inventing durable guarantees:

1. Close admission and stop producers under the owning HTTP/queue gates. Record
   what was rejected versus accepted according to those gates, not by sampling
   a status flag. Prevent new replacement/startup operations from escaping the
   stopping boundary.
2. Request cooperative cancellation as allowed by the invocation contract and
   await tracked work and scopes while budget remains. A timed-out waiter is not
   itself cancellation. Keep current-owner and stale-completion fencing checks;
   lease expiry does not prove old work stopped, and a later attempt may overlap
   it. Do not dispose or reuse a resource still in use merely to claim a graceful
   stop. The store/claim owners determine lease expiry, release and recovery.
3. After producers drain, stop Logger admission. Allow Logger and its outputs at
   most the smaller of five seconds and the remaining host budget, report
   remaining drops independently without recursive logging, and release outputs
   before their shared RuntimeStore. Each output's noncooperating operation stays
   bounded/quarantined under #132; a late write is not presumed stopped.
4. Release other resources once dependents and outstanding generation leases
   finish, in reverse dependency order. Continue other eligible cleanup after a
   fault and preserve primary and cleanup observations safely. Do not dispose a
   dependency while a live consumer still uses it.
5. At deadline report **incomplete shutdown** with the facts known. Escalation or
   process termination is host/deployment policy, not proof that arbitrary foreign
   code stopped, all cleanup ran, logs were delivered or external effects rolled
   back. The next host relies on its own durable recovery/fencing contract; it
   cannot infer exactly-once effects from a previous health report.

The sequence does not fix public status names, timeout values other than the
existing Logger upper bound, a specific process-kill policy or a live resource
replacement protocol. Decisions about admission races, readiness degradation,
probe access and response representations must be reviewed with #58/#67/#81.

## Acceptance-to-evidence handoff

| #93 criterion | Evidence required in the owning implementation |
| --- | --- |
| Readiness and liveness | Use controlled startup/dependency barriers to test not-yet-ready, ready, failed or cancelled startup, failed required dependency, lazy optional dependency and stopping. Assert liveness differs from readiness, probes do not acquire resources, and a stale read cannot grant admission. |
| Stop and drain | Race HTTP and queue admission against the gate; verify accepted/rejected outcomes through their real contracts. Hold an invocation, a lease and a Logger output at barriers; test cooperative cancellation, no unsafe early resource release, Logger's smaller deadline, cleanup ordering and independent failure reporting. |
| Restart and deadline | Use a real selected store and process restart to test stale-owner/late-completion fencing and recovery. Separately hold an uncooperative handler or output past the deadline: report incomplete shutdown without claiming rollback, termination, release or delivery. Check unrelated host isolation. |
| Trusted setup and privacy | Review #10 paths, pinned dependencies and verifier commands, including deliberate failure rejection and clean run. Test unauthorized/detailed-health access, redaction and bounded responses. Preserve existing runtime, lease and idempotency tests. |

This table is a future test plan, not evidence that readiness, HTTP admission,
drain or restart is implemented. Exact public categories, probe semantics,
response mapping, detail disclosure, admission/dependency policy and escalation
remain decisions for their owners. Merging this proposal adopts none of them and
does not close #93 or satisfy its implementation prerequisites.
