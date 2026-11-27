using System.Text.Json;
using System.Text.Json.Serialization;

namespace GhCoach.Setup;

/// <summary>
/// What an install added to the game folder, so a remove can take away exactly that and nothing else. It lives at
/// <c>BepInEx\GhCoach\install.json</c>; paths are relative to the game folder and use forward slashes.
/// </summary>
/// <param name="Schema">Format version; only <see cref="CurrentSchema"/> is understood.</param>
/// <param name="PluginVersion">The plugin version that was installed.</param>
/// <param name="BepInExVersion">The BepInEx version in the bundle at the time (what was copied, if anything was).</param>
/// <param name="BepInExAdded">GhCoach copied BepInEx in, as opposed to finding it there.</param>
/// <param name="Files">Every file GhCoach added, except the manifest itself.</param>
/// <param name="Directories">Every folder GhCoach created; removed only when empty.</param>
internal sealed record InstallManifest(
    int Schema,
    string PluginVersion,
    [property: JsonPropertyName("bepinexVersion")] string BepInExVersion,
    [property: JsonPropertyName("bepinexAdded")] bool BepInExAdded,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> Directories)
{
    public const int CurrentSchema = 1;

    /// <summary>Where plugin files go, relative to the game folder.</summary>
    public const string PluginFolder = "BepInEx/plugins/GhCoach";

    /// <summary>The settings file the plugin makes when the game first runs it (BepInEx names it after the plugin's id). It isn't in the manifest, because the install doesn't write it.</summary>
    public const string PluginConfigFile = "BepInEx/config/dev.ghcoach.bridge.cfg";

    public static string PathIn(string gameDirectory) => Path.Combine(gameDirectory, "BepInEx", "GhCoach", "install.json");

    public static string RelativePath => "BepInEx/GhCoach/install.json";

    public IEnumerable<string> PluginFiles => Files.Where(IsPluginFile);

    public static bool IsPluginFile(string relativePath) => relativePath.StartsWith(PluginFolder + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the manifest. Absent is <c>(null, null)</c>; present but unusable is <c>(null, reason)</c>.</summary>
    public static (InstallManifest? Manifest, string? Error) Read(string gameDirectory)
    {
        var path = PathIn(gameDirectory);
        if (!File.Exists(path))
            return (null, null);
        try
        {
            var manifest = JsonSerializer.Deserialize(File.ReadAllText(path), SetupJson.Default.InstallManifest);
            if (manifest is not { Schema: CurrentSchema, Files: not null, Directories: not null } || string.IsNullOrWhiteSpace(manifest.PluginVersion))
                return (null, "it is not a GhCoach manifest this version understands");
            var unusable = manifest.Files.FirstOrDefault(file => !GamePaths.IsOwnedFile(file))
                ?? manifest.Directories.FirstOrDefault(directory => !GamePaths.IsOwnedDirectory(directory));
            if (unusable is not null || manifest.Files.Contains(null!) || manifest.Directories.Contains(null!))
                return (null, $"it lists '{unusable}', which is not something GhCoach installs");
            return (manifest, null);
        }
        catch (JsonException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, ex.Message);
        }
    }
}
