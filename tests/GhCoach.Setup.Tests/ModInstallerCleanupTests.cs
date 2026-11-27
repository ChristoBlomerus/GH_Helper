using System.Security.Cryptography;
using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

/// <summary>
/// Old copies of the plugin outside its own folder (from manual drops) make the game load the wrong assembly, so an install moves them
/// aside; its own folder is made to match the bundle. Nothing that belongs to another mod is touched.
/// </summary>
public sealed class ModInstallerCleanupTests
{
    private static ModInstaller Installer() => new(new FakeProbe());

    private static string Plugins(string game, params string[] parts) => Path.Combine([game, "BepInEx", "plugins", .. parts]);

    private static string OldPlugins(string game) => Path.Combine(game, "BepInEx", "GhCoach", "old-plugins");

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static (string Game, string Bridge, string Contracts) GameWithStrayCopies(TempDirectory temp)
    {
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game, otherPlugin: true);
        var bridge = Plugins(game, "GhCoach.Bridge.dll");
        var contracts = Plugins(game, "GhCoach.Contracts.dll");
        Files.WriteAssembly(bridge, "GhCoach.Bridge", new Version(0, 1, 0));
        Files.WriteAssembly(contracts, "GhCoach.Contracts", new Version(0, 1, 0));
        return (game, bridge, contracts);
    }

    [Fact]
    public void Moves_old_copies_in_the_plugins_folder_aside_and_installs_the_new_ones()
    {
        using var temp = new TempDirectory();
        var (game, bridge, contracts) = GameWithStrayCopies(temp);
        var bridgeHash = Hash(bridge);
        var contractsHash = Hash(contracts);

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Installed, result.Outcome);
        Assert.False(File.Exists(bridge));
        Assert.False(File.Exists(contracts));
        var kept = Directory.GetFiles(OldPlugins(game), "*.dll", SearchOption.AllDirectories);
        Assert.Equal(2, kept.Length);
        Assert.Contains(kept, path => Path.GetFileName(path) == "GhCoach.Bridge.dll" && Hash(path) == bridgeHash);
        Assert.Contains(kept, path => Path.GetFileName(path) == "GhCoach.Contracts.dll" && Hash(path) == contractsHash);
        Assert.True(File.Exists(Plugins(game, "GhCoach", "GhCoach.Bridge.dll")));
        Assert.Contains("old-plugins", result.Message, StringComparison.Ordinal);
        Assert.Contains("GhCoach.Contracts.dll", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Does_not_touch_another_mods_files()
    {
        using var temp = new TempDirectory();
        var (game, _, _) = GameWithStrayCopies(temp);
        Files.Write(Plugins(game, "AnotherMod.dll"), "another");
        Files.Write(Plugins(game, "0Harmony.dll"), "shared library");
        var others = new[] { Plugins(game, "OtherMod", "OtherMod.dll"), Plugins(game, "AnotherMod.dll"), Plugins(game, "0Harmony.dll") };
        var before = others.Select(Hash).ToList();

        Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(before, others.Select(Hash).ToList());
    }

    [Fact]
    public void Moves_a_copy_that_sits_in_another_mods_folder_but_leaves_that_mods_own_files()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game, otherPlugin: true);
        var inOtherFolder = Plugins(game, "OtherMod", "GhCoach.Contracts.dll");
        Files.WriteAssembly(inOtherFolder, "GhCoach.Contracts", new Version(0, 1, 0));

        Installer().Install(game, FakeBundle.Create(temp));

        Assert.False(File.Exists(inOtherFolder));
        Assert.True(File.Exists(Plugins(game, "OtherMod", "OtherMod.dll")));
        Assert.Single(Directory.GetFiles(OldPlugins(game), "GhCoach.Contracts.dll", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("not-an-assembly")]
    [InlineData("another-assembly")]
    public void Leaves_a_file_with_our_name_that_is_not_our_assembly_and_says_so(string kind)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        var impostor = Plugins(game, "GhCoach.Contracts.dll");
        if (kind == "not-an-assembly")
            Files.Write(impostor, "text, not a dll");
        else
            Files.WriteAssembly(impostor, "SomeoneElsesLibrary", new Version(1, 0, 0));
        var hash = Hash(impostor);

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Installed, result.Outcome);
        Assert.True(File.Exists(impostor));
        Assert.Equal(hash, Hash(impostor));
        Assert.False(Directory.Exists(OldPlugins(game)));
        Assert.Contains("left alone", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Makes_its_own_folder_match_the_bundle_by_removing_files_the_bundle_does_not_have()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        var bundle = FakeBundle.Create(temp);
        Installer().Install(game, bundle);
        Files.Write(Plugins(game, "GhCoach", "Leftover.dll"), "from an older version");
        Files.Write(Plugins(game, "GhCoach", "sub", "note.txt"), "dropped in by hand");

        var result = Installer().Install(game, FakeBundle.Create(temp, pluginVersion: "0.2.1", name: "game-mod-2"));

        Assert.Equal(SetupOutcome.Updated, result.Outcome);
        Assert.False(File.Exists(Plugins(game, "GhCoach", "Leftover.dll")));
        Assert.False(File.Exists(Plugins(game, "GhCoach", "sub", "note.txt")));
        Assert.Equal(
            ["GhCoach.Bridge.dll", "GhCoach.Contracts.dll"],
            Directory.GetFiles(Plugins(game, "GhCoach"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Contains("Leftover.dll", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Cleans_up_even_when_the_same_version_is_already_installed_and_then_has_nothing_left_to_do()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        var bundle = FakeBundle.Create(temp);
        Assert.Equal(SetupOutcome.Installed, Installer().Install(game, bundle).Outcome);
        var stray = Plugins(game, "GhCoach.Bridge.dll");
        Files.WriteAssembly(stray, "GhCoach.Bridge", new Version(0, 1, 0));

        var cleaned = Installer().Install(game, bundle);
        var again = Installer().Install(game, bundle);

        Assert.Equal(SetupOutcome.Updated, cleaned.Outcome);
        Assert.False(File.Exists(stray));
        Assert.Equal(SetupOutcome.AlreadyInstalled, again.Outcome);
    }

    [Fact]
    public void A_failure_part_way_puts_everything_back_including_the_old_copies()
    {
        using var temp = new TempDirectory();
        var (game, _, _) = GameWithStrayCopies(temp);
        // A file where the old-plugins folder has to go makes the move fail after the new files have already been copied in.
        Files.Write(OldPlugins(game), "in the way");
        var before = Tree.Snapshot(game);

        var result = Installer().Install(game, FakeBundle.Create(temp));

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Fact]
    public void Puts_moved_copies_under_old_plugins_in_a_dated_folder_keeping_their_place_under_plugins()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Files.WriteAssembly(Plugins(game, "OtherMod", "GhCoach.Contracts.dll"), "GhCoach.Contracts", new Version(0, 1, 0));

        Installer().Install(game, FakeBundle.Create(temp));

        var moved = Directory.GetFiles(OldPlugins(game), "*", SearchOption.AllDirectories).Single();
        var relative = Path.GetRelativePath(OldPlugins(game), moved).Split(Path.DirectorySeparatorChar);
        Assert.Matches(@"^\d{8}-\d{6}Z(-\d+)?$", relative[0]);
        Assert.Equal(["OtherMod", "GhCoach.Contracts.dll"], relative[1..]);
    }

    [Fact]
    public void Never_replaces_a_copy_that_an_earlier_install_already_moved_aside()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        var bundle = FakeBundle.Create(temp);
        var stray = Plugins(game, "GhCoach.Bridge.dll");
        Files.WriteAssembly(stray, "GhCoach.Bridge", new Version(0, 1, 0));
        Installer().Install(game, bundle);
        Files.WriteAssembly(stray, "GhCoach.Bridge", new Version(0, 1, 1));

        Installer().Install(game, bundle);
        Files.WriteAssembly(stray, "GhCoach.Bridge", new Version(0, 1, 2));
        Installer().Install(game, bundle);

        Assert.Equal(3, Directory.GetFiles(OldPlugins(game), "GhCoach.Bridge.dll", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void Leaves_the_temporary_and_backup_files_of_a_crashed_install_alone()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Installer().Install(game, FakeBundle.Create(temp));
        var leftovers = new[]
        {
            Files.Write(Plugins(game, "GhCoach", "GhCoach.Bridge.dll.ghcoach-bak"), "the only copy"),
            Files.Write(Plugins(game, "GhCoach", "Old.dll.ghcoach-tmp"), "half written"),
        };

        Installer().Install(game, FakeBundle.Create(temp, pluginVersion: "0.2.1", name: "game-mod-2"));

        Assert.All(leftovers, path => Assert.True(File.Exists(path)));
    }

    [Fact]
    public void Does_not_replace_a_backup_that_is_already_there_when_it_has_to_make_one()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Installer().Install(game, FakeBundle.Create(temp));
        var leftover = Files.Write(Plugins(game, "GhCoach", "GhCoach.Bridge.dll.ghcoach-bak"), "the only copy");

        Installer().Install(game, FakeBundle.Create(temp, pluginVersion: "0.2.1", name: "game-mod-2"));

        Assert.Equal("the only copy", File.ReadAllText(leftover));
    }

    [Fact]
    public void Removes_the_folders_it_empties_in_its_own_folder_so_an_uninstall_can_remove_the_folder()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Installer().Install(game, FakeBundle.Create(temp));
        Files.Write(Plugins(game, "GhCoach", "sub", "deeper", "note.txt"), "by hand");

        Installer().Install(game, FakeBundle.Create(temp, pluginVersion: "0.2.1", name: "game-mod-2"));
        new ModRemover(new FakeProbe()).Remove(game);

        Assert.False(Directory.Exists(Plugins(game, "GhCoach")));
    }

    [Fact]
    public void Does_not_report_a_file_that_a_manifest_lists_but_that_is_already_gone()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Installer().Install(game, FakeBundle.Create(temp));
        // The next bundle has no Contracts file, and the one the manifest lists was deleted by hand.
        var smaller = FakeBundle.Create(temp, pluginVersion: "0.2.1", name: "game-mod-2");
        File.Delete(Path.Combine(temp.Combine("game-mod-2"), "plugin", "GhCoach.Contracts.dll"));
        File.Delete(Plugins(game, "GhCoach", "GhCoach.Contracts.dll"));

        var result = Installer().Install(game, ModBundle.Open(temp.Combine("game-mod-2")));

        Assert.DoesNotContain("GhCoach.Contracts.dll", result.Message, StringComparison.Ordinal);
        Assert.NotNull(smaller);
    }

    [Fact]
    public void Removing_the_plugin_keeps_the_old_copies_that_were_moved_aside()
    {
        using var temp = new TempDirectory();
        var (game, _, _) = GameWithStrayCopies(temp);
        Installer().Install(game, FakeBundle.Create(temp));

        var result = new ModRemover(new FakeProbe()).Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.Equal(2, Directory.GetFiles(OldPlugins(game), "*.dll", SearchOption.AllDirectories).Length);
        Assert.False(Directory.Exists(Plugins(game, "GhCoach")));
    }
}
