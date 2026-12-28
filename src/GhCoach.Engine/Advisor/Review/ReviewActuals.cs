using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Review;

/// <summary>
/// What a character did, or was expected to do, in one turn (docs/phase-4-plan.md §4f decision 4): effective damage, kills, health healed, and
/// the damage the party took from the monsters after the turn. Actual minus predicted is luck plus the model's error, so it says nothing
/// about which play was best; the verdict does that.
/// </summary>
public sealed record ReviewFigures(double Damage, double Kills, double Healing, double Taken)
{
    /// <summary>The sum of two sets of figures.</summary>
    public ReviewFigures Plus(ReviewFigures other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new ReviewFigures(Damage + other.Damage, Kills + other.Kills, Healing + other.Healing, Taken + other.Taken);
    }
}

/// <summary>Reads the figures of a played turn from the journal, and the figures the advisor expected of an option.</summary>
public static class ReviewActuals
{
    private const string Player = "Player";

    /// <summary>
    /// What the character did from the journal line at <paramref name="from"/> (the live line that opened its turn) to the end of
    /// <paramref name="round"/>, and what the monsters did to the party in that stretch. A stretch with nothing in it gives zeros.
    /// </summary>
    public static ReviewFigures Of(IReadOnlyList<JournalEvent> events, int from, int round, string classId)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentException.ThrowIfNullOrEmpty(classId);

        var stretch = events.Skip(Math.Max(0, from)).TakeWhile(entry => entry.Round <= round).ToList();
        var report = ScenarioStats.From(stretch, finished: true);
        var mine = report.Actors.GetValueOrDefault(new ActorKey(classId, Player));
        return new ReviewFigures(
            mine?.EffectiveDamage ?? 0,
            mine?.Kills ?? 0,
            (mine?.HealingGiven ?? 0) + (mine?.HealingSelf ?? 0),
            report.PartyEnemyDamageTaken);
    }

    /// <summary>
    /// What the option's own halves were expected to do: the character's, not the summons it commands, which the stretch's figures of the
    /// character leave out as well. The damage taken is the party's exposure after the turn.
    /// </summary>
    public static ReviewFigures Predicted(TurnOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return new ReviewFigures(
            option.Halves.Sum(half => half.Value.Damage),
            option.Halves.Sum(half => half.Value.Kills),
            option.Halves.Sum(half => half.Value.Healing),
            option.Exposure);
    }
}
