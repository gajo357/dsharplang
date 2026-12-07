# Issue 56: live owned-resource identity

## Plan before implementation

Base `48c82434fd06e64ec4cdcaea9e1766676d8ce7f8`. Open
[#56](https://github.com/gajo357/dsharplang/issues/56) requires independent
attempts and release of owned resources. Its stated #9 and #51 prerequisites are
closed. The internal attempt scope already rejects acquiring the same object
twice within one scope, and the executor guards reused actors and scope objects.
The scope does not currently coordinate the same explicitly owned resource
object returned to two distinct scopes. Verify that suspected behavior first
with controlled in-memory resources and suspended cleanup, before altering the
runtime. This is an internal ownership seam, not #58 production registration,
provider validation or live-claim fencing.

If the controlled check confirms the gap, guard explicitly owned resource
references by identity across this loaded runtime while their owning release is
pending. Reject duplicate acquisition without releasing the original owner's
object; clean up any earlier resources in the rejected scope. After a completed
release callback, end the active reservation; a successful release permits
legitimate sequential reacquisition. A failed release remains a fault, and
ending the reservation does not establish that the object is safe to reuse;
provider-specific quarantine remains separate. Keep keys weak, allow distinct objects
that compare equal, preserve reverse-order cleanup and all fault channels, and
avoid treating shared factory infrastructure as an owned scoped borrow.
The guard cannot undo an acquisition callback's side effects, detect different
wrappers around the same underlying resource, prove first-use freshness, stop
outside users/disposal or cover another loaded runtime. No production provider
claim follows.

Add runtime feature tests with barriers for simultaneous duplicate ownership,
cleanup-in-progress rejection, later successful reuse, independent equal
objects, partial setup and release-fault propagation. Add a new generated actor
host feature test that checks the duplicate cannot begin a second Handle while
its first owner's resource remains live. Preserve existing tests and verifiers.
Update the parent plan and implementation status with precise evidence; keep
#56 open.

Run the focused failing-before/passing-after tests, bootstrap, full verifier,
unchanged runtime and compiler verifiers, and applicable exact-base trusted
runtime staging/failure-clean attempt. All builds/tests/verifiers, including
bootstrap and documentation, run only in verified external source-matching
archives with external reports. Compare prior test identities, preserve report
size guards, record actual isolation limitations and require exact-head hosted
trusted checks. Leave one unmerged draft.

## Verification

- Against the exact base in an external archive, the new controlled test failed
  because a second distinct scope acquired the first scope's owned object.
  With the active-ownership guard, the new and unchanged existing scope tests
  passed together. They cover duplicate ownership, cleanup pending, successful
  later reuse, identity versus value equality, partial setup, release-fault
  propagation and a simultaneous reservation race; the new test passed three
  additional focused runs. The generated-actor host test passed and observed
  one actor/Handle and one release while duplicate setup failed.
- An initial local prototype retained reservations after failed release, but
  the unchanged trusted scope test failed because it reuses its controlled
  object after a release fault. The final guard ends its active reservation
  after the callback terminates without changing that test. It does not claim
  that a failed release is safe for a provider to reuse; quarantine remains a
  separate provider responsibility.
- The unchanged runtime verifier passed 2 baseline and 399 feature tests in a
  short source-matching archive with the unchanged 512000-byte guard; the
  feature report was 511716 bytes. All 398 prior runtime feature identities
  were retained plus the new case. A longer archive passed the tests but its
  512514-byte report was rejected by the same unmodified guard.
- The exact-base trusted runtime verifier restored and staged the candidate,
  then the pinned MCR image pull returned `Forbidden` before its baseline
  container ran; its missing-results error follows that pull failure. It does
  not establish isolated execution or a failure/clean pilot. The hosted exact
  head must supply those checks.
- Bootstrap passed. A full-verifier attempt from the shortest archive encountered
  an automation fixture path encoded as `%5E`; rerunning from a normal
  source-matching archive passed documentation (219 files, 530 links), all 127
  automation tests and locked restore, then hit the same MCR `Forbidden` before
  isolated compiler execution. No test, guard or verifier was changed.
- The unchanged compiler verifier produced passing summaries for 18 baseline
  and 509 feature tests (284/225), retaining all 508 prior feature identities
  and adding the generated-actor case. Reports were 358834 and 275619 bytes.
  The original shell's exit status was lost during a Cloud reconnect; after it
  completed, the unmodified result and partition validators were rerun directly
  and exited 0 on those reports. The snapshots preceded only this verification
  note and the plan's explicit acquisition-side-effect limitation; implementation
  and tests matched the final source.
