namespace AutoClickerTester.Core;

/// <summary>
/// Click timestamps (ms since the session's first click, which is at ~0),
/// used to measure the click rate over a trailing window.
/// </summary>
public sealed class ClickRateWindow
{
    private const int CompactThreshold = 4096;

    private readonly double _windowMs;
    private readonly List<double> _times = new();
    private int _head;
    private int _compacted;

    public ClickRateWindow(double windowMs)
    {
        _windowMs = windowMs;
    }

    public void Add(double timeMs)
    {
        if (_head > CompactThreshold && _head * 2 > _times.Count)
        {
            _times.RemoveRange(0, _head);
            _compacted += _head;
            _head = 0;
        }

        _times.Add(timeMs);
    }

    /// <summary>
    /// Forget clicks no query will need again. One click at or before
    /// <paramref name="timeMs"/> is kept, since it anchors the partial interval
    /// at the left edge of any window starting there.
    /// </summary>
    public void DiscardBefore(double timeMs)
    {
        while (_head + 1 < _times.Count && _times[_head + 1] <= timeMs)
        {
            _head++;
        }
    }

    public (int Count, double LastTimeMs) ClicksAtOrBefore(double atMs)
    {
        int last = LastIndexAtOrBefore(atMs);
        return last < 0 ? (0, 0) : (_compacted + last + 1, _times[last]);
    }

    /// <summary>
    /// Click intervals completed per second over the trailing window, counting
    /// partial intervals at both edges. Counting intervals rather than clicks
    /// avoids the one-click over-count that inflates short windows (4 clicks of
    /// a 25 cps macro in the first 100ms would read as 40 cps), and the
    /// fractional edges give exact, unquantized values that fall smoothly to 0
    /// after clicking stops.
    /// </summary>
    public double GetCps(double atMs)
    {
        int last = LastIndexAtOrBefore(atMs);
        if (last < _head)
        {
            return 0;
        }

        double windowStart = atMs - _windowMs;
        int anchor = Math.Max(_head, LastIndexAtOrBefore(windowStart));
        double from = Math.Max(windowStart, _times[anchor]);
        double spanMs = atMs - from;
        if (spanMs <= 0)
        {
            return 0;
        }

        return (IntervalsAt(atMs) - IntervalsAt(from)) * 1000.0 / spanMs;
    }

    public void Reset()
    {
        _times.Clear();
        _head = 0;
        _compacted = 0;
    }

    // Cumulative click intervals completed by time t, interpolated linearly
    // between clicks. After the most recent known click it stays flat.
    private double IntervalsAt(double t)
    {
        int i = LastIndexAtOrBefore(t);
        double intervals = i;
        if (i + 1 < _times.Count && _times[i + 1] > _times[i])
        {
            intervals += (t - _times[i]) / (_times[i + 1] - _times[i]);
        }

        return intervals;
    }

    private int LastIndexAtOrBefore(double atMs)
    {
        int lo = _head;
        int hi = _times.Count - 1;
        int result = _head - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_times[mid] <= atMs)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return result;
    }
}
