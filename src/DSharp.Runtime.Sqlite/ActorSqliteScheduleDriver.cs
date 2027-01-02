namespace DSharp.Runtime.Sqlite;

internal enum ScheduleStepOutcome
{
    Inactive,
    Continue,
    IntervalComplete,
    Retry
}

// The owning embedding serializes calls, including observation loss and host
// lifecycle transitions. SQLite still fences every commit against its snapshot.
internal sealed class ActorSqliteScheduleDriver
{
    private enum Observation { Inactive, Recovering, Live }

    private readonly ActorSqliteScheduleStore store;
    private readonly ActorSqliteTargetedIntake owner;
    private readonly FrozenHostSchedule schedule;
    private readonly ActorSqliteRetryPolicy? retry;
    private readonly TimeProvider clock;
    private readonly int batchLimit;
    private readonly Func<bool> stillOwnsSchedule;

    private Observation observation;
    private DateTimeOffset? cutoff;
    private DateTimeOffset? replacementBoundary;
    private bool replacementReady;
    private bool recheckReplacement;
    private ActorSqliteScheduleStore.BoundRecovery? recovery;
    private ActorSqliteScheduleStore.BoundLive? live;

    internal ActorSqliteScheduleDriver(ActorSqliteScheduleStore store, ActorSqliteTargetedIntake owner, FrozenHostSchedule schedule,
        ActorSqliteRetryPolicy? retry, TimeProvider clock, int batchLimit, Func<bool> stillOwnsSchedule)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchLimit);
        this.store = store;
        this.owner = owner;
        this.schedule = schedule;
        this.retry = retry;
        this.clock = clock;
        this.batchLimit = batchLimit;
        this.stillOwnsSchedule = stillOwnsSchedule;
    }

    internal bool IsObserving => observation != Observation.Inactive;

    internal void BeginObservation()
    {
        if (observation != Observation.Inactive)
            throw new InvalidOperationException("Schedule observation has already started.");
        RequireReadyHost();
        cutoff = clock.GetUtcNow().ToUniversalTime();
        observation = Observation.Recovering;
    }

    internal void EndObservation()
    {
        observation = Observation.Inactive;
        cutoff = null;
        ClearReplacement();
        ClearScan();
    }

    internal DateTimeOffset? BeginReplacement(CancellationToken cancellationToken = default)
    {
        if (observation != Observation.Live)
            throw new InvalidOperationException("Schedule replacement requires completed recovery and live observation.");
        RequireReadyHost();
        cancellationToken.ThrowIfCancellationRequested();
        if (replacementBoundary is { } pending) return pending;

        var boundary = clock.GetUtcNow().ToUniversalTime();
        if (boundary < cutoff || boundary < ReadProgress(cancellationToken)) return null;
        replacementBoundary = boundary;
        return boundary;
    }

    internal bool ActivateReplacement(ActorSqliteTargetedIntake intake, FrozenHostSchedule replacement,
        ActorSqliteRetryPolicy? replacementRetry, CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(intake, owner))
            throw new ArgumentException("Schedule replacement requires the owning SQLite intake.", nameof(intake));
        if (observation == Observation.Inactive)
            throw new InvalidOperationException("Schedule replacement requires live observation.");
        RequireReadyHost();
        if (!replacementReady || replacementBoundary is not { } boundary) return false;
        if (ReadProgress(cancellationToken) != boundary)
        {
            ClearReplacement();
            return false;
        }

        // The store can throw after committing. A later turn must prove that
        // this binding still owns the drained boundary before reporting it ready.
        recheckReplacement = true;
        if (!store.ActivateDrainedRevision(schedule, retry, replacement, replacementRetry, boundary, cancellationToken))
            return false;
        EndObservation();
        return true;
    }

    internal bool Deactivate(CancellationToken cancellationToken = default)
    {
        if (observation == Observation.Inactive)
            throw new InvalidOperationException("Schedule deactivation requires active observation.");
        RequireReadyHost();
        cancellationToken.ThrowIfCancellationRequested();
        var boundary = clock.GetUtcNow().ToUniversalTime();
        try
        {
            if (!store.DeactivateBound(schedule, retry, boundary, cancellationToken))
            {
                // A backward reading is retryable while the same binding is active.
                ReadProgress(cancellationToken);
                return false;
            }
        }
        catch
        {
            // The commit might already have retired the binding. Even a
            // drained replacement must check the store on its next step.
            replacementReady = false;
            ClearScan();
            throw;
        }

        EndObservation();
        return true;
    }

    internal ScheduleStepOutcome Step(int evaluationBudget, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(evaluationBudget);
        if (observation == Observation.Inactive) return ScheduleStepOutcome.Inactive;
        RequireReadyHost();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (replacementReady)
            {
                if (!recheckReplacement || ReadProgress(cancellationToken) == replacementBoundary)
                {
                    recheckReplacement = false;
                    return ScheduleStepOutcome.IntervalComplete;
                }
                ClearReplacement();
                return ScheduleStepOutcome.Retry;
            }
            var boundary = cutoff ??= replacementBoundary ?? clock.GetUtcNow().ToUniversalTime();
            OpenScan(boundary, cancellationToken);
            return recovery is { } missed
                ? AdvanceRecovery(missed, evaluationBudget, cancellationToken)
                : AdvanceLive(live!, boundary, evaluationBudget, cancellationToken);
        }
        catch
        {
            // A retry must read committed state, including after an unknown
            // commit outcome. The interval still owns its original cutoff.
            ClearScan();
            throw;
        }
    }

    private void RequireReadyHost()
    {
        if (stillOwnsSchedule()) return;
        EndObservation();
        throw new InvalidOperationException("The ready host no longer owns this schedule binding.");
    }

    private DateTimeOffset ReadProgress(CancellationToken cancellationToken)
    {
        try { return store.ReadBoundProgress(schedule, retry, cancellationToken); }
        catch (InvalidOperationException)
        {
            EndObservation();
            throw;
        }
    }

    private void OpenScan(DateTimeOffset boundary, CancellationToken cancellationToken)
    {
        if (recovery is not null || live is not null) return;
        try
        {
            if (observation == Observation.Recovering)
                recovery = new(store, schedule, retry, boundary, cancellationToken);
            else
                live = new(store, schedule, retry, boundary, batchLimit, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // The checked snapshot requires the same active definition and
            // binding. A mismatch requires a new observation.
            EndObservation();
            throw;
        }
    }

    private ScheduleStepOutcome AdvanceRecovery(ActorSqliteScheduleStore.BoundRecovery scan, int budget,
        CancellationToken cancellationToken)
    {
        if (!scan.Advance(budget, cancellationToken)) return ScheduleStepOutcome.Continue;
        recovery = null;
        if (!scan.Commit(cancellationToken)) return ScheduleStepOutcome.Retry;
        observation = Observation.Live;
        cutoff = null;
        return ScheduleStepOutcome.IntervalComplete;
    }

    private ScheduleStepOutcome AdvanceLive(ActorSqliteScheduleStore.BoundLive scan, DateTimeOffset boundary,
        int budget, CancellationToken cancellationToken)
    {
        if (!scan.Advance(budget, cancellationToken)) return ScheduleStepOutcome.Continue;
        live = null;
        if (!scan.Commit(cancellationToken)) return ScheduleStepOutcome.Retry;
        if (scan.Progress < boundary) return ScheduleStepOutcome.Continue;
        cutoff = null;
        if (replacementBoundary is { } handoff)
        {
            if (scan.Progress > handoff)
            {
                ClearReplacement();
                return ScheduleStepOutcome.Retry;
            }
            replacementReady = scan.Progress == handoff;
            if (!replacementReady) return ScheduleStepOutcome.Continue;
        }
        return ScheduleStepOutcome.IntervalComplete;
    }

    private void ClearReplacement()
    {
        replacementBoundary = null;
        replacementReady = false;
        recheckReplacement = false;
    }

    private void ClearScan()
    {
        recovery = null;
        live = null;
    }
}
