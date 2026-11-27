using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

public sealed class ModBundleTests
{
    [Fact]
    public void Open_reads_the_versions_and_lists_the_files_with_forward_slashes()
    {
        using var temp = new TempDirectory();

        var bundle = FakeBundle.Create(temp, "0.4.1", "5.4.23.6");

        Assert.Equal("0.4.1", bundle.Info.PluginVersion);
        Assert.Equal("5.4.23.6", bundle.Info.BepInExVersion);
        Assert.Equal(FakeBundle.BepInExFiles.Order(StringComparer.Ordinal), bundle.BepInExFiles.Order(StringComparer.Ordinal));
        Assert.Equal(["GhCoach.Bridge.dll", "GhCoach.Contracts.dll"], bundle.PluginFiles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Open_refuses_a_folder_without_bundle_json()
    {
        using var temp = new TempDirectory();
        Files.Write(temp.Combine("b", "plugin", "GhCoach.Bridge.dll"), "x");

        Assert.Throws<InvalidDataException>(() => ModBundle.Open(temp.Combine("b")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"pluginVersion\":\"\",\"bepinexVersion\":\"5.4.23.6\"}")]
    public void Open_refuses_a_bundle_json_without_both_versions(string json)
    {
        using var temp = new TempDirectory();
        Files.Write(temp.Combine("b", "bundle.json"), json);
        Files.Write(temp.Combine("b", "plugin", "GhCoach.Bridge.dll"), "x");

        Assert.Throws<InvalidDataException>(() => ModBundle.Open(temp.Combine("b")));
    }

    [Fact]
    public void Open_refuses_a_bundle_without_plugin_files()
    {
        using var temp = new TempDirectory();
        Files.Write(temp.Combine("b", "bundle.json"), "{\"pluginVersion\":\"0.2.0\",\"bepinexVersion\":\"5.4.23.6\"}");

        Assert.Throws<InvalidDataException>(() => ModBundle.Open(temp.Combine("b")));
    }

    [Fact]
    public void Open_refuses_a_bundle_without_the_bepinex_folder()
    {
        using var temp = new TempDirectory();
        Files.Write(temp.Combine("b", "bundle.json"), "{\"pluginVersion\":\"0.2.0\",\"bepinexVersion\":\"5.4.23.6\"}");
        Files.Write(temp.Combine("b", "plugin", "GhCoach.Bridge.dll"), "x");

        var ex = Assert.Throws<InvalidDataException>(() => ModBundle.Open(temp.Combine("b")));

        Assert.Contains("BepInEx", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_installer_reports_a_bundle_that_vanished_instead_of_crashing()
    {
        using var temp = new TempDirectory();
        var game = FakeGame.Create(temp);
        var bundle = FakeBundle.Create(temp);
        Directory.Delete(Path.Combine(bundle.Root, "plugin"), recursive: true);

        var result = new ModInstaller(new FakeProbe()).Install(game, bundle);

        Assert.Equal(SetupOutcome.Failed, result.Outcome);
        Assert.Equal(ExitCodes.Error, result.ExitCode);
    }

    [Fact]
    public void The_allowlist_accepts_a_complete_bundle()
    {
        using var temp = new TempDirectory();
        var bundle = FakeBundle.Create(temp);

        Assert.Empty(BundleAllowlist.Check(bundle.Root, FakeBundle.BepInExFiles));
    }

    [Theory]
    [InlineData("bepinex/Assembly-CSharp.dll")]
    [InlineData("bepinex/BepInEx/core/ScenarioRuleLibrary.dll")]
    [InlineData("plugin/GH.Runtime.dll")]
    [InlineData("SharedLibrary.dll")]
    [InlineData("licenses/../escape.txt")]
    public void The_allowlist_flags_any_file_that_is_not_ours_to_ship(string relativePath)
    {
        using var temp = new TempDirectory();
        var bundle = FakeBundle.Create(temp);
        Files.Write(Path.Combine(bundle.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)), "x");

        var problems = BundleAllowlist.Check(bundle.Root, FakeBundle.BepInExFiles);

        Assert.NotEmpty(problems);
    }

    [Theory]
    [InlineData("plugin/GhCoach.Bridge.dll")]
    [InlineData("plugin/GhCoach.Contracts.dll")]
    [InlineData("bepinex/winhttp.dll")]
    [InlineData("bundle.json")]
    public void The_allowlist_flags_a_missing_required_file(string relativePath)
    {
        using var temp = new TempDirectory();
        var bundle = FakeBundle.Create(temp);
        File.Delete(Path.Combine(bundle.Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

        Assert.Contains(BundleAllowlist.Check(bundle.Root, FakeBundle.BepInExFiles), problem => problem.Contains(relativePath, StringComparison.Ordinal));
    }

    [Fact]
    public void The_allowlist_accepts_licence_texts()
    {
        using var temp = new TempDirectory();
        var bundle = FakeBundle.Create(temp);
        Files.Write(Path.Combine(bundle.Root, "licenses", "BepInEx-LICENSE.txt"), "LGPL");

        Assert.Empty(BundleAllowlist.Check(bundle.Root, FakeBundle.BepInExFiles));
    }

    [Fact]
    public void The_pinned_bepinex_set_names_the_loader_files_and_no_game_assemblies()
    {
        var files = BundleAllowlist.BepInEx5_4_23_6;

        Assert.Contains("winhttp.dll", files);
        Assert.Contains("doorstop_config.ini", files);
        Assert.Contains("BepInEx/core/BepInEx.dll", files);
        Assert.DoesNotContain(files, file => file.Contains("Assembly-CSharp", StringComparison.OrdinalIgnoreCase) || file.Contains("ScenarioRuleLibrary", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_staged_bundle_passes_the_allowlist_when_it_has_been_built()
    {
        var root = FindRepositoryRoot();
        var staged = Path.Combine(root, "overlay", "resources", "game-mod");
        Assert.SkipWhen(!Directory.Exists(staged), "The installer bundle has not been staged (scripts/build-installer.ps1).");

        Assert.Empty(BundleAllowlist.Check(staged));
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GhCoach.slnx")))
                return directory.FullName;
        }
        throw new InvalidOperationException("GhCoach.slnx not found above the test output folder.");
    }
}
