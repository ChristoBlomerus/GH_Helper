using System.Text.Json;
using GhCoach.Host;
using GhCoach.Setup;

namespace GhCoach.Host.Tests;

public sealed class ModCommandTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghcoach-modcmd-" + Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly string _bundle;

    public ModCommandTests()
    {
        _game = Path.Combine(_root, "game");
        Write(Path.Combine(_game, "GH.exe"), "exe");
        _bundle = Path.Combine(_root, "game-mod");
        Write(Path.Combine(_bundle, "bundle.json"), """{"pluginVersion":"0.2.0","bepinexVersion":"5.4.23.6"}""");
        Write(Path.Combine(_bundle, "plugin", "GhCoach.Bridge.dll"), "bridge");
        Write(Path.Combine(_bundle, "bepinex", "doorstop_config.ini"), "[UnityDoorstop]");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private sealed class NoSteam : ISteamRegistry
    {
        public string? SteamPath => null;
    }

    private sealed class Probe(bool running) : IGameProcessProbe
    {
        public bool IsRunning(string gameDirectory) => running;
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private (int Code, string Out, string Err) Run(bool running = false, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var code = ModCommand.Run(args, stdout, stderr, new NoSteam(), new Probe(running), _bundle);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Status_prints_one_json_line_and_exits_0()
    {
        var (code, output, _) = Run(false, "status", "--game-dir", _game, "--json");

        Assert.Equal(0, code);
        using var json = JsonDocument.Parse(output);
        Assert.True(json.RootElement.GetProperty("gameFound").GetBoolean());
        Assert.False(json.RootElement.GetProperty("pluginInstalled").GetBoolean());
        Assert.Equal("None", json.RootElement.GetProperty("loader").GetString());
    }

    [Fact]
    public void Status_in_text_says_what_is_installed()
    {
        var (code, output, _) = Run(false, "status", "--game-dir", _game);

        Assert.Equal(0, code);
        Assert.Contains("GhCoach isn't installed", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Status_of_a_folder_without_the_game_exits_3()
    {
        var (code, output, _) = Run(false, "status", "--game-dir", _root);

        Assert.Equal(ExitCodes.GameNotFound, code);
        Assert.Contains("GH.exe", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_game_dir_and_without_steam_it_exits_3_with_json()
    {
        var (code, output, _) = Run(false, "install", "--json");

        Assert.Equal(ExitCodes.GameNotFound, code);
        using var json = JsonDocument.Parse(output);
        Assert.Equal("GameNotFound", json.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(3, json.RootElement.GetProperty("exitCode").GetInt32());
    }

    [Fact]
    public void Install_then_status_then_remove_round_trips()
    {
        var install = Run(false, "install", "--game-dir", _game, "--json");
        var status = Run(false, "status", "--game-dir", _game, "--json");
        var remove = Run(false, "remove", "--game-dir", _game, "--json");

        Assert.Equal(0, install.Code);
        using (var json = JsonDocument.Parse(install.Out))
            Assert.Equal("Installed", json.RootElement.GetProperty("outcome").GetString());
        using (var json = JsonDocument.Parse(status.Out))
        {
            Assert.True(json.RootElement.GetProperty("pluginInstalled").GetBoolean());
            Assert.Equal("0.2.0", json.RootElement.GetProperty("pluginVersion").GetString());
        }
        Assert.Equal(0, remove.Code);
        Assert.False(File.Exists(Path.Combine(_game, "BepInEx", "plugins", "GhCoach", "GhCoach.Bridge.dll")));
    }

    [Fact]
    public void Install_takes_the_bundle_from_the_command_line()
    {
        var elsewhere = Path.Combine(_root, "other-bundle");
        Directory.CreateDirectory(elsewhere);

        var (code, output, _) = Run(false, "install", "--game-dir", _game, "--bundle", elsewhere);

        Assert.Equal(ExitCodes.Error, code);
        Assert.Contains("bundle.json", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Install_exits_4_while_the_game_runs_and_5_for_a_conflict()
    {
        var running = Run(true, "install", "--game-dir", _game);
        Write(Path.Combine(_game, "winhttp.dll"), "someone else's");
        var conflict = Run(false, "install", "--game-dir", _game);

        Assert.Equal(ExitCodes.GameRunning, running.Code);
        Assert.Equal(ExitCodes.Conflict, conflict.Code);
    }

    [Fact]
    public void Force_is_accepted_by_install_only()
    {
        Assert.Equal(0, Run(false, "install", "--game-dir", _game, "--force").Code);
        Assert.Equal(2, Run(false, "remove", "--game-dir", _game, "--force").Code);
    }

    [Theory]
    [InlineData]
    [InlineData("explode")]
    [InlineData("status", "--bogus")]
    [InlineData("status", "--game-dir")]
    [InlineData("status", "--game-dir", "--json")]
    [InlineData("install", "--bundle", " ")]
    public void Misuse_exits_2_and_prints_the_usage_on_stderr(params string[] args)
    {
        var (code, output, error) = Run(false, args);

        Assert.Equal(2, code);
        Assert.Equal("", output);
        Assert.Contains("Usage: GhCoach.Host mod", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Json_output_is_exactly_one_line()
    {
        var install = Run(false, "install", "--game-dir", _game, "--json").Out;
        var status = Run(false, "status", "--game-dir", _game, "--json").Out;

        Assert.Single(install.TrimEnd().Split((char)10));
        Assert.Single(status.TrimEnd().Split((char)10));
    }

    [Theory]
    [InlineData("status")]
    [InlineData("remove")]
    public void The_bundle_option_belongs_to_install_only(string command)
    {
        var (code, _, error) = Run(false, command, "--game-dir", _game, "--bundle", _bundle);

        Assert.Equal(2, code);
        Assert.Contains("--bundle", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_folder_that_is_not_a_valid_path_is_reported_not_thrown()
    {
        var (code, output, _) = Run(false, "status", "--game-dir", "C:\bad|path");

        Assert.Equal(ExitCodes.GameNotFound, code);
        Assert.Contains("GH.exe", output, StringComparison.Ordinal);
    }
}
