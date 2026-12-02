using System.Xml.Linq;

namespace Steerium.Tests;

/// <summary>
/// The two theme dictionaries have to define exactly the same keys.
///
/// A key present in only one of them is not a compile error and not a runtime
/// error either - DynamicResource silently resolves to nothing, so the element
/// just renders with no brush. That shows up as invisible text or a transparent
/// panel in one theme only, which is exactly the kind of thing nobody notices
/// until they switch themes in front of someone. Cheaper to assert here.
///
/// Read as XML rather than loaded as WPF resources so the test needs no UI thread
/// and no STA apartment - the parity question is purely about the file contents.
/// </summary>
public class ThemeTests
{
    private static string ThemeDir()
    {
        // Walk up from the test binaries to the repo, rather than hardcoding a
        // relative depth that changes with the build configuration.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "pc", "SteeriumUI", "Themes");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("could not locate pc/SteeriumUI/Themes from " + AppContext.BaseDirectory);
    }

    private static HashSet<string> KeysIn(string file)
    {
        const string x = "{http://schemas.microsoft.com/winfx/2006/xaml}Key";

        return XDocument.Load(Path.Combine(ThemeDir(), file))
            .Root!
            .Elements()
            .Select(e => e.Attribute(x)?.Value)
            .Where(k => k is not null)
            .Select(k => k!)
            .ToHashSet();
    }

    [Fact]
    public void Dark_and_light_define_the_same_keys()
    {
        var dark = KeysIn("Dark.xaml");
        var light = KeysIn("Light.xaml");

        Assert.False(dark.Count == 0, "Dark.xaml parsed to no keys at all");

        var onlyDark = dark.Except(light).OrderBy(k => k).ToList();
        var onlyLight = light.Except(dark).OrderBy(k => k).ToList();

        Assert.True(onlyDark.Count == 0, $"only in Dark.xaml: {string.Join(", ", onlyDark)}");
        Assert.True(onlyLight.Count == 0, $"only in Light.xaml: {string.Join(", ", onlyLight)}");
    }

    [Theory]
    [InlineData("Dark.xaml")]
    [InlineData("Light.xaml")]
    public void Every_brush_the_app_asks_for_by_name_from_code_exists(string theme)
    {
        // These are resolved with FindResource at runtime rather than through a
        // XAML binding, so a rename would compile and then throw on first paint.
        var keys = KeysIn(theme);

        foreach (var name in new[] { "Accent", "Brake", "Warn", "TextFaint", "Text", "CruiseOn" })
        {
            Assert.True(keys.Contains(name), $"{theme} is missing '{name}', used by MainWindow.UpdateStatusCard/Refresh");
        }
    }
}
