using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

/// <summary>
/// The gaming PC already has the plugin, copied there by hand over the share, with no manifest. The installer must take those files over
/// (docs/phase-1-plan.md §3.4: files with our names count as ours), but keep a newer test build unless told otherwise.
/// </summary>
public sealed class ModInstallerAdoptionTests
{
    private static ModInstaller Installer() => new(new FakeProbe());

    private static string PluginFile(string game, string name) => Path.Combine(game, "BepInEx", "plugins", "GhCoach", name);

    [Fact]
    public void Takes_over_plugin_files_that_were_copied_by_hand_and_lists_them_in_the_manifest()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Files.WriteAssembly(PluginFile(game, "GhCoach.Bridge.dll"), "GhCoach.Bridge", new Version(0, 1, 0, 0));
        Files.Write(PluginFile(game, "GhCoach.Contracts.dll"), "old contracts");

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Installed, result.Outcome);
        Assert.Equal("bridge 0.2.0", File.ReadAllText(PluginFile(game, "GhCoach.Bridge.dll")));
        Assert.Equal("contracts 0.2.0", File.ReadAllText(PluginFile(game, "GhCoach.Contracts.dll")));
        Assert.True(result.Status!.PluginInstalled);
        Assert.Contains("\"BepInEx/plugins/GhCoach/GhCoach.Bridge.dll\"", File.ReadAllText(Path.Combine(game, "BepInEx", "GhCoach", "install.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_a_newer_plugin_than_the_bundled_one_unless_forced()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Files.WriteAssembly(PluginFile(game, "GhCoach.Bridge.dll"), "GhCoach.Bridge", new Version(9, 0, 0, 0));
        var before = Tree.Snapshot(game);
        var bundle = FakeBundle.Create(temp);

        var refused = Installer().Install(game, bundle);
        var treeAfterRefusal = Tree.Snapshot(game).Where(entry => !entry.Contains("game-mod", StringComparison.Ordinal));
        var forced = Installer().Install(game, bundle, force: true);

        Assert.Equal(SetupOutcome.Conflict, refused.Outcome);
        Assert.Contains("newer", refused.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, treeAfterRefusal);
        Assert.Equal(SetupOutcome.Installed, forced.Outcome);
        Assert.Equal("bridge 0.2.0", File.ReadAllText(PluginFile(game, "GhCoach.Bridge.dll")));
    }

    [Fact]
    public void Replaces_an_older_or_unreadable_plugin_without_asking()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Files.Write(PluginFile(game, "GhCoach.Bridge.dll"), "not an assembly");

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Installed, result.Outcome);
    }

    [Fact]
    public void Remove_leaves_a_file_added_to_the_plugin_folder_after_the_install_alone()
    {
        // An install makes the folder match the bundle (see ModInstallerCleanupTests); an uninstall removes only what the manifest lists.
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);

        Installer().Install(game, FakeBundle.Create(temp));
        var extra = Files.Write(PluginFile(game, "Notes.txt"), "mine");
        new ModRemover(new FakeProbe()).Remove(game);

        Assert.True(File.Exists(extra));
        Assert.False(File.Exists(PluginFile(game, "GhCoach.Bridge.dll")));
    }

    [Fact]
    public void Remove_clears_ghcoachs_own_plugin_folder_even_though_it_was_there_before_the_install()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Files.Write(PluginFile(game, "GhCoach.Bridge.dll"), "old");
        Installer().Install(game, FakeBundle.Create(temp));

        new ModRemover(new FakeProbe()).Remove(game);

        Assert.False(Directory.Exists(Path.Combine(game, "BepInEx", "plugins", "GhCoach")));
        Assert.True(Directory.Exists(Path.Combine(game, "BepInEx", "plugins")));
    }
}
