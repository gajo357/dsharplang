# Issue 80: outbound HTTP resource contract

## Plan before drafting

Base: `047ad90b20c08081ef425dcaa807e717529ea370`. This is a design-only,
reviewable proposal for [#80](https://github.com/gajo357/dsharplang/issues/80),
not an implementation or adoption. The issue explicitly allows contract review
before setup child #246. Actor handoff #239 and lifecycle #17 are merged; the
resource ownership and host-registry boundaries in open #45 and #58 must be
respected, but their implementation is not a prerequisite for proposing this
contract. Review #16, #17, #239 and #80 and distinguish their existing rules
from proposed adapter behavior. #246 owns dependency/test-project setup, and
#247 owns production implementation. Keep #80 open through both children.

Draft `docs/features/implementation/issue-80-proposal.md` with named-client
registration and pooled lifetime, operation ownership/disposal, cancellation and
error distinctions, retry/write uncertainty, isolation and a verification map.
Record exact open choices and defer D# spelling, timeout values, streaming,
production host registration and durable schema to their respective owners.
Do not silently adopt a protocol, modify runtime/compiler code, add dependencies,
change tests or claim executable behavior. A technically complete proposal may
be reviewed even while downstream implementation or unrelated codec decisions
remain outstanding.

Acceptance mapping: #80 AC1 maps to finite configured client registrations and
factory acquisition; AC2 to resource ownership and cleanup on all exits; AC3 to
explicit deadline/cancellation/error classification and write uncertainty; AC4
to opt-in retry limits and independent web/background-host test requirements.
Map each requirement to a concrete future #246 or #247 negative and positive
test, including concurrent isolation. Run bootstrap, full checkout verifier,
guarded compiler and runtime/SQLite checks per AGENTS and record actual results
and any environment limitation in this plan and the draft PR. No closing keyword.

## Verification results

The two-file proposal states its non-adopted scope and maps #80's requirements
to future #246/#247 positive and negative evidence. It distinguishes the merged
handoff's mandatory factory and lifetime rules from proposed response, failure,
retry and cancellation choices. Bootstrap and `git diff --check` passed.
Documentation verification passed 142 files and 322 links; all 77 automation
checks passed. The guarded runtime run passed 2 baseline and 393 feature tests
(508866-byte feature report); SQLite passed 1 baseline and 56 feature tests.
The guarded compiler run passed 18 baseline and 431 feature tests in
identity-checked partitions of 245 and 186, with reports of 312869 and 230345
bytes. No source, dependency, existing test or verification guard changed.

The full verifier in the Git checkout and an exact-base isolated compiler
attempt restored but the pinned MCR image pull returned `Forbidden` before
container execution. Neither establishes an isolated clean/failure pilot; hosted
checks must provide that evidence. The proposal alone does not adopt a public
contract or complete #80.
