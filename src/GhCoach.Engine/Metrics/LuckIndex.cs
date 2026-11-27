using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Metrics;

/// <param name="Luck">The sum over the character's attacks of (final attack − the deck's expected attack). Positive is luckier than average.</param>
/// <param name="Attacks">How many attacks it covers.</param>
public readonly record struct LuckResult(double Luck, int Attacks);

/// <summary>
/// The luck index, simple version (docs/metrics.md): for each attack a character made, what the modifier deck gave minus what it holds
/// on average. The deck is the one in the latest live line before the draw, so cards drawn earlier in the same round aren't taken out
/// yet; that makes it an approximation within a round, and exact when a character attacks once per round.
/// </summary>
public static class LuckIndex
{
    private const string Player = "Player";

    /// <summary>Totals per character. An attack that can't be judged (no live line, hidden deck, a monster's draw, no known card) is left out.</summary>
    public static ImmutableDictionary<ActorKey, LuckResult> From(IEnumerable<ModifierDraw> draws, IReadOnlyDictionary<string, AttackModifierCard> cards)
    {
        ArgumentNullException.ThrowIfNull(draws);
        ArgumentNullException.ThrowIfNull(cards);
        var totals = new Dictionary<ActorKey, LuckResult>();
        var parsed = new Dictionary<JournalEvent, LiveState>(ReferenceEqualityComparer.Instance);
        foreach (var draw in draws)
        {
            if (draw.Live is not { } line || draw.Attack.Str("ActorClass") is not { Length: > 0 } classId || draw.Attack.Str("ActorType") is not (null or "" or Player))
                continue;
            if (!parsed.TryGetValue(line, out var live))
                parsed[line] = live = LiveState.From(line);
            if (live.Players.FirstOrDefault(player => player.ClassId == classId)?.ModifierDeck is not { } deck)
                continue;
            var groups = DeckSummarizer.DrawGroups(deck, cards);
            if (groups.IsEmpty)
                continue;

            var baseAttack = Math.Max(0, draw.Attack.Int("PreModifierAttackStrength"));
            var expected = ModifierDeckOdds.Attack(groups, baseAttack, AdvantageOf(draw.Attack)).Expected;
            var key = new ActorKey(classId, Player);
            var before = totals.GetValueOrDefault(key);
            totals[key] = new LuckResult(before.Luck + AttackDraw.Modified(draw.Attack) - expected, before.Attacks + 1);
        }
        return totals.ToImmutableDictionary();
    }

    private static AttackAdvantage AdvantageOf(JournalEvent attack) => attack.Str("AdvantageStatus") switch
    {
        "Advantage" => AttackAdvantage.Advantage,
        "Disadvantage" => AttackAdvantage.Disadvantage,
        _ => AttackAdvantage.None,
    };
}
