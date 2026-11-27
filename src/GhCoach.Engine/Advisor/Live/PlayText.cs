using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>How a half of a play is written out for the player, whether on the tile or in <c>GhCoach.Host advise</c>.</summary>
public static class PlayText
{
    /// <summary>"Strike + Step, lead Strike (initiative 30)": a card choice, and which of its cards to lead (docs/phase-3-plan.md §3i, item 14).</summary>
    public static string PairTitle(RulesDatabase rules, CardPair pair)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(pair);
        return $"{CardNames.Of(rules, pair.First)} + {CardNames.Of(rules, pair.Second)}, lead {CardNames.Of(rules, pair.Lead)} (initiative {pair.Initiative})";
    }

    /// <summary>"Strike top (default) [card lost]" without the steps: which card and half it is.</summary>
    public static string HalfName(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnHalf half)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(half);

        var card = cards.First(candidate => candidate.Id == half.CardId);
        var slot = half.Slot.ToString().ToLowerInvariant();
        return $"{CardNames.Of(rules, card)} {(half.IsDefault ? $"{slot} (default)" : slot)}";
    }

    /// <summary>"Strike top [card lost]: Move 2, then Attack 3 on the ooze".</summary>
    public static string HalfLine(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnHalf half) =>
        $"{HalfName(rules, cards, half)}{(half.Loses ? " [card lost]" : "")}: {string.Join(", then ", StepsOf(rules, half))}";

    /// <summary>The steps of the half in words, with the song a sung one takes the place of named: it is on another card, so the half cannot say it alone.</summary>
    private static IEnumerable<string> StepsOf(RulesDatabase rules, TurnHalf half) =>
        half.Steps.Select((text, index) =>
            index < half.Play.Steps.Length
            && half.Play.Steps[index] is SongStep { Sung: not null, Replaces: > 0 } sung
            && rules.AbilityCards.TryGetValue(sung.Replaces, out var replaced)
                ? $"{text}, replacing {CardNames.Of(rules, replaced)}"
                : text);

    /// <summary>"Your Bear acts first: moves to (4,6) and attacks the Hound at (4,5)." What a summon of yours does before your first half.</summary>
    public static string OpeningLine(RulesDatabase rules, CommandedPlay opening)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(opening);
        var said = opening.Steps.Aggregate((line, step) => $"{line}{(step.StartsWith("then ", StringComparison.Ordinal) ? ", " : " and ")}{step}");
        return $"Your {ActorNames.OfSummon(rules, opening.SummonClassId)} acts first: {said}.";
    }

    /// <summary>What each summon the half commands does, one line each.</summary>
    public static IEnumerable<string> CommandedLines(RulesDatabase rules, TurnHalf half)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(half);
        return half.Commanded.Select(summon => $"{ActorNames.OfSummon(rules, summon.SummonClassId)} at {summon.From}: {string.Join(", then ", summon.Steps)}");
    }
}
