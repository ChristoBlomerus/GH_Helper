using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

public enum HalfSlot
{
    Top,
    Bottom,
}

/// <summary>One half played in a turn: from which card, in which slot, and how.</summary>
/// <param name="IsDefault">The default attack 2 or move 2 was played in this slot instead of the card's own half.</param>
/// <param name="Loses">The card goes to the lost pile for this half. A default action never loses its card.</param>
/// <param name="Steps">What the play does, in words, one entry per step, named from the board the half was played on (the indices in <paramref name="Play"/> are only good there).</param>
public sealed record TurnHalf(
    int CardId,
    HalfSlot Slot,
    bool IsDefault,
    bool Loses,
    ImmutableArray<CardEffect> Effects,
    Play Play,
    PlayValue Value,
    ImmutableArray<string> Steps)
{
    /// <summary>What each summon the half commands did, in order; empty for a half that commands none, or when the summons are not priced.</summary>
    public ImmutableArray<CommandedPlay> Commanded { get; init; } = [];

    /// <summary>The half commands, and could have picked a figure whose play is not priced: a monster, or another character.</summary>
    public bool CommandsOthers { get; init; }
}

/// <summary>What one summon did when a half commanded it: played from its own hex, on the board the plays before it left.</summary>
/// <param name="From">The tile it started on, as <c>(x,y)</c>: the character can have several summons of one class.</param>
public sealed record CommandedPlay(string SummonClassId, string From, Play Play, PlayValue Value, ImmutableArray<string> Steps);

/// <summary>A whole turn: its two halves in the order they are played, and what it comes to.</summary>
/// <param name="Exposure">The damage the party is still expected to take from the monsters after the turn, less the shields it gave.</param>
/// <param name="Score">Damage dealt and health healed, less the exposure, and what the turn does for the next round: health traded, as the damage race counts it.</param>
public sealed record TurnOption(
    ImmutableArray<TurnHalf> Halves,
    double Damage,
    double Kills,
    double Healing,
    double Exposure,
    double Score,
    ImmutableArray<string> Unpriced)
{
    /// <summary>
    /// What the turn does for the round after this one (docs/phase-3-plan.md §3g, Step 2), which <see cref="Score"/> includes: the damage the
    /// monsters it kills would have done, and what the songs it leaves up deal, heal and take off, less what the songs it replaces would have.
    /// 0 when no reply for next round was made.
    /// </summary>
    public double NextRound { get; init; }

    /// <summary>What the Stun, Disarm, Immobilize or Muddle on each monster saves, where it saves anything (docs/phase-3-plan.md §3h, Step 2).</summary>
    public ImmutableArray<ConditionSaving> Savings { get; init; } = [];

    /// <summary>What your summons did on their turns before this one (docs/phase-3-plan.md §3j, A6); the turn's figures include it.</summary>
    public ImmutableArray<CommandedPlay> Opening { get; init; } = [];

    /// <summary>The cards the turn puts in the lost pile: of two turns that score the same, the one that loses fewer is better.</summary>
    public int CardsLost => Halves.Count(half => half.Loses);

    /// <summary>The songs the turn takes the place of; after the cards lost, fewer is better.</summary>
    public int SongsReplaced => Halves.Count(half => half.Value.Replaced != 0);
}

/// <summary>The turns that were weighed, best first, and how many of the turns the cards allow that was.</summary>
public sealed record RankedTurns(ImmutableArray<TurnOption> Options, int Weighed, int Possible)
{
    /// <summary>False when the time ran out first: the best turn may be one that was not weighed.</summary>
    public bool Complete => Weighed == Possible;
}

/// <summary>
/// The greedy baseline of the turn search (docs/phase-3-plan.md, P3-M4): the turn is every way to play two cards (which half goes in which
/// slot, the default attack or move in either, either order), and each half is played as well as it can be at that moment, on the board
/// the half before it left. It never looks ahead to the next half, so a move is chosen for where it is safest, not for what it sets up.
/// It is there to be beaten by the search that does.
/// </summary>
/// <remarks>
/// What costs time is asking the monsters what they would do to a board, so that is what is spared. A half with nothing coming plays
/// without asking where else to go. The turns are weighed in the order of what they do before the monsters answer, so a limit on time
/// leaves out the turns least likely to be the best.
/// </remarks>
public static class GreedyTurn
{
    internal const double Tie = 1e-9;

    /// <summary>The decimals two scores must agree to for their ties to be settled by what they keep.</summary>
    private const int ScoreDigits = 9;

    /// <summary>How a command reads when a summon plays it; the summons' own steps say which and what.</summary>
    private const string CommandStep = "command the summons";

    /// <summary>The least a condition has to save to be named: the figures are shown to one decimal.</summary>
    private const double LeastSaving = 0.05;

    /// <summary>The most tiles the monsters are asked about when plays tie: a forecast of a busy board takes a quarter of a second.</summary>
    internal const int MostTilesAsked = 5;

