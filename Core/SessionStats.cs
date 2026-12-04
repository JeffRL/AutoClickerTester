namespace AutoClickerTester.Core;

public readonly record struct GraphPoint(double ElapsedSeconds, double CurrentCps, double AverageCps);

public sealed record SessionStats(
    SessionState State,
    int TotalClicks,
    double LiveCps,
    double AverageCps,
    double PeakCps,
    double MinCps,
    double P98Cps,
    double DutyCyclePercent,
    TimeSpan Elapsed,
    IReadOnlyList<GraphPoint> GraphPoints)
{
    public static SessionStats Empty { get; } = new(
        SessionState.Idle, 0, 0, 0, 0, 0, 0, 0, TimeSpan.Zero, Array.Empty<GraphPoint>());
}
