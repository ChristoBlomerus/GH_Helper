using GhCoach.Engine.Advisor.Conditions;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>
/// The one sentence under a suggested play (docs/phase-3-plan.md, P3-M6): a template over the play's own figures and the plays beside it, so
/// every number in it is one the tile shows and nothing in it is guessed. Differences too small to matter (under what the figures round to)
/// are left out.
/// </summary>
public static class PlayWhy
{
    private const double DamageStep = 0.5;
    private const double KillStep = 0.25;
    private const double HealingStep = 0.5;
    private const double TakenStep = 0.5;
    private const double NextRoundStep = 0.5;

    /// <param name="rank">1 for the best play.</param>
    /// <param name="best">The best play, for the plays below it to be set against.</param>
    /// <param name="next">The play ranked just under the best, for the best to be set against; null when there is none.</param>
    public static string Of(int rank, LivePlay play, LivePlay best, LivePlay? next)
    {
        ArgumentNullException.ThrowIfNull(play);
        ArgumentNullException.ThrowIfNull(best);

        var when = play.Timing is { } timing && WhenItActs(timing) is { Length: > 0 } sentence ? $" {sentence}" : "";
        return Compared(rank, play, best, next) + when + Saved(play);
    }

    /// <summary>
    /// "Acts after the Hounds 6 times in 8; 4.1 of the damage comes before your turn.": when a card choice's lead acts against each monster
    /// deck, and what comes before the turn (docs/phase-3-plan.md §3i, item 14). Empty when no deck's cards were weighed.
    /// </summary>
    public static string WhenItActs(PlayTiming timing)
    {
        ArgumentNullException.ThrowIfNull(timing);
        if (timing.Decks.IsEmpty)
            return "";

        var phrases = timing.Decks.Select(Against).ToList();
        var against = phrases.Count == 1 ? phrases[0] : $"{string.Join(", ", phrases[..^1])} and {phrases[^1]}";
        var first = Shown.Of(timing.TakenBefore) > 0 ? $"; {Shown.Text(timing.TakenBefore)} of the damage comes before your turn" : "";
        return $"Acts {against}{first}.";
    }

    private static string Against(DeckTiming deck)
    {
        var monsters = $"the {Plural(deck.Monster)}";
        if (deck.Below == 0)
            return $"before {monsters}";
        return deck.Below == deck.Left
            ? $"after {monsters}"
            : $"after {monsters} {deck.Below} {(deck.Below == 1 ? "time" : "times")} in {deck.Left}";
    }

    /// <summary>The plural of a monster's name, which the language files give only in the singular: "Living Bones", "Rat Monstrosities".</summary>
    private static string Plural(string name)
    {
        if (name.EndsWith('s'))
            return name;
        return name.Length > 1 && name[^1] == 'y' && !"aeiou".Contains(name[^2], StringComparison.Ordinal) ? $"{name[..^1]}ies" : $"{name}s";
    }

    private static string Compared(int rank, LivePlay play, LivePlay best, LivePlay? next)
    {
        if (rank <= 1)
        {
            var headline = $"Trades the most health: {Headline(play)}.";
            if (next is null)
                return headline;
            var over = Differences(play, next);
            return over.Count == 0
                ? $"{headline} The next play is within rounding."
                : $"{headline} Over the next play it {string.Join(", ", over)}.";
        }

        var gap = Shown.Text(Between(best.Score, play.Score));
        var below = Differences(play, best);
        return below.Count == 0
            ? $"{gap} health traded below the best, from small differences."
            : $"{gap} health traded below the best: {string.Join(", ", below)}.";
    }

    /// <summary>" Stunning the Hound saves 3.1 damage.": the most a condition on one monster keeps off the party (docs/phase-3-plan.md §3h).</summary>
    private static string Saved(LivePlay play)
    {
        if (play.Saving is not { } saving)
            return "";
        var doing = ConditionText.Doing(saving.Conditions);
        var when = saving.NextRound ? " next round" : "";
        return $" {char.ToUpperInvariant(doing[0])}{doing[1..]} the {saving.Monster} saves {Shown.Text(saving.Damage)} damage{when}.";
    }

    private static string Headline(LivePlay play)
    {
        var parts = new List<string> { $"{Shown.Text(play.Damage)} damage", Counted(play.Kills, "kill", "kills") };
        if (play.Healing >= HealingStep / 2)
            parts.Add($"{Shown.Text(play.Healing)} healed");
        parts.Add($"{Shown.Text(play.DamageTaken)} still to take");
        if (Math.Abs(play.NextRound) >= NextRoundStep / 2)
            parts.Add(play.NextRound > 0 ? $"worth {Shown.Text(play.NextRound)} next round" : $"costs {Shown.Text(-play.NextRound)} next round");
        return string.Join(", ", parts);
    }

    /// <summary>The difference between two figures as the tiles show them: the one rounded from the other, so that the sentence adds up.</summary>
    private static double Between(double figure, double other) => Shown.Of(Shown.Of(figure) - Shown.Of(other));

    /// <summary>How <paramref name="play"/> differs from <paramref name="other"/>, as phrases that follow "it": the ones above a step only.</summary>
    private static List<string> Differences(LivePlay play, LivePlay other)
    {
        var phrases = new List<string>();
        Add(phrases, Between(play.Damage, other.Damage), DamageStep, more => $"deals {Shown.Text(more)} more damage", less => $"deals {Shown.Text(less)} less damage");
        Add(phrases, Between(play.Kills, other.Kills), KillStep, more => $"kills {Shown.Text(more)} more", less => $"kills {Shown.Text(less)} fewer");
        Add(phrases, Between(play.Healing, other.Healing), HealingStep, more => $"heals {Shown.Text(more)} more", less => $"heals {Shown.Text(less)} less");
        Add(phrases, Between(play.DamageTaken, other.DamageTaken), TakenStep, more => $"takes {Shown.Text(more)} more damage", less => $"takes {Shown.Text(less)} less damage");
        Add(phrases, Between(play.NextRound, other.NextRound), NextRoundStep, more => $"is worth {Shown.Text(more)} more next round", less => $"is worth {Shown.Text(less)} less next round");

        var turns = play.StaminaTurns - other.StaminaTurns;
        if (turns > 0)
            phrases.Add($"costs {turns} more {(turns == 1 ? "turn" : "turns")} of stamina");
        else if (turns < 0)
            phrases.Add($"saves {-turns} {(turns == -1 ? "turn" : "turns")} of stamina");
        return phrases;
    }

    private static void Add(List<string> phrases, double difference, double step, Func<double, string> more, Func<double, string> less)
    {
        if (Math.Abs(difference) < step)
            return;
        phrases.Add(difference > 0 ? more(difference) : less(-difference));
    }

    private static string Counted(double value, string one, string many) =>
        $"{Shown.Text(value)} {(Shown.Of(value) == 1 ? one : many)}";
}
