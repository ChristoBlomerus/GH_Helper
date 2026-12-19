using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Playout;

namespace GhCoach.Engine.Advisor.Party;

/// <summary>A turn and what the round comes to with it taken: it and everything after it.</summary>
internal sealed record RankedTurn(TurnOption Option, double Value);

/// <summary>
/// A turn's advice that sees your allies (docs/phase-3-party-plan.md §3v, decision 4): the best turns of the character acting, each played out
/// from there to the end of the round with the allies still to act taking theirs and the monsters in order. So a kill an ally after you would
/// make anyway is worth less, and a shield that is up before a monster attacks is worth more.
/// </summary>
internal static class PartyTurn
{
    /// <summary>How many of the character's own best turns are played out.</summary>
    public const int Weighed = 4;

    /// <summary>
    /// The turns worth playing out: the advice's best, then the best of the others that leave things differently, up to
    /// <see cref="Weighed"/>. The advice has one turn for each card combination, and several of those often come to the same, so the other
    /// turns it weighed (<see cref="RankedTurns.Variants"/>) count too: hitting the other of two equal targets is one of them.
    /// </summary>
    public static ImmutableArray<TurnOption> Candidates(ImmutableArray<TurnOption> options, ImmutableArray<TurnOption> variants)
    {
        if (options.IsDefaultOrEmpty)
            return [];

        var others = options.Skip(1).Concat(variants).OrderByDescending(option => Math.Round(option.Score, 6));
        return [.. others.Prepend(options[0]).Where(option => option.End is not null).DistinctBy(Outcome).Take(Weighed)];
    }

    /// <summary>What tells two turns apart for the figures after them: the board each leaves, who it may have killed and who it hit.</summary>
    private static string Outcome(TurnOption option)
    {
        var (state, shields) = option.End!.Value;
        var casualties = string.Join(',', state.Casualties.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value.Chance:F6}"));
        var hit = string.Join(',', option.Halves.SelectMany(half => half.Value.Hits.Select(blow => blow.Figure)).Order());
        return $"{TurnSearch.BoardKey(state, shields)}#{casualties}#{hit}";
    }

    /// <summary>The turns by what the round comes to, best first; those that come to the same keep their own order.</summary>
    /// <param name="initiative">The initiative the character acts at.</param>
    /// <param name="choices">The round cards of the characters still to act; the acting one's turns are <paramref name="options"/>.</param>
    /// <param name="cards">The card each monster class drew.</param>
    public static ImmutableArray<RankedTurn> Rank(
        RoundPlayout playout,
        string classId,
        int initiative,
        ImmutableArray<TurnOption> options,
        IReadOnlyDictionary<string, RoundChoice> choices,
        IReadOnlyDictionary<string, int> cards,
        int? workers = null)
    {
        ArgumentNullException.ThrowIfNull(playout);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(cards);

        var values = new double[options.Length];
        PartyPlan.OnQuietThreads(workers ?? CardSelection.DefaultWorkers, options.Length, index =>
            values[index] = playout.Play(choices, cards, from: new PlayoutStart(classId, initiative, options[index])).Value);
        return
        [
            .. options.Select((option, index) => new RankedTurn(option, values[index]))
                .OrderByDescending(ranked => Math.Round(ranked.Value, 6)),
        ];
    }
}
