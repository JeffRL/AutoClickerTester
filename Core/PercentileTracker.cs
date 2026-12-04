namespace AutoClickerTester.Core;

/// <summary>
/// Exact (unbinned) percentile over CPS samples. Samples are taken at a fixed
/// time interval, so a percentile over samples is also a percentile over time.
/// </summary>
public sealed class PercentileTracker
{
    private readonly List<double> _sorted = new();

    public void Add(double value)
    {
        int index = _sorted.BinarySearch(value);
        _sorted.Insert(index < 0 ? ~index : index, value);
    }

    /// <summary>
    /// The smallest sample value that at least P% of all samples are at or below.
    /// </summary>
    public double GetPercentile(double percentile)
    {
        if (_sorted.Count == 0)
        {
            return 0;
        }

        int rank = (int)Math.Ceiling(percentile * _sorted.Count / 100.0 - 1e-9);
        return _sorted[Math.Clamp(rank - 1, 0, _sorted.Count - 1)];
    }

    public void Reset() => _sorted.Clear();
}
