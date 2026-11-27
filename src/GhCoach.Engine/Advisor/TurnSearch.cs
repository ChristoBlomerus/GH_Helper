using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// The turn search (docs/phase-3-plan.md, P3-M4): <see cref="GreedyTurn"/> plays each half as well as it can be at that moment, so a half
/// that only moves is placed for safety alone and never for the attack the next half can make from there. This looks across both halves:
/// every place the first half can leave the figure is tried with the best the second half then does, and the turn with the most to show is
/// the one whose exposure to the monsters is then asked about. The greedy turn is always among those weighed, so a turn is never worse than it.
/// </summary>
/// <remarks>
/// What costs time is still asking the monsters about a board, so none is asked about before the plays are surveyed on what they do (damage,
/// healing, shield), which costs a few milliseconds and needs no forecast.
/// </remarks>
public static class TurnSearch
{
    /// <summary>Every turn the two cards allow, best first, with no limit on time.</summary>
    public static ImmutableArray<TurnOption> Rank(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        CommandRules? commands = null) =>
        RankWithin(start, first, second, deck, monstersReply, TimeSpan.MaxValue, commands).Options;

    /// <summary>Every turn the two cards allow, best first, for a reply that is only the damage to each party class.</summary>
    public static ImmutableArray<TurnOption> Rank(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, ImmutableDictionary<string, double>> exposureOf,
        CommandRules? commands = null) =>
        Rank(start, first, second, deck, MonsterReply.Totals(exposureOf), commands);

    /// <summary><see cref="RankWithin(TurnState, AbilityCard, AbilityCard, ImmutableArray{DeckGroup}, Func{LiveBoard, MonsterReply}, TimeSpan, CommandRules?)"/> for a reply that is only the damage to each party class.</summary>
    public static RankedTurns RankWithin(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, ImmutableDictionary<string, double>> exposureOf,
        TimeSpan budget,
        CommandRules? commands = null) =>
        RankWithin(start, first, second, deck, MonsterReply.Totals(exposureOf), budget, commands);

    /// <summary>
    /// The turns the two cards allow, weighed until <paramref name="budget"/> is spent: the turn that does the most first. At least one is
    /// always weighed. The time is checked between turns and before asking the monsters about a board, so a turn under way is finished.
    /// </summary>
    public static RankedTurns RankWithin(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(monstersReply);

        var clock = Stopwatch.StartNew();
        var plans = GreedyTurn.Plans(first, second);
        var exposure = new GreedyTurn.ExposureCache(monstersReply);

        var surveyed = plans
            .Select(slots => Survey(start, slots, deck, exposure, commands))
            .OrderByDescending(survey => survey.Benefit)
            .ToList();

        var options = new List<TurnOption>();
        foreach (var survey in surveyed)
        {
            if (options.Count > 0 && clock.Elapsed >= budget)
                break;
            options.Add(Weigh(start, survey, deck, exposure, () => clock.Elapsed >= budget, commands));
        }
        return new RankedTurns([.. GreedyTurn.BestFirst(options, option => option)], options.Count, plans.Count);
    }

    /// <summary>A play with what it does at the moment it is played.</summary>
    private readonly record struct Priced(Play Play, PlayValue Value, double Benefit);

    /// <summary>A first half that leaves the figure somewhere, and the second halves that do the most from there (they tie).</summary>
    private sealed record Lead(Priced First, GreedyTurn.Reached Reached, ImmutableArray<Priced> Seconds);

    /// <summary>One way of ordering and choosing two halves, with the first halves that lead to the most the turn can do.</summary>
    private sealed record Surveyed(GreedyTurn.Slot[] Slots, double Benefit, ImmutableArray<Lead> Leads);

    /// <summary>
    /// What the turn can do, surveyed without asking the monsters (but for the one question a shield needs answered): each place the first
    /// half can leave the figure, with the best the second half does from there. The leads kept are those with the most in all.
    /// </summary>
    private static Surveyed Survey(
        TurnState start,
        GreedyTurn.Slot[] slots,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        CommandRules? commands)
    {
        var (first, second) = (slots[0], slots[1]);
        var expected = new Lazy<Expected>(() => exposure.On(start.Live));
        var shields = start.OpeningShields;
        var seconds = new Dictionary<string, (double Benefit, ImmutableArray<Priced> Tied)>(StringComparer.Ordinal);

        var leads = new List<(Lead Lead, double Total)>();
        foreach (var played in Reduced(Price(start, first.Effects, deck, expected, shields)))
        {
            var reached = GreedyTurn.Advance(start, first, played.Play, played.Value, shields, deck, exposure, commands);
            // What was put on monsters and what retaliate may have done to the summons are not on the board, and they change what the second half
            // is worth, so they are part of what tells two apart.
            var key = $"{GreedyTurn.ExposureCache.KeyOf(reached.State.Live)}#{ShieldsKey(reached.Shields)}#{reached.State.Songs.Key()}#{reached.State.AppliedKey()}#{reached.State.WearKey()}";
            if (!seconds.TryGetValue(key, out var best))
                seconds[key] = best = BestOf(Price(reached.State, second.Effects, deck, expected, reached.Shields));
            leads.Add((new Lead(played, reached, best.Tied), played.Benefit + best.Benefit));
        }

        var most = leads.Max(pair => pair.Total);
        return new Surveyed(slots, most, [.. leads.Where(pair => pair.Total >= most - GreedyTurn.Tie).Select(pair => pair.Lead)]);
    }

