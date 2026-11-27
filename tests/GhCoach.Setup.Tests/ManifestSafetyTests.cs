using System.Diagnostics;
using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

/// <summary>
/// install.json is data on disk, so remove treats every entry as hostile: only GhCoach's own files may ever be deleted, whatever the
/// manifest says (security review of M6).
/// </summary>
public sealed class ManifestSafetyTests
{
    private static string ManifestPath(string game) => Path.Combine(game, "BepInEx", "GhCoach", "install.json");

    private static void WriteManifest(string game, string filesJson, bool bepinexAdded = false) =>
        Files.Write(ManifestPath(game), "{\"schema\":1,\"pluginVersion\":\"0.2.0\",\"bepinexVersion\":\"5.4.23.6\",\"bepinexAdded\":" + (bepinexAdded ? "true" : "false") + ",\"files\":" + filesJson + ",\"directories\":[]}");

    private static ModRemover Remover() => new(new FakeProbe());

    [Theory]
    [InlineData("GH.exe::$DATA")]
    [InlineData("gh.EXE::$DATA")]
    [InlineData("BepInEx/plugins/GhCoach/GhCoach.Bridge.dll:stream")]
    [InlineData("UnityPlayer.dll")]
    [InlineData("MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll")]
    [InlineData("GH_Data/Managed/Assembly-CSharp.dll")]
    [InlineData("BepInEx/plugins/GhCoach/../../../UnityPlayer.dll")]
    [InlineData("BepInEx/plugins/GhCoach/../../core/BepInEx.dll")]
    [InlineData("BepInEx/plugins/CON")]
    [InlineData("BepInEx/plugins/aux.txt")]
    [InlineData("BepInEx/plugins/GhCoach/x.")]
    [InlineData("BepInEx/plugins/GhCoach/x ")]
    [InlineData("BepInEx/plugins/GhCoach/a*b.dll")]
    [InlineData("BepInEx/GH~1.EXE")]
    public void Refuses_a_manifest_entry_that_is_not_one_of_ghcoachs_own_kinds_of_file(string entry)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Files.Write(Path.Combine(game, "UnityPlayer.dll"), "unity");
        Files.Write(Path.Combine(game, "MonoBleedingEdge", "EmbedRuntime", "mono-2.0-bdwgc.dll"), "mono");
        Files.Write(Path.Combine(game, "GH_Data", "Managed", "Assembly-CSharp.dll"), "game code");
        FakeGame.AddBepInEx(game);
        WriteManifest(game, "[\"" + entry + "\"]");
        var before = Tree.Snapshot(game);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.Equal(before, Tree.Snapshot(game));
    }

    [Theory]
    [InlineData("winhttp.dll")]
    [InlineData("doorstop_config.ini")]
    [InlineData(".doorstop_version")]
    [InlineData("changelog.txt")]
    [InlineData("BepInEx/core/BepInEx.dll")]
    [InlineData("BepInEx/plugins/GhCoach/GhCoach.Bridge.dll")]
    public void Accepts_the_kinds_of_file_an_install_really_adds(string entry)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Files.Write(Path.Combine(game, entry.Replace('/', Path.DirectorySeparatorChar)), "x");
        WriteManifest(game, "[\"" + entry + "\"]", bepinexAdded: true);

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Removed, result.Outcome);
        Assert.False(File.Exists(Path.Combine(game, entry.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Theory]
    [InlineData("[null]")]
    [InlineData("[\"\"]")]
    [InlineData("[\"  \"]")]
    [InlineData("[1]")]
    public void Reports_a_manifest_with_unusable_entries_instead_of_crashing(string filesJson)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        WriteManifest(game, filesJson);

        var status = new ModStatusReader(new FakeProbe()).Read(game);
        var removed = Remover().Remove(game);
        var installed = new ModInstaller(new FakeProbe()).Install(game, FakeBundle.Create(temp));

        Assert.False(status.PluginInstalled);
        Assert.Equal(SetupOutcome.Failed, removed.Outcome);
        Assert.Equal(SetupOutcome.Failed, installed.Outcome);
    }

    [Fact]
    public void Does_not_delete_through_a_junction_that_leads_out_of_the_game_folder()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var outside = Files.Write(temp.Combine("Documents", "GhCoach.Bridge.dll"), "precious");
        Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins"));
        MakeJunction(Path.Combine(game, "BepInEx", "plugins", "GhCoach"), temp.Combine("Documents"));
        WriteManifest(game, "[\"BepInEx/plugins/GhCoach/GhCoach.Bridge.dll\"]");

        var result = Remover().Remove(game);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void Does_not_install_through_a_junction_that_leads_out_of_the_game_folder()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game);
        Directory.CreateDirectory(temp.Combine("Elsewhere"));
        Directory.Delete(Path.Combine(game, "BepInEx", "plugins"));
        MakeJunction(Path.Combine(game, "BepInEx", "plugins"), temp.Combine("Elsewhere"));

        var result = new ModInstaller(new FakeProbe()).Install(game, FakeBundle.Create(temp));

        Assert.True(result.Outcome is SetupOutcome.Failed or SetupOutcome.Conflict);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Combine("Elsewhere")));
    }

    [Theory]
    [InlineData(@"\\server\share\Gloomhaven")]
    [InlineData(@"\\?\C:\Gloomhaven")]
    [InlineData("//server/share/Gloomhaven")]
    public void Refuses_a_game_folder_on_the_network_or_with_a_device_prefix(string path)
    {
        using var temp = new TempDirectory();
        var install = new ModInstaller(new FakeProbe()).Install(path, FakeBundle.Create(temp));
        var remove = Remover().Remove(path);

        Assert.Equal(SetupOutcome.GameNotFound, install.Outcome);
        Assert.Equal(SetupOutcome.GameNotFound, remove.Outcome);
        Assert.False(GameLocator.IsGameDirectory(path));
    }

    [Fact]
    public void Treats_the_game_as_running_while_its_exe_is_locked_against_writes()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var probe = new GameProcessProbe();

        Assert.False(probe.IsRunning(game));
        using (new FileStream(Path.Combine(game, GameLocator.GameExe), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.True(probe.IsRunning(game));
        Assert.False(probe.IsRunning(game));
    }

    private static void MakeJunction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
