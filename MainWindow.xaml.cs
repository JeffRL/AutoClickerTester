using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AutoClickerTester.Core;
using AutoClickerTester.Interop;
using AutoClickerTester.ViewModels;

namespace AutoClickerTester;

public partial class MainWindow : Window
{
    private readonly ClickStatsEngine _engine = new();
    private readonly MainViewModel _viewModel = new();
    private readonly LowLevelMouseHook _mouseHook = new();
    private readonly LowLevelKeyboardHook _keyboardHook = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly object _boundsLock = new();

    private InputHookThread? _hookThread;
    private IntPtr _windowHandle;
    private volatile MouseButtonKind _selectedMouseButton = MouseButtonKind.Left;
    private Rect _clickPanelScreenBounds;

    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += OnTimerTick;
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        _engine.DurationSeconds = DurationForPreset(SelectedPreset());
        UpdateClickPanelBounds();
        _windowHandle = new WindowInteropHelper(this).Handle;

        _mouseHook.MouseButtonDown += OnHookMouseButtonDown;
        _keyboardHook.SpaceDown += OnHookSpaceDown;
        _hookThread = new InputHookThread(_mouseHook, _keyboardHook);

        _timer.Start();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _hookThread?.Dispose();
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => UpdateClickPanelBounds();

    private void OnWindowLocationChanged(object? sender, EventArgs e) => UpdateClickPanelBounds();

    private void UpdateClickPanelBounds()
    {
        if (!ClickPanelBorder.IsLoaded || ClickPanelBorder.ActualWidth <= 0)
        {
            return;
        }

        Point topLeft = ClickPanelBorder.PointToScreen(new Point(0, 0));
        var bounds = new Rect(topLeft, new Size(ClickPanelBorder.ActualWidth, ClickPanelBorder.ActualHeight));
        lock (_boundsLock)
        {
            _clickPanelScreenBounds = bounds;
        }
    }

    // Runs on the input-hook thread, not the UI thread. The mouse hook sees every
    // click system-wide, so clicks only count while this window is focused; the
    // click that activates it from the background isn't counted.
    private void OnHookMouseButtonDown(MouseButtonKind kind, Point screenPoint)
    {
        if (kind != _selectedMouseButton || !ForegroundWindow.Is(_windowHandle))
        {
            return;
        }

        bool inside;
        lock (_boundsLock)
        {
            inside = _clickPanelScreenBounds.Contains(screenPoint);
        }

        if (inside)
        {
            _engine.RegisterClick();
        }
    }

    // Runs on the input-hook thread. The keyboard hook sees every key system-wide,
    // so Space only counts while this window is the one being typed into.
    private void OnHookSpaceDown()
    {
        if (ForegroundWindow.Is(_windowHandle))
        {
            _engine.RegisterClick();
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            // Space is counted by the hook; without this it would also press
            // whichever button last had focus (e.g. Reset Session).
            case Key.Space:
                e.Handled = true;
                break;
            case Key.Escape:
                _engine.Stop();
                e.Handled = true;
                break;
        }
    }

    private void OnStopSessionClick(object sender, RoutedEventArgs e)
    {
        _engine.Stop();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        SessionStats stats = _engine.Tick();
        _viewModel.UpdateFrom(stats);

        TotalClicksText.Text = _viewModel.TotalClicks.ToString(CultureInfo.InvariantCulture);
        LiveCpsText.Text = _viewModel.LiveCpsText;
        ElapsedCornerText.Text = _viewModel.ElapsedText;
        AverageCpsText.Text = _viewModel.AverageCpsText;
        PeakCpsText.Text = _viewModel.PeakCpsText;
        MinCpsText.Text = _viewModel.MinCpsText;
        P98CpsText.Text = _viewModel.P98CpsText;
        DutyCycleText.Text = _viewModel.DutyCycleText;
        Graph.UpdatePoints(stats.GraphPoints);
    }

    private void OnPresetChecked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton preset)
        {
            _engine.DurationSeconds = DurationForPreset(preset);
        }
    }

    private double? DurationForPreset(RadioButton preset) => (string)preset.Tag switch
    {
        "inf" => null,
        "custom" => TryParseCustomDuration(),
        var seconds => double.Parse(seconds, CultureInfo.InvariantCulture)
    };

    private RadioButton SelectedPreset() =>
        new[] { Preset5, Preset10, Preset30, Preset60, PresetInfinite, PresetCustom }.First(p => p.IsChecked == true);

    private void OnMouseButtonChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse<MouseButtonKind>(tag, out var kind))
        {
            _selectedMouseButton = kind;
        }
    }

    private static readonly Regex DigitsOnly = new("^[0-9]+$");

    private void OnCustomDurationPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !DigitsOnly.IsMatch(e.Text);
    }

    private void OnSetCustomDurationClick(object sender, RoutedEventArgs e)
    {
        PresetCustom.IsChecked = true;
        _engine.DurationSeconds = TryParseCustomDuration();
    }

    private double? TryParseCustomDuration()
    {
        if (double.TryParse(CustomDurationTextBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out double seconds) && seconds > 0)
        {
            return seconds;
        }

        return null;
    }

    private void OnResetSessionClick(object sender, RoutedEventArgs e)
    {
        _engine.Reset();
        if (PresetCustom.IsChecked == true)
        {
            _engine.DurationSeconds = TryParseCustomDuration();
        }
        else if (PresetInfinite.IsChecked == true)
        {
            _engine.DurationSeconds = null;
        }

        _viewModel.ResetDisplay();
        TotalClicksText.Text = "0";
        LiveCpsText.Text = "0.00";
        ElapsedCornerText.Text = "0.00s";
        AverageCpsText.Text = "0.00";
        PeakCpsText.Text = "0.00";
        MinCpsText.Text = "0.00";
        P98CpsText.Text = "0.00";
        DutyCycleText.Text = "0.0%";
        Graph.UpdatePoints(Array.Empty<GraphPoint>());
    }
}
