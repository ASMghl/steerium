using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteeriumUI;

/// <summary>
/// A user-created or user-duplicated game profile - the editable counterpart to the
/// read-only <see cref="GameProfile"/> templates. Same four fields as those, and the
/// same fields <see cref="Steerium.SteeringConfig"/> stores, because applying one is
/// just copying its values across.
/// </summary>
public sealed class UserGameProfile
{
    public string Name { get; set; } = "";
    public string GearUpButton { get; set; } = "RightShoulder";
    public string GearDownButton { get; set; } = "LeftShoulder";
    public string HornButton { get; set; } = "LeftThumb";
    public string HandbrakeButton { get; set; } = "A";
}

/// <summary>
/// Persists the profiles a person builds themselves, separately from the read-only
/// templates in <see cref="GameProfile"/> - so an app update that changes or adds a
/// template can never silently rewrite something someone actually tuned.
/// </summary>
public static class GameProfileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static List<UserGameProfile> Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<List<UserGameProfile>>(File.ReadAllText(path), Json);
                if (loaded is not null) return loaded;
            }
        }
        catch
        {
            // A corrupt file starts an empty list rather than blocking the window
            // from opening - nothing here is unrecoverable by hand later.
        }

        return [];
    }

    public static void Save(string path, IReadOnlyList<UserGameProfile> profiles)
    {
        try { File.WriteAllText(path, JsonSerializer.Serialize(profiles, Json)); }
        catch { /* read-only install dir etc. - not worth a dialog */ }
    }

    /// <summary>"Name", then "Name 2", "Name 3"... - never a silent overwrite.</summary>
    public static string UniqueName(IEnumerable<string> existingNames, string wanted)
    {
        var taken = existingNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(wanted)) return wanted;

        for (var i = 2; ; i++)
        {
            var candidate = $"{wanted} {i}";
            if (!taken.Contains(candidate)) return candidate;
        }
    }
}
