using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AutoClickerTester.Core;

namespace AutoClickerTester.UI.Controls;

/// <summary>
/// Lightweight hand-drawn line + area chart. Rebuilt only when new points
/// arrive (driven by the host's DispatcherTimer tick), never per click, and
/// uses no charting library dependency.
/// </summary>
public partial class PerformanceGraph : UserControl
{
    private static readonly SolidColorBrush AccentBrush = new(Color.FromRgb(0xE0, 0x5A, 0x72));
    private static readonly SolidColorBrush AccentFillBrush = new(Color.FromArgb(0x33, 0xE0, 0x5A, 0x72));
    private static readonly SolidColorBrush AverageBrush = new(Color.FromRgb(0xC7, 0xC7, 0xCF));
    private static readonly SolidColorBrush GridBrush = new(Color.FromRgb(0x2A, 0x2A, 0x31));
    private static readonly SolidColorBrush LabelBrush = new(Color.FromRgb(0x8A, 0x8A, 0x93));

    private IReadOnlyList<GraphPoint> _points = Array.Empty<GraphPoint>();

    public PerformanceGraph()
    {
        InitializeComponent();
    }

    public void UpdatePoints(IReadOnlyList<GraphPoint> points)
    {
        _points = points;
        Redraw();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        PlotCanvas.Children.Clear();

        double width = PlotCanvas.ActualWidth;
        double height = PlotCanvas.ActualHeight;
        if (width <= 0 || height <= 0 || _points.Count < 2)
        {
            return;
        }

        const double leftPad = 55, bottomPad = 22, topPad = 8, rightPad = 8;
        double plotWidth = Math.Max(1, width - leftPad - rightPad);
        double plotHeight = Math.Max(1, height - topPad - bottomPad);

        double minX = _points[0].ElapsedSeconds;
        double maxX = _points[^1].ElapsedSeconds;
        if (maxX - minX < 0.001)
        {
            maxX = minX + 1;
        }

        double maxCps = 0;
        foreach (var p in _points)
        {
            maxCps = Math.Max(maxCps, Math.Max(p.CurrentCps, p.AverageCps));
        }

        double niceMax = NiceAxisMax(maxCps);

        double X(double seconds) => leftPad + (seconds - minX) / (maxX - minX) * plotWidth;
        double Y(double cps) => topPad + plotHeight - cps / niceMax * plotHeight;

        DrawGridAndAxes(niceMax, minX, maxX, leftPad, topPad, plotWidth, plotHeight);

        var fillGeometry = new StreamGeometry();
        using (var ctx = fillGeometry.Open())
        {
            ctx.BeginFigure(new Point(X(_points[0].ElapsedSeconds), Y(0)), true, true);
            foreach (var p in _points)
            {
                ctx.LineTo(new Point(X(p.ElapsedSeconds), Y(p.CurrentCps)), true, false);
            }
            ctx.LineTo(new Point(X(_points[^1].ElapsedSeconds), Y(0)), true, false);
        }
        fillGeometry.Freeze();
        PlotCanvas.Children.Add(new System.Windows.Shapes.Path { Data = fillGeometry, Fill = AccentFillBrush });

        var currentLine = new PointCollection();
        var averageLine = new PointCollection();
        foreach (var p in _points)
        {
            currentLine.Add(new Point(X(p.ElapsedSeconds), Y(p.CurrentCps)));
            averageLine.Add(new Point(X(p.ElapsedSeconds), Y(p.AverageCps)));
        }

        PlotCanvas.Children.Add(new Polyline
        {
            Points = averageLine,
            Stroke = AverageBrush,
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 4, 3 }
        });

        PlotCanvas.Children.Add(new Polyline
        {
            Points = currentLine,
            Stroke = AccentBrush,
            StrokeThickness = 2
        });
    }

    private void DrawGridAndAxes(double niceMax, double minX, double maxX, double leftPad, double topPad, double plotWidth, double plotHeight)
    {
        const int yTicks = 5;
        for (int i = 0; i <= yTicks; i++)
        {
            double value = niceMax * i / yTicks;
            double y = topPad + plotHeight - value / niceMax * plotHeight;

            var line = new System.Windows.Shapes.Line
            {
                X1 = leftPad, X2 = leftPad + plotWidth, Y1 = y, Y2 = y,
                Stroke = GridBrush, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 3 }
            };
            PlotCanvas.Children.Add(line);

            var label = new TextBlock
            {
                Text = value.ToString("0", CultureInfo.InvariantCulture),
                Foreground = LabelBrush,
                FontSize = 10,
                FontFamily = new FontFamily("Consolas")
            };
            Canvas.SetLeft(label, 4);
            Canvas.SetTop(label, y - 7);
            PlotCanvas.Children.Add(label);
        }

        const int xTicks = 6;
        for (int i = 0; i <= xTicks; i++)
        {
            double seconds = minX + (maxX - minX) * i / xTicks;
            double x = leftPad + plotWidth * i / xTicks;

            var label = new TextBlock
            {
                Text = seconds.ToString("0.0", CultureInfo.InvariantCulture) + "s",
                Foreground = LabelBrush,
                FontSize = 10,
                FontFamily = new FontFamily("Consolas")
            };
            Canvas.SetLeft(label, x - 12);
            Canvas.SetTop(label, topPad + plotHeight + 4);
            PlotCanvas.Children.Add(label);
        }
    }

    private static double NiceAxisMax(double value)
    {
        if (value <= 0)
        {
            return 10;
        }

        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
        double normalized = value / magnitude;
        double niceNormalized = normalized switch
        {
            <= 1 => 1,
            <= 2 => 2,
            <= 5 => 5,
            _ => 10
        };
        return niceNormalized * magnitude * 1.1;
    }
}
