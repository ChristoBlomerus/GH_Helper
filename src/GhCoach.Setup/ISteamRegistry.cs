using Microsoft.Win32;

namespace GhCoach.Setup;

/// <summary>Where Steam says it is installed. Behind an interface so tests don't read the real registry.</summary>
public interface ISteamRegistry
{
    string? SteamPath { get; }
}

public sealed class WindowsSteamRegistry : ISteamRegistry
{
    public string? SteamPath
    {
        get
        {
            if (!OperatingSystem.IsWindows())
                return null;
            try
            {
                return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                    ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            }
            catch (System.Security.SecurityException)
            {
                return null; // the registry can't be read: the caller falls back to --game-dir
            }
        }
    }
}
