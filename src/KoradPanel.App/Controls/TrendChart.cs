using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace KoradPanel.App.Controls;

/// <summary>
/// Oscilloscope-like strip chart (dark background, grey grid) showing voltage and current on one plot:
/// voltage scale on the left, current scale on the right. Periods in which the supply was in
/// constant current mode (CC) are highlighted with a background band.
/// </summary>
public sealed class TrendChart : Control
{
    public static readonly StyledProperty<MeasurementBuffer?> SamplesProperty =
        AvaloniaProperty.Register<TrendChart, MeasurementBuffer?>(nameof(Samples));

    public static readonly StyledProperty<double> TimeWindowSecondsProperty =
        AvaloniaProperty.Register<TrendChart, double>(nameof(TimeWindowSeconds), 60);

    /// <summary>Voltage axis upper limit (used when <see cref="AutoScale"/> is off).</summary>
    public static readonly StyledProperty<double> MaxVoltageProperty =
        AvaloniaProperty.Register<TrendChart, double>(nameof(MaxVoltage), 31);

    /// <summary>Current axis upper limit (used when <see cref="AutoScale"/> is off).</summary>
    public static readonly StyledProperty<double> MaxCurrentProperty =
        AvaloniaProperty.Register<TrendChart, double>(nameof(MaxCurrent), 5.1);

    public static readonly StyledProperty<bool> AutoScaleProperty =
        AvaloniaProperty.Register<TrendChart, bool>(nameof(AutoScale));

