using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ArgeusBTC.Core.Formatting;

namespace ArgeusBTC.Desktop.Controls;

internal static class Ink
{
    public static readonly Brush Text = Freeze(new SolidColorBrush(Color.FromRgb(0xEC, 0xE7, 0xDA)));
    public static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromRgb(0xA2, 0x9D, 0x8F)));
    public static readonly Brush Faint = Freeze(new SolidColorBrush(Color.FromRgb(0x67, 0x63, 0x5A)));
    public static readonly Brush Line = Freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x3C, 0x33)));
    public static readonly Brush Amber = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xB2, 0x24)));
    public static readonly Brush Fail = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x5B)));
    public static readonly Brush Pass = Freeze(new SolidColorBrush(Color.FromRgb(0x8F, 0xD6, 0x94)));
    public static readonly Typeface Mono = new("Consolas");
    public static readonly Typeface Display = new(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    public static FormattedText Label(Visual owner, string text, Typeface face, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush,
            VisualTreeHelper.GetDpi(owner).PixelsPerDip);
}

/// <summary>Logarithmic ruler from 1 H/s to 1 TH/s showing the measured rate against the target.</summary>
public sealed class MagnitudeScale : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(MagnitudeScale),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsSimulatedProperty = DependencyProperty.Register(
        nameof(IsSimulated), typeof(bool), typeof(MagnitudeScale),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly string[] Prefixes = ["H", "kH", "MH", "GH", "TH"];
    private static readonly Pen TickPen = Ink.Freeze(new Pen(Ink.Line, 1));
    private static readonly Pen MajorPen = Ink.Freeze(new Pen(Ink.Faint, 1));
    private static readonly Pen TargetPen = Ink.Freeze(new Pen(Ink.Amber, 1) { DashStyle = new DashStyle([3, 3], 0) });

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsSimulated
    {
        get => (bool)GetValue(IsSimulatedProperty);
        set => SetValue(IsSimulatedProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, 78);

    protected override void OnRender(DrawingContext dc)
    {
        const double left = 4;
        var right = ActualWidth - 4;
        var width = right - left;
        const double axisY = 40;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        // Decade ticks 10^0 .. 10^12
        for (var d = 0; d <= 12; d++)
        {
            var x = Snap(left + width * d / 12.0);
            var major = d % 3 == 0;
            dc.DrawLine(major ? MajorPen : TickPen, new Point(x, axisY - (major ? 9 : 5)), new Point(x, axisY + (major ? 9 : 5)));

            if (major)
            {
                var label = Ink.Label(this, Prefixes[d / 3], Ink.Mono, 11, d == 12 ? Ink.Amber : Ink.Dim);
                var lx = Math.Clamp(x - label.Width / 2, 0, ActualWidth - label.Width);
                dc.DrawText(label, new Point(lx, axisY + 14));
            }
        }

        // Base axis
        dc.DrawRectangle(Ink.Line, null, new Rect(left, axisY - 0.5, width, 1));

        // Filled progress segment
        var progress = HashrateFormatter.LogProgressToTarget(Value);
        if (progress > 0)
        {
            var fill = new LinearGradientBrush(Color.FromArgb(0x20, 0xFF, 0xB2, 0x24), Color.FromRgb(0xFF, 0xB2, 0x24), 0);
            dc.DrawRectangle(fill, null, new Rect(left, axisY - 1.5, width * progress, 3));
        }

        // Target flag
        dc.DrawLine(TargetPen, new Point(Snap(right), 6), new Point(Snap(right), axisY - 10));
        var target = Ink.Label(this, "META 1 TH/s", Ink.Display, 10.5, Ink.Amber);
        dc.DrawText(target, new Point(right - target.Width - 6, 4));

        // Current marker
        var mx = left + width * progress;
        var marker = new StreamGeometry();
        using (var g = marker.Open())
        {
            g.BeginFigure(new Point(mx, axisY - 3), true, true);
            g.LineTo(new Point(mx - 6, axisY - 13), true, false);
            g.LineTo(new Point(mx + 6, axisY - 13), true, false);
        }

        marker.Freeze();
        var markerBrush = Value > 0 ? Ink.Text : Ink.Faint;
        dc.DrawGeometry(markerBrush, null, marker);

        var text = Value > 0
            ? (IsSimulated ? "SIMULADO · " : "MEDIDO · ") + HashrateFormatter.Format(Value, CultureInfo.GetCultureInfo("es-AR"))
            : "SIN MEDICIÓN";
        var current = Ink.Label(this, text, Ink.Display, 10.5, markerBrush);
        var cx = Math.Clamp(mx - current.Width / 2, 0, Math.Max(0, right - target.Width - current.Width - 20));
        dc.DrawText(current, new Point(cx, 4));
    }

    private static double Snap(double x) => Math.Round(x) + 0.5;
}

/// <summary>Minimal history trace for hashrate or temperature samples.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Ink.Amber, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(Sparkline),
        new FrameworkPropertyMetadata("Sin datos", FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen GridPen = Ink.Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), 1));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        for (var i = 1; i < 4; i++)
        {
            var y = Math.Round(h * i / 4) + 0.5;
            dc.DrawLine(GridPen, new Point(0, y), new Point(w, y));
        }

        var values = Values;
        if (values is null || values.Count < 2)
        {
            var empty = Ink.Label(this, EmptyText, Ink.Display, 11, Ink.Faint);
            dc.DrawText(empty, new Point((w - empty.Width) / 2, (h - empty.Height) / 2));
            return;
        }

        var min = values.Min();
        var max = values.Max();
        var span = Math.Max(max - min, Math.Abs(max) * 0.05 + 1e-9);
        min -= span * 0.15;
        span *= 1.3;

        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var gl = line.Open())
        using (var ga = area.Open())
        {
            for (var i = 0; i < values.Count; i++)
            {
                var p = new Point(w * i / (values.Count - 1), h - (values[i] - min) / span * h);
                if (i == 0)
                {
                    gl.BeginFigure(p, false, false);
                    ga.BeginFigure(new Point(0, h), true, true);
                    ga.LineTo(p, false, false);
                }
                else
                {
                    gl.LineTo(p, true, true);
                    ga.LineTo(p, false, false);
                }
            }

            ga.LineTo(new Point(w, h), false, false);
        }

        var baseColor = (Stroke as SolidColorBrush)?.Color ?? Colors.Orange;
        var fill = new LinearGradientBrush(Color.FromArgb(0x38, baseColor.R, baseColor.G, baseColor.B),
            Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B), 90);
        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, new Pen(Stroke, 1.5) { LineJoin = PenLineJoin.Round }, line);
    }
}

