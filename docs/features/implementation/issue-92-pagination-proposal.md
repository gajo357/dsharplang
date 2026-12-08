# Read-only Observer pagination for #92

**Status: proposal for review, not adopted or implemented.** This refines the
[Observer proposal](issue-92-observer-proposal.md)'s unresolved page consistency
for [#92](https://github.com/gajo357/dsharplang/issues/92). It defines observable
distinctions and future evidence, not an endpoint, public schema, token format,
database query, UI, retention period or authentication system. The
[plan](issue-92-pagination-plan.md) records the scope. Merging this proposal
does not approve the page/API contract, waive setup and pinned-dependency gates,
implement #71/#243/#85/#91, or close #92. The owner closed #91 after proposal
work; that closure does not establish instrumentation exists.

## What a page can claim

Each bounded page should identify its query scope, consistency mode and
observation/freshness information, and indicate whether another page exists,
the traversal ended under that mode, or continuation is unavailable. An empty
page is only empty within the authorized query and the stated view; it is not
proof that history never existed. Distinguish a genuinely empty current result
from unavailable store, expired retention, expired continuation, denied access,
partial ancestry and a stale observation. Do not turn any of those into a
successful empty complete history. Counts and totals are optional; if they are
not from the same supported consistency boundary, do not present them as a
consistent total for the displayed rows.

Two possible modes need different evidence; an implementation may expose only
what its actual #71 store contract supports:

- **Stable snapshot:** membership and displayed values are read from the same
  retained snapshot/version for all pages, with a documented bound and
  lifetime. The snapshot may expire or become unavailable. Continuation must then
  report that fact, not silently restart and append new data. A snapshot cannot
  preserve an authorization that has since been revoked.
- **High-water traversal:** a first-page boundary and stable total order bound
  which records may be traversed, but later pages can observe changed values or
  missing records. The backend must state the ordering, tie-break, boundary,
  mutation and retention semantics it actually guarantees. A high-water mark is
  not a stable snapshot and does not by itself prove no gaps or duplicate rows.
  If late commits can receive keys at or below the boundary, or mutable sort or
  filter fields can move records across a cursor, the view must disclose that
  limitation or use a separately proven mechanism. Do not claim completeness
  merely because an opaque continuation exists.

The store owner must prove any ordering and visibility assumptions. A sequence
allocated before commit, wall-clock timestamp, or sorted display label is not
automatically a commit order. Concurrent inserts, updates and retention can
change what a traversal sees. An expired or unverifiable boundary, deleted
required ancestor, incompatible version or unavailable read must be reported
as incomplete/unknown according to its cause; a refresh starts a new view and
must not silently merge it into the old one as a single snapshot. Whether the
backend can distinguish each cause remains with its typed #71 contract.

## Illustrative views

Suppose a reader opens page one while another attempt is appended and an older
failure is removed by retention. A supported stable snapshot either continues
with the same retained membership and values or reports snapshot expiry; it
does not quietly splice in the new attempt. A high-water view may exclude the
new record only if its store-proven boundary says so; it may be incomplete when
the older record disappears. It must not claim a complete historical snapshot.
If an attempt changes state between pages, the reader sees that the observations
may be from different times instead of an invented single coherent state.

Opening a specific failure remains read-only. Its ancestor chain must use the
actual parent-attempt and origin records, not the incidental order of paginated
search results. Missing or redacted ancestors are explicitly incomplete; a
detached Dispatch or publication delivery is not promoted into an awaited
parent. Reading or refreshing cannot retry, pause or alter an invocation.

## Authorization, bounds and ownership

The #85/#71 owners authenticate and authorize each page and detail read against
the current identity, permission and resource scope. A continuation is a
position in a bounded query, not a bearer grant or proof of authorization.
Changed or revoked permission must stop or constrain continuation according to
that actual contract; a caller-supplied tenant filter is not authorization.
Tokens and failures must not expose secrets, raw payloads or unauthorized
records, and diagnostic text remains bounded data. Exact token protection,
permissions, error representation, page limits and retention are separate
decisions. Controls and their concurrency/audit rules remain a separate slice.

## Evidence required before implementation claims

With the actual typed #71 API and selected provider, use barriers to insert,
update and remove records between pages. Exercise duplicate sort keys,
late commits, changed filter membership, retention expiry, expired or invalid
continuations, unavailable stores and refresh. Verify each advertised mode's
real completeness/consistency limits, bounded pages and explicit incomplete
states. Independently test revoked/changed access on continuation, denied
readers and non-mutating navigation; verify no secret or unauthorized data is
returned. Exercise a real SQLite restart and retained failure ancestry without
requiring optional log storage. Exact paths, pinned dependencies and trusted
failure/clean commands require separately reviewed setup. These are future
acceptance tests, not evidence that any Observer or inspection API exists.
