using System.Diagnostics;

namespace AutoClickerTester.Core;

/// <summary>
/// Pure counting/statistics engine, decoupled from WPF. CPS is measured over a
/// trailing 1-second window and sampled at a fixed interval; Peak/Min/98th
/// percentile/Duty Cycle/graph only start once the first full second has been
/// observed, so a partially-filled window can't produce a bogus early reading.
/// Live CPS shows the latest of those samples, so it stays consistent with them.
/// Samples are replayed at their own historical instants (not "now"), so an
/// irregular or delayed DispatcherTimer tick can't skew them. Clicks arrive on
/// the input-hook thread and ticks on the UI thread, so all state is guarded
/// by one lock; timestamps are taken inside it so they stay in order.
/// </summary>
public sealed class ClickStatsEngine
{
    private readonly object _gate = new();

    private const double CpsWindowMs = 1000.0;
    private const double SampleIntervalMs = 20.0;

    // Samples trail real time so the click following each sample has usually
    // arrived; otherwise one slightly late click reads as a momentary slowdown.
    private const double SampleLagMs = 100.0;
    private const int SamplesPerGraphPoint = 5;
    private const int MaxGraphPoints = 600;
    private const long FirstFullWindowSample = (long)(CpsWindowMs / SampleIntervalMs);

    private readonly Stopwatch _stopwatch = new();
    private readonly ClickRateWindow _window = new(CpsWindowMs);
    private readonly PercentileTracker _percentiles = new();
    private readonly List<GraphPoint> _graphPoints = new();

    private int _totalClicks;
    private long _nextSample = FirstFullWindowSample;
    private double? _peakCps;
    private double? _minCps;
    private double _lastSampleCps;
    private int _sampleCount;
    private int _activeSampleCount;
    private TimeSpan _stoppedElapsed;

    private SessionState _state = SessionState.Idle;
    private double? _durationSeconds;
    private double? _stopRequestedAtMs;

    public double? DurationSeconds
    {
        get { lock (_gate) { return _durationSeconds; } }
        set { lock (_gate) { _durationSeconds = value; } }
    }