    public static readonly StyledProperty<IBrush> VoltageBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(VoltageBrush), new SolidColorBrush(Color.Parse("#FFD43B")));

    public static readonly StyledProperty<IBrush> CurrentBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(CurrentBrush), new SolidColorBrush(Color.Parse("#4DABF7")));

    public static readonly StyledProperty<IBrush> CcBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(CcBrush), new SolidColorBrush(Color.Parse("#55C62828")));

    /// <summary>Visibility of the voltage / current trace (toggled from the legend).</summary>
    public static readonly StyledProperty<bool> ShowVoltageProperty =
        AvaloniaProperty.Register<TrendChart, bool>(nameof(ShowVoltage), true);

    public static readonly StyledProperty<bool> ShowCurrentProperty =
        AvaloniaProperty.Register<TrendChart, bool>(nameof(ShowCurrent), true);

    public bool ShowVoltage { get => GetValue(ShowVoltageProperty); set => SetValue(ShowVoltageProperty, value); }
    public bool ShowCurrent { get => GetValue(ShowCurrentProperty); set => SetValue(ShowCurrentProperty, value); }

    /// <summary>Calculated power P = U·I, own scale (outer right column).</summary>
    public static readonly StyledProperty<bool> ShowPowerProperty =
        AvaloniaProperty.Register<TrendChart, bool>(nameof(ShowPower), true);

    public bool ShowPower { get => GetValue(ShowPowerProperty); set => SetValue(ShowPowerProperty, value); }

    public static readonly StyledProperty<IBrush> PowerBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(PowerBrush), new SolidColorBrush(Color.Parse("#FF922B")));

    public IBrush PowerBrush { get => GetValue(PowerBrushProperty); set => SetValue(PowerBrushProperty, value); }

    /// <summary>Axis titles with units (localised, e.g. "Voltage [V]"), drawn rotated next to each scale.</summary>
    public static readonly StyledProperty<string?> VoltageTitleProperty =
        AvaloniaProperty.Register<TrendChart, string?>(nameof(VoltageTitle));
    public static readonly StyledProperty<string?> CurrentTitleProperty =
        AvaloniaProperty.Register<TrendChart, string?>(nameof(CurrentTitle));
    public static readonly StyledProperty<string?> PowerTitleProperty =
        AvaloniaProperty.Register<TrendChart, string?>(nameof(PowerTitle));

    public string? VoltageTitle { get => GetValue(VoltageTitleProperty); set => SetValue(VoltageTitleProperty, value); }
    public string? CurrentTitle { get => GetValue(CurrentTitleProperty); set => SetValue(CurrentTitleProperty, value); }
    public string? PowerTitle { get => GetValue(PowerTitleProperty); set => SetValue(PowerTitleProperty, value); }

    // Theme colours (set per theme in Styles/AppStyles.axaml).
    public static readonly StyledProperty<IBrush> ChartBackgroundProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(ChartBackground), new SolidColorBrush(Color.Parse("#1D1E21")));

    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(GridBrush), new SolidColorBrush(Color.Parse("#80606060")));

    public static readonly StyledProperty<IBrush> FrameBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(FrameBrush), new SolidColorBrush(Color.Parse("#808080")));

    public static readonly StyledProperty<IBrush> LabelBrushProperty =
        AvaloniaProperty.Register<TrendChart, IBrush>(nameof(LabelBrush), new SolidColorBrush(Color.Parse("#B0B8B0")));

    static TrendChart()
    {
        AffectsRender<TrendChart>(SamplesProperty, TimeWindowSecondsProperty, MaxVoltageProperty, MaxCurrentProperty,
            AutoScaleProperty, VoltageBrushProperty, CurrentBrushProperty, CcBrushProperty,
            ChartBackgroundProperty, GridBrushProperty, FrameBrushProperty, LabelBrushProperty,
            ShowVoltageProperty, ShowCurrentProperty, ShowPowerProperty, PowerBrushProperty,
            VoltageTitleProperty, CurrentTitleProperty, PowerTitleProperty);
    }

    public MeasurementBuffer? Samples { get => GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    public double TimeWindowSeconds { get => GetValue(TimeWindowSecondsProperty); set => SetValue(TimeWindowSecondsProperty, value); }
    public double MaxVoltage { get => GetValue(MaxVoltageProperty); set => SetValue(MaxVoltageProperty, value); }
    public double MaxCurrent { get => GetValue(MaxCurrentProperty); set => SetValue(MaxCurrentProperty, value); }
    public bool AutoScale { get => GetValue(AutoScaleProperty); set => SetValue(AutoScaleProperty, value); }
    public IBrush VoltageBrush { get => GetValue(VoltageBrushProperty); set => SetValue(VoltageBrushProperty, value); }
    public IBrush CurrentBrush { get => GetValue(CurrentBrushProperty); set => SetValue(CurrentBrushProperty, value); }
    public IBrush CcBrush { get => GetValue(CcBrushProperty); set => SetValue(CcBrushProperty, value); }

    public IBrush ChartBackground { get => GetValue(ChartBackgroundProperty); set => SetValue(ChartBackgroundProperty, value); }
    public IBrush GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public IBrush FrameBrush { get => GetValue(FrameBrushProperty); set => SetValue(FrameBrushProperty, value); }
    public IBrush LabelBrush { get => GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    private static readonly Typeface LabelFace = new("Inter");
    private const double LabelSpacingPx = 24;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SamplesProperty)
        {
            if (change.OldValue is MeasurementBuffer o) o.Changed -= OnSamplesChanged;
            if (change.NewValue is MeasurementBuffer n) n.Changed += OnSamplesChanged;
        }
    }

    private void OnSamplesChanged(object? sender, EventArgs e) => InvalidateVisual();

    // Displayed scale values; they follow the target values (model range, auto scale, time window)
    // exponentially so that rescaling is animated instead of jumping.
    private const double ScaleTimeConstant = 0.15;   // seconds (~95 % after 0.45 s)
    private double _shownVMax = double.NaN, _shownIMax = double.NaN, _shownPMax = double.NaN, _shownWindow = double.NaN;
    private long _lastRenderTicks;

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.FillRectangle(ChartBackground, bounds);
        var GridPen = new Pen(GridBrush, 1);
        var FramePen = new Pen(FrameBrush, 1);

        // Scale columns: 44 px of numbers + 18 px for the rotated axis title.
        // Left: voltage; right: current, then power (each only while visible).
        const double labelsW = 44, titleW = 18, columnW = labelsW + titleW, top = 10, bottom = 26;
        var left = ShowVoltage ? columnW + 2 : 16;
        var right = (ShowCurrent ? columnW : 0) + (ShowPower ? columnW : 0);
        if (right == 0) right = 16;
        var plot = new Rect(left, top, Math.Max(10, bounds.Width - left - right), Math.Max(10, bounds.Height - top - bottom));

        // ----- smooth scale changes -----
        var animating = false;
        var nowTicks = Stopwatch.GetTimestamp();
        var dt = _lastRenderTicks == 0 ? 1.0 : Math.Min(0.1, Stopwatch.GetElapsedTime(_lastRenderTicks, nowTicks).TotalSeconds);
        _lastRenderTicks = nowTicks;
        double Ease(ref double shown, double target)
        {
            if (double.IsNaN(shown) || target <= 0) return shown = target;
            shown += (target - shown) * (1 - Math.Exp(-dt / ScaleTimeConstant));
            if (Math.Abs(shown - target) <= target * 0.002) shown = target;   // (scale loops allow 0.5 % over the max)
            else animating = true;
            return shown;
        }

        // ----- time range -----
        var window = TimeSpan.FromSeconds(Ease(ref _shownWindow, Math.Max(1, TimeWindowSeconds)));
        var items = Samples?.Items;
        var end = items is { Count: > 0 } ? items[^1].Time : DateTime.Now;
        if (end < DateTime.Now - window) end = DateTime.Now; // stale data – keep axis moving
        var start = end - window;
        var first = Samples is null ? 0 : Math.Max(0, Samples.LowerBound(start) - 1);
        var scaleX = plot.Width / window.TotalMilliseconds;
        double X(DateTime t) => plot.Left + (t - start).TotalMilliseconds * scaleX;

        // ----- Y ranges -----
        double vMax = MaxVoltage, iMax = MaxCurrent;
        var pMax = NiceCeiling(Math.Max(1, MaxVoltage * MaxCurrent));   // full-range power scale
        if (AutoScale || vMax <= 0 || iMax <= 0)
        {
            double mv = 0, mi = 0, mp = 0;
            if (items is not null)
                for (var k = first; k < items.Count; k++)
                {
                    mv = Math.Max(mv, items[k].Voltage);
                    mi = Math.Max(mi, items[k].Current);
                    mp = Math.Max(mp, items[k].Voltage * items[k].Current);
                }
            if (AutoScale || vMax <= 0) vMax = NiceCeiling(mv <= 0 ? 1 : mv * 1.1);
            if (AutoScale || iMax <= 0) iMax = NiceCeiling(mi <= 0 ? 0.1 : mi * 1.1);
            if (AutoScale) pMax = NiceCeiling(mp <= 0 ? 1 : mp * 1.1);
        }
        vMax = Ease(ref _shownVMax, vMax);
        iMax = Ease(ref _shownIMax, iMax);
        pMax = Ease(ref _shownPMax, pMax);
        if (animating)
            TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());

        double YV(double v) => plot.Bottom - Math.Clamp(v / vMax, -0.05, 1.05) * plot.Height;
        double YI(double i) => plot.Bottom - Math.Clamp(i / iMax, -0.05, 1.05) * plot.Height;
        double YP(double w) => plot.Bottom - Math.Clamp(w / pMax, -0.05, 1.05) * plot.Height;

        // ----- CC bands (behind everything) -----
        if (items is { Count: > 0 })
        {
            using (ctx.PushClip(plot))
            {
                DateTime? runStart = null;
                for (var k = first; k < items.Count; k++)
                {
                    var s = items[k];
                    if (s.IsCc && runStart is null) runStart = s.Time;
                    else if (!s.IsCc && runStart is not null)
                    {
                        FillBand(ctx, plot, X(runStart.Value), X(s.Time));
                        runStart = null;
                    }
                }
                if (runStart is not null) FillBand(ctx, plot, X(runStart.Value), X(items[^1].Time));
            }
        }

        // ----- grid + labels -----
        var divisions = Math.Clamp(Math.Floor(plot.Height / LabelSpacingPx), 2, 8);

        // Horizontal grid lines follow the voltage scale; when only current is shown, its scale.
        // (voltage > current > power, whichever is visible first)
        var gridFromVoltage = ShowVoltage || (!ShowCurrent && !ShowPower);
        var gridFromCurrent = !gridFromVoltage && ShowCurrent;
        var gridFromPower = !gridFromVoltage && !gridFromCurrent;

        // Voltage: labels on the left (only while the voltage trace is visible).
        var vStep = NiceCeiling(vMax / divisions);
        for (var v = 0.0; v <= vMax * 1.005 + vStep * 1e-6; v += vStep)
        {
            var y = YV(v);
            if (gridFromVoltage) ctx.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            if (ShowVoltage)
                DrawText(ctx, v.ToString("0.#", CultureInfo.CurrentCulture), VoltageBrush, new Point(plot.Left - 5, y), TextAnchor.Right);
        }

        // Current: own nice steps, labels + tick marks on the right.
        var iStep = NiceCeiling(iMax / divisions);
        var tickPen = new Pen(CurrentBrush, 1);
        for (var i = 0.0; i <= iMax * 1.005 + iStep * 1e-6; i += iStep)
        {
            var y = YI(i);
            if (gridFromCurrent) ctx.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            if (!ShowCurrent) continue;
            ctx.DrawLine(tickPen, new Point(plot.Right, y), new Point(plot.Right + 4, y));
            DrawText(ctx, i.ToString("0.0#", CultureInfo.CurrentCulture), CurrentBrush, new Point(plot.Right + 7, y), TextAnchor.Left);
        }

        // Power: own nice steps, labels in an extra column right of the current labels
        // (or in the current column when current is hidden).
        var pStep = NiceCeiling(pMax / divisions);
        var pTickPen = new Pen(PowerBrush, 1);
        var pColumn = plot.Right + (ShowCurrent ? columnW : 0);
        var pLabelX = pColumn + 7;
        for (var w = 0.0; w <= pMax * 1.005 + pStep * 1e-6; w += pStep)
        {
            var y = YP(w);
            if (gridFromPower) ctx.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            if (!ShowPower) continue;
            if (!ShowCurrent) ctx.DrawLine(pTickPen, new Point(plot.Right, y), new Point(plot.Right + 4, y));
            DrawText(ctx, w.ToString(pStep < 1 ? "0.0#" : "0.#", CultureInfo.CurrentCulture), PowerBrush, new Point(pLabelX, y), TextAnchor.Left);
        }

        // Time: vertical grid lines + labels at the bottom.
        const int vLines = 6;
        for (var k = 0; k <= vLines; k++)
        {
            var x = plot.Left + plot.Width * k / vLines;
            ctx.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var t = start + TimeSpan.FromTicks(window.Ticks * k / vLines);
            var label = t.ToString(window.TotalMinutes > 10 ? "HH:mm" : "mm:ss");
            DrawText(ctx, label, LabelBrush, new Point(x, plot.Bottom + 8), TextAnchor.TopCenter);
        }
        ctx.DrawRectangle(null, FramePen, plot);

        // Axis titles (rotated, centred along each scale)
        var midY = plot.Top + plot.Height / 2;
        if (ShowVoltage) DrawVertical(ctx, VoltageTitle, VoltageBrush, new Point(titleW / 2 + 2, midY));
        if (ShowCurrent) DrawVertical(ctx, CurrentTitle, CurrentBrush, new Point(plot.Right + labelsW + titleW / 2, midY));
        if (ShowPower) DrawVertical(ctx, PowerTitle, PowerBrush, new Point(pColumn + labelsW + titleW / 2, midY));

        if (items is not { Count: > 0 }) return;

        // ----- traces -----
        using (ctx.PushClip(plot))
        {
            if (ShowPower) ctx.DrawGeometry(null, new Pen(PowerBrush, 1.5), BuildLine(items, first, X, s => YP(s.Voltage * s.Current)));
            if (ShowCurrent) ctx.DrawGeometry(null, new Pen(CurrentBrush, 1.5), BuildLine(items, first, X, s => YI(s.Current)));
            if (ShowVoltage) ctx.DrawGeometry(null, new Pen(VoltageBrush, 1.5), BuildLine(items, first, X, s => YV(s.Voltage)));
        }
    }

    private void FillBand(DrawingContext ctx, Rect plot, double x1, double x2)
    {
        if (x2 - x1 < 1) x2 = x1 + 1;
        ctx.FillRectangle(CcBrush, new Rect(x1, plot.Top, x2 - x1, plot.Height));
    }

    private static StreamGeometry BuildLine(IReadOnlyList<MeasurementSample> items, int first,
        Func<DateTime, double> x, Func<MeasurementSample, double> y)
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();
        var started = false;
        for (var k = first; k < items.Count; k++)
        {
            var pt = new Point(x(items[k].Time), y(items[k]));
            if (!started) { g.BeginFigure(pt, false); started = true; }
            else g.LineTo(pt);
        }
        if (started) g.EndFigure(false);
        return geo;
    }

    /// <summary>Text rotated by -90° (reading bottom-up), centred on <paramref name="center"/>.</summary>
    private static void DrawVertical(DrawingContext ctx, string? text, IBrush brush, Point center)
    {
        if (string.IsNullOrEmpty(text)) return;
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, TitleFace, 11, brush);
        using (ctx.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(center.X, center.Y)))
            ctx.DrawText(ft, new Point(-ft.Width / 2, -ft.Height / 2));
    }

    private static readonly Typeface TitleFace = new("Inter", FontStyle.Normal, FontWeight.SemiBold);

    private enum TextAnchor { Left, Right, TopCenter }

    private static void DrawText(DrawingContext ctx, string text, IBrush brush, Point anchor, TextAnchor align)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelFace, 10, brush);
        var p = align switch
        {
            TextAnchor.Left => new Point(anchor.X, anchor.Y - ft.Height / 2),
            TextAnchor.Right => new Point(anchor.X - ft.Width, anchor.Y - ft.Height / 2),
            _ => new Point(anchor.X - ft.Width / 2, anchor.Y),
        };
        ctx.DrawText(ft, p);
    }

    private static double NiceCeiling(double v)
    {
        var exp = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var step in new[] { 1, 2, 2.5, 5, 10 })
            if (step * exp >= v) return step * exp;
        return 10 * exp;
    }
}
