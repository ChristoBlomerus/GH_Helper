namespace GhCoach.Host.Rules;

/// <summary>Whether the rules export has been read, which decides what the tiles that need it can say.</summary>
public enum RulesState
{
    /// <summary>Being read in the background.</summary>
    Loading,

    /// <summary>Ready.</summary>
    Loaded,

    /// <summary>The export folder doesn't exist (the game's Export YML hasn't been run).</summary>
    Missing,

    /// <summary>The folder exists but reading it failed.</summary>
    Failed,
}

public static class RulesStateExtensions
{
    /// <summary>The word the protocol uses for the state (docs/overlay-protocol.md).</summary>
    public static string ToWire(this RulesState state) => state switch
    {
        RulesState.Loading => "loading",
        RulesState.Loaded => "loaded",
        RulesState.Missing => "missing",
        RulesState.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown rules state."),
    };

    /// <summary>
    /// Why a tile that needs the rules can't show yet, in the protocol's words. A state of <c>loaded</c> can't be the reason (the rules are there
    /// then), so a tile asked for before the holder has handed them over reads as still <c>loading</c>.
    /// </summary>
    public static string ToUnavailableWire(this RulesState state) => state == RulesState.Loaded ? RulesState.Loading.ToWire() : state.ToWire();
}
