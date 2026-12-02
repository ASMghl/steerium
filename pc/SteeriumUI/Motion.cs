using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SteeriumUI;

/// <summary>
/// The window's motion, in one place.
///
/// Rules this follows, deliberately:
///  - Everything is gated on <see cref="Enabled"/>: Windows' "Show animations"
///    setting and the app's own "Reduce motion" both switch it all off, and with it
///    off every call here is a no-op - the UI is just there.
///  - Entrances use a strong ease-out and stay under ~300 ms. Nothing starts from
///    scale 0 or from invisible-and-large; elements rise a few pixels and fade.
///  - Press feedback is a 3% scale, hover feedback a 1px lift: enough to feel the
///    interface heard you, little enough not to become a distraction at the tens of
///    times a day a button is used.
///  - Nothing here touches the live steering/telemetry path. The wheel and bars
///    are painted by the 60 Hz window tick; only chrome is animated.
/// </summary>
public static class Motion
{
    /// <summary>Whether any animation should run at all.</summary>
    public static bool Enabled =>
        SystemParameters.ClientAreaAnimation && !(App.Settings?.ReduceMotion ?? false);

    private static readonly IEasingFunction EaseOut = new ExponentialEase
    {
        EasingMode = EasingMode.EaseOut,
        Exponent = 5
    };

    private static readonly IEasingFunction EaseInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

    // ------------------------------------------------------------- transforms ----

    private sealed record Transforms(ScaleTransform Scale, TranslateTransform Translate);

    private static readonly DependencyProperty TransformsProperty = DependencyProperty.RegisterAttached(
        "Transforms", typeof(Transforms), typeof(Motion));

    /// <summary>
    /// Gives <paramref name="el"/> a scale + translate pair it owns. Created lazily
    /// and only once, so elements that never animate never pay for it, and an
    /// element a style already gave a RenderTransform is left alone.
    /// </summary>
    private static Transforms Ensure(UIElement el)
    {
        if (el.GetValue(TransformsProperty) is Transforms existing) return existing;

        var scale = new ScaleTransform(1, 1);
        var translate = new TranslateTransform();
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(translate);
        el.RenderTransform = group;
        el.RenderTransformOrigin = new Point(0.5, 0.5);

        var t = new Transforms(scale, translate);
        el.SetValue(TransformsProperty, t);
        return t;
    }

    private static void Animate<T>(T target, DependencyProperty property, double to, double ms,
        double delayMs = 0, IEasingFunction? ease = null, Action? done = null)
        where T : DependencyObject, IAnimatable
    {
        var anim = new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(ms),
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = ease ?? EaseOut,
            FillBehavior = FillBehavior.Stop
        };

