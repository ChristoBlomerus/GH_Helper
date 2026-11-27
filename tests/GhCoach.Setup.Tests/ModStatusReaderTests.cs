using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

public sealed class ModStatusReaderTests
{
    private static ModStatus Read(string game, bool running = false) => new ModStatusReader(new FakeProbe(running)).Read(game);

    [Fact]
    public void Reports_a_clean_game_as_having_no_loader_and_no_plugin()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);

        var status = Read(game);

        Assert.True(status.GameFound);
        Assert.False(status.GameRunning);
        Assert.Equal(LoaderKind.None, status.Loader);
        Assert.False(status.PluginInstalled);
        Assert.Null(status.PluginVersion);
        Assert.Null(status.ConflictReason);
    }

    [Fact]
    public void Reports_a_folder_without_the_game_exe_as_not_found()
    {
        using var temp = new TempDirectory();

        var status = Read(temp.Path);

        Assert.False(status.GameFound);
        Assert.Equal(temp.Path, status.GameDirectory);
    }

    [Fact]
    public void Reports_a_running_game()
    {
        using var temp = new TempDirectory();

        Assert.True(Read(FakeGame.Create(temp), running: true).GameRunning);
    }

    [Fact]
    public void Reads_the_version_of_an_existing_bepinex_5()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game, "5.4.21.0");

        var status = Read(game);

        Assert.Equal(LoaderKind.BepInEx5, status.Loader);
        Assert.Equal("5.4.21.0", status.LoaderVersion);
        Assert.Null(status.ConflictReason);
    }

    [Theory]
    [InlineData("6.0.0.0")]
    [InlineData("4.0.0.0")]
    public void Treats_any_other_bepinex_major_version_as_another_loader(string version)
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        FakeGame.AddBepInEx(game, version);

        var status = Read(game);

        Assert.Equal(LoaderKind.Other, status.Loader);
        Assert.False(string.IsNullOrWhiteSpace(status.ConflictReason));
    }

    [Fact]
    public void Treats_a_bepinex_dll_that_cannot_be_read_as_another_loader()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Files.Write(Path.Combine(game, "winhttp.dll"), "doorstop");
        Files.Write(Path.Combine(game, "BepInEx", "core", "BepInEx.dll"), "not an assembly");

        var status = Read(game);

        Assert.Equal(LoaderKind.Other, status.Loader);
        Assert.Contains("BepInEx", status.ConflictReason, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_the_installed_plugin_and_its_version()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        new ModInstaller(new FakeProbe()).Install(game, FakeBundle.Create(temp, "0.2.0"));

        var status = Read(game);

        Assert.True(status.PluginInstalled);
        Assert.Equal("0.2.0", status.PluginVersion);
        Assert.True(status.BepInExAddedByGhCoach);
    }

    [Fact]
    public void Reports_the_plugin_as_not_installed_when_one_of_its_files_is_missing()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        new ModInstaller(new FakeProbe()).Install(game, FakeBundle.Create(temp));
        File.Delete(Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Contracts.dll"));

        Assert.False(Read(game).PluginInstalled);
    }

    [Fact]
    public void Reports_an_unreadable_manifest_as_not_installed()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        Files.Write(Path.Combine(game, "BepInEx", "GhCoach", "install.json"), "{");

        Assert.False(Read(game).PluginInstalled);
    }

    [Fact]
    public void The_real_process_probe_does_not_see_a_game_running_from_a_scratch_folder()
    {
        using var temp = new TempDirectory();

        Assert.False(new GameProcessProbe().IsRunning(FakeGame.Create(temp)));
    }
}
