using System.Windows;
using System.Windows.Media.Animation;

namespace SteeriumUI;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Play();
    }

    private void Play()
    {
        // Honours Windows' "Show animations" and the app's "Reduce motion": with
        // either off, every element is already in its final state and nothing runs.
        if (!Motion.Enabled) return;

        Mark.PlayIntro();

        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var begin = TimeSpan.FromMilliseconds(380);

        Wordmark.Opacity = 0;
        WordShift.Y = 10;
        Tagline.Opacity = 0;

        Wordmark.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = begin, EasingFunction = ease });
        WordShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(420)) { BeginTime = begin, EasingFunction = ease });
        Tagline.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = begin + TimeSpan.FromMilliseconds(120), EasingFunction = ease });

        PulseShift.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
            new DoubleAnimation(-52, 150, TimeSpan.FromMilliseconds(1100)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
