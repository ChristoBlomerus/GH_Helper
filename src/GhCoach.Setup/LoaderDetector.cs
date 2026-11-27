using System.Reflection;

namespace GhCoach.Setup;

/// <summary>Looks at the game folder for a mod loader and decides whether GhCoach can live next to it.</summary>
internal static class LoaderDetector
{
    public sealed record Detection(LoaderKind Kind, string? Version, string? Conflict);

    public static Detection Detect(string gameDirectory)
    {
        var bepinexDll = Path.Combine(gameDirectory, "BepInEx", "core", "BepInEx.dll");
        var winhttp = Path.Combine(gameDirectory, "winhttp.dll");

        if (Directory.Exists(Path.Combine(gameDirectory, "MelonLoader")))
            return new Detection(LoaderKind.Other, null, "MelonLoader is installed. GhCoach needs BepInEx 5, and the two don't share a game folder.");

        if (File.Exists(bepinexDll))
            return DetectBepInEx(bepinexDll, File.Exists(winhttp));

        return File.Exists(winhttp)
            ? new Detection(LoaderKind.Other, null, "winhttp.dll is in the game folder but BepInEx isn't, so another mod loader is probably installed.")
            : new Detection(LoaderKind.None, null, null);
    }

    private static Detection DetectBepInEx(string bepinexDll, bool hasDoorstop)
    {
        var version = ReadVersion(bepinexDll);
        if (version is null)
            return new Detection(LoaderKind.Other, null, @"BepInEx\core\BepInEx.dll can't be read, so its version is unknown.");
        if (version.Major != 5)
            return new Detection(LoaderKind.Other, version.ToString(), $"BepInEx {version} is installed. GhCoach needs BepInEx 5.");
        if (!hasDoorstop)
            return new Detection(LoaderKind.Other, version.ToString(), "BepInEx is there but winhttp.dll, the file that starts it, is missing. Repair or reinstall BepInEx first.");
        return new Detection(LoaderKind.BepInEx5, version.ToString(), null);
    }

    internal static Version? ReadVersion(string assemblyPath)
    {
        try
        {
            return AssemblyName.GetAssemblyName(assemblyPath).Version;
        }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
