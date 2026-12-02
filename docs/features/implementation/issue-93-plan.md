# Issue 93: health and bounded drain proposal

## Plan before drafting

Base: `ac9f2ecd3990b87aa9667b7d7cc5bbd5ba7a7b10`.
[#93](https://github.com/gajo357/dsharplang/issues/93) requires an exact
health/status contract before implementation. Draft an independently reviewable,
unadopted proposal; do not implement a host or endpoint, select a deployment
platform, adopt public status types or close #93. Its #58 registry/lifecycle,
#67 cancellation/admission, #81 HTTP and applicable #10 setup implementation
gates remain open. #132 owns Logger delivery/drain; #93 coordinates its lifecycle,
not its implementation. A proposal does not satisfy those prerequisites.

Draft `issue-93-health-proposal.md` using adopted DEC-07, the actor handoff and
#93/#58/#67/#81/#132 issue criteria. Distinguish liveness, readiness and admitted
work; describe startup failure, dependency failure and gate races honestly without
inventing a public endpoint. Map admission stop, cooperative cancellation,
tracked work, leases/fencing, reverse dependency cleanup, bounded Logger drain
and deadline escalation to existing owners. A deadline is not evidence that
foreign work stopped, effects rolled back, resources were disposed or logs were
delivered. List data exposure/authentication, clock, endpoint and policy choices
as unadopted. Map each acceptance criterion to controlled barriers and real
restart/stale-owner evidence before a later implementation claims it.

Only this plan and proposal change. Preserve source, tests, dependencies, trusted
verification and implementation status. Run bootstrap and full verifier in the
actual Git checkout, guarded compiler/runtime/SQLite checks in a fresh short
snapshot, and an exact-base isolated compiler attempt. Record actual outcomes and
limitations. #93 stays open.

## Verification

- Bootstrap and documentation checks passed (152 files, 336 local links).
  The full verifier ran in the Git checkout and all 77 automation tests passed;
  its isolated compiler restored but the pinned MCR pull returned `Forbidden`
  before container execution. This is not an isolated-test pass.
- Guarded runtime passed 2 baseline and 393 features (508,866-byte feature
  report); SQLite passed 1 baseline and 56 features. Guarded compiler passed
  18 baseline and all 432 features in identity-checked 246/186 partitions
  (314,125 and 230,345 bytes). No existing test or guard was changed.
- The exact-base compiler verifier from `ac9f2ecd3990b87aa9667b7d7cc5bbd5ba7a7b10`
  restored, then the pinned MCR image pull returned `Forbidden` before container
  execution. Hosted exact-head isolation remains required.

This proposal does not adopt a public status API, implement health or draining,
close #93, or satisfy its implementation prerequisites.
