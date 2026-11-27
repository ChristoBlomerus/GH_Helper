using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

public sealed class ModRemoverTests
{
    private static ModInstaller Installer() => new(new FakeProbe());

    private static ModRemover Remover(bool running = false) => new(new FakeProbe(running));

    private static string ManifestPath(string game) => Path.Combine(game, "BepInEx", "GhCoach", "install.json");

    private static void WriteManifest(string game, params string[] files) =>
        Files.Write(ManifestPath(game),
            "{\"schema\":1,\"pluginVersion\":\"0.2.0\",\"bepinexVersion\":\"5.4.23.6\",\"bepinexAdded\":false,\"files\":["
            + string.Join(",", files.Select(file => "\"" + file.Replace("\\", "\\\\") + "\"")) + "],\"directories\":[]}");

    [Fact]
    public void Install_then_remove_restores_the_exact_tree_when_there_was_no_loader()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var before = Tree.Snapshot(game);
        Installer().Install(game, FakeBundle.Create(temp));

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(ExitCodes.Ok, result.ExitCode);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Install_then_remove_restores_the_exact_tree_when_bepinex_was_already_there()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game, otherPlugin: true);
        var before = Tree.Snapshot(game);
        Installer().Install(game, FakeBundle.Create(temp));

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Keeps_bepinex_when_another_plugin_appeared_but_still_removes_ours()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp));
        Files.Write(Path.Combine(game, "BepInEx", "plugins", "OtherMod", "OtherMod.dll"), "other");

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.True(File.Exists(Path.Combine(game, "BepInEx", "plugins", "OtherMod", "OtherMod.dll")));
        Assert.True(File.Exists(Path.Combine(game, "winhttp.dll")));
        Assert.False(Directory.Exists(Path.Combine(game, "BepInEx", "plugins", "GhCoach")));
        Assert.False(File.Exists(ManifestPath(game)));
        Assert.Contains("BepInEx", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Never_deletes_journals()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp));
        var journal = Files.Write(Path.Combine(game, "BepInEx", "GhCoach", "journal-20261119-120000-1.ndjson"), "{}");

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.True(File.Exists(journal));
        Assert.False(File.Exists(ManifestPath(game)));
        Assert.False(File.Exists(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Bridge.dll")));
    }

    [Fact]
    public void Removes_the_config_file_the_plugin_wrote_but_not_other_mods_configs()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game, otherPlugin: true);
        Installer().Install(game, FakeBundle.Create(temp));
        var ours = Files.Write(Path.Combine(game, "BepInEx", "config", "dev.ghcoach.bridge.cfg"), "## settings");
        var other = Files.Write(Path.Combine(game, "BepInEx", "config", "other.mod.cfg"), "## other");

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.False(File.Exists(ours));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void The_plugins_config_file_does_not_stop_bepinex_going_when_ghcoach_added_it()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var before = Tree.Snapshot(game);
        Installer().Install(game, FakeBundle.Create(temp));
        Files.Write(Path.Combine(game, "BepInEx", "config", "BepInEx.cfg"), "## loader");
        Files.Write(Path.Combine(game, "BepInEx", "config", "dev.ghcoach.bridge.cfg"), "## settings");

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Refuses_while_the_game_is_running_and_changes_nothing()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp));
        var before = Tree.Snapshot(game);

        var result = Remover(running: true).Remove(game);

        Assert.Equal(SetupOutcome.GameRunning, result.Outcome);
        Assert.Equal(ExitCodes.GameRunning, result.ExitCode);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Says_nothing_is_installed_when_there_is_no_manifest()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        var before = Tree.Snapshot(game);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.NotInstalled, result.Outcome);
        Assert.Equal(ExitCodes.Ok, result.ExitCode);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Refuses_a_folder_that_is_not_the_game()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("notagame");
        Directory.CreateDirectory(folder);

        var result = Remover().Remove(folder);

        Assert.Equal(SetupOutcome.GameNotFound, result.Outcome);
    }

    [Fact]
    public void Refuses_a_manifest_entry_that_climbs_out_of_the_game_folder()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var outside = Files.Write(temp.Combine("steamapps", "outside.txt"), "keep me");
        WriteManifest(game, "BepInEx/plugins/GhCoach/GhCoach.Bridge.dll", "../../outside.txt");
        Files.Write(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Bridge.dll"), "bridge");
        var before = Tree.Snapshot(game);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.True(File.Exists(outside));
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Refuses_a_manifest_entry_with_an_absolute_path()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var outside = Files.Write(temp.Combine("elsewhere", "precious.txt"), "keep me");
        WriteManifest(game, outside);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.True(File.Exists(outside));
    }

    [Theory]
    [InlineData("GH.exe")]
    [InlineData("GH_Data/Managed/Assembly-CSharp.dll")]
    public void Refuses_a_manifest_entry_that_names_the_game_itself(string entry)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Files.Write(Path.Combine(game, "GH_Data", "Managed", "Assembly-CSharp.dll"), "game code");
        WriteManifest(game, entry);
        var before = Tree.Snapshot(game);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Refuses_a_manifest_that_cannot_be_read()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp));
        File.WriteAllText(ManifestPath(game), "not json");
        var before = Tree.Snapshot(game);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.Equal(ExitCodes.Error, result.ExitCode);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Tolerates_files_that_are_already_gone()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp));
        File.Delete(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Bridge.dll"));

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.False(File.Exists(Path.Combine(game, "winhttp.dll")));
    }
}
