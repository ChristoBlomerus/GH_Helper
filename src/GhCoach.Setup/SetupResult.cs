namespace GhCoach.Setup;

/// <summary>Process exit codes of the host's <c>mod</c> command (docs/phase-1-plan.md §3.4). 2 is taken by command-line misuse.</summary>
public static class ExitCodes
{
    public const int Ok = 0;
    public const int Error = 1;
    public const int GameNotFound = 3;
    public const int GameRunning = 4;
    public const int Conflict = 5;
    public const int AccessDenied = 6;
}

public enum SetupOutcome
{
    Installed,
    Updated,
    AlreadyInstalled,
    Removed,
    NotInstalled,
    GameNotFound,
    GameRunning,
    Conflict,
    AccessDenied,
    Failed,
}

/// <summary>Which mod loader sits next to the game.</summary>
public enum LoaderKind
{
    None,
    BepInEx5,
    Other,
}

/// <summary>What the game folder looks like, as far as GhCoach is concerned.</summary>
/// <param name="GameDirectory">The folder that was looked at.</param>
/// <param name="GameFound">The folder holds the game's exe.</param>
/// <param name="GameRunning">The game is running from this folder, so files in it can't be changed.</param>
/// <param name="Loader">The mod loader that is there.</param>
/// <param name="LoaderVersion">Its version, when it could be read.</param>
/// <param name="ConflictReason">Why GhCoach can't install next to what is there; null when it can.</param>
/// <param name="PluginInstalled">The manifest is readable and every plugin file it lists is present.</param>
/// <param name="PluginVersion">The installed plugin's version.</param>
/// <param name="BepInExAddedByGhCoach">GhCoach put BepInEx there, so removing GhCoach may remove it too.</param>
/// <param name="ManifestError">Why <c>install.json</c> can't be used; null when it is fine or absent.</param>
public sealed record ModStatus(
    string GameDirectory,
    bool GameFound,
    bool GameRunning,
    LoaderKind Loader,
    string? LoaderVersion,
    string? ConflictReason,
    bool PluginInstalled,
    string? PluginVersion,
    bool BepInExAddedByGhCoach,
    string? ManifestError = null)
{
    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, SetupJson.Default.ModStatus);
}

/// <summary>What an install or remove did, and the exit code the host's command ends with.</summary>
public sealed record SetupResult(SetupOutcome Outcome, string Message, ModStatus? Status = null)
{
    public int ExitCode => Outcome switch
    {
        SetupOutcome.GameNotFound => ExitCodes.GameNotFound,
        SetupOutcome.GameRunning => ExitCodes.GameRunning,
        SetupOutcome.Conflict => ExitCodes.Conflict,
        SetupOutcome.AccessDenied => ExitCodes.AccessDenied,
        SetupOutcome.Failed => ExitCodes.Error,
        _ => ExitCodes.Ok,
    };

    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, SetupJson.Default.SetupResult);
}
