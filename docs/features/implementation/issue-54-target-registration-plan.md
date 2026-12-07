# Issue 54: public target registration decision

## Plan before drafting

Base: `048ef70cb432b333c32432e33006471c4d95b054`. The owner of
[#54](https://github.com/gajo357/dsharplang/issues/54) requests checked,
explicit public-target registration and ordered specializations; the merged
comparison is unadopted and implements neither. Select a bounded source form
and static checking boundary for that portion, effective only after review and
merge. Do not claim compiler implementation or issue completion.

Adapt the handoff's illustrative fluent shape to
`config.Register<A>().SpecializeWith<B>()` on an explicitly typed
application-configuration receiver. The current parser reserves `app`, so
the receiver name is illustrative rather than part of the spelling. Specify
ordinary method precedence, one exact actor type argument, flat source order,
checked Handle identity and predicate requirements, and no implicit target or
subscription. Leave creation of the configuration receiver, subscriptions,
resource/provider syntax, policies, routes, transport, stable durable identity
and runtime binding to their owners. Do not infer missing implementations from
closed issues. Probe only what the current compiler can actually demonstrate.

Run bootstrap, full verifier and unchanged compiler verifier, validate docs and
the diff, and record actual results and local isolation limits. Preserve existing
tests, trusted checks and untracked user files; publish one draft for review.

## Verification

- The current CLI accepted an ordinary record receiver control, rejected its
  `config.Register<Worker>()` call with DS2018, and rejected a local identifier
  `app` as reserved. These are observations of existing code, not support for
  the proposed configuration capability.
- Bootstrap, documentation (202 files and 487 local links) and all 127
  automation tests passed. Full verification restored packages but the pinned
  MCR SDK image pull returned `Forbidden` before isolation.
- The unchanged compiler verifier passed from an exact-source short archive:
  18 baseline and 500 feature tests (276 and 224), preserving all 500 prior
  feature identities. Feature reports were 348536 and 274373 bytes. Exact-head
  hosted checks and trusted pilots remain necessary evidence.
