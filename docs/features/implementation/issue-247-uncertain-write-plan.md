# Issue 247: controlled uncertain-write evidence

## Plan before implementation

Base `367bc0177458b854c3e358755648731106529666`. Open
[#247](https://github.com/gajo357/dsharplang/issues/247) asks for a
repeat-safe external write or explicit reconciliation when a write's outcome
is uncertain. Existing retry-boundary evidence covers a status operation,
not a write that took effect before the caller's cancellation. This bounded
test-only slice uses both existing factory-backed host fixtures and a controlled
loopback server with an in-memory operation identity and value.

Send one explicit POST; only after the server records its effect and a test
handler receives the response, hold that response and arm the caller's deadline. Assert
one server request and one effect, then explicitly retry the same identity and
value, and separately reject a conflicting value for the same identity. Assert
the retry does not duplicate the effect. Use bounded cancellation, deterministic
barriers, explicit object disposal and a valid local-only client path. The
server's behavior is a test fixture, not a production service, persistence,
adapter, general retry/idempotency policy or evidence of cancellation provenance
in the production API. Do not touch the prior unsafe cancellation/body
experiments or close #247. No existing tests, dependencies, security or verifier
changes are authorized.

Add one HTTP feature theory and precise status evidence. Run focused and full
HTTP verification, bootstrap, full and compiler checks in verified external
source-matching archives with external reports. Record actual results and local
isolation limits; exact-head hosted trusted HTTP base and real failure/clean
pilots remain required. Publish one unmerged draft.

## Verification

- The two focused host cases passed on three consecutive runs. After the
  fixture server recorded the write, a controlled handler held the response
  until the caller deadline; the first operation remained the only request
  until an explicit repeat. Matching identity/value returned the recorded
  fixture result, a conflicting value was rejected, and the effect count
  remained one. This is not production cancellation or provider evidence.
- The unchanged HTTP verifier exited 0: 2 baseline and 49 feature tests,
  retaining all 47 previous feature identities and adding these two. Its feature
  report was 71697 bytes. The exact-base trusted HTTP verifier staged and
  restored the candidate, but the pinned MCR image pull returned `Forbidden`
  before offline execution. Its hosted exact-head base run and real
  failure/clean pilot remain required.
- Bootstrap and documentation passed (223 files, 536 links); the full verifier
  passed 127 automation tests and locked restore, then the same MCR pull failed
  before isolation. The standalone compiler verifier exited 0 with 18 baseline
  and 512 feature cases (287/225), retaining all prior identities; reports were
  362762 and 275619 bytes. All checks ran from verified external snapshots with
  external reports. No existing test or trusted verifier was changed.
