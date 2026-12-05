# First database resource provider for #244

**Status: scoped driver decision for review; effective when reviewed and
merged.** For the first business-database resource in [#244](https://github.com/gajo357/dsharplang/issues/244), select PostgreSQL through the Npgsql ADO.NET driver. This is one bounded provider target, not a universal database requirement or a PostgreSQL RuntimeStore decision. It implements no provider, makes no public D# API or runtime-durability claim, and does not complete #244 or [#77](https://github.com/gajo357/dsharplang/issues/77).

The shared resource requirements in the [#77 decision](issue-77-decision.md), the separate-store outbox design in [OPS-05](OPS-05.md), and DEC-06/DEC-07 remain controlling. The [issue plan](issue-244-plan.md) records the scope and checks. Driver version, locked dependencies, exact project paths, PostgreSQL server/image and platform support require a separately reviewed #10 setup child; host binding #58, compiler lifetime enforcement #45 and secret initialization #75 remain their respective owners. No package or production service is enabled by this decision.

## Rationale and boundaries

Npgsql documents a thread-safe `NpgsqlDataSource` that normally owns a connection pool and supplies connections for scoped operations, with asynchronous connection and command APIs. That model is a candidate fit for #77's shared infrastructure and separately owned borrows; it does not itself establish safe actor scope, cancellation completion or pool reuse after an uncertain transaction. See [Npgsql basic usage](https://www.npgsql.org/doc/basic-usage.html) and its [connection-string parameters](https://www.npgsql.org/doc/connection-string-parameters).

The repository already has pinned Microsoft.Data.Sqlite setup for the separate RuntimeStore work, but that is not a business-resource binding or proof for #244. Microsoft's [SQLite async limitations](https://learn.microsoft.com/dotnet/standard/data/sqlite/async) state that its async ADO.NET methods execute synchronously. That distinction matters to the ordinary awaited database operations required here; it does not prohibit a separately scoped SQLite provider or make a performance guarantee for Npgsql.

Use one explicitly configured, concurrency-safe data source per chosen application resource and borrow a connection for a bounded operation or transaction. A transaction, its commands and readers remain in their owning scope; they must finish before a cross-actor invocation, durable wait or restart. Finish or reconcile an uncertain commit rather than reporting rollback or blindly replaying it. A connection is returned to the pool only when the selected driver's documented and tested behavior establishes that this is safe; otherwise quarantine or dispose it. No rule here assumes cancellation stops a database operation immediately.

Configuration, credentials and connection-string components are host-owned and must not appear in messages, persisted outcomes, logs or diagnostic chains. Later setup must explicitly specify authentication, TLS, test credentials, endpoint access and logging/redaction; driver defaults alone are not a security proof. Business transactions remain distinct from RuntimeStore transactions. The [#95 outbox boundary](OPS-05.md) governs later coordination; it is not a distributed transaction or an exactly-once external-effect guarantee.

## Required later evidence

The separately reviewed provider setup must pin exact versions and transitive hashes, define permitted files, preserve compiler-only and background-only builds, and run a trusted real-PostgreSQL verifier with a deliberately failing test followed by a clean pass. It must define the database instance and isolation strategy, server/image provenance, failure-injection tools and cleanup, and avoid relying on a mock as proof of provider behavior. No exact version or image is chosen here.

The #244 implementation must demonstrate against that real provider:

- shared data-source lifetime, separately borrowed connections, scoped readers and transactions, multiple awaited commands and concurrent isolated invocations;
- commit, rollback, failure and cancellation cleanup, with controlled unknown-commit and connection-return/quarantine cases rather than assuming a cancelled operation stopped;
- compiler rejection of live handles at actor/message/result boundaries and completion of the transaction before dispatch or durable wait;
- repeat-safe writes or explicit reconciliation using stable operation identity, and separate-store outbox recovery under the adopted #95 boundary once #61/#69/#78 and the selected relay are ready;
- no credential, connection string or live handle in returned actor data or diagnostic chains, plus real failure/clean verification under the setup's trusted guard.

These are future acceptance checks, not current evidence. Opening bounded driver and relay implementation handoffs under #95 follows the selected driver and the adopted design; neither a setup plan nor this decision completes those issues.
