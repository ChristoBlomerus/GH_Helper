namespace GhCoach.Setup;

/// <summary>
/// The build fails when the staged installer bundle holds a file that isn't on this list. That is what keeps the game's own assemblies
/// (Assembly-CSharp, ScenarioRuleLibrary, ...) out of anything we ship (docs/phase-1-plan.md §3.4, "Never ship game DLLs").
/// </summary>
public static class BundleAllowlist
{
    /// <summary>Exactly the files of BepInEx_win_x64_5.4.23.6.zip, relative to the game folder.</summary>
    public static readonly IReadOnlyList<string> BepInEx5_4_23_6 =
    [
        ".doorstop_version",
        "changelog.txt",
        "doorstop_config.ini",
        "winhttp.dll",
        "BepInEx/core/0Harmony.dll",
        "BepInEx/core/0Harmony.xml",
        "BepInEx/core/0Harmony20.dll",
        "BepInEx/core/BepInEx.dll",
        "BepInEx/core/BepInEx.Harmony.dll",
        "BepInEx/core/BepInEx.Harmony.xml",
        "BepInEx/core/BepInEx.Preloader.dll",
        "BepInEx/core/BepInEx.Preloader.xml",
        "BepInEx/core/BepInEx.xml",
        "BepInEx/core/HarmonyXInterop.dll",
        "BepInEx/core/Mono.Cecil.dll",
        "BepInEx/core/Mono.Cecil.Mdb.dll",
        "BepInEx/core/Mono.Cecil.Pdb.dll",
        "BepInEx/core/Mono.Cecil.Rocks.dll",
        "BepInEx/core/MonoMod.RuntimeDetour.dll",
        "BepInEx/core/MonoMod.RuntimeDetour.xml",
        "BepInEx/core/MonoMod.Utils.dll",
        "BepInEx/core/MonoMod.Utils.xml",
    ];

    private static readonly string[] RequiredOwnFiles = ["bundle.json", "plugin/GhCoach.Bridge.dll", "plugin/GhCoach.Contracts.dll"];

    private static readonly string[] LicenceExtensions = [".txt", ".md"];

    /// <param name="root">The staged bundle folder.</param>
    /// <param name="bepinexFiles">The BepInEx files that may be present (and must be); defaults to <see cref="BepInEx5_4_23_6"/>.</param>
    /// <returns>One line per problem; empty when the bundle is exactly what it should be.</returns>
    public static IReadOnlyList<string> Check(string root, IReadOnlyCollection<string>? bepinexFiles = null)
    {
        if (!Directory.Exists(root))
            return [$"The bundle folder doesn't exist: {root}"];

        var required = new HashSet<string>(RequiredOwnFiles.Concat((bepinexFiles ?? BepInEx5_4_23_6).Select(file => "bepinex/" + file)), StringComparer.OrdinalIgnoreCase);
        var actual = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .ToList();

        var problems = new List<string>();
        problems.AddRange(actual.Where(file => !required.Contains(file) && !IsLicence(file)).Order(StringComparer.Ordinal).Select(file => $"Unexpected file: {file}"));
        problems.AddRange(required.Where(file => !actual.Contains(file, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).Select(file => $"Missing file: {file}"));
        return problems;
    }

    private static bool IsLicence(string relativePath) =>
        relativePath.StartsWith("licenses/", StringComparison.OrdinalIgnoreCase)
        && LicenceExtensions.Contains(Path.GetExtension(relativePath), StringComparer.OrdinalIgnoreCase);
}
