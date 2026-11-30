using System.Collections.Concurrent;

namespace Attendance.Application.TimeSources;

public sealed class TimeSourceHealth(TimeProvider clock, TrustedClockOptions options)
{
    private readonly ConcurrentDictionary<string, ProviderState> _states = new(StringComparer.Ordinal);

    public IReadOnlyList<ITimeSource> Order(IReadOnlyList<ITimeSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var now = clock.GetUtcNow();
        var ready = new List<ITimeSource>(sources.Count);
        var resting = new List<ITimeSource>(sources.Count);
        foreach (var source in sources)
        {
            (IsResting(source.Name, now) ? resting : ready).Add(source);
        }

        ready.AddRange(resting);
        return ready;
    }

    public void RecordSuccess(string provider) => State(provider).Reset();

    public void RecordFailure(string provider) =>
        State(provider).Fail(clock.GetUtcNow(), options.FailuresBeforeRest, options.RestPeriod);

    public void Rest(string provider, TimeSpan period) => State(provider).RestUntil(clock.GetUtcNow() + period);

    private bool IsResting(string provider, DateTimeOffset now) =>
        _states.TryGetValue(provider, out var state) && state.IsResting(now);

    private ProviderState State(string provider) => _states.GetOrAdd(provider, static _ => new ProviderState());

    private sealed class ProviderState
    {
        private readonly Lock _gate = new();
        private int _consecutiveFailures;
        private DateTimeOffset _restingUntil;

        public bool IsResting(DateTimeOffset now)
        {
            lock (_gate)
            {
                return now < _restingUntil;
            }
        }

        public void Reset()
        {
            lock (_gate)
            {
                _consecutiveFailures = 0;
                _restingUntil = default;
            }
        }

        public void Fail(DateTimeOffset now, int threshold, TimeSpan restPeriod)
        {
            lock (_gate)
            {
                _consecutiveFailures++;
                if (_consecutiveFailures >= threshold)
                {
                    _consecutiveFailures = 0;
                    _restingUntil = now + restPeriod;
                }
            }
        }

        public void RestUntil(DateTimeOffset until)
        {
            lock (_gate)
            {
                _consecutiveFailures = 0;
                if (until > _restingUntil)
                {
                    _restingUntil = until;
                }
            }
        }
    }
}
