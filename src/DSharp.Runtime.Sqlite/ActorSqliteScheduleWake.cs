using System.Threading.Channels;

namespace DSharp.Runtime.Sqlite;

// The embedding owns the observation and awaits its signal before asking for a turn.
// Wake sources only signal admission; the owner performs SQLite work.
internal sealed class ActorSqliteScheduleWake
{
    private enum Admission { Closed, Open, AwaitingRetry }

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
                PauseOrClose(observation);
                throw;
            }

            if (outcome == ScheduleStepOutcome.Continue)
                Request(observation);
            else if (outcome is ScheduleStepOutcome.Retry or ScheduleStepOutcome.Inactive)
                PauseOrClose(observation);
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
                current = null;
            }
            driver.EndObservation();
            var ending = registration;
            registration = null;
            ending?.Dispose();
        }
    }

    private void Request(Observation observation)
    {
        lock (admission)
        {
            if (ReferenceEquals(current, observation) && state == Admission.Open)
                observation.Signal();
        }
    }

    private void PauseOrClose(Observation observation)
    {
        lock (admission)
        {
            if (state == Admission.Closed) return;
            if (!driver.IsObserving)
            {
                Close(observation);
                return;
            }
            state = Admission.AwaitingRetry;
            observation.Take();
        }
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