    /// <summary>Every legal play of a half, with what it does now; a shield is worth the damage it takes off what is coming, and a song what it adds over the one it replaces.</summary>
    private static List<Priced> Price(
        TurnState state,
        ImmutableArray<CardEffect> effects,
        ImmutableArray<DeckGroup> deck,
        Lazy<Expected> expected,
        ImmutableDictionary<string, double> shields) =>
        LegalPlays.Of(state, effects)
            .Select(play => (Play: play, Value: PlayValues.Of(state, effects, play, deck)))
            .Select(pair => new Priced(pair.Play, pair.Value, GreedyTurn.Benefit(state, pair.Value, GreedyTurn.AsksTheMonsters(state, pair.Value) ? expected.Value : null, shields)))
            .ToList();

    /// <summary>One play for each place it leaves the figure and each set it hits, heals, shields or puts conditions on: the one that does the most.</summary>
    private static IEnumerable<Priced> Reduced(List<Priced> plays) =>
        plays.GroupBy(EffectKey).Select(group => group.MaxBy(play => play.Benefit));

    private static string EffectKey(Priced play) =>
        string.Join(
            '|',
            play.Play.EndHex,
            string.Join(',', play.Value.Hits.Select(hit => hit.Figure).Order()),
            string.Join(',', play.Value.Heals.Select(gain => gain.Figure).Order()),
            string.Join(',', play.Value.Shields.Select(gain => gain.Figure).Order()),
            string.Join(',', play.Value.Cleansed.Order()),
            string.Join(',', play.Value.Inflicted.Select(put => $"{put.Figure}:{put.Condition}").Order(StringComparer.Ordinal)),
            play.Value.Sung?.CardId ?? 0,
            play.Value.Replaced,
            play.Value.SlotsAdded);

    private static (double Benefit, ImmutableArray<Priced> Tied) BestOf(List<Priced> plays)
    {
        var best = plays.Max(play => play.Benefit);
        return (best, [.. plays.Where(play => play.Benefit >= best - GreedyTurn.Tie)]);
    }

    private static string ShieldsKey(ImmutableDictionary<string, double> shields) =>
        string.Join(',', shields.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value}"));

    /// <summary>
    /// The best turn for these halves. Where the leads tie on what they do, the monsters are asked about the few boards they would leave that
    /// are likeliest to be safest (staying, then the farthest from the enemies), and the greedy turn is weighed with them.
    /// </summary>
    private static TurnOption Weigh(
        TurnState start,
        Surveyed survey,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        Func<bool> hurry,
        CommandRules? commands)
    {
        var farFromFoes = GreedyTurn.FarFromFoes(start);
        var finals = survey.Leads
            .SelectMany(lead => lead.Seconds.Select(second => (Lead: lead, Second: second)))
            .OrderBy(pair => Stays(start, pair.Lead, pair.Second) ? 0 : 1)
            .ThenByDescending(pair => farFromFoes(pair.Second.Play.EndHex))
            .ThenByDescending(pair => GreedyTurn.HelpUsed(pair.Lead.First.Value) + GreedyTurn.HelpUsed(pair.Second.Value))
            .Take(GreedyTurn.MostTilesAsked);

        TurnOption? best = null;
        foreach (var (lead, second) in finals)
        {
            if (best is not null && hurry())
                break;
            var option = Complete(survey.Slots, lead, second, deck, exposure, commands);
            if (best is null || GreedyTurn.Beats(option, best))
                best = option;
        }

        if (hurry())
            return best!;
        var greedy = GreedyTurn.Play(start, survey.Slots, deck, exposure, hurry, commands);
        return GreedyTurn.Beats(greedy, best!) ? greedy : best!;
    }

    private static bool Stays(TurnState start, Lead lead, Priced second) =>
        lead.First.Play.EndHex == start.ActorHex && second.Play.EndHex == lead.Reached.State.ActorHex;

    private static TurnOption Complete(
        GreedyTurn.Slot[] slots,
        Lead lead,
        Priced second,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        CommandRules? commands)
    {
        var reached = GreedyTurn.Advance(lead.Reached.State, slots[1], second.Play, second.Value, lead.Reached.Shields, deck, exposure, commands);
        return GreedyTurn.Finish([lead.Reached.Half, reached.Half], reached.State, reached.Shields, exposure, commands);
    }
}