/// <summary>Horizontal thermometer with reduce/pause thresholds.</summary>
public sealed class ThermalGauge : FrameworkElement
{
    public static readonly DependencyProperty TemperatureProperty = DependencyProperty.Register(
        nameof(Temperature), typeof(double?), typeof(ThermalGauge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ReduceAtProperty = DependencyProperty.Register(
        nameof(ReduceAt), typeof(double), typeof(ThermalGauge),
        new FrameworkPropertyMetadata(70d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PauseAtProperty = DependencyProperty.Register(
        nameof(PauseAt), typeof(double), typeof(ThermalGauge),
        new FrameworkPropertyMetadata(80d, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double MinC = 30;
    private const double MaxC = 100;

    public double? Temperature
    {
        get => (double?)GetValue(TemperatureProperty);
        set => SetValue(TemperatureProperty, value);
    }

    public double ReduceAt
    {
        get => (double)GetValue(ReduceAtProperty);
        set => SetValue(ReduceAtProperty, value);
    }

    public double PauseAt
    {
        get => (double)GetValue(PauseAtProperty);
        set => SetValue(PauseAtProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, 44);

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        const double barY = 8;
        const double barH = 8;

        double X(double c) => Math.Clamp((c - MinC) / (MaxC - MinC), 0, 1) * w;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1A, 0x1B, 0x16)), null, new Rect(0, barY, w, barH));
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xB2, 0x24)), null,
            new Rect(X(ReduceAt), barY, Math.Max(0, X(PauseAt) - X(ReduceAt)), barH));
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0x6B, 0x5B)), null,
            new Rect(X(PauseAt), barY, Math.Max(0, w - X(PauseAt)), barH));

        if (Temperature is { } t)
        {
            var brush = t >= PauseAt ? Ink.Fail : t >= ReduceAt ? Ink.Amber : Ink.Pass;
            dc.DrawRectangle(brush, null, new Rect(0, barY + 2, X(t), barH - 4));
            dc.DrawRectangle(Ink.Text, null, new Rect(Math.Round(X(t)) - 1, barY - 3, 2, barH + 6));
        }

        foreach (var (c, brush) in new[] { (MinC, Ink.Faint), (ReduceAt, Ink.Amber), (PauseAt, Ink.Fail), (MaxC, Ink.Faint) })
        {
            var label = Ink.Label(this, $"{c:0}°", Ink.Mono, 10.5, brush);
            var x = Math.Clamp(X(c) - label.Width / 2, 0, w - label.Width);
            dc.DrawText(label, new Point(x, barY + barH + 8));
        }
    }
}