    /// <summary>Ends a running session now, keeping its results until Reset.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_state == SessionState.Running && !_stopRequestedAtMs.HasValue)
            {
                _stopRequestedAtMs = _stopwatch.Elapsed.TotalMilliseconds;
            }
        }
    }

    private double? SessionEndMs()
    {
        double? durationEndMs = _durationSeconds * 1000.0;
        if (durationEndMs.HasValue && _stopRequestedAtMs.HasValue)
        {
            return Math.Min(durationEndMs.Value, _stopRequestedAtMs.Value);
        }

        return durationEndMs ?? _stopRequestedAtMs;
    }

    public void RegisterClick()
    {
        lock (_gate)
        {
            if (_state == SessionState.Stopped)
            {
                return;
            }

            if (_state == SessionState.Idle)
            {
                _state = SessionState.Running;
                _stopwatch.Restart();
            }

            // The session is only marked Stopped on the next UI tick, which lags
            // behind the real end. Clicks past the end aren't counted, but are
            // kept to measure the partial interval running up to the end.
            double nowMs = _stopwatch.Elapsed.TotalMilliseconds;
            _window.Add(nowMs);
            double? endMs = SessionEndMs();
            if (!endMs.HasValue || nowMs < endMs.Value)
            {
                _totalClicks++;
            }
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            ResetLocked();
        }
    }

    private void ResetLocked()
    {
        _state = SessionState.Idle;
        _stopwatch.Reset();
        _window.Reset();
        _percentiles.Reset();
        _graphPoints.Clear();
        _totalClicks = 0;
        _nextSample = FirstFullWindowSample;
        _peakCps = null;
        _minCps = null;
        _lastSampleCps = 0;
        _sampleCount = 0;
        _activeSampleCount = 0;
        _stoppedElapsed = TimeSpan.Zero;
        _stopRequestedAtMs = null;
    }

    public SessionStats Tick()
    {
        lock (_gate)
        {
            return TickLocked();
        }
    }

    private SessionStats TickLocked()
    {
        if (_state != SessionState.Running)
        {
            return BuildSnapshot(_state == SessionState.Stopped ? _stoppedElapsed : TimeSpan.Zero, _lastSampleCps);
        }

        double nowMs = _stopwatch.Elapsed.TotalMilliseconds;
        double? sessionEndMs = SessionEndMs();
        double endMs = sessionEndMs.HasValue ? Math.Min(nowMs, sessionEndMs.Value) : nowMs;
        bool ended = endMs < nowMs;

        double sampleUntilMs = ended ? endMs : endMs - SampleLagMs;
        while (_nextSample * SampleIntervalMs <= sampleUntilMs)
        {
            RecordSample(_nextSample);
            _nextSample++;
        }

        _window.DiscardBefore(_nextSample * SampleIntervalMs - CpsWindowMs);
        // Live CPS reads the latest sample, the same lagged measurement behind
        // Peak/Min/graph, so it can never fall outside them. Measuring at "now"
        // would sag between clicks, since the next click isn't known yet.
        double liveCps = _sampleCount > 0 ? _lastSampleCps : _window.GetCps(Math.Max(0, sampleUntilMs));

        if (ended)
        {
            _state = SessionState.Stopped;
            _stopwatch.Stop();
            _stoppedElapsed = TimeSpan.FromMilliseconds(endMs);
        }

        return BuildSnapshot(TimeSpan.FromMilliseconds(endMs), liveCps);
    }

    private void RecordSample(long sampleIndex)
    {
        double atMs = sampleIndex * SampleIntervalMs;
        double cps = _window.GetCps(atMs);

        _lastSampleCps = cps;
        _peakCps = _peakCps.HasValue ? Math.Max(_peakCps.Value, cps) : cps;
        _minCps = _minCps.HasValue ? Math.Min(_minCps.Value, cps) : cps;
        _percentiles.Add(cps);
        _sampleCount++;
        if (cps > 0)
        {
            _activeSampleCount++;
        }

        if (sampleIndex % SamplesPerGraphPoint == 0)
        {
            _graphPoints.Add(new GraphPoint(atMs / 1000.0, cps, AverageCpsAt(atMs)));
            if (_graphPoints.Count > MaxGraphPoints)
            {
                _graphPoints.RemoveAt(0);
            }
        }
    }

    /// <summary>
    /// Click intervals per second from the session's first click (at ~0) to
    /// <paramref name="atMs"/> - the same unit as Peak/Min, so a steady rate
    /// gives identical values. Clicks / elapsed would overstate it by 1/elapsed,
    /// since N clicks only span N-1 intervals. Once the gap since the last click
    /// exceeds the average interval, it's counted as idle time.
    /// </summary>
    private double AverageCpsAt(double atMs)
    {
        var (count, lastMs) = _window.ClicksAtOrBefore(atMs);
        if (count < 2)
        {
            return 0;
        }

        double intervals = count - 1;
        double idleMs = Math.Max(0, atMs - lastMs - lastMs / intervals);
        double totalMs = lastMs + idleMs;
        return totalMs > 0 ? intervals * 1000.0 / totalMs : 0;
    }

    private SessionStats BuildSnapshot(TimeSpan elapsed, double liveCps)
    {
        double averageCps = AverageCpsAt(elapsed.TotalMilliseconds);
        double dutyCycle = _sampleCount > 0 ? _activeSampleCount * 100.0 / _sampleCount : 0;

        return new SessionStats(
            _state,
            _totalClicks,
            liveCps,
            averageCps,
            _peakCps ?? 0,
            _minCps ?? 0,
            _percentiles.GetPercentile(98),
            dutyCycle,
            elapsed,
            _graphPoints.ToArray());
    }
}
