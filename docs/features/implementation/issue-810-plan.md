# Issue #810 · Persist frozen publication intents atomically in SQLite

[Issue #810](https://github.com/gajo357/dsharplang/issues/810) is the first
SQLite publication acceptance slice of [#69](https://github.com/gajo357/dsharplang/issues/69).
Base `cea6accb55ca5d8c5455e88831c76eefa4224643` on `origin/main`.

Use the [DEC-04 publication rules](DEC-04.md#publication-and-detached-delivery),
the #59 reference request and intent types, and #60's bound file schema.
[#803](https://github.com/gajo357/dsharplang/pull/803),
[#805](https://github.com/gajo357/dsharplang/pull/805) and
[#807](https://github.com/gajo357/dsharplang/pull/807) provide checked,
host-local subscription identities and route selection.
[#809](https://github.com/gajo357/dsharplang/pull/809) provides the same-file
follow-up store primitive for later integration. This child needs no new
public contract, dependencies or schema.

## Implementation

1. Add `ActorSqlitePublicationIntake` to the existing SQLite provider. Read
   one retained submission and its complete frozen set in one SQLite snapshot.
   Distinguish absent, matching and conflicting submissions in the existing
   shared application/submission namespace.
2. Resolve retained requests before consulting the caller's routing function.
   For new work, snapshot and validate the complete list outside the SQLite
   write transaction. Recheck the submission once holding the write transaction,
   then insert the submission, publication and all frozen intents atomically.
   An accepted empty publication still owns its submission ID.
3. Reuse the existing publication record and result types. A commit or reply
   failure can be reconciled by rereading the retained submission. Keep the
   frozen prospective deliveries separate from executable invocations.
4. Add real-provider tests under `tests/sqlite-features` and update the
   implementation status with the verified boundary.

| Acceptance | Test evidence |
| --- | --- |
| Commit one complete frozen set, including an empty set | Reopen the file, compare the original stored request and pins, and verify no executable invocations appear. |
| Honor stable receipt and conflict rules | Retry with a changed selector, test byte and cross-kind conflict, publication-ID collision, and racing acceptors. |
| Reject invalid routing and partial writes | Count records after a duplicate subscription or later intent insert failure, then reuse the same identities successfully. |
| Reconcile lost acknowledgement across process death | Stop a separate writer immediately before and immediately after commit. Reopen and verify the absence or complete presence of the publication, then retry without duplicates. |

Public dispatch binding, durable expansion to detached invocations, subscriber
execution and its retry policies are later slices. Keep #69 open.

## Verification

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh` and
`git diff --check`. Record completed checks and known local limitations.

### Results

- Pinned bootstrap, documentation validation and whitespace checks passed.
- All nine focused SQLite tests passed. The before-commit subprocess test
  found no publication or intents after reopening. The after-commit test
  recovered the original receipt and both intents without invoking routing.
- The full verification results are tracked in the draft PR.

The first hosted standalone compiler run passed 18 baseline and 776 feature
tests, but its A–M TRX exceeded the existing 512,000-byte size limit. This PR
rebalances the standalone reports to A–L and the complement. It retains the
same tests, both reports and all existing result and size guards. The isolated
base verifier keeps its existing partition. A verifier regression test checks
the M boundary in both modes and rejection of an oversized standalone report.
