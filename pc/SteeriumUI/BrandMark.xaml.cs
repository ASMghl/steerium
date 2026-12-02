using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SteeriumUI;

/// <summary>The Steerium logo mark, drawn from vectors so it follows the theme.</summary>
public partial class BrandMark : UserControl
{
    public static readonly DependencyProperty MarkBrushProperty = DependencyProperty.Register(
        nameof(MarkBrush), typeof(Brush), typeof(BrandMark),
        new PropertyMetadata(null, (d, e) => ((BrandMark)d).ApplyMarkBrush((Brush?)e.NewValue)));

    public BrandMark()
    {
        InitializeComponent();
    }

    /// <summary>Overrides rim/spoke/hub colour (e.g. white on a gradient tile).</summary>
    public Brush? MarkBrush
    {
        get => (Brush?)GetValue(MarkBrushProperty);
        set => SetValue(MarkBrushProperty, value);
    }

    private void ApplyMarkBrush(Brush? brush)
    {
        if (brush is null)
        {
            Rim.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
            Spokes.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
            Hub.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent");
            return;
        }

        Rim.Stroke = brush;
        Spokes.Stroke = brush;
        Hub.Fill = brush;
    }

    /// <summary>
    /// The splash intro: the rim traces itself, the spokes and hub arrive, then the
    /// marker pops in. Played once, and skipped (shown complete) when motion is off.
    /// </summary>
    public void PlayIntro()
    {
        if (!Motion.Enabled) return;

        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };

        // Rim arc length is ~51.9 units; dash lengths are measured in stroke
        // widths (2.7), so ~19.2. A dash a touch longer than the arc, then slid
        // along, draws the arc in rather than fading it.
        const double dash = 19.6;
        Rim.StrokeDashArray = new DoubleCollection { dash, dash * 2 };
        Rim.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,
            new DoubleAnimation(dash, 0, TimeSpan.FromMilliseconds(620)) { EasingFunction = ease });

        foreach (var (el, delay) in new (UIElement, int)[] { (Spokes, 260), (Hub, 340) })
        {
            el.Opacity = 0;
            el.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = ease });
        }

        Marker.Opacity = 0;
        Marker.RenderTransformOrigin = new Point(0.5, 0.5);
        var drop = new TranslateTransform(0, -3);
        Marker.RenderTransform = drop;
        var begin = TimeSpan.FromMilliseconds(520);
        Marker.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { BeginTime = begin, EasingFunction = ease });
        drop.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-3, 0, TimeSpan.FromMilliseconds(320)) { BeginTime = begin, EasingFunction = ease });
    }
}
