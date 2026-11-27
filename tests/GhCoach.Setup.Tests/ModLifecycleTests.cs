using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

/// <summary>Whole-life scenarios from the M6 reviews: upgrades, failures, a game that has been run, folders deleted by hand.</summary>
public sealed class ModLifecycleTests
{
    private static ModInstaller Installer() => new(new FakeProbe());

    private static ModRemover Remover() => new(new FakeProbe());

    private static string ManifestPath(string game) => Path.Combine(game, "BepInEx", "GhCoach", "install.json");

    [Fact]
    public void A_failed_upgrade_puts_the_previous_version_back_and_leaves_nothing_behind()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp, "0.2.0", name: "older"));
        var before = Tree.Snapshot(game);

        SetupResult result;
        using (new FileStream(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Contracts.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
            result = Installer().Install(game, FakeBundle.Create(temp, "0.3.0", name: "newer"));

        Assert.True(result.Outcome is SetupOutcome.Failed or SetupOutcome.AccessDenied);
        Assert.Equal(before, Tree.Snapshot(game));
        Assert.Equal("0.2.0", result.Status!.PluginVersion);
    }

    [Fact]
    public void Install_then_upgrade_then_remove_restores_the_exact_tree()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var before = Tree.Snapshot(game);

        Installer().Install(game, FakeBundle.Create(temp, "0.2.0", name: "older"));
        Installer().Install(game, FakeBundle.Create(temp, "0.3.0", name: "newer"));
        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Refuses_to_downgrade_unless_forced()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp, "0.3.0", name: "newer"));
        var older = FakeBundle.Create(temp, "0.2.0", name: "older");
        var before = Tree.Snapshot(game);

        var refused = Installer().Install(game, older);
        var treeAfterRefusal = Tree.Snapshot(game);
        var forced = Installer().Install(game, older, force: true);

        Assert.Equal(SetupOutcome.Conflict, refused.Outcome);
        Assert.Equal(before, treeAfterRefusal);
        Assert.Equal(SetupOutcome.Updated, forced.Outcome);
        Assert.Equal("0.2.0", forced.Status!.PluginVersion);
    }

    [Fact]
    public void Remove_works_when_folders_were_deleted_by_hand()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var before = Tree.Snapshot(game);
        Installer().Install(game, FakeBundle.Create(temp));
        Directory.Delete(Path.Combine(game, "BepInEx", "plugins", "GhCoach"), recursive: true);
        Directory.Delete(Path.Combine(game, "BepInEx", "core"), recursive: true);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Remove_clears_what_bepinex_made_by_running_when_ghcoach_added_it()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var before = Tree.Snapshot(game);
        Installer().Install(game, FakeBundle.Create(temp));
        Files.Write(Path.Combine(game, "BepInEx", "LogOutput.log"), "log");
        Files.Write(Path.Combine(game, "BepInEx", "config", "BepInEx.cfg"), "[Logging]");
        Files.Write(Path.Combine(game, "BepInEx", "cache", "chainloader.dat"), "cache");
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "patchers"));

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Theory]
    [InlineData("config/Other.Mod.cfg")]
    [InlineData("monomod/patch.mm.dll")]
    [InlineData("patchers/Patcher.dll")]
    [InlineData("scripts/run.csx")]
    public void Keeps_bepinex_when_any_other_mod_has_left_files_in_it(string otherFile)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp));
        var other = Files.Write(Path.Combine(game, "BepInEx", otherFile.Replace('/', Path.DirectorySeparatorChar)), "other mod");

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.True(File.Exists(other));
        Assert.True(File.Exists(Path.Combine(game, "winhttp.dll")));
    }

    [Fact]
    public void Journals_survive_a_remove_and_a_second_install_and_remove()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var bundle = FakeBundle.Create(temp);
        Installer().Install(game, bundle);
        var journal = Files.Write(Path.Combine(game, "BepInEx", "GhCoach", "journal-1.ndjson"), "{}");
        Remover().Remove(game);

        Installer().Install(game, bundle);
        Remover().Remove(game);

        Assert.True(File.Exists(journal));
        Assert.False(File.Exists(ManifestPath(game)));
    }

    [Fact]
    public void Brings_back_a_loader_file_that_ghcoach_added_and_that_went_missing()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var bundle = FakeBundle.Create(temp);
        Installer().Install(game, bundle);
        File.Delete(Path.Combine(game, "BepInEx", "core", "0Harmony.dll"));

        var result = Installer().Install(game, bundle);

        Assert.Equal(SetupOutcome.Updated, result.Outcome);
        Assert.True(File.Exists(Path.Combine(game, "BepInEx", "core", "0Harmony.dll")));
    }

    [Fact]
    public void Status_says_why_an_unusable_manifest_is_unusable()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Files.Write(ManifestPath(game), "{");

        var status = new ModStatusReader(new FakeProbe()).Read(game);

        Assert.False(status.PluginInstalled);
        Assert.False(string.IsNullOrWhiteSpace(status.ManifestError));
    }

    [Fact]
    public void An_install_that_succeeds_leaves_no_backup_or_temp_files()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Installer().Install(game, FakeBundle.Create(temp, "0.2.0", name: "older"));
        Installer().Install(game, FakeBundle.Create(temp, "0.3.0", name: "newer"));

        var leftovers = Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".ghcoach-bak", StringComparison.Ordinal) || path.EndsWith(".ghcoach-tmp", StringComparison.Ordinal));

        Assert.Empty(leftovers);
    }
}
