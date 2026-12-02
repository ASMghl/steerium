using System.Text.Json;

namespace Steerium.Tests;

/// <summary>
/// The configuration reference has to keep up with the config class.
///
/// docs/CONFIGURATION.md is the one place every key is explained, and a key added
/// to <see cref="SteeringConfig"/> without a line there is the usual way a
/// reference rots. Cheaper to fail a test than to find out from a user.
/// </summary>
public class ConfigDocsTests
{
    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("could not locate " + string.Join('/', parts) + " from " + AppContext.BaseDirectory);
    }

    private static string[] ConfigKeys() => typeof(SteeringConfig)
        .GetProperties()
        .Where(p => p.CanRead && p.CanWrite)
        .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))
        .ToArray();

    [Fact]
    public void Every_config_key_is_documented()
    {
        var docs = File.ReadAllText(RepoFile("docs", "CONFIGURATION.md"));

        var missing = ConfigKeys().Where(k => !docs.Contains($"`{k}`")).OrderBy(k => k).ToList();

        Assert.True(missing.Count == 0, "undocumented in docs/CONFIGURATION.md: " + string.Join(", ", missing));
    }

    [Fact]
    public void The_docs_do_not_describe_keys_that_no_longer_exist()
    {
        var docs = File.ReadAllText(RepoFile("docs", "CONFIGURATION.md"));
        var real = ConfigKeys().ToHashSet();

        // Only the first column of the key tables: a backticked camelCase word at the
        // start of a row. Prose elsewhere may legitimately name flags or button names.
        var documented = System.Text.RegularExpressions.Regex
            .Matches(docs, @"^\| `([a-z][A-Za-z0-9]+)` \|", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToList();

        Assert.NotEmpty(documented);
        var stale = documented.Where(k => !real.Contains(k)).Distinct().OrderBy(k => k).ToList();

        Assert.True(stale.Count == 0, "documented but not in SteeringConfig: " + string.Join(", ", stale));
    }

    [Fact]
    public void The_example_config_only_uses_real_keys()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(RepoFile("pc", "Steerium", "config.example.json")));
        var real = ConfigKeys().ToHashSet();

        var bad = doc.RootElement.EnumerateObject().Select(p => p.Name).Where(n => !real.Contains(n)).ToList();

        Assert.True(bad.Count == 0, "config.example.json has unknown keys: " + string.Join(", ", bad));
    }
}
