using System.Threading.Channels;

namespace DSharp.Runtime.Sqlite;

// The embedding owns the observation and awaits its signal before asking for a turn.
// Wake sources only signal admission; the owner performs SQLite work.
internal sealed class ActorSqliteScheduleWake
{
    private enum Admission { Closed, Open, AwaitingRetry, Deactivating }

    private readonly ActorSqliteScheduleDriver driver;
    private readonly int evaluationBudget;
    private readonly object operations = new();
    private readonly object admission = new();
    private Observation? current;
    private IDisposable? registration;
    private Admission state;

    internal ActorSqliteScheduleWake(ActorSqliteScheduleDriver driver, int evaluationBudget)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(evaluationBudget);
        this.driver = driver;
        this.evaluationBudget = evaluationBudget;
    }

    internal Observation BeginObservation(Func<Action, IDisposable> registerWake)
    {
        ArgumentNullException.ThrowIfNull(registerWake);
        lock (operations)
        {
            if (current is not null)
                throw new InvalidOperationException("End the current schedule observation before starting another.");

            var observation = new Observation();
            driver.BeginObservation();
            try
            {
                registration = registerWake(() => Request(observation))
                    ?? throw new InvalidOperationException("The wake source did not return a registration.");
            }
            catch
            {
                driver.EndObservation();
                throw;
            }

            lock (admission)
            {
                current = observation;
                state = Admission.Open;
                observation.Signal();
            }
            return observation;
        }
    }

    internal ScheduleStepOutcome? TryRunTurn(Observation observation, CancellationToken cancellationToken = default)
    {
        lock (operations)
        {
            lock (admission)
            {
                if (!ReferenceEquals(current, observation) || state != Admission.Open || !observation.Take())
                    return null;
            }

            ScheduleStepOutcome outcome;
            try
            {
                outcome = driver.Step(evaluationBudget, cancellationToken);
            }
            catch
            {
                PauseOrClose(observation, Admission.Open);
                throw;
            }

            if (outcome == ScheduleStepOutcome.Continue)
                Request(observation);
            else if (outcome is ScheduleStepOutcome.Retry or ScheduleStepOutcome.Inactive)
                PauseOrClose(observation, Admission.Open);
            return outcome;
        }
    }

    internal bool Rearm(Observation observation)
    {
        lock (admission)
        {
            if (!ReferenceEquals(current, observation) || state != Admission.AwaitingRetry) return false;
            state = Admission.Open;
            observation.Signal();
            return true;
        }
    }

    internal DateTimeOffset? TryBeginReplacement(Observation observation, CancellationToken cancellationToken = default)
    {
        lock (operations)
        {
            if (!CanRunLifecycleOperation(observation)) return null;
            DateTimeOffset? boundary;
            try
            {
                boundary = driver.BeginReplacement(cancellationToken);
            }
            catch
            {
                PauseOrClose(observation, Admission.Open);
                throw;
            }

            if (boundary is not null) Request(observation);
            return boundary;
        }
    }

    internal bool TryActivateReplacement(Observation observation, ActorSqliteTargetedIntake owner,
        FrozenHostSchedule replacement, ActorSqliteRetryPolicy? retry, CancellationToken cancellationToken)
    {
        lock (operations)
        {
            if (!CanRunLifecycleOperation(observation)) return false;
            bool activated;
            try
            {
                activated = driver.ActivateReplacement(owner, replacement, retry, cancellationToken);
            }
            catch
            {
                PauseOrClose(observation, Admission.Open);
                throw;
            }

            if (activated) FinishObservation(observation);
            return activated;
        }
    }

    // The caller holds operations. Revocation can still close admission while
    // an admitted operation settles, so check the lifetime at admission.
    private bool CanRunLifecycleOperation(Observation observation)
    {
        lock (admission)
            return ReferenceEquals(current, observation) && state == Admission.Open;
    }

    internal bool TryDeactivate(Observation observation, CancellationToken cancellationToken = default)
    {
        lock (admission)
        {
            if (!ReferenceEquals(current, observation) || state is not (Admission.Open or Admission.AwaitingRetry))
                return false;
            state = Admission.Deactivating;
            observation.Take();
        }

        lock (operations)
        {
            lock (admission)
            {
                if (state != Admission.Deactivating || !ReferenceEquals(current, observation))
                    return false;
            }

            bool retired;
            try
            {
                retired = driver.IsObserving && driver.Deactivate(cancellationToken);
            }
            catch
            {
                PauseOrClose(observation, Admission.Deactivating);
                throw;
            }

            if (retired || !driver.IsObserving)
                FinishObservation(observation);
            else
                PauseOrClose(observation, Admission.Deactivating);
            return retired;
        }
    }

    internal void EndObservation(Observation observation)
    {
        // Close admission before waiting for any already admitted step.
        lock (admission)
        {
            if (!ReferenceEquals(current, observation)) return;
            Close(observation);
        }

        lock (operations)
        {
            lock (admission)
            {
                if (!ReferenceEquals(current, observation)) return;
            }
            FinishObservation(observation);
        }
    }

    // Only the holder of the operations lock may release an observation.
    private void FinishObservation(Observation observation)
    {
        lock (admission)
        {
            Close(observation);
            current = null;
        }
        driver.EndObservation();
        var ending = registration;
        registration = null;
        ending?.Dispose();
    }

    private void Request(Observation observation)
    {
        lock (admission)
        {
            if (ReferenceEquals(current, observation) && state == Admission.Open)
                observation.Signal();
        }
    }

    private void PauseOrClose(Observation observation, Admission expected)
    {
        lock (admission)
        {
            if (state != expected) return;
            if (driver.IsObserving)
            {
                state = Admission.AwaitingRetry;
                observation.Take();
                return;
            }
        }
        FinishObservation(observation);
    }

    private void Close(Observation observation)
    {
        state = Admission.Closed;
        observation.Take();
        observation.Complete();
    }

    internal sealed class Observation
    {
        private readonly Channel<bool> pending = Channel.CreateBounded<bool>(1);

        // The signal is a hint. TryRunTurn rechecks the lifetime and consumes it.
        internal ValueTask<bool> WaitForTurnAsync(CancellationToken cancellationToken = default) =>
            pending.Reader.WaitToReadAsync(cancellationToken);

        internal void Signal() => pending.Writer.TryWrite(true);
        internal bool Take() => pending.Reader.TryRead(out _);
        internal void Complete() => pending.Writer.TryComplete();
    }
}
