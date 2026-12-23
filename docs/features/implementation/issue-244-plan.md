# Issue #244: scoped database resource for actors

## Materialize a bounded PostgreSQL query inside its owned transaction

Base `854f6baa0770c3e48d944ed65b6a4f03573a1f44` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) requires a complete provider transaction and scoped readers. [#768](https://github.com/gajo357/dsharplang/pull/768) supplies the private writer. The [resource decision](issue-77-decision.md#accepted-boundaries), [approved driver](issue-244-provider-decision.md), and [trusted provider setup](https://github.com/gajo357/dsharplang/pull/486) establish the ownership and test boundaries. The existing real reader fixtures exercise direct Npgsql use. The writer still has no operation that owns a query and publishes its bounded result after commit.

1. Extend the internal `PostgresWriteTransaction` adapter in `src/DSharp.Business.Postgres/PostgresWriteTransaction.cs`. Execute the same preplanned writes and then one parameterized single-column query on the same borrowed connection and transaction. Use a private query description with a positive caller-selected maximum. Materialize non-null scalar values supported by Npgsql into an immutable array of unmanaged values. Reject incompatible shape and excessive rows without publishing a partial result.
2. Dispose the reader and command before commit. Keep the existing cancellation boundary, driver-cause reporting and reverse transaction and connection cleanup. Return the materialized values only when commit and cleanup succeed. A query failure rolls back pending writes. A commit failure preserves its driver cause and never publishes the result or retries the operation.
3. Add only `tests/postgres-business-features/PostgresTransactionReaderTests.cs` and update implementation status. Keep the existing provider pin, verifier, tests, and public contracts. Actor resource binding, durable dispatch and retry, general row mapping, and public D# spelling remain open. Leave #244 open.

| Acceptance | Planned evidence |
| --- | --- |
| Own awaited reads with the same transaction as earlier writes | Read the ordered, parameterized query's own uncommitted writes. Receive immutable values after commit and reopen the same one-slot borrow. |
| Release a partially consumed reader on an operation failure | Exceed the configured row limit with an unread row left. Receive no result, observe rollback of all earlier writes and open the same pool again. |
| Distinguish the completed read from an acknowledged commit | Materialize a scalar query, have PostgreSQL reject a deferred constraint at commit, retain the driver cause, and prove the query ran once via a nontransactional sequence. Observe no committed business rows or successful result. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` and `git diff --check`. Compare the exact-base and candidate provider test identities, repeat all new provider cases three times, and record the real deliberate failure and clean pass from the trusted verifier. Record any local isolation restriction alongside exact hosted evidence.

### Transaction reader verification

- Exact base `854f6baa0770c3e48d944ed65b6a4f03573a1f44` passed 1 PostgreSQL baseline and 30 feature cases. Tested source `cdedc97d1d45565b58744d4c62e49b5ee63d37e0` passed 1 baseline and 35 feature cases using SDK 11.0.100 and PostgreSQL 17.12. Each of the five added cases passed three further runs.
- The reader returned the transaction's own writes as unchanged immutable data after commit and released the same borrow. An exceeded row limit and both invalid shapes rolled back earlier writes and left the pool usable. A query observed through a nontransactional sequence ran once, then a real deferred commit rejection withheld the materialized result and preserved the original driver cause.
- The direct failure run passed all 36 regular cases and rejected only `PostgresBusinessVerifierFailurePilot.DeliberateFailure`. The clean run passed all 36 regular cases and the private server and socket were released. Direct checks used the binary of the existing digest-verified image through a private Unix socket. The unchanged local isolated verifier and pilot reached the pinned SDK pull and got `Forbidden` before tests. The exact hosted checks provide the required separate isolation evidence.

## Own one ordered PostgreSQL write transaction

Base `468383f664576eca3ef52ada574bdb198572e0e3` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) calls for a narrow adapter that can own a complete transaction. The [accepted resource rules](issue-77-decision.md#accepted-boundaries), [PostgreSQL driver decision](issue-244-provider-decision.md) and [merged setup](https://github.com/gajo357/dsharplang/pull/486) establish the ownership boundary, pinned Npgsql and the trusted real-provider test path. The current optional project only creates the shared pool for setup. [#767](https://github.com/gajo357/dsharplang/pull/767) separately demonstrates recovery after a lost driver acknowledgement.

1. Add an internal PostgreSQL adapter in `src/DSharp.Business.Postgres/PostgresWriteTransaction.cs`. Accept preplanned parameterized write statements from trusted provider code. Borrow one connection from the supplied data source, execute each statement in order on one transaction and commit once. Each command, transaction and borrowed connection has one owner. The caller keeps ownership of the data source.
2. Honor cancellation through command execution and until the commit starts. Observe the driver outcome once commit starts. Surface a commit-phase failure with its original cause and leave reconciliation to the caller. Retain separate cleanup failure evidence if cleanup also fails. Do not retry the work or claim a definite rollback after a failed commit.
3. Add real PostgreSQL cases in `tests/postgres-business-features/PostgresWriteTransactionTests.cs` and record tested behavior in the implementation status. Preserve all old tests, manifests, pins, trusted isolation and failure/clean pilots.

| Acceptance | Evidence |
| --- | --- |
| Close an owned transaction over several awaited operations | A parameterized insert and its dependent update commit together. A borrowed connection returns to the one-slot pool with its server session reusable. |
| Roll back on failed work and cancellation | A later constraint violation or a canceled blocked command leaves the first write uncommitted. An independent observer reads the rows and verifies release of the lock. |
| Keep failure to acknowledge commit distinct from failed work | A deferred constraint causes the real server to reject the commit. Preserve the driver cause, observe no committed business row and verify the adapter ran the statements once. Existing #767 remains the evidence for an actual lost acknowledgement. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` and `git diff --check`. Verify exact base controls, the new case results and retained test identities. Use the existing pinned PostgreSQL image and trusted paired verifier and pilot. Record hosted evidence or any local isolated-execution limitation.

This is an internal write-only transaction boundary. Reader APIs, public D# spelling, host binding, durable actor retries, normalized fault envelopes and a stable operation protocol retain their existing owners. Leave #244 open.

### Write transaction verification

- Locked restore and Release build passed without warnings on `f16f164ce3ebc2d350b62d62138d6147c4541842` using SDK `11.0.100`. The exact base passed 1 PostgreSQL baseline and 26 features. The adapter passed 1 baseline and 30 features. The four adapter cases each passed three more runs.
- The tests exercised a committed dependent update through one reusable borrow, a later write failure, cancellation while the second write waited on a real row lock, and a server-rejected commit with its original driver cause. The commit test's nontransactional sequence recorded one execution.
- Docker VFS ran out of space before the local server could start. Direct paired checks instead ran the PostgreSQL 17.12 binary from the existing digest-verified server image through a private Unix socket with a disposable unprivileged test role. The unchanged trusted PostgreSQL verifier and its official pilot reached the pinned SDK pull and received `Forbidden` before their tests ran. Exact-head hosted checks supply the required isolation evidence.
- The direct PostgreSQL failure run passed all 31 regular cases and reported only the injected `PostgresBusinessVerifierFailurePilot.DeliberateFailure`. Removing that test restored the same 31 passing cases. The direct run verified the previous test identities, then removed its private server and socket.

## Reconcile a lost PostgreSQL commit acknowledgement

Base `a546b87d0bd651f224ec24b3b6ae2f5abcd27e36` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) requires real-driver transaction completion and a repeat-safe write using stable operation identity. [#582](https://github.com/gajo357/dsharplang/pull/582) covers server rejection and a connection lost while a commit is still blocked. [#583](https://github.com/gajo357/dsharplang/pull/583) simulates an application reply lost after the driver finishes. Neither scenario shows a client whose driver receives no acknowledgement for a transaction that actually commits. The [#77 decision](issue-77-decision.md#accepted-boundaries) requires explicit reconciliation of an unknown commit. The locked [#486 setup](https://github.com/gajo357/dsharplang/pull/486) already runs additive driver fixtures through a private PostgreSQL socket.

1. Add `tests/postgres-business-features/PostgresCommitAcknowledgementTests.cs`. Use one test-owned passthrough socket to withhold the response from a real transaction after the commit is sent. Confirm the committed receipt from a separate connection while the original driver is still awaiting its result. Close only the test connection and require the driver's commit call to fail without a server rejection or acknowledgement. Bound all waits and dispose sockets, borrows and test tables.
2. Replay the same operation against a direct connection. Check that its existing receipt is returned with the same data and that no second business row is added. This is a concrete driver-level ambiguity and recovery test using the existing provider. Actor retry and the provider contract keep their existing scope.
3. Record the observed behavior in `docs/features/DSharp_Implementation_Status.md`. Keep #244 open. Production binding, authorization, normalized fault data and actor retry remain outside this test. Preserve existing tests, the isolated verifier, its network settings and all pinned dependencies.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh`, and `git diff --check`. Use the pinned disposable PostgreSQL server and a synthetic unprivileged role. Check all prior test identities and repeat the new case independently. Record pinned-container limitations and leave the draft for exact-head hosted verification and its existing real failure and clean pilots.

### Commit acknowledgement verification

- Tested commit `9394f296ce317e2b227b49c67ccd7fa6b479fad8` in byte-verified snapshots on SDK `11.0.100`. The documentation records the results of that test source.
- The pinned PostgreSQL 17.12 server committed the receipt while the original driver still awaited its response. Closing the fixture connection produced a driver failure. Replaying the operation preserved the original amount and the single committed row. The standalone PostgreSQL checks passed 1 baseline and 26 feature tests, including all 25 prior identities. The new case passed three further real-server runs. The enclosing local wrapper returned 1 after the passing checks and repeats. A separate inspection confirmed the owned server and test socket directories were absent.
- The standalone compiler runner executed 18 baseline and 669 feature tests successfully. Its first feature report was 529,532 bytes on the longer checkout path, above the 512,000-byte guard. Re-executed that 396-case partition after building the full locked solution in a verified short checkout. The same guard accepted both reports at 507,356 and 356,049 bytes and all 669 feature identities matched the prior suite. The retained 18-case baseline report also passed its guard and identity check.
- Standalone runtime verification passed 2 baseline and 517 feature tests in the existing partitions, preserving all prior identities and the allocation threshold. Bootstrap, whitespace, documentation and all 130 trusted automation tests passed. The full isolated verifier, exact-base PostgreSQL verifier and local PostgreSQL pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before container execution. The hosted checks still need to supply the isolated results and real failure and clean pilot evidence.

## Cancel a partially consumed PostgreSQL reader

Base `40b77e0a09eee7f07afa86b934ecdac76a160acf` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) and the [adopted resource decision](issue-77-decision.md#accepted-boundaries) require cleanup after cancellation and safe connection reuse. The [merged provider decision](https://github.com/gajo357/dsharplang/pull/483) and [locked test setup](https://github.com/gajo357/dsharplang/pull/486) provide Npgsql 11.0.0 and a disposable PostgreSQL 17.12 server. [#492](https://github.com/gajo357/dsharplang/pull/492) covers active command cancellation, [#600](https://github.com/gajo357/dsharplang/pull/600) covers normal reader disposal, and [#603](https://github.com/gajo357/dsharplang/pull/603) covers cancellation before acquiring a connection. This slice checks cancellation during a read after a result is already available.

1. Add `tests/postgres-business-features/PostgresReaderCancellationTests.cs`. Stage an uncommitted change on the owner's row. A separate connection locks another test-owned row. Read the first field of a two-result batch, then attempt to advance to and read the second result. An independent connection verifies that the exact reader backend is blocked by the fixture's lock holder before cancellation.
2. Await the canceled read and dispose the reader and its batch before rolling back the owner. Return the connection and verify a new borrow receives the same backend with the original committed value. Bound the waits, dispose all borrows, and remove only resources owned by the test. Update implementation status.

| #244 acceptance | Planned evidence |
| --- | --- |
| Scope the reader and transaction | The first field is available, and the exact backend is blocked during the subsequent read. The operation completes as canceled before reader and transaction cleanup. |
| Release resources on cancellation | After rollback and return, the same backend serves a fresh query with the original value. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` on exact base and candidate, and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare guarded report identities, repeat the focused case three times, and verify owned server cleanup. Attempt the trusted exact-base PostgreSQL verifier and candidate failure and recovery pilot. Exact-head hosted isolation and real pilot outcomes remain required.

Production host binding, generated D# ownership and durable execution remain open.

### PostgreSQL reader cancellation verification

- The reader consumed the first field and remained pending while its exact backend waited on the fixture's other connection. The read completed as canceled. After the reader and batch were disposed and the owner rolled back, a new borrow used the same backend and returned the original committed value.
- Pinned PostgreSQL 17.12 and Npgsql 11.0.0 passed 1 baseline and 24 feature cases on the exact base, and 1 baseline and 25 on the candidate. The candidate retained all 24 prior feature identities. The new case passed three focused repeats, and both test-owned servers were removed and verified absent.
- Standalone runtime passed 2 baseline and 461 feature cases. Standalone compiler passed 18 baseline and 525 feature cases. Both retained all prior test identities in guarded reports.
- Bootstrap, whitespace and documentation validation for 260 files and 665 local links passed. The initial full verifier hit the inventory example's 170-second subprocess timeout. All 130 unchanged trusted automation checks passed on rerun with `--test-concurrency=2`. The separately invoked trusted compiler verifier, exact-base isolated PostgreSQL verifier and candidate failure and recovery pilot received `Forbidden` while pulling the pinned SDK image before isolation. Exact-head hosted checks and both real pilot outcomes remain required.

## Cancel a waiting PostgreSQL pool acquisition

Base `6f393247caf2dfddd27ab3988c57753136d55e9c` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) and the [adopted resource decision](issue-77-decision.md#accepted-boundaries) require isolated borrowed connections and cleanup on cancellation. The merged [provider decision](https://github.com/gajo357/dsharplang/pull/483) and [optional setup](https://github.com/gajo357/dsharplang/pull/486) provide the locked Npgsql 11.0.0 project and disposable PostgreSQL 17.12 server. [#492](https://github.com/gajo357/dsharplang/pull/492) tests cancellation of an active SQL command and [#602](https://github.com/gajo357/dsharplang/pull/602) tests transaction disposal during application cancellation. This slice exercises cancellation before acquiring a pool slot.

1. Add `tests/postgres-business-features/PostgresPoolAcquisitionCancellationTests.cs`. Keep the one-slot pool occupied by an owner with a test-owned pending write. Start two additional borrows and verify both wait. Cancel the first queued request and await its canceled task while the other remains pending.
2. Complete and commit a query in the owner's transaction, then return the connection. Verify the surviving request receives the same backend and sees the committed row. Bound all waits, dispose the test borrows and remove the owned table and server. Update implementation status.

| #244 acceptance | Planned evidence |
| --- | --- |
| Keep concurrent scopes separate | Canceling a waiting acquisition leaves the sole owner able to execute and commit its transaction. |
| Handle cancellation and return a usable connection | The other pending acquisition remains active and receives the expected backend after the owner closes. Its query sees the committed row. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` on exact base and candidate, and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare guarded report identities. Repeat the focused PostgreSQL case three times and verify server cleanup. Attempt the trusted exact-base PostgreSQL verifier and candidate failure and recovery pilot. Exact-head hosted isolation and real failure and recovery outcomes remain required before merge.

Production host registration, generated D# ownership and durable execution remain separate.

### Pool-acquisition cancellation verification

- Two requests waited while the one-slot pool's owner held a transaction. The first task finished as canceled. The other stayed pending while the owner queried and committed. After the owner returned the connection, the remaining request received the same backend and read the committed row.
- Pinned PostgreSQL 17.12 and Npgsql 11.0.0 passed 1 baseline and 23 feature cases on the exact base, and 1 baseline and 24 on the candidate. The candidate retained all 23 prior feature identities. The new case passed three focused repeats, and both test-owned server containers were removed and verified absent.
- Standalone runtime passed 2 baseline and 458 feature cases. Standalone compiler passed 18 baseline and 525 feature cases. Both retained all prior test identities in guarded reports.
- Bootstrap, whitespace checks, documentation validation for 260 files and 663 local links, and all 130 automation tests passed. The full verifier, exact-base isolated PostgreSQL verifier and candidate failure and recovery pilot received `Forbidden` while pulling the pinned SDK image before isolation. Exact-head hosted checks and real failure and recovery results remain required.

## Roll back uncommitted PostgreSQL changes when an application scope unwinds

Base `a986c94a867c91c3fac6c66e7e921ee4c5caee82` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) requires releasing transactions after failures and cancellations. The [adopted resource decision](issue-77-decision.md#accepted-boundaries), [selected driver](https://github.com/gajo357/dsharplang/pull/483) and [pinned provider setup](https://github.com/gajo357/dsharplang/pull/486) provide the current test boundary. [#492](https://github.com/gajo357/dsharplang/pull/492) verifies explicit rollback after a failed or canceled database command. This slice exercises disposing an uncommitted transaction after completed SQL, when application control flow faults or observes cancellation.

1. Add `tests/postgres-business-features/PostgresTransactionDisposalTests.cs`. Change a test-owned row in a transaction. Before unwinding, verify that the owning connection sees the new value and that a separate backend immediately receives a lock conflict on the same row.
2. Trigger either a distinct application fault or caller-token cancellation after the SQL has finished. Allow `await using` to dispose the transaction while leaving its connection open. Verify the original outcome reaches the caller and an independent connection can immediately acquire the row and see its original value.
3. Reborrow from the same one-slot data source. Verify the backend is still usable and the uncommitted change is absent. Use a disposable server, bounded operations and test-owned tables. Update the implementation status.

| #244 requirement | Planned evidence |
| --- | --- |
| Dispose a transaction on fault or cancellation | Both application exit paths unwind the uncommitted transaction, restore the original value and release a lock while the borrowed connection remains open. |
| Return a safe connection to the pool | A fresh borrower gets the same backend and reads the restored value. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` on exact base and candidate, and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare guarded report identities, repeat both PostgreSQL cases three times, and confirm removal of both owned servers. Attempt the trusted exact-base PostgreSQL verifier and candidate failure and recovery pilot. Require exact-head hosted isolation and genuine pilot outcomes before merge.

The scope is application cancellation between completed database operations. Interrupting pending driver I/O, production host registration, generated D# ownership and crash recovery remain open.

### PostgreSQL transaction disposal verification

- The owning transaction observed its changed value. A different backend received a lock conflict on the test row while the change was pending. The injected fault or caller-token cancellation reached the caller after transaction disposal.
- The independent backend then locked the row and read its original value while the owning connection remained open. A fresh one-slot pool borrow reused the same backend and returned the original value.
- Pinned PostgreSQL 17.12 and Npgsql 11.0.0 passed 1 baseline and 21 feature cases on exact base, and 1 baseline and 23 feature cases on the candidate. All 21 prior feature identities were retained. Both new cases passed three additional runs. Both disposable server containers were removed and verified absent.
- Standalone runtime verification passed 2 baseline and 458 feature cases in guarded partitions of 290 and 168, preserving all prior identities.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 662 local links, and all 130 automation checks passed. The local full verifier, exact-base PostgreSQL verifier and candidate failure and recovery pilot received `Forbidden` at the pinned SDK image pull before isolated execution. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Verify session reset when reusing a PostgreSQL backend

Base `adc0873e77852f18eb00a1a780d423376a66a0bb` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) and the [adopted resource decision](issue-77-decision.md#accepted-boundaries) require a borrowed connection to be safe for its next scope. The merged [provider decision](https://github.com/gajo357/dsharplang/pull/483) and [optional test setup](https://github.com/gajo357/dsharplang/pull/486) pin Npgsql 11.0.0 and a disposable PostgreSQL 17.12 server. [#600](https://github.com/gajo357/dsharplang/pull/600) verifies completed reader and transaction cleanup. This slice independently checks session state that can outlive a transaction.

1. Add `tests/postgres-business-features/PostgresSessionResetTests.cs`. On a disposable test-owned server, use one pooled backend and set the first borrower's session application name and temporary table. Read both values back before the borrow closes.
2. Reopen the one-slot pool. Verify the same backend reports the pool's configured application name and no longer has the first borrower's temporary table. Dispose both borrows and the data source. Update the implementation status.

| #244 acceptance | Planned evidence |
| --- | --- |
| Isolate borrowed connection state | The owner observes its actual session setting and a row in its temporary table. The same backend exposes the original setting and no temporary table after normal return. |
| Release resources back to the pool | A subsequent borrow executes a fresh query, and the test disposes the data source and verifies removal of its disposable server. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` on exact base and candidate, and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Compare guarded report identities. Repeat the focused PostgreSQL test three times and verify server cleanup. Attempt the trusted exact-base PostgreSQL verifier and candidate failure and recovery pilot. Exact-head hosted isolation and real failure and recovery outcomes remain required before merge.

Production host and actor registration, generated D# lifetime enforcement and durable work remain separate. This verifies the pinned test data source's configured session settings and temporary table behavior.

### Pooled session reset verification

- The first borrower read its changed session application name and a row in its temporary table after the setup batch completed. The next borrower received the same backend, and its first query returned the configured application name and confirmed the table was absent.
- Pinned PostgreSQL 17.12 and Npgsql 11.0.0 passed 1 baseline and 20 feature cases on the exact base, and 1 baseline and 21 on the candidate. The candidate retained all 20 prior feature identities. The new case passed three focused repeats. Both test-owned server containers were removed and verified absent.
- Standalone runtime verification passed 2 baseline and 458 feature cases in guarded partitions. Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions. Both retained all prior test identities.
- Bootstrap, whitespace checks, documentation validation for 260 files and 661 local links, and all 130 automation checks passed. The full verifier, exact-base isolated PostgreSQL verifier and candidate failure and recovery pilot received `Forbidden` while pulling the pinned SDK image before isolated execution. Exact-head hosted checks and both real pilot outcomes remain required.

## Release a partially consumed PostgreSQL reader before returning a borrow

Base `8904187e478329c39933f6bd01b8751e61f05b96` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) requires scoped readers and transactions using the selected provider. The merged [PostgreSQL/Npgsql decision](https://github.com/gajo357/dsharplang/pull/483) and [pinned optional setup](https://github.com/gajo357/dsharplang/pull/486) provide a real Npgsql 11.0.0 and PostgreSQL 17.12 test boundary. [#492](https://github.com/gajo357/dsharplang/pull/492) already verifies pool reuse after a command fault or cancellation. This slice exercises an active reader with unread rows and a later result set.

1. Add `tests/postgres-business-features/PostgresReaderLifetimeTests.cs`. Borrow a connection from a one-slot pool, insert a row in a transaction, and read only the first row of a two-result batch using sequential access. Start a second borrow and observe that it remains pending while the first borrow owns the reader and transaction.
2. Dispose the reader and its batch, then execute another command on the same transaction. In separate cases commit or roll back the test-owned write. Verify the second borrow remains pending until the first connection is released.
3. Require the waiter to reuse the same backend and observe the expected committed or rolled back result through a clean query. Use a private test-owned PostgreSQL instance and table, bound all operations and clean up the owned resources. Update the implementation status.

| #244 requirement | Planned evidence |
| --- | --- |
| Scope each borrowed connection, reader and transaction | A second borrower waits while the first owns the partially consumed reader and until the first connection closes. |
| Complete several awaited operations in one transaction | A query after reader disposal sees the first write in the same transaction before the commit or rollback. |
| Release resources on successful or rolled back work | A new borrower queries on the returned backend and sees one committed row or zero rows after rollback. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, `bash scripts/verify-postgres-business.sh` on the exact base and candidate, and `git diff --check` with SDK 11.0.100 in byte-verified external archives. Compare prior guarded report identities. Repeat both focused PostgreSQL cases three times and verify owned server removal. Attempt the trusted base PostgreSQL verifier and candidate failure and recovery pilot with the unchanged isolation and image pins. Require exact-head hosted proof for merge.

The scope is driver evidence for a caller that abandons a reader before consuming the remaining results. Production provider binding, generated D# ownership, host registration and durability remain open.

### PostgreSQL reader lifetime verification

- Both cases consumed only the first row of the first result. The waiting borrow remained pending while the reader was open and after the transaction ended. Disposing the reader and batch allowed a new query in the original transaction before commit or rollback.
- The waiter received the same backend after the first connection closed. Its query reported a count of one after commit and zero after rollback, with a single result row and no extra result set.
- Pinned PostgreSQL 17.12 and Npgsql 11.0.0 passed 1 baseline and 18 features on the exact base and 1 baseline and 20 features on the candidate. All 18 prior feature identities were retained, both new cases passed three additional runs, and both disposable server containers were removed. The servers used private local sockets and an unprivileged test role.
- Standalone runtime verification passed 2 baseline and 458 feature cases in guarded partitions of 290 and 168. All prior test identities remained.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230. All prior test identities remained.
- Bootstrap, whitespace, documentation validation for 260 files and 660 local links, and all 130 automation checks passed. The local full verifier, exact-base isolated PostgreSQL verifier and candidate failure and recovery pilot received `Forbidden` during the pinned SDK image pull before isolated execution. Exact-head hosted isolation and genuine pilot outcomes remain required.

## Resolve contention on one PostgreSQL outbox submission ID

Base `00faf98b27907a6cabcc452326a18871b50af0dd` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) requires evidence for competing invocations, repeat-safe writes and the business-store outbox boundary. [#491](https://github.com/gajo357/dsharplang/pull/491) exercises overlapping matching business identities. [#584](https://github.com/gajo357/dsharplang/pull/584) verifies a committed outbox pair and a sequential conflicting insert. This slice observes concurrent PostgreSQL writers contending for one outbox submission ID and resolves the wait after the first writer commits or rolls back.

1. Add `tests/postgres-business-features/PostgresOutboxContentionTests.cs` and update the implementation status. Use the real pinned provider and disposable server from [#483](https://github.com/gajo357/dsharplang/pull/483) and [#486](https://github.com/gajo357/dsharplang/pull/486), following the business-store boundary in [OPS-05](OPS-05.md). Both transactions use separate borrows. An independent connection observes the wait between those exact test backend IDs before allowing the first transaction to complete.
2. Exercise both outcomes. A first commit makes its pair visible and the waiting conflicting insert fails with a uniqueness error. A first rollback releases the key to the waiter, whose pair stays private until it commits. After either outcome, verify the single complete winning pair including the operation ID, submission ID, amount and request. Use bounded waits and remove only test-owned tables and servers.
3. Run `bash scripts/verify-postgres-business.sh` and focused repetitions on the pinned disposable server, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, the exact-base PostgreSQL verifier and proposed pilot where the pinned image is accessible, and `git diff --check`. Use byte-verified external archives and preserve prior test identities and trust controls.

| #244 requirement | Planned evidence |
| --- | --- |
| Keep overlapping transactions separate | Observe the server-reported wait between two separate borrowed backends. The independent observer sees no uncommitted pair. |
| Resolve a stable identity conflict without a duplicate effect | Confirm one complete pair after owner commit and conflict rollback. Verify that owner rollback lets the waiter commit the only visible pair. |
| Respect the business-store boundary | Test table ownership, distinct connections and cleanup are explicit. Both records are committed within one PostgreSQL transaction. |

The tests exercise controlled overlapping driver transactions. Actor host binding, RuntimeStore admission and relay delivery remain separate.

### Outbox contention verification

Pinned PostgreSQL 17.12 and Npgsql 11.0.0 passed one baseline and 18 feature cases with no skips. All 16 prior identities were retained, and both new outcomes passed three additional focused runs. The network-disabled disposable server used a private Unix socket and an unprivileged role. Its removal was verified.

An independent backend observed the waiting insert blocked by the exact owner backend and saw neither uncommitted pair. After the owner committed, the waiter received the PostgreSQL uniqueness error and rolled its invoice back. After the owner rolled back, the waiter inserted its intent and the observer still saw no pair until the waiter committed. Both tests verified the winning operation ID, submission ID, amount and request, with one invoice and one intent visible.

The standalone compiler passed 18 baseline and 525 feature cases in partitions of 295 and 230. Runtime passed two baseline and 428 feature cases. Every prior compiler and runtime identity was retained. Bootstrap, whitespace, documentation validation for 259 files and 646 local links, and all 130 automation checks passed. The local full verifier, exact-base PostgreSQL verifier and proposed pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before isolated execution. Exact-head hosted verification and its real failure and clean pilots remain required.

## Record a PostgreSQL business change and outbox intent atomically

Base `2cf19d134ef415a0c4eb54ee8f4860cf1d58d953` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) owns the first scoped business-database provider and its repeat-safe write evidence. The adopted [OPS-05 design](OPS-05.md#evidence-and-implementation-handoff) calls for real-provider proof that a business change and uniquely identified application-owned outbox intent commit together and roll back together. [#583](https://github.com/gajo357/dsharplang/pull/583) exercises recovery of a stored business result. This slice tests the separate business-store intent boundary using [#486](https://github.com/gajo357/dsharplang/pull/486), with Npgsql 11.0.0, PostgreSQL 17.12, and SDK 11.0.100.

1. Add `tests/postgres-business-features/PostgresOutboxAtomicityTests.cs` to the existing optional test project `tests/DSharp.Business.Postgres.Tests/`. Use uniquely named test-owned invoice and intent tables and a separate PostgreSQL backend to observe both tables in one statement. Stage both writes on one owned transaction, confirm neither is visible before commit, then dispose the writer and check both committed rows with the original operation ID, submission ID and request data.
2. Begin a different business operation using an already committed submission ID and differing request data. Assert that PostgreSQL rejects the second intent after the invoice insert succeeds. Roll back and verify that only the original complete pair remains. This maps to the commit/rollback and stable identity criteria in #244 and the first business-store boundary in OPS-05.
3. Keep the schema and request values test-local. Provider/host binding, general uncertain-commit reconciliation, durable RuntimeStore admission and relay implementation remain pending. Leave #244 open and preserve prior test identities, dependencies and trusted verification.

Run `bash scripts/verify-postgres-business.sh` on the network-disabled pinned PostgreSQL server with an unprivileged role and private Unix socket. Compare the exact base and candidate test identities, repeat each new case three times, and verify server cleanup. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, and `git diff --check` using byte-verified external archives. Require the trusted base `node .github/ai/verify-postgres-business.mjs <candidate> <reports>` and candidate `node .github/ai/postgres-business-pilot.mjs <reports>` to pass at the exact hosted head before merge.

### Local outbox atomicity verification

- Exact base and candidate runs passed against separate disposable PostgreSQL 17.12 servers on private Unix sockets. Baseline passed 1/1 on both revisions, and feature tests passed 14/14 on the base and 16/16 on the candidate. The reports preserved all prior identities, and both new test identities passed three additional runs. Both disposable servers were verified absent after cleanup.
- A separate backend saw neither row before commit and read the original operation ID, submission ID and request after the writer released its connection. Reusing that submission ID for a different operation produced a unique-constraint violation. Rolling back removed the second invoice and preserved the original invoice and intent.
- Standalone compiler verification passed 18/18 baseline and 525/525 features in two guarded partitions, preserving all prior identities. The final draft adds only plan and status documentation to the tested program and test files.
- Standalone runtime verification passed 2/2 baseline and 428/428 features in two guarded partitions, preserving all prior identities.
- Bootstrap passed, and the full verifier passed documentation validation for 259 files and 645 local links and all 130 automation cases. The local full verifier, isolated PostgreSQL verifier and candidate pilot reached the pinned Microsoft SDK image pull, which returned `Forbidden` before isolated tests. The pilot produced no success summary. Exact-head hosted verification remains required.

## Recover a missing application reply from a PostgreSQL operation record

Base `e95021befa43d3065eddd23791d0dafdbb2cd5bf` on `main`. [#244](https://github.com/gajo357/dsharplang/issues/244) calls for repeat-safe writes and reconciliation by stable operation identity. [#491](https://github.com/gajo357/dsharplang/pull/491) exercises concurrent matching writes and conflicting identities. [#582](https://github.com/gajo357/dsharplang/pull/582) covers two particular commit failures. Here the client of a test operation receives no application reply, and a fresh borrower must recover the exact prior result if it was committed or apply the operation once if it was rolled back.

1. Add a test-only case in `tests/postgres-business-features/PostgresReceiptRecoveryTests.cs` and record the evidence in the implementation status. Use the reviewed provider decision and locked optional setup [#483](https://github.com/gajo357/dsharplang/pull/483) and [#486](https://github.com/gajo357/dsharplang/pull/486) against a disposable PostgreSQL 17.12 instance and pinned Npgsql 11.0.0. Create and remove only tables owned by the test.
2. Atomically record the test operation's stable ID, amount and resulting balance with its business update. Inject application-reply loss after a deliberately observed commit or rollback. Make a separate committed update before the retry to distinguish the stored operation result from the current balance. Recover using a separate data source, verify the matching identity and input, and verify repeated recovery produces a single effect and one stored result.
3. Run `bash scripts/verify-postgres-business.sh` on the pinned disposable server with focused repetitions, `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, the exact-base PostgreSQL isolated verifier and pilot where the pinned SDK image is accessible, and `git diff --check`. Use byte-verified external archives and preserve existing test identities and trust controls.

| #244 requirement | Planned evidence |
| --- | --- |
| Recover a repeat-safe write by stable identity | After a lost application reply, recover the stored result for a committed ID or apply the rolled-back ID once. An intervening committed write verifies that a stored reply is independent of the latest balance. |
| Preserve the atomic relationship between writes and evidence | The transaction commits its test update and receipt together. The rollback path leaves neither, and the final query verifies one receipt for each intended operation and the exact total. |
| Keep borrow boundaries observable | A new data source uses a different PostgreSQL backend. Dispose each owned borrow and remove only the disposable test tables and server. |

The injected interruption is at the application reply boundary after PostgreSQL has returned a known result. This slice provides serial recovery evidence for the test operation. Production unknown-commit reconciliation, actor binding and cross-store relay remain separate.

### Application reply recovery verification

The pinned PostgreSQL 17.12 and Npgsql 11.0.0 setup passed one baseline and 14 feature cases on a network-disabled disposable server through a private Unix socket and an unprivileged role. All 12 prior feature identities were retained. Each of the two new identities passed three further focused runs, and container removal was verified.

A confirmed first commit left a receipt for balance 13. After an independent committed write changed the current balance to 18, serial recovery returned the stored 13 twice. A confirmed rollback left no update or receipt from the first attempt. After the independent write, serial recovery applied that missing operation once and returned 18 twice. Each run ended with two receipts and balance 18, observed from a PostgreSQL backend distinct from the initial caller's. The injected fault suppressed the application reply after the driver returned.

Standalone compiler verification passed 18 baseline and 525 feature cases in partitions of 295 and 230. Runtime passed two baseline and 428 feature cases. All prior compiler and runtime identities were retained without skips.

Bootstrap, whitespace checks, documentation validation for 259 files and 644 local links, and all 130 automation cases passed. The local full verifier, exact-base PostgreSQL verifier and proposed PostgreSQL pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before isolated tests. Exact-head hosted isolation and real failure and clean pilots remain required.

## First-provider decision plan

Base `b6d9caf523387ac7ba8f3d9261d25cfa4e3dc1da`. [#244](https://github.com/gajo357/dsharplang/issues/244) owns the database child of #77 and driver-specific choices. The shared resource boundary was reviewed and merged in #470; the separately reviewed #95 outbox/reconciliation design is now merged. #244 still requires provider setup under #10, lifetime enforcement #45, host binding #58 and real generated-D# provider evidence. #61/#69/#78 remain separate runtime/codec gates for an actual relay. No open #244 owner or PR was found at dispatch.

Prepare a scoped decision for review in `issue-244-provider-decision.md`: choose PostgreSQL through the Npgsql ADO.NET provider as the first business-resource target, effective only if reviewed and merged, while leaving provider version, exact package/project paths, locked setup and trusted verification to a separate #10 child. Record why the shared data-source/borrowed-connection model fits #77, and why the existing SQLite RuntimeStore setup does not automatically establish a suitable asynchronous business-resource provider. Link primary driver documentation, and explicitly separate driver capabilities from unproven runtime claims. This is a first-provider choice, not a universal database requirement, a PostgreSQL RuntimeStore selection or an implementation. No dependency, source, test or verifier changes.

Map #244 acceptance to future real-PostgreSQL evidence: bounded shared data source and per-operation borrows, several ordinary awaited commands in one transaction, scope/actor boundary rejection, commit/rollback and uncertain commit, cancellation and cleanup/quarantine, concurrent isolated invocations, repeat-safe write/reconciliation and separate business-store outbox coordination. Require explicit security and secret/log handling, server/image versions, TLS/auth and deterministic failure/barrier controls in the later setup and implementation; do not claim guarantees from driver documentation alone. Keep #244 and #77 open, and do not open implementation issues assuming #10 or #58 already exist.

Run bootstrap, full checkout verifier, guarded compiler, runtime and SQLite checks in a fresh short snapshot, documentation validation and `git diff --check`; record actual outcomes and local isolation limitations. Do not select public D# names, a database schema, retention value or relay implementation.

## First-provider decision verification

- Reviewed #244, the merged #77 boundary and #95 outbox design against the linked official Npgsql data-source and connection-configuration documentation, and Microsoft's documented Microsoft.Data.Sqlite async limitation. The decision selects a first business-provider target only on review and merge; it makes no tested pooling, cancellation, transaction, driver safety or real-PostgreSQL claim. Provider setup/version, trusted verification, secret handling and host binding remain separate prerequisites.
- Bootstrap passed. Full checkout verification passed documentation 181/428 and automation 86/86, then the pinned MCR image pull returned `Forbidden` before isolated compiler execution. Hosted exact-head verification and real failure/clean pilots remain required.
- A fresh short candidate snapshot passed compiler baseline 18/18 and features 454/454 in 267/187 guarded partitions (338650/230440 bytes), retaining all 454 prior feature identities. Runtime passed 2+393 and SQLite 1+56. The snapshot preceded only this evidence note. No source, existing test, package or trusted verifier changed. No real PostgreSQL server or provider implementation was tested.

## Real-driver transaction evidence plan

Base `5016ccb1a23731199a7af0e68325f3247c0e7927` incorporates #484's reviewed locked Npgsql/PostgreSQL setup and trusted verifier. This independently actionable #244 slice adds only a new `tests/postgres-business-features/` file and this plan/status evidence. It exercises existing setup directly against a real PostgreSQL server: several awaited commands in one transaction with explicit commit and rollback, and overlapping transactions from one shared data source with independent connections and controlled synchronization. It supplies driver evidence only; it does not implement an adapter, public D# API, actor invocation, host binding, compiler lifetime checks, secret provider, uncertain-commit handling, outbox relay or RuntimeStore.

Acceptance mapping: multi-command commit/rollback and independent transaction state map to the ordinary-operation and concurrent-isolation parts of #244. Pool reuse, cancellation/cleanup, generated actor boundaries and repeat-safe recovery still need their own implementation and tests. Use unique test tables and owned cleanup; retain every existing baseline and feature test. #45/#58/#75 and other actor integration gates remain open and are not waived.

Run the pinned PostgreSQL setup script against a disposable server with a synthetic unprivileged role, focused new real-driver tests, the current AGENTS bootstrap/full verifier and compiler script; record exact results and limitations. The exact-base isolated PostgreSQL verifier and its real failure/clean pilot must pass in hosted CI on the draft head when the locally pinned SDK image cannot be pulled. No premature issue closure.

## Local transaction evidence

- The pinned Npgsql setup script ran against a disposable PostgreSQL 17.12 server using a synthetic non-superuser role. Baseline 1/1 and feature 4/4 passed, including both existing feature tests and the two new cases. A fresh-server retry again reported 1/1 and 4/4; the script itself explicitly returned 0, but its enclosing command reported exit 1 after cleanup. Both owned server containers were verified absent. This was a direct local loopback run, not the isolated trusted verifier or its failure/clean pilot.
- Bootstrap passed. The full checkout verifier passed documentation 184/430 and automation 121/121, then the known local pinned SDK image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted PostgreSQL trusted-base execution and real failure/clean pilot are still required.
- The required compiler script passed from a fresh short snapshot `/tmp/f244.Huo` of unchanged compiler inputs: baseline 18/18 and features 267/267 + 187/187 without skips, in 340786/231936-byte guarded reports. All 454 prior feature identities were preserved.
- The new evidence covers ordinary transaction commands and overlapping driver connections only; it does not resolve actor lifetime, adapter, binding, cleanup under cancellation or uncertain commit, repeat-safe writes, outbox coordination or production credentials.

## Real-driver failure and cancellation evidence plan

Base `3bc97353fd772c9e392c89ad91b5ef7dbd523d60` includes the reviewed #489 transaction evidence and #484's locked PostgreSQL setup. This independent, test-only #244 slice adds one new file under `tests/postgres-business-features/` plus plan/status evidence. Against the real selected driver and server, check that a transaction can explicitly roll back after a database constraint fault, and that a canceled active database command actually terminates before an explicit rollback and subsequent query. Synchronize the cancellation case by observing the selected backend executing its long-running command; bound the wait and clean up owned tables/connections. Preserve all existing tests, dependencies, verifiers and report guards.

These are controlled driver observations, not a resource adapter, automatic cancellation guarantee, unknown-commit decision, unsafe-connection quarantine, host binding, actor integration, error contract or #244 completion. #45/#58/#75 and #95 remain separate. Run real-server setup and feature tests, bootstrap/full checkout verifier and the compiler script; record actual exits and exact hosted PostgreSQL base/failure/clean proof requirements. If the local pinned SDK image cannot be pulled, the real direct-server run does not replace isolated hosted verification.

## Local failure and cancellation evidence

- Against a disposable PostgreSQL 17.12 server with a synthetic non-superuser role, the locked PostgreSQL setup script explicitly returned 0: baseline 1/1 and features 6/6, including all four prior feature identities and the two new cases. Its enclosing command returned 1 during cleanup despite confirming the owned server absent, matching the earlier reported wrapper discrepancy. A separate fresh server ran the cancellation test three more times, each passing, and its cleanup command exited 0. These are direct loopback runs, not the network-disabled trusted verifier or its pilot.
- Bootstrap passed; the full checkout verifier passed documentation 184/430 and automation 121/121, then the known local pinned SDK image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted PostgreSQL trusted-base execution and real failure/clean pilot remain required.
- The compiler script exited 0 in fresh short snapshot `/tmp/h244.xHk` of unchanged compiler inputs: baseline 18/18 and features 267/267 + 187/187, no skips, with all 454 prior feature identities preserved. The two guarded feature reports were 340786 and 231936 bytes.
- The cancellation observation synchronizes with an active server wait, awaits the command's termination and explicitly rolls back before querying on the same connection. It does not establish arbitrary cancellation, uncertain-commit, connection-quarantine, actor, host-binding or cross-store guarantees.

## Real-driver repeat-safe write evidence plan

Base `081b2af789fb5e8af8fcd27ed367b0969d131674` includes the reviewed #489 and #490 driver evidence and the locked #484 setup. This independent, test-only #244 slice adds one new file under `tests/postgres-business-features/` plus plan/status evidence. In a real PostgreSQL database, use a stable operation identity and an application-owned unique key in the same transaction as a bounded business update. Synchronize two overlapping attempts for the same identity and matching immutable input; check that one update commits and the other observes the existing matching operation. A later attempt with the same identity but different input must detect the conflict without another update. Use owned temporary test tables, bounded waits and cleanup.

This tests a concrete application-level database pattern relevant to #244's repeat-safe-write criterion; it does not implement actor retry, an adapter, a public API, unknown-commit reconciliation, a cross-store outbox, production schema or a general exactly-once guarantee. #45/#58/#75 and #95 remain separate. Preserve all tests, dependencies, verifier scripts and report guards. Run the real-server setup/feature script, controlled repeats, bootstrap/full checkout verifier and compiler script; record actual results and require exact-head hosted PostgreSQL trusted-base and real failure/clean proof.

## Local repeat-safe write evidence

- Against a disposable PostgreSQL 17.12 server with a synthetic non-superuser role, the locked PostgreSQL setup script explicitly returned 0: baseline 1/1 and features 7/7, including all six prior feature identities and the new case. Its enclosing cleanup command returned 1 despite the owned server being absent, matching the earlier disclosed wrapper discrepancy. A separate fresh server ran the concurrent case three more times, each passing, and its cleanup command exited 0. These were direct loopback runs, not the network-disabled trusted verifier or its pilot.
- Bootstrap passed; the full checkout verifier passed documentation 184/430 and automation 121/121, then the known local pinned SDK image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted PostgreSQL trusted-base execution and real failure/clean pilot remain required.
- The compiler script exited 0 in fresh short snapshot `/tmp/j244.nus` of unchanged compiler inputs: baseline 18/18 and features 267/267 + 187/187, no skips, with all 454 prior feature identities preserved. The guarded feature reports were 340786 and 231936 bytes.
- The observed application-owned unique-key pattern covers only a committed local transaction with one integer input. It is not actor retry, an adapter, an unknown-commit reconciliation mechanism, an outbox or a general exactly-once guarantee.

## Controlled pool-return evidence plan

Base `14aac7206fceac38b4a14c5ccd75de1003b5e833` includes the reviewed #489/#490/#491 driver evidence and #484's locked PostgreSQL setup. This independently actionable, test-only #244 slice adds one file under `tests/postgres-business-features/` plus plan/status evidence. With one pooled connection, check controlled constraint-fault and active-command cancellation cases: await the operation's termination, explicitly roll back, keep a second borrow pending while the first is still owned, then release and verify the waiter can query on the returned backend with no uncommitted row. A separate observer synchronizes the active cancellation without using the one-slot pool. Bound waits and clean up owned test tables and connections.

The tests address one concrete release/pool-return part of #244; they do not implement a resource adapter or actor/host binding, and do not assert safety for unknown commits, broken connections, arbitrary cancellations, quarantine, crash recovery or external effects. #45/#58/#75 and #95 remain separate. Preserve prior tests, dependencies, verification scripts and guards. Run controlled real-server feature tests, bootstrap/full checkout verifier and compiler script; record actual results and require exact-head hosted PostgreSQL trusted-base and real failure/clean proof.

## Local pool-return evidence

- Against a disposable PostgreSQL 17.12 server with a synthetic non-superuser role, the locked setup script explicitly returned 0: baseline 1/1 and features 9/9, including all seven prior feature identities and the two new cases. Its enclosing cleanup command returned 1 despite the owned server being absent, matching the earlier disclosed wrapper discrepancy. A separate fresh server ran both new scenarios three more times, all six cases passing with cleanup exit 0. These were direct loopback runs, not the network-disabled trusted verifier or its pilot.
- Bootstrap passed; the full checkout verifier passed documentation 184/430 and automation 121/121, then the known local pinned SDK image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted PostgreSQL trusted-base execution and real failure/clean pilot remain required.
- The compiler script exited 0 in fresh short snapshot `/tmp/k244.WML` of unchanged compiler inputs: baseline 18/18 and features 267/267 + 187/187, no skips, with all 454 prior feature identities preserved. Guarded feature reports were 340786 and 231936 bytes.
- The observed one-slot pool handoff follows a controlled constraint fault or an active cancellation that has terminated, with explicit rollback before release. It does not establish arbitrary cancellation, unknown-commit, broken-connection quarantine, actor, host-binding or cross-store guarantees.

## Controlled broken-connection evidence plan

Base `4ae2b5917aa6f07fcafd7544b0e948732f4d0788` includes the reviewed #489–#492 driver evidence and #484's locked PostgreSQL setup. This independently actionable, test-only #244 slice adds one file under `tests/postgres-business-features/` plus plan/status evidence. On a disposable real PostgreSQL server, use separate same-role connections to terminate only the test-owned backend while its transaction has an uncommitted write and before any commit is sent. Observe the driver error and dispose the failed borrow, then borrow from the one-slot pool again, verify a different backend is usable and that the uncommitted row is absent. Bound waits and clean up the owned table and connections.

This supplies one controlled broken-backend disposal/pool-replacement observation for #244. Because no commit is sent, it is not unknown-commit or reconciliation evidence, nor does it implement an adapter, general quarantine policy, actor/host binding, cross-store outbox or crash guarantee. #45/#58/#75 and #95 remain separate. Preserve all existing tests, dependencies, verifiers and report guards. Run the real-server setup and feature tests with controlled repetitions, bootstrap/full checkout verifier and compiler script; record actual results and require exact-head hosted PostgreSQL trusted-base and real failure/clean proof.

## Local broken-connection evidence

- Against a disposable PostgreSQL 17.12 server with a synthetic non-superuser role, the locked setup script explicitly returned 0: baseline 1/1 and features 10/10, including all nine prior feature identities and the new case. Its enclosing cleanup command returned 1 despite the owned server being absent, matching the earlier disclosed wrapper discrepancy. A separate fresh server ran the new case three more times, all passing with cleanup exit 0. These were direct loopback runs, not the network-disabled trusted verifier or its pilot.
- Bootstrap passed; the full checkout verifier passed documentation 184/430 and automation 121/121, then the known local pinned SDK image pull returned `Forbidden` before isolated compiler execution. Exact-head hosted PostgreSQL trusted-base execution and real failure/clean pilot remain required.
- The compiler script exited 0 in fresh short snapshot `/tmp/l244.510` of unchanged compiler inputs: baseline 18/18 and features 267/267 + 187/187, no skips, with all 454 prior feature identities preserved. Guarded feature reports were 340786 and 231936 bytes.
- The backend was terminated before any commit was sent; the observed uncommitted rollback and replacement do not establish unknown-commit reconciliation, general quarantine, actor binding or crash durability.

## Deferred PostgreSQL commit evidence

Base `b8dec01a5bd334214ede456c551efeb170525fb1`. [#244](https://github.com/gajo357/dsharplang/issues/244) requires real-driver transaction completion and pool cleanup evidence. The [adopted #77 decision](issue-77-decision.md) distinguishes a known rollback from a commit whose result cannot be established by the caller. [#486](https://github.com/gajo357/dsharplang/pull/486) provides `src/DSharp.Business.Postgres/`, `tests/DSharp.Business.Postgres.Tests/`, the locked Npgsql 11.0.0 dependency and disposable PostgreSQL 17.12 verification. The earlier [broken-backend evidence](https://github.com/gajo357/dsharplang/pull/493) terminates the backend before sending a commit.

1. Add `tests/postgres-business-features/PostgresCommitEvidenceTests.cs`. Use a real deferred foreign key so a statement can succeed and the server can reject the transaction at commit. Assert the server error code, check that no row from that transaction remains, and make a new successful transaction using the one-slot pool.
2. Hold a parent-row lock with a separate borrow, then start a commit that must check the deferred key. Observe the committing backend waiting on precisely the test-owned blocker before terminating that committing backend. Assert that the client never receives commit success, and use a separate usable borrow to verify that neither pending write persists in this controlled rollback. Limit all waits to the owned disposable server and clean up both tables and connections.
3. Map these cases to the transaction completion and cleanup acceptance criterion. They demonstrate known commit rejection and the absence of success after a connection break during commit. The latter has an independently observed rollback in this test; a production connection failure does not establish rollback. Actor integration, deployment behavior, and general uncertain-commit reconciliation remain open. Leave #244 open and preserve earlier test coverage and verifier behavior.

Run the exact candidate from byte-verified external archives with SDK 11.0.100. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, and `bash scripts/verify-runtime.sh`. Run `bash scripts/verify-postgres-business.sh` with the pinned disposable server and a synthetic unprivileged test role. Retain the PostgreSQL baseline and every prior feature test, and repeat the two new cases. Before merge require exact-head hosted `node .github/ai/verify-postgres-business.mjs <candidate> <reports>` from the trusted base and `node .github/ai/postgres-business-pilot.mjs <reports>` from the candidate, including real failure/clean evidence. Record actual results below.

### Local commit evidence

- The pinned PostgreSQL 17.12 image and locked Npgsql 11.0.0 ran with a synthetic unprivileged role on a disposable loopback server. `bash scripts/verify-postgres-business.sh` exited 0 on the base and candidate with baseline 1/1 and features 10/10 and 12/12 respectively. TRX comparison preserved the baseline and every prior feature identity. Both new tests passed three additional runs. Both owned server instances were confirmed removed.
- A foreign-key violation at commit is reported by PostgreSQL after the writes succeeded as statements. The interrupted commit reports failure after the test first observes it waiting on the owned blocker. A replacement connection confirms rollback for that controlled interruption. The result of an interrupted production commit still requires independent evidence.
- `bash scripts/verify-runtime.sh` passed 2/2 baseline and 428/428 features in two guarded partitions with all prior test identities preserved.
- The required bootstrap passed. `bash .github/ai/verify.sh` passed documentation (259 files and 644 local links) and all 130 automation checks. The full verifier, isolated PostgreSQL base verifier and candidate failure/clean pilot reached the digest-pinned Microsoft SDK pull, which returned `Forbidden` after six attempts before isolated tests. The pilot produced no success summary. The direct PostgreSQL run provides real-server evidence. Exact-head hosted trust and the real failure/clean pilot remain required before merge.
- `bash scripts/verify-compiler.sh` passed 18/18 baseline and 525/525 features in two guarded partitions. All prior test identities were preserved. The final draft changes only these verification notes and the implementation status after the tested archives were made.
