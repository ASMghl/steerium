using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SteeriumUI;

/// <summary>
/// The live wheel.
///
/// Drawn rather than assembled from XAML shapes because the whole thing is one
/// rotating figure with a few arcs - expressing that as a shape tree plus render
/// transforms is more code and more layout passes for exactly the same pixels.
///
/// It shows the true wheel angle, not the -1..1 stick value: at a 900 degree range
/// those differ by two and a half turns, and a wheel that reaches full lock a
/// quarter turn in would be lying about what the phone is doing. The rim arc and
/// the numeric readout come from the same number so they can never disagree.
/// </summary>
public sealed class SteeringWheel : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(
        nameof(Angle), typeof(double), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RangeProperty = DependencyProperty.Register(
        nameof(Range), typeof(double), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(900.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register(
        nameof(Active), typeof(bool), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RimBrushProperty = DependencyProperty.Register(
        nameof(RimBrush), typeof(Brush), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SpokeBrushProperty = DependencyProperty.Register(
        nameof(SpokeBrush), typeof(Brush), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(
        nameof(MarkBrush), typeof(Brush), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(Brushes.Aqua, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty VoltBrushProperty = DependencyProperty.Register(
        nameof(VoltBrush), typeof(Brush), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(Brushes.Yellow, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(
        nameof(TextBrush), typeof(Brush), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MutedBrushProperty = DependencyProperty.Register(
        nameof(MutedBrush), typeof(Brush), typeof(SteeringWheel),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Wheel rotation in degrees, signed. Positive is right.</summary>
    public double Angle
    {
        get => (double)GetValue(AngleProperty);
        set => SetValue(AngleProperty, value);
    }

    /// <summary>Lock to lock, as a wheel is quoted. Full lock is half of this.</summary>
    public double Range
    {
        get => (double)GetValue(RangeProperty);
        set => SetValue(RangeProperty, value);
    }

    /// <summary>Dims the whole figure when nothing is connected.</summary>
    public bool Active
    {
        get => (bool)GetValue(ActiveProperty);
        set => SetValue(ActiveProperty, value);
    }

    public Brush RimBrush
    {
        get => (Brush)GetValue(RimBrushProperty);
        set => SetValue(RimBrushProperty, value);
    }

    public Brush SpokeBrush
    {
        get => (Brush)GetValue(SpokeBrushProperty);
        set => SetValue(SpokeBrushProperty, value);
    }

    public Brush MarkBrush
    {
        get => (Brush)GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    /// <summary>The hot accent: the centre marker, same as in the logo.</summary>
    public Brush VoltBrush
    {
        get => (Brush)GetValue(VoltBrushProperty);
        set => SetValue(VoltBrushProperty, value);
    }

    public Brush TextBrush
    {
        get => (Brush)GetValue(TextBrushProperty);
        set => SetValue(TextBrushProperty, value);
    }

    public Brush MutedBrush
    {
        get => (Brush)GetValue(MutedBrushProperty);
        set => SetValue(MutedBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        var centre = new Point(w / 2.0, h / 2.0);
        var radius = Math.Min(w, h) / 2.0 - 10.0;
        if (radius <= 4) return;

        var dim = Active ? 1.0 : 0.38;
        var lock_ = Math.Max(1.0, Range / 2.0);
        var angle = Math.Clamp(Angle, -lock_, lock_);

        var rimThickness = Math.Max(6.0, radius * 0.13);
        var rimRadius = radius - rimThickness / 2.0;

        // --- travel track, the full sweep the wheel can reach ---------------------
        var track = new Pen(RimBrush, rimThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        track.Freeze();
        dc.PushOpacity(dim * 0.55);
        dc.DrawEllipse(null, track, centre, rimRadius, rimRadius);
        dc.Pop();

        // --- travel so far, swept from twelve o'clock -----------------------------
        // Capped at one full turn of arc: past 360 the arc would lap itself and read
        // as less travel than it is, so beyond that the number carries the meaning.
        var sweep = Math.Clamp(angle / lock_, -1.0, 1.0) * Math.Min(lock_, 360.0);
        if (Math.Abs(sweep) > 0.4)
        {
            var arc = BuildArc(centre, rimRadius, sweep);

            // A wider, translucent pass under the arc: the one place a glow is
            // functional rather than decorative - it shows the wheel is live.
            if (Active)
            {
                var glowPen = new Pen(MarkBrush, rimThickness * 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                glowPen.Freeze();
                dc.PushOpacity(0.16);
                dc.DrawGeometry(null, glowPen, arc);
                dc.Pop();
            }

            var arcPen = new Pen(MarkBrush, rimThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            arcPen.Freeze();
            dc.PushOpacity(dim);
            dc.DrawGeometry(null, arcPen, arc);
            dc.Pop();
        }

        // --- the wheel itself, rotated -------------------------------------------
        dc.PushOpacity(dim);
        dc.PushTransform(new RotateTransform(angle, centre.X, centre.Y));

        var hubRadius = radius * 0.20;
        var innerRadius = rimRadius - rimThickness * 0.85;
        var spokePen = new Pen(SpokeBrush, Math.Max(3.0, radius * 0.085))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        spokePen.Freeze();

        // Three spokes, as in the logo: left and right with a slight droop, and one
        // down - the gap at twelve o'clock is where the volt marker sits.
        foreach (var deg in new[] { 170.0, 10.0, 90.0 })
        {
            var rad = deg * Math.PI / 180.0;
            var from = new Point(centre.X + Math.Cos(rad) * hubRadius * 0.8,
                                 centre.Y + Math.Sin(rad) * hubRadius * 0.8);
            var to = new Point(centre.X + Math.Cos(rad) * innerRadius,
                               centre.Y + Math.Sin(rad) * innerRadius);
            dc.DrawLine(spokePen, from, to);
        }

        dc.DrawEllipse(SpokeBrush, null, centre, hubRadius, hubRadius);

        // Twelve o'clock index, so rotation is readable even mid-turn.
        var markPen = new Pen(VoltBrush, Math.Max(3.5, radius * 0.07)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        markPen.Freeze();
        dc.DrawLine(markPen,
            new Point(centre.X, centre.Y - rimRadius + rimThickness * 0.75),
            new Point(centre.X, centre.Y - rimRadius - rimThickness * 0.15));

        dc.Pop();
        dc.Pop();

        // --- readout, deliberately outside the rotation ---------------------------
        DrawText(dc, $"{angle:+0;-0;0}°", centre.X, centre.Y - radius * 0.10,
            Math.Max(18.0, radius * 0.40), TextBrush, dim, bold: true);

        DrawText(dc, $"{Range:0}° lock to lock", centre.X, centre.Y + radius * 0.30,
            Math.Max(8.5, radius * 0.115), MutedBrush, dim, bold: false);
    }

    /// <summary>An arc from twelve o'clock, sweeping <paramref name="sweep"/> degrees.</summary>
    private static Geometry BuildArc(Point centre, double radius, double sweep)
    {
        var start = new Point(centre.X, centre.Y - radius);
        var endRad = (sweep - 90.0) * Math.PI / 180.0;
        var end = new Point(centre.X + Math.Cos(endRad) * radius,
                            centre.Y + Math.Sin(endRad) * radius);

        var figure = new PathFigure { StartPoint = start, IsClosed = false, IsFilled = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new Size(radius, radius),
            SweepDirection = sweep >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
            IsLargeArc = Math.Abs(sweep) > 180.0
        });

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    private void DrawText(DrawingContext dc, string text, double cx, double cy,
        double size, Brush brush, double opacity, bool bold)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily(bold ? "Bahnschrift SemiBold, Bahnschrift, Segoe UI Variable Display, Segoe UI" : "Segoe UI Variable Text, Segoe UI"),
                FontStyles.Normal,
                bold ? FontWeights.SemiBold : FontWeights.Normal,
                FontStretches.Normal),
            size,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        dc.PushOpacity(opacity);
        dc.DrawText(ft, new Point(cx - ft.Width / 2.0, cy - ft.Height / 2.0));
        dc.Pop();
    }
}