        // FillBehavior.Stop hands the property back once finished, so write the
        // end value first: otherwise it would snap back to what it was.
        anim.Completed += (_, _) =>
        {
            target.SetValue(property, to);
            done?.Invoke();
        };
        target.BeginAnimation(property, anim, HandoffBehavior.SnapshotAndReplace);
    }

    // ---------------------------------------------------------------- entrances ----

    /// <summary>
    /// A page change: the whole page fades in and rises 8 px. Quick, because
    /// switching pages is something people do a lot.
    /// </summary>
    public static void PageIn(UIElement page)
    {
        if (!Enabled) return;

        var t = Ensure(page);
        page.Opacity = 0;
        t.Translate.Y = 8;
        Animate(page, UIElement.OpacityProperty, 1, 180);
        Animate(t.Translate, TranslateTransform.YProperty, 0, 240);
    }

    /// <summary>
    /// The one authored moment: the first time the window opens, the dashboard's
    /// cards arrive in sequence rather than all at once. Played once per run.
    /// </summary>
    public static void StaggerIn(Panel stack, double stepMs = 55, int max = 8)
    {
        if (!Enabled) return;

        var i = 0;
        foreach (UIElement child in stack.Children)
        {
            if (i >= max) break;
            var t = Ensure(child);
            child.Opacity = 0;
            t.Translate.Y = 14;
            var delay = i * stepMs;
            Animate(child, UIElement.OpacityProperty, 1, 260, delay);
            Animate(t.Translate, TranslateTransform.YProperty, 0, 380, delay);
            i++;
        }
    }

    // -------------------------------------------------------- hover and press ----

    public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached(
        "Press", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPressChanged));

    public static bool GetPress(DependencyObject d) => (bool)d.GetValue(PressProperty);
    public static void SetPress(DependencyObject d, bool v) => d.SetValue(PressProperty, v);

    private static void OnPressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;

        if ((bool)e.NewValue)
        {
            el.PreviewMouseLeftButtonDown += Down;
            el.PreviewMouseLeftButtonUp += Up;
            el.MouseLeave += Leave;
            el.MouseEnter += Enter;
        }
        else
        {
            el.PreviewMouseLeftButtonDown -= Down;
            el.PreviewMouseLeftButtonUp -= Up;
            el.MouseLeave -= Leave;
            el.MouseEnter -= Enter;
        }
    }

    private static void Enter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!Enabled || sender is not UIElement el || !IsLive(el)) return;
        Animate(Ensure(el).Translate, TranslateTransform.YProperty, -1, 150);
    }

    private static void Down(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!Enabled || sender is not UIElement el || !IsLive(el)) return;
        var t = Ensure(el);
        Animate(t.Scale, ScaleTransform.ScaleXProperty, 0.97, 110);
        Animate(t.Scale, ScaleTransform.ScaleYProperty, 0.97, 110);
    }

    private static void Up(object sender, System.Windows.Input.MouseButtonEventArgs e) => Rest(sender, keepLift: true);
    private static void Leave(object sender, System.Windows.Input.MouseEventArgs e) => Rest(sender, keepLift: false);

    private static void Rest(object sender, bool keepLift)
    {
        if (sender is not UIElement el || el.GetValue(TransformsProperty) is not Transforms t) return;
        Animate(t.Scale, ScaleTransform.ScaleXProperty, 1, 160);
        Animate(t.Scale, ScaleTransform.ScaleYProperty, 1, 160);
        if (!keepLift) Animate(t.Translate, TranslateTransform.YProperty, 0, 180);
    }

    /// <summary>A disabled control should not react to the pointer.</summary>
    private static bool IsLive(UIElement el) => el.IsEnabled;

    // ------------------------------------------------------------------- pulse ----

    private static readonly DependencyProperty PulsingProperty = DependencyProperty.RegisterAttached(
        "Pulsing", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    /// <summary>
    /// A soft expanding ring behind the status lamp while connected - the one
    /// continuous animation in the app, and it carries meaning: it says "live".
    /// Idempotent: calling it every tick with the same state costs a property read.
    /// </summary>
    public static void SetPulse(FrameworkElement ring, bool on)
    {
        var want = on && Enabled;
        if ((bool)ring.GetValue(PulsingProperty) == want) return;
        ring.SetValue(PulsingProperty, want);

        var t = Ensure(ring);
        if (!want)
        {
            t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ring.BeginAnimation(UIElement.OpacityProperty, null);
            ring.Opacity = 0;
            return;
        }

        var grow = new DoubleAnimation(1, 2.6, TimeSpan.FromMilliseconds(1800))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = EaseOut
        };
        var fade = new DoubleAnimation(0.55, 0, TimeSpan.FromMilliseconds(1800))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = EaseInOut
        };
        t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        ring.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>
    /// Eases an element's opacity - used to bring a glow up and down as a phone
    /// connects and drops. With motion off it just jumps to the end value.
    /// </summary>
    public static void Fade(UIElement el, double to, double ms = 300)
    {
        if (!Enabled)
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = to;
            return;
        }

        Animate(el, UIElement.OpacityProperty, to, ms, ease: EaseInOut);
    }

    // ---------------------------------------------------------------- ambience ----

    /// <summary>
    /// Drifts a background glow slowly back and forth. Very slow and very low
    /// contrast: it should register as the room's light shifting, never as motion.
    /// </summary>
    public static void Drift(FrameworkElement glow, double dx, double dy, double seconds)
    {
        if (!Enabled) return;

        var t = Ensure(glow);
        var x = new DoubleAnimation(-dx, dx, TimeSpan.FromSeconds(seconds))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = EaseInOut
        };
        var y = new DoubleAnimation(-dy, dy, TimeSpan.FromSeconds(seconds * 1.31))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = EaseInOut
        };
        t.Translate.BeginAnimation(TranslateTransform.XProperty, x);
        t.Translate.BeginAnimation(TranslateTransform.YProperty, y);
    }

    /// <summary>Stops <see cref="Drift"/>, for when the user turns animation off mid-session.</summary>
    public static void StopDrift(FrameworkElement glow)
    {
        if (glow.GetValue(TransformsProperty) is not Transforms t) return;
        t.Translate.BeginAnimation(TranslateTransform.XProperty, null);
        t.Translate.BeginAnimation(TranslateTransform.YProperty, null);
        t.Translate.X = 0;
        t.Translate.Y = 0;
    }
}
