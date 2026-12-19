using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What a lost card is priced with (docs/phase-3-plan.md §3i, item 16): what a round of each character is worth, and the rounds the scenario
/// still needs. Both are read from the rounds before the one asked about, never from the round under way, as the win outlook reads them, and
/// worked out once for a round start.
/// </summary>
internal static class ScenarioPace
{
    /// <summary>
    /// What a round of a character is worth until two rounds have shown it: the median damage plus healing per round over the 48
    /// characters of the 12 saved journals that had two rounds or more behind them (4.83).
    /// </summary>
    internal const double UsualRoundValue = 4.8;

    /// <summary>
    /// The rounds a scenario takes when the win outlook has no figure: the median of the last rounds of the 4 saved scenarios that were
    /// finished (8, 14, 20 and 23).
    /// </summary>
    internal const int UsualScenarioRounds = 17;

    private const string SelectionPhase = "SelectAbilityCardsOrLongRest";
    private const int RoundsToShowAPace = 2;
    private const int CardsInATurn = 2;

    /// <summary>What the round start showed: each character's worth for a round, by class, and the rounds the scenario needs after the round.</summary>
    internal sealed record RoundPace(ImmutableDictionary<string, double> ValueByClass, int RoundsNeeded)
    {
        public double ValueOf(string classId) => ValueByClass.TryGetValue(classId, out var value) ? value : UsualRoundValue;
    }

    private static readonly ConditionalWeakTable<JournalEvent, RoundPace> Known = [];

    /// <summary>The price of a lost card for <paramref name="player"/>, in the round <paramref name="round"/>, from the journal's lines before the moment.</summary>
    /// <param name="choosing">The cards are being chosen, so the two that will be played are still in the hand and not yet discarded.</param>
    public static StaminaPrice For(RulesDatabase rules, IReadOnlyList<JournalEvent> before, LivePlayer player, int round, bool choosing)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(player);

        // A character that rests plays no card, so none can be lost from it this round.
        if (player.LongResting)
            return StaminaPrice.Free;
        var (hand, discard) = AfterThePlay(player, choosing);
        var pace = PaceAt(rules, before, round);
        return new StaminaPrice(hand, discard, pace.ValueOf(player.ClassId), pace.RoundsNeeded) { Lost = player.LostCount };
    }

    /// <summary>
    /// The hand and the discard pile once the turn's two cards are played, which is where a card lost this turn is lost from. A card played
    /// this round counts as discarded (<see cref="Live.LiveAdvisor"/> reads it so too).
    /// </summary>
    internal static (int Hand, int Discard) AfterThePlay(LivePlayer player, bool choosing)
    {
        var hand = Math.Max(0, player.HandCount);
        var discard = Math.Max(0, player.DiscardCount) + Math.Max(0, player.RoundCount);
        return choosing ? (Math.Max(0, hand - CardsInATurn), discard + CardsInATurn) : (hand, discard);
    }

    private static RoundPace PaceAt(RulesDatabase rules, IReadOnlyList<JournalEvent> before, int round)
    {
        var start = StartOf(before, round);
        if (start < 0)
            return Usual(round);

        var key = before[start];
        if (Known.TryGetValue(key, out var known))
            return known;
        var made = Measure(rules, before.Take(start + 1), round);
        return Known.GetValue(key, _ => made);
    }

    /// <summary>The line the round's card choice was made on, the latest before the moment; -1 when the journal has none.</summary>
    private static int StartOf(IReadOnlyList<JournalEvent> before, int round)
    {
        for (var index = before.Count - 1; index >= 0; index--)
        {
            var line = before[index];
            if (line.Kind == JournalKind.Live && line.Phase == SelectionPhase && line.Round == round)
                return index;
        }
        return -1;
    }

    /// <summary>What a journal with no round start in it says: the usual worth of a round, and the usual scenario less the rounds played.</summary>
    private static RoundPace Usual(int round) => new(ImmutableDictionary<string, double>.Empty, Math.Max(1, UsualScenarioRounds - round));

    private static RoundPace Measure(RulesDatabase rules, IEnumerable<JournalEvent> through, int round)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var line in through)
            segmenter.Add(line);
        if (segmenter.Current is not { } segment)
            return Usual(round);

        var needed = ScenarioOutlook.Now(segment, rules)?.Outlook.RoundsNeeded is { } rounds
            ? Math.Max(0, (int)Math.Ceiling(rounds) - 1)
            : Math.Max(1, UsualScenarioRounds - round);
        return new RoundPace(ValuesOf(rules, segment, round), needed);
    }

    /// <summary>Each character's damage, its summons' too, plus the healing it gave, for each round the journal has shown; none until two have been.</summary>
    private static ImmutableDictionary<string, double> ValuesOf(RulesDatabase rules, ScenarioSegment segment, int round)
    {
        var completed = Math.Max(0, round - segment.StartRound);
        if (completed < RoundsToShowAPace)
            return ImmutableDictionary<string, double>.Empty;

        var owners = SummonOwners.Of(rules);
        var worth = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (key, stats) in ScenarioStats.From(segment.Events, round, finished: false).Actors)
        {
            if (key.Type is not ("Player" or "HeroSummon"))
                continue;
            var owner = owners.TryGetValue(key.ClassId, out var summonOwner) ? summonOwner : key.Type == "Player" ? key.ClassId : null;
            if (owner is null)
                continue;
            var healed = key.Type == "Player" && !owners.ContainsKey(key.ClassId) ? stats.HealingGiven : 0;
            worth[owner] = worth.GetValueOrDefault(owner) + stats.EffectiveDamage + healed;
        }
        return worth.ToImmutableDictionary(pair => pair.Key, pair => pair.Value / completed, StringComparer.Ordinal);
    }
}
