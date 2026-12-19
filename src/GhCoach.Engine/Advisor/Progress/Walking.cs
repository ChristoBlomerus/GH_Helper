using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Progress;

/// <summary>What a turn does for the party's walk besides the hexes its own moves gain (docs/phase-3-completion-plan.md §3s).</summary>
internal static class Walking
{
    /// <summary>A round of the character for the loot token it ends its turn on, which it picks up.</summary>
    public static double Picked(TurnState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Goals is { } goals && goals.Tokens.Contains(state.ActorHex) ? goals.Round : 0;
    }

    /// <summary>
    /// What a change of the songs up does for the others' walk in a room with no enemy, or none that can come: a hex for each one a song of
    /// speed adds to an ally's move still to come, this round and next (§3s, decision 4).
    /// </summary>
    public static double Speed(TurnState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Goals is not { } goals || !state.Songs.HasChanged || (goals.Kind != GoalKind.Waiting && ProgressSetup.AnyEnemy(state.Live)))
            return 0;

        var selecting = state.Live.Phase == ScenarioSegmenter.CardSelection;
        var started = state.Songs.AtStart();
        var hexes = state.Live.Figures
            .Where(figure => figure.Role == FigureRole.Player && figure.ClassId != state.Actor.ClassId)
            .Sum(figure => (state.Songs.BonusFor(figure.ClassId).Move - started.BonusFor(figure.ClassId).Move)
                * (SongPricing.TurnToCome(figure, state, state.Songs, selecting) ? 2 : 1));
        return hexes * goals.PerHex;
    }
}
