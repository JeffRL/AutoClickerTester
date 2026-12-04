using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using AutoClickerTester.Core;

namespace AutoClickerTester.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    private int _totalClicks;
    public int TotalClicks { get => _totalClicks; private set => Set(ref _totalClicks, value); }

    private string _liveCpsText = "0.00";
    public string LiveCpsText { get => _liveCpsText; private set => Set(ref _liveCpsText, value); }

    private string _elapsedText = "0.00s";
    public string ElapsedText { get => _elapsedText; private set => Set(ref _elapsedText, value); }

    private string _averageCpsText = "0.00";
    public string AverageCpsText { get => _averageCpsText; private set => Set(ref _averageCpsText, value); }

    private string _peakCpsText = "0.00";
    public string PeakCpsText { get => _peakCpsText; private set => Set(ref _peakCpsText, value); }

    private string _minCpsText = "0.00";
    public string MinCpsText { get => _minCpsText; private set => Set(ref _minCpsText, value); }

    private string _p98CpsText = "0.00";
    public string P98CpsText { get => _p98CpsText; private set => Set(ref _p98CpsText, value); }

    private string _dutyCycleText = "0.0%";
    public string DutyCycleText { get => _dutyCycleText; private set => Set(ref _dutyCycleText, value); }

    private IReadOnlyList<GraphPoint> _graphPoints = Array.Empty<GraphPoint>();
    public IReadOnlyList<GraphPoint> GraphPoints { get => _graphPoints; private set => Set(ref _graphPoints, value); }

    public void UpdateFrom(SessionStats stats)
    {
        TotalClicks = stats.TotalClicks;
        LiveCpsText = stats.LiveCps.ToString("0.00", CultureInfo.InvariantCulture);
        ElapsedText = stats.Elapsed.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + "s";
        AverageCpsText = stats.AverageCps.ToString("0.00", CultureInfo.InvariantCulture);
        PeakCpsText = stats.PeakCps.ToString("0.00", CultureInfo.InvariantCulture);
        MinCpsText = stats.MinCps.ToString("0.00", CultureInfo.InvariantCulture);
        P98CpsText = stats.P98Cps.ToString("0.00", CultureInfo.InvariantCulture);
        DutyCycleText = stats.DutyCyclePercent.ToString("0.0", CultureInfo.InvariantCulture) + "%";
        GraphPoints = stats.GraphPoints;
    }

    public void ResetDisplay()
    {
        UpdateFrom(SessionStats.Empty);
    }
}
