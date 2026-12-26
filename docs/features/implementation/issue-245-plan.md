# Issue #245: scoped filesystem resource

## Share one configured filesystem capability across actor attempts

Base `df1dfa8a455008d534eb02e2ef794e46676dbed4` on `main`. The accepted
[#77 filesystem boundary](issue-77-decision.md#accepted-boundaries) requires one
configured root and explicit operations. The checked host from [#775](https://github.com/gajo357/dsharplang/pull/775)
can own and lend a typed resource. [#771](https://github.com/gajo357/dsharplang/pull/771),
[#772](https://github.com/gajo357/dsharplang/pull/772) and [#773](https://github.com/gajo357/dsharplang/pull/773)
provide confined read, atomic replacement and create-only write primitives. The
generated actor tests in [#788](https://github.com/gajo357/dsharplang/pull/788),
[#789](https://github.com/gajo357/dsharplang/pull/789) and [#790](https://github.com/gajo357/dsharplang/pull/790)
bind individual write operations. A combined capability needs one directory
identity and an explicit operation policy shared by its attempts.

1. Add an internal Linux x64 filesystem resource to `src/DSharp.Runtime`. Open
   one directory from trusted startup settings and validate a positive byte
   limit and a nonempty supported operation set before acquisition. Refuse
   disabled operations before accessing a file. Reuse the existing confined
   operations, passing the same live root to each and retaining their existing
   scoped file ownership, redaction and cancellation behavior.
2. Add `tests/features/CheckedFilesystemCapabilityTests.cs`. Start a checked
   generated actor with the resource, use a renamed fixture root to distinguish
   opened authority from the configured spelling, and exercise independent
   concurrent calls, operation denial, clean shutdown and invalid setup.
   Add `tests/runtime-features/ConfinedFilesystemResourceTests.cs` to exercise
   the shared byte limit and cancellation directly through the runtime API.
3. Record verified behavior in implementation status. Use the existing compiler
   and runtime projects and test harnesses. Public spelling and error types,
   other platforms, in-place updates and power-loss guarantees stay outside
   this slice. Use `Refs #245` because production provider work remains open.

| #245 criterion | Planned evidence |
| --- | --- |
| Configured path and operation confinement | A generated read and replacement reach the original opened directory after the configured path changes. Disabled creation and a read outside the root are refused. A shadow directory remains untouched. |
| Concurrent ownership and immutable results | Two generated attempts return separate immutable text results while sharing one root. File and directory descriptors release at their respective boundaries. |
| Invalid startup and cleanup | An invalid operation set opens no root and admits no actor work. Shutdown closes the configured root and admission for the valid host. |
| Bounded and cancelled operations | The runtime tests exercise exact-fit and oversized operations through the combined resource. Failed or cancelled creation preserves completed bytes. A refused or cancelled replacement preserves the destination. A peer can still use the shared root. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, the focused
generated test and confined-operation regressions with guarded TRX reports, and
`git diff --check`.

### Configured capability verification

- `bash .github/ai/bootstrap.sh`, the locked solution restore and the Release
  runtime build passed with SDK 11.0.100. The generated actor feature passed
  with one case and zero skips in the guarded TRX.
- The generated actor returned both immutable read results from overlapping
  attempts, used the original directory for replacement after a rename and
  preserved the shadow path. A create-only host created its own file and
  refused the other operations. Invalid operation sets and a zero byte limit
  left admission closed. File descriptors closed after each operation and the
  directory descriptor closed on host shutdown.
- The first trusted run reported that runtime source changes require a new
  runtime feature test. The same branch now adds two runtime cases. The
  base-owned stager accepted the added test file and preserved 154 existing
  feature files. The guarded filesystem TRX passed all 14 cases with zero
  skips, including the shared-limit and cancellation cases. The draft records
  the broader verifier outcomes.

## Observe partial direct writes in a generated actor attempt

Base `9590737435c32b638a283a390d7d6d287df2e584` on `main`.
The [#101 queue](https://github.com/gajo357/dsharplang/issues/101) calls for
generated filesystem provider evidence after checked host binding and durable
retry are available. [#773](https://github.com/gajo357/dsharplang/pull/773)
supplies the internal Linux x64 create-only writer. The generated cases in
[#788](https://github.com/gajo357/dsharplang/pull/788) and
[#789](https://github.com/gajo357/dsharplang/pull/789) exercise atomic
replacement. The ordinary direct write still needs generated actor evidence.

1. Add `tests/features/CheckedFilesystemDirectWriteTests.cs`. Compile a D#
   actor that awaits a write through an ordinary interface and returns the
   byte count. Bind a configured directory and the internal direct writer
   through the checked startup recipe. Give each attempt an owned interface
   instance that carries its cancellation token.
2. Pause one write after its first chunk has completed. Observe its bytes and
   open descriptor. Run a peer against a distinct name while the first waits.
   Cancel the first attempt before its second chunk is written. Verify the
   cancellation, partial file and descriptor release. Inject a separate write
   failure by crossing the configured byte limit after one completed chunk.
3. Verify a second call cannot recreate the partial destination and that the
   host releases the configured directory after its attempts finish. Record
   the observed behavior in `docs/features/DSharp_Implementation_Status.md`.

| #245 criterion | Planned evidence |
| --- | --- |
| Typed binding and concurrent operation ownership | A generated call completes for its own file while a peer holds a different descriptor. Each attempt releases its own binding and the host releases the directory. |
| Cleanup after cancellation and failure | The interrupted attempts return no result and leave no open file descriptor. The unrelated successful attempt returns its exact UTF-8 byte count. |
| Partial writes and repeat behavior | The completed prefix remains visible, later chunks are absent, and another create at the same name is refused without altering the prefix. Reapplying atomic replacement across SQLite restart remains covered by #789. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, the focused
compiler feature test with guarded TRX discovery, and `git diff --check`.
Record actual results and exact-head hosted checks. This slice uses the existing
compiler, runtime operation and assembly boundaries. Production provider APIs,
confined in-place updates and platform guarantees beyond Linux x64 remain open.

### Generated direct-write verification

- Bootstrap and the locked solution restore passed on SDK 11.0.100. The
  runtime Release build succeeded without warnings. The focused compiler
  feature ran the generated host on Linux x64. Its guarded TRX reported one
  passed case with zero skips.
- The peer returned all three UTF-8 bytes while the interrupted write still
  held its descriptor. Cancellation preserved only the completed prefix and
  released the descriptor. Exceeding the byte limit also preserved only the
  first chunk and released its descriptor. A repeated create was refused and
  preserved the existing bytes. All four attempt bindings released before
  shutdown closed the configured directory.
- The draft records full compiler, runtime and base-owned verifier results.

## Repeat a confined replacement after a SQLite restart

Base `72bcc752f2b5b80c3f66e7a97e7655fb4ed4bbc3` on `main`. The
[#101 queue](https://github.com/gajo357/dsharplang/issues/101) calls for
generated provider and durable retry evidence. [#788](https://github.com/gajo357/dsharplang/pull/788)
supplies the checked filesystem binding. The [generated SQLite executor](https://github.com/gajo357/dsharplang/pull/779)
and [fixed-delay retry](https://github.com/gajo357/dsharplang/pull/780) are merged.

1. Compile a D# actor that accepts a file name and text, performs an atomic
   replacement through its bound interface and returns a record with the byte
   count. Add its emitted C# and source to `tests/sqlite-features/` following the
   existing generated fixture pattern. Keep the SQLite harness and internal
   runtime assembly boundaries.
2. Run one accepted invocation against a real Linux directory and SQLite file.
   Inject a classified Handle fault after the replacement. Check that the
   attempt released its binding, the file contains the complete UTF-8 payload,
   and the data store retained a reschedule with an empty diagnostic payload.
3. Stop the first host and run the same invocation in a fresh process. Before
   the fixed delay expires there should be no new attempt. At the due time the
   original selection can replace the same destination and commit the typed
   result. Check both attempts, the new binding's release, and the final file.

| #245 criterion | Planned evidence |
| --- | --- |
| Retry a filesystem effect | The first attempt publishes then faults. A different process runs the same accepted invocation at its due time and records its completed result. |
| Preserve attempt ownership and immutable output | Each host opens its configured directory and each attempt releases its own binding. Persist the byte count or sanitized fault data. |
| Distinguish partial writes from deliberate replacement | Both attempts leave one complete destination and no stage. The direct-write tests in this plan cover partial writes, separately from SQLite. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-sqlite.sh`,
the focused SQLite test with guarded TRX discovery, and `git diff --check`.
Record local results and exact-head hosted verification. This test needs no
new syntax, dependency, public API or verifier changes. The fixture covers a
process restart after a committed reschedule. Power-loss durability and atomic
coordination of SQLite with filesystem publication are outside this slice.

### SQLite restart verification

- The pinned SDK 11.0.100 passed bootstrap and locked restores for the core
  solution and SQLite test project. `dsharp compile` built the D# source in the
  generated fixture. Only the namespace was changed to isolate its C# types.
- The focused `ActorSqliteFilesystemRetryTests` passed with one discovered case
  and no skips in the guarded TRX. The test observed the committed reschedule,
  both attempt exits, exact UTF-8 contents and the persisted six-byte result.
- The draft records the full compiler, SQLite and trusted verification results.

## Bind an atomic replacement capability to a checked actor

Base `3a6dcfb0f9c0dd8c53d055e0b9b16c1a86a6553a` on `main`.
The [#101 queue](https://github.com/gajo357/dsharplang/issues/101) calls for
generated provider evidence in [#245](https://github.com/gajo357/dsharplang/issues/245).
Use the merged [checked startup](https://github.com/gajo357/dsharplang/pull/775),
[configuration check](https://github.com/gajo357/dsharplang/pull/787), and
[confined replacement](https://github.com/gajo357/dsharplang/pull/772).
Use the existing [#45 ownership boundary](https://github.com/gajo357/dsharplang/issues/45)
and the [#77 resource decision](issue-77-decision.md#accepted-boundaries).

1. Add `tests/features/CheckedFilesystemBindingTests.cs`. Compile an actor
   that declares an ordinary interface and awaits one bounded replacement.
   Execute the generated registration in the checked host. Its typed provider
   owns one confined Linux directory capability, opened from the validated
   configuration. Give each attempt an owned interface instance carrying its
   cancellation token while sharing the host's directory capability.
2. Run overlapping attempts against independent names under one root. Exercise
   cancellation after entering the interface and before file acquisition, a
   real publication failure against an existing directory, and rejection of a
   non-leaf name. Check immutable byte counts, cleanup, redacted error text,
   unchanged contents on failure, and host release. Repeat a successful
   replacement with the same input and confirm its final effect.
3. Check that a filesystem interface cannot appear in a generated actor
   message, result or returned dependency. Record the measured behavior in
   `docs/features/DSharp_Implementation_Status.md`.

| #245 criterion | Planned evidence |
| --- | --- |
| Typed configured binding and concurrent operations | Generated registration binds the typed provider. Overlapping attempts share the configured authority and keep independent results and ownership. |
| Scoped operations and escape rejection | Successful, denied, failed and cancelled attempts release their bindings. The failed publication leaves the existing directory and no stage. Compile-time failures keep the interface out of actor data. |
| Repeat-safe replacement | The same generated operation produces one complete file on repetition. The existing direct-write proof owns partial effects. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`,
`bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, the focused
feature test with guarded TRX discovery, and `git diff --check`. Record actual
local results and link exact-head hosted verification. The fixture calls the
existing checked internal executor and needs no new syntax, runtime API,
dependency or verifier change. Durable retry and process restart through
SQLite remain a subsequent #245 integration, using the landed #64/#65 path.

### Checked filesystem verification

- The pinned SDK 11.0.100 on Linux x64 passed the focused generated-host case
  and four compile rejection cases in a guarded TRX. The generated actor
  returned the correct independent byte counts for overlapping requests. Its
  cancelled call created no file, its invalid path left the sibling file
  intact, and its failed publication left the original directory and no stage.
- A repeated replacement yielded the same complete file. All six attempt
  bindings and the host-owned capability released. The compiler refused
  the interface in direct and record message inputs, as an actor result and
  as a local alias of the dependency.
- The draft records the standalone compiler and runtime checks and the
  base-owned hosted verification.

## Write one new file directly within its opened directory

Base `b606ce70966a82f6794a6701eae0727c1c33ea7d` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) and the [accepted #77 resource boundary](issue-77-decision.md#accepted-boundaries) require real partial-write behavior in addition to explicit atomic replacement. The [existing fixture](https://github.com/gajo357/dsharplang/pull/586) shows the distinction with ordinary file paths. Merged [#771](https://github.com/gajo357/dsharplang/pull/771) and [#772](https://github.com/gajo357/dsharplang/pull/772) supply the private Linux x64 handle-relative read and replacement capabilities. The [existing isolated runtime setup](https://github.com/gajo357/dsharplang/pull/253) covers internal runtime code and additive tests without project changes.

1. Add `src/DSharp.Runtime/ConfinedFilesystemWriter.cs` as a separate, internal create-only capability. It opens the trusted configured directory, exclusively creates one direct owner-only entry beneath it, and writes immutable chunks sequentially from a private runtime input. It returns the number of bytes only after the bounded operation finishes. Existing files are never opened for mutation. Share the direct filename and exclusive creation rules with the existing replacement implementation.
2. Await each completed write before handling the next chunk. Require nonempty initialized chunks and enforce the cumulative byte limit before issuing the next write. Cancel before acquisition and check cancellation for each chunk. Dispose the owned descriptor on every completed exit and redact physical paths in filesystem errors. A failure or cancellation may leave bytes already written, including a newly created empty file. No cleanup removes that externally visible entry. Reconciliation or the existing explicit atomic replacement is a separate operation.
3. Add `tests/runtime-features/ConfinedFilesystemWriterTests.cs` using only fixture-owned ordinary directories and direct paths. Update implementation status with the tested private guarantees. Host binding, generated actors, inter-process authority, mutation of existing files and crash recovery remain separate. No new provider dependency, public syntax, workflow, project or existing test changes.

| #245 behavior | Planned evidence |
| --- | --- |
| Constrain an ordinary direct write | A new file receives completed immutable bytes and existing destinations, non-leaf paths and the private stage namespace are refused. |
| Preserve the real partial effect | Controlled failure, cancellation or a byte-limit refusal after a completed chunk leaves that chunk visible and releases the handle. Another independent operation can finish. |
| Separate concurrent operation ownership | Distinct immutable inputs create independent entries and return their own counts. Existing scoped reader and replacement tests continue to pass. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Repeat the new focused real-filesystem cases on the pinned SDK and compare all prior runtime case identities. Retain trusted isolated verification and failure/clean pilot evidence, and report any local limit accurately.

### Direct write verification

- The archived product source `08b5a53a10799b51ccbd9c78d7f13821d3e073f0` exercised all twelve focused reader, replacement and writer cases on pinned SDK 11.0.100. All twelve passed three further runs. Four new actual-filesystem cases cover independent results, ordinary denials, the prior visible bytes after a fault, cancellation or byte-limit refusal, and descriptor release. Each fixture removed its own directory.
- The product archive verified all 1,001 source blobs and executable modes. Bootstrap and documentation validation passed. The draft records the broader compiler, runtime, trusted verification and pilot results with their execution context.

## Atomically replace one file within its opened directory

Base `628afe275009d550adee7b1588318816a5ea1f91` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) and the adopted [#77 resource boundary](issue-77-decision.md#accepted-boundaries) distinguish partial writes from explicit atomic replacement. Merged [#771](https://github.com/gajo357/dsharplang/pull/771) establishes a private Linux x64 directory authority for ordinary reads. The same guarded native directory operation supports a separate private replacement capability. Type-checked host binding, durable actor retry and restart are outside this slice.

1. Share the checked directory acquisition and rooted lookup with the private reader without expanding its permissions. The replacement owner accepts one direct file name and a bounded immutable payload. It creates one exclusive owner-only stage relative to the opened directory, writes and closes it, and publishes with one atomic directory-relative rename. No destination data is opened for in-place writing.
2. Reserve the stage name namespace for the replacement implementation. Use one directory borrow throughout the operation. Errors hide physical paths. Cancellation before publication and errors close the stage and remove only that operation's acquired name. Cancellation after the final pre-publication check does not invalidate a successful replacement. Atomic visibility is scoped to the destination entry; this is not a durability guarantee. Host-supplied directory ownership and Linux x64 are the same boundary as the reader.
3. Add real private runtime tests for a completed repeat on the same file, old and new readers, independent destinations, actual failed publication and stage cleanup, and rejected names, size and cancellation. Preserve existing tests, public API, project inputs and trusted verification.

| #245 behavior | Verification |
| --- | --- |
| Confine real writes to the opened authority | Accepted file replacements affect one direct entry. Non-leaf and invalid names are rejected before acquisition. |
| Release every owned stage | A failed atomic publication leaves the destination directory intact and removes the stage. Invalid input and cancellation leave no stage. |
| Atomic replacement and a repeat-safe example | The old opened reader retains its original full bytes and a later reader gets the full replacement. Reapplying identical bytes leaves one file. Distinct concurrent destinations retain each complete value. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Run and repeat the focused cases on the pinned SDK, compare all prior runtime identities, and attempt trusted isolated runtime verification and its failure-and-clean pilot. Exact hosted checks and pilots gate merge. Files are limited to the internal runtime ownership code, additive runtime feature tests, this plan and implementation status.


### Atomic replacement verification

- On the pinned SDK 11.0.100, the first implementation passed all 2 runtime baseline and 525 feature cases in partitions of 290 and 235. The archived results retain all 521 prior case identities and add four replacement cases. The original 8 focused read and replacement cases passed in four runs.
- The refined source `9f7eef11d34fa8e9180459de8ba5fb870de05451` reserves the private stage-name prefix independently of case. It ran all 8 focused cases successfully four times on real Linux x64, including denial of the reserved name. It also passed both runtime baseline tests. The first standalone JSON partition of that refined run observed the previously variable allocation check at 21,197,336 bytes against the original 17,800,000-byte limit. No JSON source, test, verifier or limit changed. The unchanged tests and exact hosted verification are still required.
- The exact refined source archive verified all 999 source blobs and modes, bootstrap and documentation validation reported 260 files and 693 links. The default sandbox denied the test runner's private loopback communication. The managed rerun exercised the same test cases and guards. Full compiler and trusted verifier results, including host limitations and genuine hosted pilots, are recorded with the draft.

## Confine a read to an opened filesystem root

Base `fae75e1f00306c36359f29fd65d2a91faec80af3` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) owns operation-time filesystem confinement under the [accepted #77 resource contract](issue-77-decision.md#accepted-boundaries). The [merged runtime setup](https://github.com/gajo357/dsharplang/pull/253) already stages internal runtime C# and additive runtime feature tests in the isolated Linux verifier. Prior #245 fixtures prove ordinary filesystem and volatile attempt lifetimes. They do not give an invocation an operation-time confined reader.

1. Add internal `src/DSharp.Runtime/ConfinedFilesystemReader.cs`. Select Linux x64 with the operating system's directory-relative `openat2` operation for this private read capability. Open the trusted configured directory once. Open requested paths beneath that directory handle with symbolic links and mount crossings disabled. Keep each opened entry scoped to one operation and accept only regular files before opening a data stream from the verified descriptor. Use the host's normal procfs descriptor path. An unavailable authority or unsupported platform fails closed. No fallback to ordinary path reopening is permitted.
2. Return only copied immutable bytes, with a positive caller-selected limit and cancellation. Reject invalid input and oversized data without returning a partial result. Read-only access is inherent to this adapter. Shared root ownership and independent per-operation handles preserve concurrent use. Dispose the entry and stream before returning. Redact the physical path in operation errors.
3. Add only `tests/runtime-features/ConfinedFilesystemReaderTests.cs` and update implementation status with the verified behavior. Use ordinary private files, input rejection and capability denial controls. Leave generated actor binding, durable retry, writes, replacements and other platform backends open. Preserve public APIs, package dependencies, existing tests, projects and verifier setup.

| Acceptance | Planned evidence |
| --- | --- |
| Confine an actual regular-file read | Open an ordinary nested Unicode file and return the expected bytes. An absolute path, unknown file, directory or ordinary in-root symbolic link is denied. |
| Scope handles and return only immutable data | Overlapping reads return their own bytes. Changing a test-owned file after a completed read leaves that result unchanged. A canceled or over-limit read leaves the capability usable. |
| Keep unsupported systems outside the authority | Guard the native operating system and architecture. The verified Linux path must run real reads; an unsupported platform must reject construction instead of entering a fallback. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Repeat the new real-filesystem cases, compare prior test identities and retain the hosted exact-head isolated runtime and failure and clean pilot evidence. Record any local verifier limitation separately.

### Confined read verification

- Exact product source `dab20291796236e19acb854ab79cc3b54cbbd644` passed the four focused cases on Linux 6.18.64 x64 with SDK 11.0.100. The reader returned a nested file and detached bytes, denied ordinary entries outside its read policy, recovered after a canceled or oversized read, and rejected reuse after disposal. The fixtures cleaned up their own directories.
- The unchanged local isolated runtime verifier and pilot reached the pinned SDK image pull and received `Forbidden` before isolated testing. An independent local solution build stopped in the compiler project when its compiler process exited with code 137. The local runtime test project and exact-head hosted checks are recorded separately.

## Repeat a completed filesystem replacement after a volatile actor fault

Base `56cbb17f059032a804a48cc460d47995a3626fef` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) calls for repeat-safe writes under actor retry. [#586](https://github.com/gajo357/dsharplang/pull/586) checks standalone staged replacement, and [#592](https://github.com/gajo357/dsharplang/pull/592) uses a fresh claim after setup fails. This slice retries the same invocation through the merged [volatile fault rescheduling](https://github.com/gajo357/dsharplang/commit/8b3ab3c9a2d7b2ec977f710658275512ac40f711), [normal completion](https://github.com/gajo357/dsharplang/commit/f4348a595317fed99f6e5b49b4da50f91126b5eb), and [owned execution](https://github.com/gajo357/dsharplang/pull/409). The [#77 resource boundary](issue-77-decision.md#accepted-boundaries) and [#253 test setup](https://github.com/gajo357/dsharplang/pull/253) cover this disposable filesystem fixture.

1. Add `tests/runtime-features/FilesystemAttemptRetryTests.cs`. Admit one invocation with a fixed replacement payload. A claimed attempt acquires its own staging stream, writes and closes it, and replaces a file in the same test-owned directory. Inject a handler fault after the move, before the volatile store records a completion.
2. Observe the real file and missing completion. Explicitly reschedule the fault and reclaim the same invocation with a fresh attempt and token. Stage the admitted payload again. Check that the retry publishes and returns the expected byte count, while the final directory still has one file with the expected full bytes.
3. Confirm that completing with the previous attempt is rejected and that normal completion records the current attempt. Record this scoped evidence in the implementation status.

| #245 requirement | Planned evidence |
| --- | --- |
| Exercise a repeat-safe write after actor retry | Two claimed attempts physically publish the same admitted bytes to the same path. After the first handler faults and the invocation is rescheduled, replay leaves one complete file. |
| Release owned resources and retain an immutable result | Each staging stream belongs to the attempt. No stage remains, and the retry records a byte count as its result. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior test identities and repeat the new case three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate. Require exact-head hosted isolation and real failure and recovery evidence before merge.

The fixture uses one supplied path and one replacement payload. Production typed binding, operation-time confinement, durable crash recovery and behavior under conflicting writes remain open. Leave #245 open.

### Volatile write retry verification

- The first attempt moved its closed stage into place, then returned a handler fault. The replacement bytes were visible and the volatile store still held a running invocation with no completion. Fault rescheduling retained the invocation and its prior attempt identity.
- A fresh claim under the same invocation moved a new stage containing the same admitted bytes. Both publications were observed. Only the complete destination remained, and the private test root had no leftover fixture directory after cleanup. The old claim could not complete. The new claim recorded the byte count.
- Standalone runtime verification passed 2 baseline and 442 feature cases in guarded partitions of 290 and 152. All 441 prior feature identities were retained, and the new case passed three focused repeats.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 654 local links, and all 130 automation checks passed. The local full verifier, exact-base runtime verifier and failure and clean pilot reached the pinned SDK image pull and got `Forbidden` before isolated execution. Exact-head hosted verification and real pilot evidence remain required.

## Release real files when a claimed attempt only partially sets up

Base `ebde6429981dd6ab8db90f74d2c5164b0624c6cc` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) requires releasing acquired files on error and cancellation while preserving independent owners. [#591](https://github.com/gajo357/dsharplang/pull/591) checks a single exclusive reader on handler exits. This slice uses the existing [phase-aware claimed attempt](https://github.com/gajo357/dsharplang/pull/413) and [owned scope](https://github.com/gajo357/dsharplang/pull/409) to check real files before actor construction. The [#77 resource decision](issue-77-decision.md#accepted-boundaries) and [#253 runtime setup](https://github.com/gajo357/dsharplang/pull/253) cover this fixture.

1. Add `tests/runtime-features/FilesystemScopeSetupTests.cs`. Use the volatile claim path and two files in an owned temporary directory. Acquire the first exclusively, then attempt to acquire the second while an external fixture reader already holds it. The second open must fail with its actual sharing exception.
2. Exercise cancellation while the second acquisition awaits a token in a controlled fixture gate, with the first file still exclusively owned. In both cases record the setup exception, await cleanup of only the acquired first reader and verify that no actor factory or handler runs. Verify the external reader is still usable and exclusive.
3. After the external reader closes, use a fresh volatile claim to acquire both, read the expected values, and release both in reverse acquisition order. Verify both paths can be reopened. Map these cases to setup failure isolation and release of acquired resources. Host binding, operation-time confinement, pending kernel I/O and durable retry remain open, and #245 stays open.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` on SDK 11.0.100 in byte-verified external archives. Preserve all tests, compare guarded test identities and repeat the two focused cases three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from a candidate archive. Require exact-head hosted verification and real failure and recovery evidence before merge.

### Partial setup verification

- Standalone runtime verification passed 2/2 baseline and 441/441 features in guarded partitions of 290 and 151, preserving all 439 prior feature identities. The two new identities passed three additional focused runs, and the test-owned directories were absent after cleanup.
- A real sharing error or cancellation at the second acquisition gate was recorded in setup. Only the first file was released, the external reader stayed exclusive and usable, and neither the factory nor the handler ran. A fresh volatile claim returned the expected two values, released both readers in reverse order and left both paths available for exclusive opens.
- Standalone compiler verification passed 18/18 baseline and 525/525 feature tests in guarded partitions of 295 and 230. All prior identities were retained. The final draft changes only plan and status documentation after the tested archives.
- Bootstrap and full-verifier documentation validation passed for 260 files and 653 local links, along with all 130 automation checks. The full verifier, exact-base runtime verifier and candidate runtime pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before isolated tests. The pilot produced no success evidence. Exact-head hosted verification remains required.

## Release an exclusive filesystem reader when a scoped attempt exits

Base `3672653ebef7083adc1a566226d76edaa7326af5` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) requires releasing real handles across success, error and cancellation. [#590](https://github.com/gajo357/dsharplang/pull/590) covers complete and truncated reads in a standalone filesystem fixture. This slice exercises the merged [owned attempt scope](https://github.com/gajo357/dsharplang/pull/409) and [phase-aware observation](https://github.com/gajo357/dsharplang/pull/413) with a real stream. The [#77 resource boundary](issue-77-decision.md#accepted-boundaries) and [#253 runtime test setup](https://github.com/gajo357/dsharplang/pull/253) provide the reviewed contract and test entry point.

1. Add `tests/runtime-features/FilesystemAttemptLifetimeTests.cs`. Configure the existing `ScopedAttemptExecutor.ObserveOwned` path to acquire an exclusive stream on a file created inside a private test directory. After reading a prefix, check that a competing exclusive open fails while the handler owns its stream.
2. In one case inject a handler fault. In another cancel after the prefix before the next read. Verify the observer records the expected handler exception and no result, setup fault or cleanup fault.
3. Run a fresh scoped attempt in each case. Require it to reopen the same file exclusively and return the complete immutable bytes. Confirm exclusive access is possible after the successful observation is returned. Record the result in the implementation status.

| #245 requirement | Planned evidence |
| --- | --- |
| Scope a real handle to its owning attempt | The active handler can read the prefix. An overlapping exclusive open fails. |
| Release the handle on error, cancellation and success | The expected failure has a handler phase and no result. A fresh scoped attempt reopens and reads the file, and a final exclusive open succeeds after the successful observation. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare prior test identities and repeat both focused cases three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the exact trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate. Require exact-head hosted isolation and real failure and recovery evidence before merge.

The cancellation boundary is between two reads. Actual interruption of pending kernel I/O, production typed provider binding, operation-time confinement, durable retry and generated D# integration remain open.

### Scoped attempt verification

- In both cases the handler read the expected prefix, then a competing exclusive reader was refused. The executor recorded the original injected fault or the cancellation exception with its matching token in the handler phase. Neither case returned a result or reported setup or cleanup faults.
- Each fresh attempt reopened the file exclusively and returned the complete immutable payload. An exclusive open after its successful observation also worked. The private temporary root contained no leftover fixture directories.
- Standalone runtime verification passed 2 baseline and 439 feature cases in guarded partitions of 290 and 149, preserving all 437 prior feature identities. Both new cases passed three focused repeats.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities.
- Bootstrap, whitespace, documentation validation for 260 files and 652 local links, and all 130 automation checks passed. The local full verifier, exact-base runtime verifier and proposed failure and recovery pilot stopped at the pinned Microsoft SDK image pull with `Forbidden` before isolated execution. Exact-head hosted isolation and real pilot evidence remain required.

## Keep completed filesystem reads independent of the file and buffer

Base `884eb17cdc2e7e9e8bc8a803e0ff999c7aae3c98` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) requires immutable results and cleanup after read errors. [#589](https://github.com/gajo357/dsharplang/pull/589) establishes the observed open-reader behavior across staged replacement. This independent slice tests the result of a completed read and the failure of a read interrupted by in-place truncation. It uses a test-owned directory, the adopted [#77 resource boundary](issue-77-decision.md#accepted-boundaries) and the existing [#253 runtime test setup](https://github.com/gajo357/dsharplang/pull/253). The pinned framework already provides `System.Collections.Immutable`.

1. Add `tests/runtime-features/FilesystemReadResultTests.cs`. Use a fixture that reads a fixed expected byte count into reusable scratch storage and returns an immutable copy only after the read finishes. Verify the returned bytes after overwriting the test-owned file and using the same scratch storage for a second successful read.
2. Read a known prefix with stream buffering disabled, then have a second, explicitly shared handle truncate the same file. Require the first reader to encounter premature EOF without returning a result. Verify an exclusive writer can reopen the path and restore the file, then retry the read and check the complete bytes.
3. Map the first case to immutable results beyond handle lifetime and the second to release on error and absence of a partial result. These tests do not select a production byte type, a read limit, a concurrency policy or a consistency guarantee for arbitrary in-place updates. Actor binding, generated D# ownership and operation-time confinement remain open. Leave #245 open.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare all prior guarded report identities and repeat both new tests three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from the candidate. Require exact-head hosted runtime verification and its real failure and recovery pilot before merge. Preserve existing tests, dependencies and guards.

### Filesystem read-result verification

- Standalone runtime verification passed 2/2 baseline and 437/437 feature tests in guarded partitions of 290 and 147. All 435 previous test identities were retained. Both new tests passed three additional focused runs, and the test-owned directories were absent after cleanup.
- The first immutable result kept the original bytes after the same file and scratch buffer were reused to read different bytes. Truncation after the first read caused premature EOF without a returned value. The exclusive repair writer reopened the path, and retry returned the complete restored contents.
- Standalone compiler verification passed 18/18 baseline and 525/525 feature tests in guarded partitions of 295 and 230. All prior identities were retained. The final draft changes only plan and status documentation after the tested archives.
- Bootstrap and full-verifier documentation validation passed for 260 files and 651 local links, along with all 130 automation cases. The full verifier, exact-base runtime verifier and candidate runtime pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before isolated tests. The pilot produced no success evidence. Exact-head hosted verification remains required.

## Keep a filesystem reader open across staged replacement

Base `ba9bf8e64e52c2d0b36ae726ec7fc96d0000d132` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) calls for real-filesystem evidence of concurrent access and scoped handles. The [adopted #77 resource boundary](issue-77-decision.md#accepted-boundaries) and [merged runtime test setup](https://github.com/gajo357/dsharplang/pull/253) support a BCL-only fixture. Earlier tests observe independent reads at separate stages, and [#588](https://github.com/gajo357/dsharplang/pull/588) covers failed publication. This slice holds a reader open while a complete replacement becomes visible at the path.

1. Add `tests/runtime-features/FilesystemReplacementReaderTests.cs`. In a test-owned directory, open the original file with read and delete sharing and read a known prefix without stream read-ahead. Completely write and close a stage in the same directory, then replace the destination while the original reader remains open.
2. A reader opened after publication must return the entire replacement. The original reader must return the remaining original bytes and reach EOF at the original length. Dispose both readers, remove the destination and verify that no staging file remains. Record the observed behavior in the implementation status.
3. If Windows refuses the move with a sharing or access error, verify that both files remain intact and both readers see the original bytes. Retry after closing the readers and require the complete replacement. Linux must complete the move with the original handle open.

| #245 requirement | Planned evidence |
| --- | --- |
| Concurrent access to scoped streams | An existing reader and a later opener each see the complete contents associated with their own handle while both handles are open. |
| Release acquired resources | The shared readers are scoped to the fixture, dispose on each exit and leave a clean test-owned directory. |

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives with SDK 11.0.100. Compare prior test identities and repeat the focused runtime case three times. Use the exact-base `node .github/ai/verify-runtime.mjs <candidate> <reports>` and proposed `node .github/ai/runtime-pilot.mjs <reports>` with the pinned image. Require exact-head hosted base and proposed verification and the real failure and clean pilots before merge.

The observations apply to the tested filesystem, explicit sharing mode and same-directory move. The Windows fallback follows the [documented open-handle behavior](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-_file_rename_information). Operation-time confinement, platform and crash guarantees, typed host binding, generated D# ownership and actor retry remain open.

### Open reader verification

- On Linux, the original reader finished the original contents after replacement, and the later reader reached EOF after the complete replacement while both handles were open. The fixture removed the destination after both handles closed and verified that the directory was empty. The Windows-only sharing-refusal branch follows the linked documentation and was unexercised locally.
- Standalone runtime verification passed 2 baseline and 435 feature cases in guarded partitions of 290 and 145. The results retained all 434 prior feature identities. The new test passed three dedicated repeats, and the private temporary root had no fixture directories left behind.
- Standalone compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities.
- Bootstrap, whitespace checks, documentation validation for 260 files and 650 local links, and all 130 automation checks passed. The full verifier, exact-base runtime verifier and candidate pilot reached the pinned Microsoft SDK image pull and got `Forbidden` before isolated execution. Exact-head hosted verification and the real failure and clean pilots remain required.

## Clean up a prepared filesystem stage after publication fails

Base `273c60b613d6721583b5a501c17c114385ab42b9` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) requires real-filesystem evidence for releasing acquired resources on errors and for repeat-safe or explicitly reconciled writes. [#586](https://github.com/gajo357/dsharplang/pull/586) covers cancellation before a move and [#587](https://github.com/gajo357/dsharplang/pull/587) covers stage ownership and failed acquisition. This slice tests actual move failures after exclusive acquisition, complete staging and stream disposal, using the adopted [#77 resource boundary](issue-77-decision.md#accepted-boundaries) and [#253 test setup](https://github.com/gajo357/dsharplang/pull/253).

1. Add `tests/runtime-features/FilesystemStagePublicationFailureTests.cs`. Pause a fully prepared no-overwrite attempt and let a separate stage publish to the vacant destination first. Verify that the paused attempt reaches its move, receives the real destination conflict, and cleans up its own stage while the winner's bytes and path survive.
2. Prepare an overwrite attempt whose destination is an existing test-owned directory. Verify that the move fails, the directory and its child data survive, and the acquired stage disappears. After correcting the test-owned destination, retry the same payload and verify the completed bytes and absence of staging files.
3. Map both cases to cleanup after an acquired-resource error. The second case also maps to retry after correcting a known failed publication. The tests use only the existing .NET file APIs in test-owned temporary directories. A production arbitration policy, operation-time confinement, crash durability, #45 ownership integration, #58 host binding and generated D# actor retry remain open. Leave #245 open.

Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check` in byte-verified external archives on SDK 11.0.100. Compare all prior test identities with guarded reports and repeat both new runtime tests three times. Attempt `node .github/ai/verify-runtime.mjs <candidate> <reports>` from the exact trusted base and `node .github/ai/runtime-pilot.mjs <reports>` from a candidate archive. Require exact-head hosted runtime verification and the real failure/clean pilot before merge. Preserve prior tests and trusted guards.

### Publication failure verification

- Standalone runtime verification passed 2/2 baseline and 434/434 feature tests in guarded partitions of 290 and 144. All 432 prior feature identities were preserved. Both new identities passed three additional focused runs, and the owned test directories were absent after cleanup.
- The no-overwrite destination conflict occurred after both stages had been prepared and the competing operation published. Only the winning file remained. The overwrite move to the test-owned directory failed after preparation, preserved the directory and child bytes, and removed the stage. Correcting that destination allowed the same payload to publish on retry.
- Standalone compiler verification passed 18/18 baseline and 525/525 feature tests in two guarded partitions, preserving all prior identities. The final draft changes only plan and status documentation after the tested archives.
- Bootstrap and full-verifier documentation validation passed for 260 files and 649 local links, along with all 130 automation checks. The local full verifier, exact-base runtime verifier and candidate runtime pilot reached the pinned Microsoft SDK image pull, which returned `Forbidden` before isolated tests. The pilot produced no success proof. Exact-head hosted verification remains required.

## Keep overlapping filesystem stages independently owned

Base `9bde98ac8f6bafbf566d73872c570c393d2fc22d` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) asks for independent filesystem ownership under concurrent calls and cleanup on failure or cancellation. [#586](https://github.com/gajo357/dsharplang/pull/586) verifies direct partial writes, single-writer cancellation before staged replacement and repeat-safe content. The [adopted #77 boundary](issue-77-decision.md#accepted-boundaries) and [merged runtime test setup](https://github.com/gajo357/dsharplang/pull/253) permit an independent BCL-only test slice in a disposable directory.

1. Add `tests/runtime-features/FilesystemStageOwnershipTests.cs` and update the implementation status. Park one replacement at the prepared boundary and begin a second with its own stage in the same directory. Cancel the second after both prepared files are observable. Verify that the old destination and the first attempt's bytes survive until the first attempt publishes.
2. Exercise a second attempt to acquire the exact stage name with exclusive creation while the first owns it. Verify that the failed acquisition leaves the first stage and old destination intact. The first attempt must still publish and leave only the completed destination. Arrange both overlaps at a deterministic test boundary and use only test-owned files.
3. Run `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh`, focused runtime repeats and `git diff --check` in byte-verified external archives. Compare exact prior test identities and run the exact-base isolated runtime verifier and proposed pilot where the pinned image is accessible.

| #245 requirement | Planned evidence |
| --- | --- |
| Preserve independent operation ownership | Cancel one of two prepared stages and observe that only its stage is removed, while the destination stays unchanged until the other publishes. |
| Clean up only an acquired stage | Competing exclusive acquisition fails and preserves the existing stage bytes. The owner completes the replacement and leaves no leftover staging files. |

These cases cover overlapping staged operations in an owned directory. Production host binding, operation-time confinement, crash durability and arbitration between simultaneous publishes remain separate.

### Overlapping stage verification

Runtime passed two baseline and 432 feature cases in guarded partitions of 290 and 142. All 430 prior feature identities were retained, and both new identities passed three additional focused runs. The runtime temporary root was checked for leftovers from both fixtures.

The tests observed both prepared stages and the original destination before cancellation. After cancellation, the second stage was gone and the first stage and destination retained their bytes. In the collision case, exclusive acquisition failed before the contender reached preparation, leaving the owner stage and old destination intact. In both cases the owner subsequently published and the directory held one file with the expected contents.

Compiler verification passed 18 baseline and 525 feature cases in guarded partitions of 295 and 230, preserving all prior identities. Bootstrap, whitespace, documentation validation for 260 files and 648 local links, and all 130 automation checks passed. The local full verifier, exact-base runtime verifier and candidate pilot reached the pinned Microsoft SDK image pull and received `Forbidden` before isolated tests ran. Exact-head hosted verification and the real failure and clean pilots remain required.

## Direct write and staged replacement evidence

Base `ec577f9cdbe9f9b7fd930d7b5d83b8826e28bb5d` on `main`. [#245](https://github.com/gajo357/dsharplang/issues/245) asks for real-filesystem evidence about partial writes and repeat-safe replacement. The [adopted #77 boundary](issue-77-decision.md#accepted-boundaries) distinguishes ordinary partial writes from deliberate replacement. This independently testable slice uses only the existing .NET file APIs. The [merged runtime test setup](https://github.com/gajo357/dsharplang/pull/253) provides `tests/DSharp.Runtime.Tests/`, additive `tests/runtime-features/`, SDK 11.0.100 and `net11.0`. Its locked test graph already includes Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3 and xunit.runner.visualstudio 3.1.5. No optional package or project setup is needed for these test fixtures.

1. Add `tests/runtime-features/FilesystemReplacementEvidenceTests.cs`. On a test-owned temporary directory, open an existing file for direct overwrite. Flush a known prefix and cancel the second write before it starts. Reopen the destination after disposing the writer and verify the partial bytes remain.
2. Prepare the replacement in a new file in the same directory and close its stream before publishing. Observe the original bytes through a separate read at that boundary and inject cancellation before the move. Verify that cancellation preserves the destination and removes the staged file. Retry with identical bytes, then repeat the successful replacement and verify the final bytes, path and absence of staging files.
3. Map these cases to the partial-write versus replacement and repeat-safe example requirements in #245. The repeated operation tests final content at one path in an owned temporary directory. Platform-wide guarantees, concurrent filesystem confinement and crash durability require separate evidence. The production adapter, #45 ownership integration, #58 binding and generated D# actor retry remain open. Leave #245 open.

Use byte-verified external archives for `bash .github/ai/bootstrap.sh`, `bash .github/ai/verify.sh`, `bash scripts/verify-compiler.sh`, `bash scripts/verify-runtime.sh` and `git diff --check`. Compare baseline and feature identities, repeat both new tests three times, and retain exact-head trusted runtime verification and its real failure/clean pilot. Use the trusted base `node .github/ai/verify-runtime.mjs <candidate> <reports>` and candidate `node .github/ai/runtime-pilot.mjs <reports>` where the pinned SDK image is accessible. Preserve all existing tests, packages, guards and workflow inputs.

### Local verification

- `bash scripts/verify-runtime.sh` passed 2/2 baseline and 430/430 feature tests in guarded partitions of 290 and 140, with all 428 prior feature identities preserved. Both new identities also passed three further focused runs. The test-owned directories were absent after cleanup.
- Reopening the directly overwritten destination returned only the flushed prefix. The staged case read the old destination and the full staged file immediately before cancellation. The old destination survived, and retrying the same payload twice left one destination with the original replacement bytes and no staging file.
- Bootstrap passed. The full verifier passed documentation validation for 260 files and 647 local links and all 130 automation checks. The full verifier, exact-base runtime verifier and candidate runtime pilot reached the pinned Microsoft SDK image pull, which returned `Forbidden` before isolated tests. The pilot produced no success proof. Exact-head hosted verification remains required.
- `bash scripts/verify-compiler.sh` passed 18/18 baseline and 525/525 features in guarded partitions of 295 and 230. All prior test identities were preserved. The final draft adds only verification and status documentation to the tested files.
