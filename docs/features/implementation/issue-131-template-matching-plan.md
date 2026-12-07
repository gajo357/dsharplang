# Issue 131: structured-template field matching proposal

## Plan before drafting

Base `cf80422df1d856926d5625d5fe6145c1365e855b`. Open
[#131](https://github.com/gajo357/dsharplang/issues/131) requires checked
structured templates and eager named-field capture. Its existing
[LogEvent proposal](issue-131-logevent-proposal.md) describes the target but
leaves field/key comparison and concrete checking unresolved. The
[pipes/logging target](../DSharp_Pipes_and_Logging.md#7-caller-api-and-templates)
is a specification, not an implemented Logger. #37/#38/#41 and #137 are
closed; #45 remains open, #78/#79 were owner-closed without all proposed
implementations, and logging/runtime setup, codec and delivery remain separate.
This is independently reviewable in-flight contract work, not authorization
to implement those pending prerequisites.

Propose ordinal case-sensitive matching of a template placeholder to an
explicit event field, including duplicate detection, escaped braces, missing
fields, repeated placeholders and scope separation, with illustrative cases
and future verification. Preserve the target's eager once-only source order,
nonwaiting submission and no general variadic-call change. Restrict this choice
to structured template/event field names: do not decide arbitrary map-key
comparison, output serialization, public syntax, runtime delivery or diagnostic
codes. This proposal is not effective until reviewed and merged and does not
implement or close #131. The target defines named-field spelling illustratively;
this document must not make it into implemented source behavior.

Map #131 template and evaluation acceptance to future positive, negative and
executed evidence; keep event schema, resource scope, codec and delivery gates
explicit. Only the new proposal and this/parent plan change; implementation
status remains reserved for tested behavior. Preserve source, tests, pinned
dependencies and trusted verification. Run bootstrap, full verifier and
compiler verifier only in a verified external source-matching archive with
external reports. Record actual outcomes and require exact-head hosted checks
and pilots if local isolation is unavailable. Leave one unmerged draft.

## Verification

- Reviewed the current logging target and the earlier #131 LogEvent proposal.
  The examples describe proposed matching, not executable Logger behavior; no
  map-key, codec, provider or public syntax is selected here.
- From a verified source-matching external archive, bootstrap passed and
  documentation validation passed for 217 files and 528 local links. The full
  verifier passed 127 automation tests and locked restore; the pinned MCR SDK
  image pull then returned `Forbidden` before isolated compiler verification.
  Exact-head hosted checks and trusted pilots remain required.
- The unchanged standalone compiler verifier exited 0 from that archive: 18
  baseline and 504 feature tests (280/224), no failures or skips. Both feature
  partitions retained all corresponding previous test identities; reports were
  353558 and 274373 bytes. No implementation, existing test or verifier changed.
