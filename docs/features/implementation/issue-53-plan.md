# Issue 53: checked actor policy metadata

## Plan before drafting

Base `27431a48cfd3faa8564905b44197ea0d94c42cb0` (`origin/main`).
[#53](https://github.com/gajo357/dsharplang/issues/53) requires checked public
target policies and safe tighter implementation constraints. Its listed #239,
#51, #52 and #14 prerequisites are closed; #52's owner closure did not
implement HTTP Dispatch descriptors or the codec, and this proposal does not
depend on or claim either. #54/#58 own registration/startup and #64–#67 own
runtime enforcement.

The current compiler has checked actors and trigger candidates but no adopted
policy spelling or policy metadata. [DEC-04](DEC-04.md) freezes target-wide
ordering, bounded retries and provider capability principles without universal
defaults or concrete field syntax. Independently propose a reviewable policy
metadata boundary in `issue-53-policy-proposal.md`: separate checked public
guarantees from optional implementation limits and provider requirements;
identify unresolved syntax, bounds, key selection and inheritance choices;
and map the issue's acceptance criteria to future compiler and runtime evidence.
Mark all additional choices unadopted. Do not change the compiler, test baselines,
runtime, configuration, public syntax or provider contract; do not close #53.

Check an illustrative policy-shaped input against the exact current compiler
without treating it as approved grammar. Run `bash .github/ai/bootstrap.sh`,
`bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, documentation
validation and `git diff --check`. Preserve existing trusted verification,
record actual outcomes and local isolation limits, and leave one draft for
independent review.

## Verification

- At source matching the base, a policy-shaped input was rejected at the
  opening brace with DS1002 (`Expected '(', found '{'`). This is a current
  parser observation, not accepted syntax or implementation evidence.
- Bootstrap passed. The full verifier passed documentation (198 files, 482
  links), all 127 automation tests and locked restore; the pinned MCR pull
  returned `Forbidden` before isolated compiler execution. The exact-head
  hosted trusted checks and failure/clean pilots remain required.
- In a source-matched external archive, the unchanged compiler verifier passed
  18 baseline and 500 feature tests in 276/224 partitions (348,536 and 274,373
  byte reports). All 500 prior test-name occurrences were retained. Existing
  tests, dependencies, trusted verification and report guards were unchanged.
