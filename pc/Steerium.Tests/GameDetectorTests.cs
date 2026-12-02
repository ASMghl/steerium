namespace Steerium.Tests;

public class GameDetectorTests
{
    [Fact]
    public void No_processes_matches_nothing()
    {
        Assert.Null(GameDetector.Match([]));
    }

    [Fact]
    public void Unrelated_processes_match_nothing()
    {
        Assert.Null(GameDetector.Match(["explorer", "chrome", "Discord"]));
    }

    [Theory]
    [InlineData("ForzaHorizon5", "Forza Horizon")]
    [InlineData("ForzaHorizon4", "Forza Horizon")]
    [InlineData("eurotrucks2", "Euro Truck Simulator 2")]
    [InlineData("acs", "Assetto Corsa")]
    [InlineData("GTA5", "Grand Theft Auto V")]
    [InlineData("forza_motorsport", "Forza Motorsport")]
    public void Known_executables_map_to_their_profile(string process, string profile)
    {
        Assert.Equal(profile, GameDetector.Match(["explorer", process])?.ProfileName);
    }

    [Fact]
    public void Matching_ignores_case_and_a_trailing_exe()
    {
        Assert.Equal("Euro Truck Simulator 2", GameDetector.Match(["EUROTRUCKS2.EXE"])?.ProfileName);
        Assert.Equal("Grand Theft Auto V", GameDetector.Match(["gta5"])?.ProfileName);
    }

    [Fact]
    public void Blank_names_are_ignored_rather_than_throwing()
    {
        Assert.Null(GameDetector.Match(["", "   ", null!]));
    }

    [Fact]
    public void Every_known_game_names_a_real_built_in_profile_and_has_executables()
    {
        // The profile names here are looked up by string in the UI's built-in list;
        // a typo would silently never apply anything.
        foreach (var game in GameDetector.Known)
        {
            Assert.False(string.IsNullOrWhiteSpace(game.ProfileName));
            Assert.NotEmpty(game.ProcessNames);
            Assert.All(game.ProcessNames, n => Assert.DoesNotContain(".", n));
        }
    }

    [Fact]
    public void A_substring_of_a_known_name_does_not_match()
    {
        // "acs" is short; make sure it only matches the whole process name.
        Assert.Null(GameDetector.Match(["facsimile", "tacs", "macso"]));
    }
}
