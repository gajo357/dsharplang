# Scheduling design proposal for #70

[Issue #70](https://github.com/gajo357/dsharplang/issues/70) owns durable
occurrence creation. This proposal scopes the first review to a pure numeric
cron parser and UTC calendar predicate. It draws from the [DEC-08 scheduling
proposal](DEC-08.md#1-proposed-scheduling-contract). The compiler continues to
preserve the raw expression from its checked Cron descriptor. No descriptor
activates a schedule.

## First implementation slice

Parse five fields and match a supplied UTC minute against the resulting calendar
values. A matching minute has second and fractional second zero. Compare day
of week using Sunday as zero. Month length and weekday come from the Gregorian
date, so a schedule for February 29 matches in leap years and February 30
has no match. A nonexistent calendar date alone is valid expression syntax.
The predicate reads neither a clock nor store state. Evaluation over longer
intervals belongs to the due-occurrence policy slice.

| Field | Inclusive bounds |
| --- | --- |
| Minute | 0–59 |
| Hour | 0–23 |
| Day of month | 1–31 |
| Month | 1–12 |
| Day of week | 0–6 |

The proposed grammar uses ASCII decimal numbers, including leading zeros.
Separate fields with spaces or tabs and allow leading and trailing spaces or
tabs. A field is a comma-separated list of numbers, ascending inclusive ranges
or wildcards. A positive step may follow a wildcard or range. Expand each step
from its range's lower bound, and combine list items as a set. Reject malformed
or overflowing numeric elements, zero steps, wrapped ranges, weekday 7, names,
macros and additional fields. Require at least one of the day
fields to be the literal `*` before expansion. For instance, the expression
`0 9 */1 * 1` is invalid even though the day-of-month mask covers every day.

Test exact bounds, empty list items, illegal characters, single-value step
rejection, positive steps anchored to each range, duplicate set entries,
overflow, weekday numbering, the literal wildcard rule, non-minute instants,
leap days and impossible dates. Valid UTC examples include `0 9 * * 1`
for Mondays at 09:00 and `15-45/15 0 * * *` at 00:15, 00:30 and 00:45.

The runtime child can place this logic in the already enabled core runtime
and exercise it in the existing runtime feature harness. An internal numeric
calendar predicate needs no dependency or timezone database. Accept this
boundary explicitly before using it in a schedule. This draft proposes no
D# syntax, runtime start method, or new library.

## Later scoped decisions

- **IANA time and missed occurrences.** Specify how an embedding identifies
  and validates its rule-data version. Use DEC-08's gap and first-instant
  overlap examples for the versioned fixtures. Use a fixed cutoff, exclude
  the lower boundary, and iterate eligible occurrences under explicit bounds.
  Verify inclusive age and count limits, chronological output, and progress
  with no selected work. Choose no rule-data provider or policy API here.
- **Same-store persistence.** Define active-revision and progress guards,
  occurrence identity and enqueue mapping for the existing typed queue.
  The transaction must settle the entire selected batch, discard accounting
  and progress together, including on revision handoff. A stale writer or
  failed insert leaves progress unchanged. Retrying a committed submission
  must not recreate logical queue work. The SQLite harness already has
  process-death infrastructure for the relevant commit boundaries.
- **Checked host binding.** Specify explicit registration and payload sourcing
  after the calendar and store boundaries merge. Startup validation must
  reject incompatible definitions before admitting any scheduled work.
  Keep queue ownership, retry and result behavior in normal actor execution.
  Background wakeups and additional providers remain separate.