    /// <summary>Every turn the two cards allow, best first, with no limit on time.</summary>
    /// <param name="start">The board at the start of the turn, for the acting figure.</param>
    /// <param name="deck">The cards the actor's next draw comes from; empty when unknown.</param>
    /// <param name="monstersReply">What the monsters still to act are expected to do to the party on a board.</param>
    /// <param name="commands">Stats and owners of the summons a card may command; without it a command is left unpriced.</param>
    public static ImmutableArray<TurnOption> Rank(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        CommandRules? commands = null) =>
        RankWithin(start, first, second, deck, monstersReply, TimeSpan.MaxValue, commands).Options;

    /// <summary><see cref="Rank(TurnState, AbilityCard, AbilityCard, ImmutableArray{DeckGroup}, Func{LiveBoard, MonsterReply}, CommandRules?)"/> for a reply that is only the damage to each party class.</summary>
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
    /// always weighed. The time is checked between turns and before asking the monsters about a tile, so a turn under way is finished.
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
        var plans = Plans(first, second);

        // What each turn does before anyone answers costs no forecast, and it is what the best turns have most of.
        var nobody = new ExposureCache(_ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));
        var promising = plans
            .Select(slots => (Slots: slots, Hope: Play(start, slots, deck, nobody, () => true, commands).Score))
            .OrderByDescending(plan => plan.Hope)
            .ToList();

        var exposure = new ExposureCache(monstersReply);
        var options = new List<TurnOption>();
        foreach (var (slots, _) in promising)
        {
            if (options.Count > 0 && clock.Elapsed >= budget)
                break;
            options.Add(Play(start, slots, deck, exposure, () => clock.Elapsed >= budget, commands));
        }
        return new RankedTurns([.. BestFirst(options, option => option)], options.Count, plans.Count);
    }

    /// <summary>
    /// Best first (docs/phase-3-plan.md §3i): the higher score; of scores that are the same, the one that keeps more, which is fewer lost cards
    /// and then fewer songs replaced; and then the order they came in.
    /// </summary>
    internal static IOrderedEnumerable<T> BestFirst<T>(IEnumerable<T> items, Func<T, TurnOption> turnOf) =>
        items
            .OrderByDescending(item => Math.Round(turnOf(item).Score, ScoreDigits))
            .ThenBy(item => turnOf(item).CardsLost)
            .ThenBy(item => turnOf(item).SongsReplaced);

    /// <summary>Whether a turn weighed later is better than one already kept: it scores more, or the same while keeping more.</summary>
    internal static bool Beats(TurnOption later, TurnOption kept) =>
        later.Score > kept.Score + Tie
        || (later.Score >= kept.Score - Tie && (later.CardsLost, later.SongsReplaced).CompareTo((kept.CardsLost, kept.SongsReplaced)) < 0);

    /// <summary>The ways to play the one half a turn has left, best first, with no limit on time.</summary>
    public static ImmutableArray<TurnOption> RankHalf(
        TurnState start,
        AbilityCard card,
        HalfSlot slot,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        CommandRules? commands = null) =>
        RankHalfWithin(start, card, slot, deck, monstersReply, TimeSpan.MaxValue, commands).Options;

    /// <summary><see cref="RankHalf(TurnState, AbilityCard, HalfSlot, ImmutableArray{DeckGroup}, Func{LiveBoard, MonsterReply}, CommandRules?)"/> for a reply that is only the damage to each party class.</summary>
    public static ImmutableArray<TurnOption> RankHalf(
        TurnState start,
        AbilityCard card,
        HalfSlot slot,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, ImmutableDictionary<string, double>> exposureOf,
        CommandRules? commands = null) =>
        RankHalf(start, card, slot, deck, MonsterReply.Totals(exposureOf), commands);

    /// <summary>
    /// The turn has one half left, in the slot the half before it did not use, on the card that is left: that card's own half or the
    /// default action of the slot, each played as well as it can be on the board the first half left. With one half there is nothing after
    /// it to place a move for, so this is all the search there is to make. At least one is always weighed.
    /// </summary>
    /// <param name="start">The board now, for the acting figure.</param>
    public static RankedTurns RankHalfWithin(
        TurnState start,
        AbilityCard card,
        HalfSlot slot,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(monstersReply);

        var clock = Stopwatch.StartNew();
        var plans = new List<Slot[]> { new[] { new Slot(card, slot, false) }, new[] { new Slot(card, slot, true) } };
        var exposure = new ExposureCache(monstersReply);
        var options = new List<TurnOption>();
        foreach (var slots in plans)
        {
            if (options.Count > 0 && clock.Elapsed >= budget)
                break;
            options.Add(Play(start, slots, deck, exposure, () => clock.Elapsed >= budget, commands));
        }
        return new RankedTurns([.. BestFirst(options, option => option)], options.Count, plans.Count);
    }

    internal sealed record Slot(AbilityCard Card, HalfSlot Which, bool IsDefault)
    {
        public ImmutableArray<CardEffect> Effects { get; } =
            IsDefault
                ? (Which == HalfSlot.Top ? LegalPlays.DefaultTop : LegalPlays.DefaultBottom)
                : CardEffects.Of(Which == HalfSlot.Top ? Card.Top : Card.Bottom, Card.Id);

        public bool Loses => !IsDefault && (Which == HalfSlot.Top ? Card.TopPile : Card.BottomPile) != CardPile.Discard;
    }

    /// <summary>Every sequence of two halves the cards allow: which card in which slot, each slot its card's half or the default, either order.</summary>
    internal static List<Slot[]> Plans(AbilityCard first, AbilityCard second)
    {
        var plans = new List<Slot[]>();
        foreach (var (topCard, bottomCard) in new[] { (first, second), (second, first) })
        {
            foreach (var topDefault in new[] { false, true })
            {
                foreach (var bottomDefault in new[] { false, true })
                {
                    // With both slots on the default the cards are interchangeable, so the second assignment would repeat the first.
                    if (topDefault && bottomDefault && topCard == second)
                        continue;
                    var top = new Slot(topCard, HalfSlot.Top, topDefault);
                    var bottom = new Slot(bottomCard, HalfSlot.Bottom, bottomDefault);
                    plans.Add([top, bottom]);
                    plans.Add([bottom, top]);
                }
            }
        }
        return plans;
    }

    /// <summary>The turn the greedy baseline plays for these slots: each half the best it can be at that moment.</summary>
    internal static TurnOption Play(TurnState start, Slot[] slots, ImmutableArray<DeckGroup> deck, ExposureCache exposure, Func<bool> hurry, CommandRules? commands)
    {
        var state = start;
        var played = ImmutableArray.CreateBuilder<TurnHalf>();
        var shields = start.OpeningShields;

        foreach (var slot in slots)
        {
            var (play, value) = BestPlay(state, slot.Effects, deck, exposure, shields, hurry);
            var reached = Advance(state, slot, play, value, shields, deck, exposure, commands);
            played.Add(reached.Half);
            (state, shields) = (reached.State, reached.Shields);
        }
        return Finish(played.ToImmutable(), state, shields, exposure, commands);
    }

    /// <summary>A half that has been played, and the board and the shields it leaves for the half after it.</summary>
    internal sealed record Reached(TurnHalf Half, TurnState State, ImmutableDictionary<string, double> Shields);

    /// <summary>Plays <paramref name="play"/> as the half in <paramref name="slot"/>: what it does, the board after it, and what the summons it commands then do.</summary>
    internal static Reached Advance(
        TurnState state,
        Slot slot,
        Play play,
        PlayValue value,
        ImmutableDictionary<string, double> shields,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        CommandRules? commands)
    {
        var steps = Describe(state, play, value);
        var covered = Shielded(shields, state, value);
        var commanded = Commanded(HypotheticalBoard.Next(state, value), slot.Effects, commands, deck, exposure, covered);
        if (commands is not null && commanded.Plays.IsEmpty)
        {
            var instead = commanded.CommandsOthers ? "play the command as printed" : "command no one: nothing it can command is in reach";
            steps = [.. steps.Select(step => step == CommandStep ? instead : step)];
        }
        var half = new TurnHalf(slot.Card.Id, slot.Which, slot.IsDefault, slot.Loses, slot.Effects, play, value, steps)
        {
            Commanded = commanded.Plays,
            CommandsOthers = commanded.CommandsOthers,
        };
        return new Reached(half, commanded.State, commanded.Shields);
    }

    /// <summary>
    /// The turn made of the halves played, scored on the board they leave: damage and healing, less what the monsters are still expected to
    /// do. The songs the turn left up change that: shields and disadvantage lower what is still to take, and what a retaliate or a heal does
    /// is counted for the songs the turn changed, less the songs it replaced (docs/phase-3-plan.md §3g).
    /// </summary>
    internal static TurnOption Finish(
        ImmutableArray<TurnHalf> halves,
        TurnState state,
        ImmutableDictionary<string, double> shields,
        ExposureCache exposure,
        CommandRules? commands)
    {
        var coming = exposure.ComingAfter(state);
        // A curse turns some of the attacks still to come into misses, and with Poison it has hits left to come (docs/phase-3-plan.md §3h).
        var conditions = ConditionPricing.OfTurn(state, coming);
        // What your summons did before the turn counts in its figures (§3j, A6).
        var values = state.Openings.Select(opening => opening.Value)
            .Concat(halves.SelectMany(half => half.Commanded.Select(commanded => commanded.Value).Prepend(half.Value)))
            .ToList();
        // The retaliates the turn's attacks drew come after the shields, which do not take them off (docs/phase-3-plan.md §3i).
        var net = Math.Max(0, NetExposure(coming, state, shields) - conditions.ThisRound) + Retaliated(values, state);
        double damage = values.Sum(v => v.Damage), kills = values.Sum(v => v.Kills) + KilledByWounds(state), healing = values.Sum(v => v.Healing);
        var stops = Disables.On(state.Applied, _ => true).Any();
        if (state.Songs.HasChanged || stops)
        {
            var started = state.Songs.AtStart();
            // What the songs would have dealt had no monster been stopped, so that a stunned one's attacks into a retaliate are given up.
            var untouched = stops ? exposure.ComingAfter(state.WithApplied(Disables.WithoutAll(state.Applied))) : coming;
            damage += SongPricing.Retaliated(coming, state.Songs, state) - SongPricing.Retaliated(untouched, started, state);
            healing += SongPricing.Healed(state.Songs, state) - SongPricing.Healed(started, state);
        }

        // The monsters it kills do nothing next round, and the songs it leaves up are the ones that act then (docs/phase-3-plan.md §3g, Step 2).
        int[] cards = [.. halves.Select(half => half.CardId)];
        var worth = state.Ahead.Worth(state, cards);
        var later = worth + conditions.Later;

        // A command that was priced is not left out, and a summon that is not there has nothing to price; one that could pick a monster or another character is.
        var priced = commands is not null && !halves.Any(half => half.CommandsOthers);
        var unpriced = values.SelectMany(v => v.Unpriced).Distinct(StringComparer.Ordinal).Where(type => !priced || type != Command.Type);
        return new TurnOption(halves, damage, kills, healing, net, damage + healing - net + later, [.. unpriced])
        {
            NextRound = later,
            Savings = stops ? SavingsOf(state, shields, exposure, NetExposure(coming, state, shields), worth, cards) : [],
            Opening = state.Openings,
        };
    }

    /// <summary>What the retaliates take off the party over the turn: each attacker's, capped at the most it had to lose (<see cref="MostToLose"/>).</summary>
    private static double Retaliated(IReadOnlyList<PlayValue> values, TurnState end) =>
        values
            .GroupBy(value => value.Attacker)
            .Sum(attacker => PlayValues.AtMost(attacker.Sum(value => value.RetaliateTaken), MostToLose(end, attacker.Key)));

    /// <summary>
    /// The health the attacker had when the turn started; for a summon, with what the turn healed it too, since the monsters are then
    /// counted to take no more than what it has left, and what retaliate took of that is no saving (docs/phase-3-plan.md §3j, A5).
    /// </summary>
    private static int MostToLose(TurnState end, int attacker)
    {
        var atStart = end.Start.Figures[attacker].Health;
        var atEnd = end.Live.Figures[attacker];
        return atEnd.Role == FigureRole.HeroSummon && atStart > 0 ? Math.Max(atStart, atEnd.Health) : atStart;
    }

    /// <summary>
    /// The monsters the turn leaves to die of a Wound before they act, and that would not have before it, each counted for the chance the
    /// turn's attacks left it alive: with those, the turn kills it.
    /// </summary>
    private static double KilledByWounds(TurnState end)
    {
        var already = Wounds.DieBeforeActing(end.Start, ImmutableDictionary<string, ImmutableArray<string>>.Empty, end.Acted);
        return Wounds.DieBeforeActing(end.Live, end.Applied, end.Acted)
            .Where(monster => !already.Contains(monster))
            .Sum(monster => end.Casualties.TryGetValue(monster, out var casualty) ? 1 - casualty.Chance : 1.0);
    }

    /// <summary>
    /// What the conditions on each monster the turn stops or hinders save: the damage still to take, or next round's worth, over what it
    /// would be with that monster left as it was and the others as the turn leaves them.
    /// </summary>
    /// <param name="taken">The damage still to take after the turn, shields taken into account.</param>
    /// <param name="worth">What the turn does for next round besides its Poison and curses (<see cref="RoundAhead.Worth"/>).</param>
    private static ImmutableArray<ConditionSaving> SavingsOf(
        TurnState end,
        ImmutableDictionary<string, double> shields,
        ExposureCache exposure,
        double taken,
        double worth,
        int[] cards)
    {
        var savings = ImmutableArray.CreateBuilder<ConditionSaving>();
        foreach (var (monster, conditions) in Disables.On(end.Applied, _ => true))
        {
            var left = end.WithApplied(Disables.Without(end.Applied, monster));
            var nextRound = end.Acted.Contains(monster);
            var saved = nextRound
                ? worth - end.Ahead.Worth(left, cards)
                : NetExposure(exposure.ComingAfter(left), left, shields) - taken;
            if (saved >= LeastSaving)
                savings.Add(new ConditionSaving(MonsterReply.ClassOf(monster), conditions, saved, nextRound));
        }
        return savings.ToImmutable();
    }

    /// <summary>
    /// What the summons the half commands do: each one a command picks plays its abilities from its own hex, as well as it can on the board
    /// the plays before it left. When a command reaches more of the character's summons than it takes, the one whose play does most is taken
    /// each time. The character is the one acting again when the state comes back.
    /// </summary>
    /// <remarks>
    /// The live line lists the players, then their summons, then the monsters, and only a monster is ever taken off the board, so the
    /// character and the summons keep their places in it through every play.
    /// </remarks>
    private static (ImmutableArray<CommandedPlay> Plays, TurnState State, ImmutableDictionary<string, double> Shields, bool CommandsOthers) Commanded(
        TurnState state,
        ImmutableArray<CardEffect> effects,
        CommandRules? commands,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        ImmutableDictionary<string, double> shields)
    {
        var plays = ImmutableArray.CreateBuilder<CommandedPlay>();
        if (commands is null)
            return (plays.ToImmutable(), state, shields, false);

        var character = state.ActorIndex;
        var others = false;
        foreach (var command in LegalPlays.PlayedBy(effects).Where(effect => effect.Type == Command.Type))
        {
            // Whom it can pick is settled before the first of them acts.
            var pick = commands.PickedBy(command, state.WithLive(state.Live, character));
            others |= pick.CanPickOthers;
            var waiting = pick.Summons.ToList();
            for (var taken = 0; taken < pick.Most && waiting.Count > 0; taken++)
            {
                var chosen = waiting.Count <= pick.Most - taken
                    ? CommandedPlayOf(state, waiting[0], command, commands, deck, exposure, shields)
                    : waiting
                        .Select(index => CommandedPlayOf(state, index, command, commands, deck, exposure, shields))
                        .MaxBy(candidate => WorthNow(candidate.State, candidate.Value, exposure, shields));
                var (summonState, play, value) = chosen;
                waiting.Remove(summonState.ActorIndex);
                plays.Add(new CommandedPlay(summonState.Actor.ClassId, TileText(summonState, summonState.ActorHex), play, value, Describe(summonState, play, value)));
                shields = Shielded(shields, summonState, value);
                state = HypotheticalBoard.Next(summonState, value);
            }
        }
        return (plays.ToImmutable(), state.WithLive(state.Live, character), shields, others);
    }

    /// <summary>The best play of the summon at <paramref name="index"/> under the command, and the state it is made from.</summary>
    private static (TurnState State, Play Play, PlayValue Value) CommandedPlayOf(
        TurnState state,
        int index,
        CardEffect command,
        CommandRules commands,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        ImmutableDictionary<string, double> shields)
    {
        var summonState = state.WithLive(state.Live, index);
        var nested = Command.For(command, commands.Summons[summonState.Actor.ClassId]);
        // A summon's own safety is not asked of the monsters: a character can have five, and a forecast for each tile of each would take
        // the whole budget. What it does to the monsters is what the card is for, so ties between its plays are left to staying put.
        var (play, value) = BestPlay(summonState, nested, deck, exposure, shields, hurry: () => true);
        return (summonState, play, value);
    }

    /// <summary><see cref="Benefit"/>, asking the monsters only when the play's worth rests on what they do.</summary>
    private static double WorthNow(TurnState state, PlayValue value, ExposureCache exposure, ImmutableDictionary<string, double> shields) =>
        Benefit(state, value, AsksTheMonsters(state, value) ? exposure.On(state.Live) : null, shields);

    /// <summary>What a play does, step by step, in words: where it moves to, and whom each ability is aimed at, by name and tile.</summary>
    internal static ImmutableArray<string> Describe(TurnState state, Play play, PlayValue value)
    {
        var at = state.ActorHex;
        var hits = 0; // the value's hits are in the order of the attacks, each in the order of its targets
        var steps = ImmutableArray.CreateBuilder<string>();
        foreach (var step in play.Steps)
        {
            switch (step)
            {
                case MoveStep move:
                    steps.Add(move.To == at ? "stay put" : $"move to {TileText(state, move.To)}");
                    at = move.To;
                    break;
                case TargetStep { Targets.IsEmpty: true } none:
                    steps.Add($"skip the {none.Type.ToLowerInvariant()}");
                    break;
                case TargetStep { Type: "Attack" } attack:
                    var struck = value.Hits.Skip(hits).Take(attack.Targets.Length).ToList();
                    hits += attack.Targets.Length;
                    // A summon's targets are listed in the order it attacks them in, which for the ones you pick is part of the advice.
                    var inOrder = attack with { Targets = [.. struck.Select(hit => hit.Figure)] };
                    steps.Add(Aimed(state, inOrder) + RetaliateText(struck) + OtherKillText(state, inOrder.Targets));
                    break;
                case TargetStep aimed:
                    steps.Add(Aimed(state, aimed));
                    break;
                case UnchosenStep { Type: Command.Type }:
                    steps.Add(CommandStep);
                    break;
                case SongStep sung:
                    steps.Add(SongText.Of(sung));
                    break;
                default:
                    steps.Add($"{step.Type} as printed");
                    break;
            }
        }
        return steps.ToImmutable();
    }

    /// <summary>An ability aimed at figures, with what it does to them besides: what a heal cures, and the conditions it puts on them (§3h).</summary>
    private static string Aimed(TurnState state, TargetStep step)
    {
        string NameOf(int figure) => $"{state.NameOf(figure)} at {TileText(state, state.HexOf(figure))}";

        var isCondition = CardConditions.IsCondition(step.Type);
        var names = step.Targets.Select(target =>
            $"{NameOf(target)}{(step.Type == "Heal" ? Cures(state.Live.Figures[target]) : "")}{ConditionText.ImmunitiesOf(state, step, target)}");
        var verb = isCondition ? ConditionText.VerbsOf(step) : step.Type.ToLowerInvariant();
        var riders = isCondition ? "" : ConditionText.RidersOf(state, step);
        return $"{verb} {string.Join(" and ", names)}{riders}{ConditionText.FriendsOf(state, step, NameOf)}";
    }

    /// <summary>What the attack's targets are expected to deal back to the attacker, to follow their names; nothing when none retaliates.</summary>
    private static string RetaliateText(IReadOnlyList<AttackHit> struck)
    {
        var taken = Shown.Of(struck.Sum(hit => hit.RetaliateTaken));
        if (taken <= 0)
            return "";
        var whose = struck.Count(hit => hit.RetaliateTaken > 0) > 1 ? "their retaliate" : "its retaliate";
        return $" (takes {Shown.Text(taken)} from {whose})";
    }

    /// <summary>
    /// The summons of other characters that may kill a target before you act, each with its chance (docs/phase-3-plan.md §3j, A8), to follow
    /// an attack; nothing when none may. With more than one target, the one meant is named.
    /// </summary>
    private static string OtherKillText(TurnState state, ImmutableArray<int> targets)
    {
        if (state.OtherKills.IsEmpty)
            return "";

        var said = targets.SelectMany(target =>
        {
            var monster = MonsterReply.KeyOf(state.Live.Figures[target]);
            var whom = targets.Length > 1 ? $"the {state.NameOf(target)} at {TileText(state, state.HexOf(target))}" : "it";
            return state.OtherKills
                .Where(kill => kill.Monster == monster && Shown.Percent(kill.Chance) > 0)
                .Select(kill => $"; the {state.NameOf(kill.Summon)} may kill {whom} first ({Shown.Percent(kill.Chance)}%)");
        });
        return string.Concat(said);
    }

    /// <summary>What a heal on the figure takes off it, to follow its name; a heal on a poisoned figure restores no health, and this says why it is played.</summary>
    private static string Cures(BoardFigure figure) =>
        (figure.IsPoisoned, figure.Has("Wound")) switch
        {
            (true, true) => " (cures Poison and Wound)",
            (true, false) => " (cures Poison)",
            (false, true) => " (cures Wound)",
            _ => "",
        };

    private static string TileText(TurnState state, int hex)
    {
        var (x, y) = state.Board.TileOf(hex);
        return $"({x},{y})";
    }

    /// <summary>
    /// The play with the most to show now: damage, healing and the shield that has damage to take off. Plays that tie are told apart by how
    /// little damage the party is expected to take after them, which is all a move is judged by; that is only asked when there is damage coming,
    /// and while there is time.
    /// </summary>
    internal static (Play Play, PlayValue Value) BestPlay(
        TurnState state,
        ImmutableArray<CardEffect> effects,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        ImmutableDictionary<string, double> shields,
        Func<bool> hurry)
    {
        var priced = LegalPlays.Of(state, effects).Select(play => (Play: play, Value: PlayValues.Of(state, effects, play, deck))).ToList();

        // Only some plays need to know what is coming to be weighed, so the monsters are not asked about a half that has none.
        var expected = priced.Any(pair => AsksTheMonsters(state, pair.Value)) ? exposure.On(state.Live) : null;
        var candidates = priced.Select(pair => (pair.Play, pair.Value, Benefit: Benefit(state, pair.Value, expected, shields))).ToList();

        var best = candidates.Max(candidate => candidate.Benefit);
        var tied = candidates
            .Where(candidate => candidate.Benefit >= best - Tie)
            .OrderByDescending(candidate => HelpUsed(candidate.Value))
            .ToList();
        if (tied.Count == 1)
            return (tied[0].Play, tied[0].Value);

        // With nothing coming no tile is safer than another, and with no time left there is no asking: the figure stays where it is if it can.
        var staying = tied.FirstOrDefault(candidate => candidate.Play.EndHex == state.ActorHex);
        var fallback = staying.Play is not null ? staying : tied[0];
        if (hurry() || NetExposure(exposure.On(state.Live).With(state, state.Applied), state, shields) <= Tie)
            return (fallback.Play, fallback.Value);

        // Each question costs a forecast, so only the few likeliest are asked: staying, then the tiles farthest from the enemies.
        var farFromFoes = FarFromFoes(state);
        var asked = tied
            .OrderBy(candidate => candidate.Play.EndHex == state.ActorHex ? 0 : 1)
            .ThenByDescending(candidate => farFromFoes(candidate.Play.EndHex))
            .Take(MostTilesAsked);

        var safest = fallback;
        var least = double.MaxValue;
        var weighed = false;
        foreach (var candidate in asked)
        {
            if (weighed && hurry())
                break;
            var next = HypotheticalBoard.Next(state, candidate.Value);
            // Health a heal gives a summon is more it can lose, which does not make where it ends less safe, so none is counted.
            var net = SongPricing.Taken(
                exposure.On(next.Live).With(next, next.Applied), next.Songs, next, Shielded(shields, state, candidate.Value), summonsOn: state.Live);
            weighed = true;
            if (net < least - Tie)
                (least, safest) = (net, candidate);
        }
        return (safest.Play, safest.Value);
    }

    /// <summary>
    /// How many times the play gives help that does something: a heal that restores health or cures, or a shield. It settles a tie in favour
    /// of giving it: help to a summon the monsters have more for than the health it has left changes nothing the turn is scored on, but in
    /// the game it can still keep it alive, and it costs nothing. Neither how much nor to whom counts, so it never takes a heal from the
    /// target the tie would otherwise go to, such as a character it cures. A heal nobody needs gives nothing, and is still left out.
    /// </summary>
    internal static int HelpUsed(PlayValue value) =>
        value.Heals.Length + value.Shields.Length + value.Cleansed.Count(cured => !value.Heals.Any(heal => heal.Figure == cured));

    /// <summary>How far a hex is from the nearest enemy, in steps: a guess at which tiles are safer, to decide which to ask the monsters about.</summary>
    internal static Func<int, int> FarFromFoes(TurnState state)
    {
        var distances = Enumerable.Range(0, state.Live.Figures.Length)
            .Where(figure => state.SideOf(figure) == Side.Foe)
            .Select(figure => state.Grid.ProximityDistances(state.HexOf(figure)))
            .ToList();
        return hex => distances.Count == 0 ? 0 : distances.Min(fromFoe => fromFoe[hex]);
    }

    /// <summary>
    /// Whether weighing the play takes the monsters' reply: its worth rests on what they do (<see cref="PlayValue.NeedsForecast"/>), or it
    /// heals a summon, which they take no more from than the health it has left.
    /// </summary>
    internal static bool AsksTheMonsters(TurnState state, PlayValue value) =>
        value.NeedsForecast || value.Heals.Any(heal => state.Live.Figures[heal.Figure].Role == FigureRole.HeroSummon);

    /// <summary>
    /// What a play does now: its damage and healing, the damage still to take that its shields, its song, its cures and the conditions it
    /// puts on monsters take off (and the Poison it puts on the party and the health it gives a summon add), what the song it sings deals or
    /// heals more than the one it replaces, what the song or the conditions do for next round, and what the Poison and curses it puts on
    /// monsters are worth. <paramref name="expected"/> is needed only when <see cref="AsksTheMonsters"/>. A kill's next round is not here:
    /// a half is chosen by what it does, and the turn is scored with it (<see cref="Finish"/>).
    /// </summary>
    /// <param name="expected">What the monsters are expected to do on the board the play is made from, or on the one before it.</param>
    internal static double Benefit(TurnState state, PlayValue value, Expected? expected, ImmutableDictionary<string, double> shields)
    {
        var applied = value.HindersMonsters ? HypotheticalBoard.AppliedAfter(state, value) : state.Applied;
        var coming = expected?.With(state, applied);
        // What a target retaliates with is damage taken, so a play that is worth less than it costs is not taken for free.
        var done = value.Damage + value.Healing + ConditionPricing.OfPlay(state, value, coming) - value.RetaliateTaken;
        if (!AsksTheMonsters(state, value))
            return done;

        var before = expected!.With(state, state.Applied);
        var covered = Shielded(shields, state, value);
        var songs = state.Songs.After(value, state.Actor.ClassId);
        var after = HypotheticalBoard.WithPartyConditions(HypotheticalBoard.Cured(state.Live, value.Cleansed), value.Inflicted);
        // The forecast in hand was made before the play, so Poison's 1 comes off whoever it cures and goes on whoever it poisons.
        IReadOnlyList<string> cured = [.. HypotheticalBoard.PoisonTakenOff(state.Live, after), .. SongPricing.CuredBySongs(songs, state, after)];
        var absorbed = SongPricing.Taken(before, state.Songs, state, shields)
            - SongPricing.Taken(
                coming!, songs, state, covered,
                cured: cured, poisoned: HypotheticalBoard.PoisonPutOn(state.Live, after), summonsOn: HypotheticalBoard.Healed(state.Live, value.Heals));
        var sung = value.ChangesSongs || value.HindersMonsters
            ? SongPricing.Retaliated(coming!, songs, state) - SongPricing.Retaliated(before, state.Songs, state)
                + SongPricing.Healed(songs, state) - SongPricing.Healed(state.Songs, state)
            : 0.0;
        var changesNextRound = value.ChangesSongs || !value.Cleansed.IsEmpty || value.PoisonsParty || value.HindersMonsters;
        return done + absorbed + sung + (changesNextRound ? state.Ahead.Change(state, songs, after, applied) : 0.0);
    }

    internal static ImmutableDictionary<string, double> Shielded(ImmutableDictionary<string, double> shields, TurnState state, PlayValue value) =>
        value.Shields.Aggregate(shields, (total, gain) =>
        {
            var classId = state.Live.Figures[gain.Figure].ClassId;
            return total.SetItem(classId, total.GetValueOrDefault(classId) + gain.Amount * gain.Share);
        });

    /// <summary>
    /// What the party is still expected to take: each class's share, less the shield it holds on each attack made on it (the turn's cards' and
    /// the songs' that are up), never below nothing.
    /// </summary>
    internal static double NetExposure(Coming coming, TurnState state, ImmutableDictionary<string, double> shields) =>
        SongPricing.Taken(coming, state.Songs, state, shields);

    /// <summary>The monsters' reply on a board, worked out once for each arrangement of figures and health the search comes to.</summary>
    internal sealed class ExposureCache(Func<LiveBoard, MonsterReply> forecast)
    {
        private readonly ConcurrentDictionary<string, Lazy<MonsterReply>> _known = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, Expected> _expected = new(StringComparer.Ordinal);

        /// <summary>
        /// What tells one arrangement of figures, health and the party's conditions from another: the monsters' reply is the same for the
        /// same key. The monsters' own conditions are not in it: no play changes them on the board.
        /// </summary>
        public static string KeyOf(LiveBoard board) =>
            string.Join('|', board.Figures.Select(figure => $"{(int)figure.Role}:{figure.ClassId}:{figure.X},{figure.Y}:{figure.Health}{PartyConditions(figure)}"));

        /// <summary>A party figure's conditions can change what the monsters do to it (Poison), and a heal takes them off.</summary>
        private static string PartyConditions(BoardFigure figure) =>
            SituationBuilder.IsTarget(figure) && !figure.Conditions.IsDefaultOrEmpty
                ? $":{string.Join('+', figure.Conditions.Order(StringComparer.Ordinal))}"
                : "";

        /// <remarks>
        /// The pairs of a hand are weighed on several threads that share this cache. Different boards are forecast side by side; a board that
        /// threads come to together is forecast by one of them while the others wait for it, so it is asked about once however many come.
        /// </remarks>
        public MonsterReply ReplyOf(LiveBoard board) =>
            _known.GetOrAdd(KeyOf(board), _ => new Lazy<MonsterReply>(() => forecast(board), LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        /// <summary>What the monsters are expected to do on the board as it stands, ready to be asked about with conditions on them.</summary>
        public Expected On(LiveBoard board) => _expected.GetOrAdd(KeyOf(board), _ => new Expected(ReplyOf(board), board));

        /// <summary>
        /// What the monsters are still expected to do after the plays of <paramref name="state"/>, with the conditions they put on monsters
        /// yet to act. A monster the plays may have killed counts for the chance it is alive, so the board is the one with every monster not
        /// surely dead on it. A reply that does not say which monster does what is asked of the board as the plays leave it, with the likelier
        /// outcome of each attack.
        /// </summary>
        public Coming ComingAfter(TurnState state)
        {
            if (state.Casualties.IsEmpty)
                return CountingSummons(On(state.Live).With(state, state.Applied), state);

            var board = state.LiveWithCasualties();
            var reply = ReplyOf(board);
            if (reply.ByMonster is null)
                return CountingSummons(On(state.Live).With(state, state.Applied), state);
            var dying = Wounds.DieBeforeActing(state.Live, state.Applied, state.Acted);
            return CountingSummons(
                Coming.WeighedBy(
                    Disables.Applied(reply, state.Applied, monster => !state.Acted.Contains(monster)),
                    board,
                    monster => dying.Contains(monster) ? 0.0 : state.Casualties.TryGetValue(monster, out var casualty) ? casualty.CountedInReply : 1.0),
                state);
        }

        /// <summary>
        /// The reply with a summon retaliate may have killed taking only its share of it (§3j, A5). The reply tells summons apart by class
        /// alone, so two of one class each take the average of their shares.
        /// </summary>
        private static Coming CountingSummons(Coming coming, TurnState state) =>
            state.Wear.IsEmpty
                ? coming
                : coming.Counting(state.Live.Figures
                    .Select((figure, index) => (Figure: figure, Index: index))
                    .Where(pair => pair.Figure.Role == FigureRole.HeroSummon)
                    .GroupBy(pair => pair.Figure.ClassId)
                    .ToImmutableDictionary(group => group.Key, group => group.Average(pair => state.ShareAlive(pair.Index))));
    }
}
