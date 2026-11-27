using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

public sealed class ModInstallerTests
{
    private static ModInstaller Installer(bool running = false) => new(new FakeProbe(running));

    [Fact]
    public void Installs_bepinex_and_the_plugin_into_a_game_without_a_loader()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var bundle = FakeBundle.Create(temp);

        var result = Installer().Install(game, bundle);

        Assert.Equal(SetupOutcome.Installed, result.Outcome);
        Assert.Equal(ExitCodes.Ok, result.ExitCode);
        Assert.True(File.Exists(Path.Combine(game, "winhttp.dll")));
        Assert.True(File.Exists(Path.Combine(game, "BepInEx", "core", "BepInEx.dll")));
        Assert.True(File.Exists(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Bridge.dll")));
        Assert.True(File.Exists(Path.Combine(game, "BepInEx", "GhCoach", "install.json")));
        Assert.NotNull(result.Status);
        Assert.True(result.Status.PluginInstalled);
        Assert.True(result.Status.BepInExAddedByGhCoach);
        Assert.Equal("0.2.0", result.Status.PluginVersion);
        Assert.Equal(LoaderKind.BepInEx5, result.Status.Loader);
    }

    [Fact]
    public void Leaves_an_existing_bepinex_untouched_and_only_adds_the_plugin()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        var before = Tree.Snapshot(game);

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Installed, result.Outcome);
        Assert.False(result.Status!.BepInExAddedByGhCoach);
        Assert.Equal(before, Tree.Snapshot(game).Where(entry => !entry.Contains("GhCoach", StringComparison.Ordinal)));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(game, "BepInEx", "plugins", "GhCoach")).Length);
    }

    [Fact]
    public void Refuses_while_the_game_is_running_and_changes_nothing()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var before = Tree.Snapshot(game);

        var result = Installer(running: true).Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.GameRunning, result.Outcome);
        Assert.Equal(ExitCodes.GameRunning, result.ExitCode);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Refuses_a_folder_that_is_not_the_game()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("notagame");
        Directory.CreateDirectory(folder);

        var result = Installer().Install(folder, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.GameNotFound, result.Outcome);
        Assert.Equal(ExitCodes.GameNotFound, result.ExitCode);
        Assert.Empty(Directory.GetFileSystemEntries(folder));
    }

    [Theory]
    [InlineData("unknown-doorstop")]
    [InlineData("melonloader")]
    [InlineData("bepinex6")]
    [InlineData("bepinex-without-doorstop")]
    public void Refuses_another_loader_and_changes_nothing(string situation)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        switch (situation)
        {
            case "unknown-doorstop":
                Files.Write(Path.Combine(game, "winhttp.dll"), "someone else's");
                break;
            case "melonloader":
                Directory.CreateDirectory(Path.Combine(game, "MelonLoader"));
                break;
            case "bepinex6":
                FakeGame.AddBepInEx(game, "6.0.0.0");
                break;
            default:
                Files.WriteAssembly(Path.Combine(game, "BepInEx", "core", "BepInEx.dll"), "BepInEx", new Version(5, 4, 23, 6));
                break;
        }
        var before = Tree.Snapshot(game);

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Conflict, result.Outcome);
        Assert.Equal(ExitCodes.Conflict, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Installing_twice_changes_nothing_the_second_time()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var bundle = FakeBundle.Create(temp);
        Installer().Install(game, bundle);
        var afterFirst = Tree.Snapshot(game);

        var second = Installer().Install(game, bundle);

        Assert.Equal(SetupOutcome.AlreadyInstalled, second.Outcome);
        Assert.Equal(ExitCodes.Ok, second.ExitCode);
        Assert.Equal(afterFirst, Tree.Snapshot(game));
    }

    [Fact]
    public void Upgrades_the_plugin_and_removes_files_the_new_version_no_longer_ships()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var older = FakeBundle.Create(temp, "0.2.0", name: "older");
        Files.Write(Path.Combine(older.Root, "plugin", "Old.dll"), "old");
        Installer().Install(game, older);

        var result = Installer().Install(game, FakeBundle.Create(temp, "0.3.0", name: "newer"));

        var plugin = Path.Combine(game, "BepInEx", "plugins", "GhCoach");
        Assert.Equal(SetupOutcome.Updated, result.Outcome);
        Assert.False(File.Exists(Path.Combine(plugin, "Old.dll")));
        Assert.Equal("bridge 0.3.0", File.ReadAllText(Path.Combine(plugin, "GhCoach.Bridge.dll")));
        Assert.Equal("0.3.0", result.Status!.PluginVersion);
        Assert.True(result.Status.BepInExAddedByGhCoach);
    }

    [Fact]
    public void Rolls_back_everything_when_a_copy_fails()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Contracts.dll")); // a folder where the second plugin file must go
        var before = Tree.Snapshot(game);

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.True(result.Outcome is SetupOutcome.Failed or SetupOutcome.AccessDenied);
        Assert.NotEqual(ExitCodes.Ok, result.ExitCode);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Writes_a_manifest_listing_every_file_it_added()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);

        Installer().Install(game, FakeBundle.Create(temp));

        var manifest = File.ReadAllText(Path.Combine(game, "BepInEx", "GhCoach", "install.json"));
        foreach (var entry in new[] { "winhttp.dll", "BepInEx/core/BepInEx.dll", "BepInEx/plugins/GhCoach/GhCoach.Bridge.dll", "BepInEx/plugins/GhCoach/GhCoach.Contracts.dll" })
            Assert.Contains($"\"{entry}\"", manifest, StringComparison.Ordinal);
    }
}
