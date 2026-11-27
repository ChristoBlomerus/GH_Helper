using System.Text.Json;
using System.Text.Json.Serialization;

namespace GhCoach.Setup;

/// <summary>The two versions the installer carries; written next to the files by scripts/build-installer.ps1.</summary>
public sealed record BundleInfo(
    [property: JsonPropertyName("pluginVersion")] string PluginVersion,
    [property: JsonPropertyName("bepinexVersion")] string BepInExVersion);

/// <summary>
/// The files the installer puts in the game folder: <c>bepinex\</c> (copied to the game folder as it is), <c>plugin\</c> (copied to
/// <c>BepInEx\plugins\GhCoach</c>) and <c>bundle.json</c>. <see cref="BundleAllowlist"/> keeps anything else out.
/// </summary>
public sealed class ModBundle
{
    private ModBundle(string root, BundleInfo info)
    {
        Root = root;
        Info = info;
    }

    public string Root { get; }

    public BundleInfo Info { get; }

    public string BepInExDirectory => Path.Combine(Root, "bepinex");

    public string PluginDirectory => Path.Combine(Root, "plugin");

    /// <summary>The BepInEx files, relative to the game folder, with forward slashes. Read from disk on every call.</summary>
    public IReadOnlyList<string> BepInExFiles =>
        [.. Directory.EnumerateFiles(BepInExDirectory, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(BepInExDirectory, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];

    /// <summary>The plugin's file names. Read from disk on every call.</summary>
    public IReadOnlyList<string> PluginFiles =>
        [.. Directory.EnumerateFiles(PluginDirectory).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    /// <exception cref="InvalidDataException">The folder isn't a usable bundle.</exception>
    public static ModBundle Open(string root)
    {
        var full = Path.GetFullPath(root);
        var infoPath = Path.Combine(full, "bundle.json");
        BundleInfo? info;
        try
        {
            info = JsonSerializer.Deserialize(File.ReadAllText(infoPath), SetupJson.Default.BundleInfo);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"The installer's bundle.json can't be read ({ex.Message}).", ex);
        }
        if (info is null || string.IsNullOrWhiteSpace(info.PluginVersion) || string.IsNullOrWhiteSpace(info.BepInExVersion))
            throw new InvalidDataException("The installer's bundle.json doesn't name both versions.");

        var bundle = new ModBundle(full, info);
        try
        {
            if (!Directory.Exists(bundle.PluginDirectory) || bundle.PluginFiles.Count == 0)
                throw new InvalidDataException("The installer's bundle has no plugin files.");
            if (!Directory.Exists(bundle.BepInExDirectory))
                throw new InvalidDataException("The installer's bundle has no BepInEx files.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"The installer's bundle can't be read ({ex.Message}).", ex);
        }
        return bundle;
    }
}
