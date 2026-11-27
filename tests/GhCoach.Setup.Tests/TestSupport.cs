using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using GhCoach.Setup;

namespace GhCoach.Setup.Tests;

/// <summary>A scratch folder that goes away with the test.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghcoach-setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A scratch folder left behind in %TEMP% is harmless.
        }
    }
}

internal sealed class FakeProbe(bool running = false) : IGameProcessProbe
{
    public bool IsRunning(string gameDirectory) => running;
}

internal sealed class FakeRegistry(string? steamPath) : ISteamRegistry
{
    public string? SteamPath => steamPath;
}

internal static class Files
{
    public static string Write(string path, string content)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>A real managed assembly, so version detection reads it like it would read the game's BepInEx.dll.</summary>
    public static void WriteAssembly(string path, string name, Version version)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = version }, typeof(object).Assembly);
        builder.DefineDynamicModule(name);
        builder.Save(path);
    }
}

internal static class FakeGame
{
    public static string Create(TempDirectory root, string name = "Gloomhaven")
    {
        var directory = root.Combine("steamapps", "common", name);
        Files.Write(System.IO.Path.Combine(directory, GameLocator.GameExe), "exe");
        return directory;
    }

    /// <summary>Puts a BepInEx 5 next to the game the way a manual install leaves it, plus another mod's plugin when asked.</summary>
    public static void AddBepInEx(string gameDirectory, string version = "5.4.23.6", bool otherPlugin = false)
    {
        Files.Write(System.IO.Path.Combine(gameDirectory, "winhttp.dll"), "doorstop");
        Files.Write(System.IO.Path.Combine(gameDirectory, "doorstop_config.ini"), "[UnityDoorstop]");
        Files.WriteAssembly(System.IO.Path.Combine(gameDirectory, "BepInEx", "core", "BepInEx.dll"), "BepInEx", Version.Parse(version));
        Directory.CreateDirectory(System.IO.Path.Combine(gameDirectory, "BepInEx", "plugins"));
        if (otherPlugin)
            Files.Write(System.IO.Path.Combine(gameDirectory, "BepInEx", "plugins", "OtherMod", "OtherMod.dll"), "other");
    }
}

internal static class FakeBundle
{
    /// <summary>The BepInEx files the fake bundle carries; tests pass this set to the allowlist.</summary>
    public static readonly string[] BepInExFiles =
    [
        "winhttp.dll",
        "doorstop_config.ini",
        "BepInEx/core/BepInEx.dll",
        "BepInEx/core/0Harmony.dll",
    ];

    public static ModBundle Create(TempDirectory root, string pluginVersion = "0.2.0", string bepinexVersion = "5.4.23.6", string name = "game-mod")
    {
        var bundle = root.Combine(name);
        Files.Write(System.IO.Path.Combine(bundle, "bepinex", "winhttp.dll"), "doorstop");
        Files.Write(System.IO.Path.Combine(bundle, "bepinex", "doorstop_config.ini"), "[UnityDoorstop]");
        Files.Write(System.IO.Path.Combine(bundle, "bepinex", "BepInEx", "core", "0Harmony.dll"), "harmony");
        Files.WriteAssembly(System.IO.Path.Combine(bundle, "bepinex", "BepInEx", "core", "BepInEx.dll"), "BepInEx", Version.Parse(bepinexVersion));
        Files.Write(System.IO.Path.Combine(bundle, "plugin", "GhCoach.Bridge.dll"), "bridge " + pluginVersion);
        Files.Write(System.IO.Path.Combine(bundle, "plugin", "GhCoach.Contracts.dll"), "contracts " + pluginVersion);
        Files.Write(System.IO.Path.Combine(bundle, "bundle.json"), "{\"pluginVersion\":\"" + pluginVersion + "\",\"bepinexVersion\":\"" + bepinexVersion + "\"}");
        return ModBundle.Open(bundle);
    }
}

internal static class Tree
{
    /// <summary>Every file (with its hash) and folder under the root, so two states can be compared exactly.</summary>
    public static IReadOnlyList<string> Snapshot(string root) =>
    [
        .. Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .Select(path => System.IO.Path.GetRelativePath(root, path).Replace('\\', '/')
                + (Directory.Exists(path) ? "/" : "|" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))))
            .Order(StringComparer.Ordinal),
    ];
}
