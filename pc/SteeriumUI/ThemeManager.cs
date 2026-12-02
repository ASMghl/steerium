using System.Windows;
using Microsoft.Win32;

namespace SteeriumUI;

/// <summary>
/// Swaps the active colour dictionary.
///
/// The theme dictionary is always kept at a known index in
/// <see cref="Application.Resources"/>, so switching is a replace rather than an
/// add - otherwise repeated toggles would stack dictionaries, and the resolution
/// order between them is not something to rely on.
///
/// Every colour in the app is referenced with DynamicResource, which is what makes
/// the swap repaint a live window instead of needing it reopened.
/// </summary>
public static class ThemeManager
{
    private const string DarkUri = "Themes/Dark.xaml";
    private const string LightUri = "Themes/Light.xaml";

    /// <summary>
    /// Index of the colour dictionary in App.xaml's merged list. App.xaml lists it
    /// first, and this must keep pointing at it: WPF resolves duplicate keys from
    /// the *last* matching dictionary, so inserting a theme rather than replacing
    /// one leaves the original still merged behind it and still winning - the
    /// window then stays in whichever theme App.xaml declared, no matter what is
    /// selected.
    /// </summary>
    private const int ThemeSlot = 0;

    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    public static void Apply(AppTheme theme)
    {
        Current = theme;

        var dark = theme switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => SystemPrefersDark()
        };

        var dict = new ResourceDictionary
        {
            Source = new Uri(dark ? DarkUri : LightUri, UriKind.Relative)
        };

        var merged = Application.Current.Resources.MergedDictionaries;

        if (merged.Count > ThemeSlot) merged[ThemeSlot] = dict;
        else merged.Insert(ThemeSlot, dict);
    }

    /// <summary>
    /// Windows' own app-theme preference. The registry value is inverted from how
    /// it reads: AppsUseLightTheme = 0 means dark.
    /// </summary>
    public static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return true;
        }
    }
}
