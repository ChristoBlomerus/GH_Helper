using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

public sealed class GameLocatorTests
{
    private static void WriteManifest(string library, string installDir) =>
        Files.Write(Path.Combine(library, "steamapps", $"appmanifest_{GameLocator.AppId}.acf"),
            $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{GameLocator.AppId}\"\n\t\"installdir\"\t\t\"{installDir.Replace("\\", "\\\\")}\"\n}}\n");

    private static void WriteLibraryFolders(string steam, params string[] libraries)
    {
        var entries = string.Concat(libraries.Select((path, i) =>
            $"\t\"{i + 1}\"\n\t{{\n\t\t\"path\"\t\t\"{path.Replace("\\", "\\\\")}\"\n\t}}\n"));
        Files.Write(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), $"\"libraryfolders\"\n{{\n{entries}}}\n");
    }

    [Fact]
    public void Finds_the_game_in_the_main_steam_library()
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        var game = Path.Combine(steam, "steamapps", "common", "Gloomhaven");
        Files.Write(Path.Combine(game, GameLocator.GameExe), "exe");
        WriteManifest(steam, "Gloomhaven");

        Assert.Equal(game, GameLocator.Find(new FakeRegistry(steam)));
    }

    [Fact]
    public void Finds_the_game_in_a_second_library_listed_in_libraryfolders()
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        var library = temp.Combine("SteamLibrary2");
        var game = Path.Combine(library, "steamapps", "common", "Gloomhaven");
        Files.Write(Path.Combine(game, GameLocator.GameExe), "exe");
        WriteManifest(library, "Gloomhaven");
        WriteLibraryFolders(steam, steam, library);

        Assert.Equal(game, GameLocator.Find(new FakeRegistry(steam)));
    }

    [Fact]
    public void Accepts_a_steam_path_written_with_forward_slashes()
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        var game = Path.Combine(steam, "steamapps", "common", "Gloomhaven");
        Files.Write(Path.Combine(game, GameLocator.GameExe), "exe");
        WriteManifest(steam, "Gloomhaven");

        Assert.Equal(game, GameLocator.Find(new FakeRegistry(steam.Replace('\\', '/'))));
    }

    [Fact]
    public void Ignores_a_manifest_whose_folder_has_no_game_exe()
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps", "common", "Gloomhaven"));
        WriteManifest(steam, "Gloomhaven");

        Assert.Null(GameLocator.Find(new FakeRegistry(steam)));
    }

    [Fact]
    public void Returns_null_when_steam_is_not_installed()
    {
        Assert.Null(GameLocator.Find(new FakeRegistry(null)));
    }

    [Fact]
    public void Returns_null_when_steam_path_does_not_exist()
    {
        using var temp = new TempDirectory();

        Assert.Null(GameLocator.Find(new FakeRegistry(temp.Combine("missing"))));
    }

    [Fact]
    public void Survives_a_malformed_libraryfolders_file_and_still_checks_the_main_library()
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        var game = Path.Combine(steam, "steamapps", "common", "Gloomhaven");
        Files.Write(Path.Combine(game, GameLocator.GameExe), "exe");
        WriteManifest(steam, "Gloomhaven");
        Files.Write(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\" { \"0\" {");

        Assert.Equal(game, GameLocator.Find(new FakeRegistry(steam)));
    }

    [Fact]
    public void Survives_a_malformed_app_manifest()
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        Files.Write(Path.Combine(steam, "steamapps", $"appmanifest_{GameLocator.AppId}.acf"), "\"AppState\" {");

        Assert.Null(GameLocator.Find(new FakeRegistry(steam)));
    }

    [Theory]
    [InlineData("..\\..\\outside")]
    [InlineData("C:\\elsewhere")]
    public void Refuses_an_installdir_that_leaves_the_common_folder(string installDir)
    {
        using var temp = new TempDirectory();
        var steam = temp.Combine("Steam");
        WriteManifest(steam, installDir);
        Files.Write(temp.Combine("outside", GameLocator.GameExe), "exe");

        Assert.Null(GameLocator.Find(new FakeRegistry(steam)));
    }

    [Fact]
    public void IsGameDirectory_needs_the_game_exe()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);

        Assert.True(GameLocator.IsGameDirectory(game));
        Assert.False(GameLocator.IsGameDirectory(temp.Path));
        Assert.False(GameLocator.IsGameDirectory(temp.Combine("missing")));
    }

    [Fact]
    public void The_real_registry_gives_a_steam_path_or_nothing_and_never_throws()
    {
        var path = new WindowsSteamRegistry().SteamPath;

        Assert.True(path is null || path.Length > 0);
    }
}
