using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Bonuses;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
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

    /// <summary>The elements the half's card could have used up when it was played (§3o).</summary>
    public ImmutableArray<string> CouldUse { get; init; } = [];

    /// <summary>The item that lets the half be played besides the two (§3p: Ring of Haste); null for a half of the turn's own.</summary>
    public string? Item { get; init; }
}

/// <summary>What one figure did when a half commanded it: played from its own hex, on the board the plays before it left.</summary>
/// <param name="SummonClassId">The commanded figure's class: a summon's, or an ally character's (<see cref="Role"/> says which).</param>
/// <param name="From">The tile it started on, as <c>(x,y)</c>: the character can have several summons of one class.</param>
public sealed record CommandedPlay(string SummonClassId, string From, Play Play, PlayValue Value, ImmutableArray<string> Steps)
{
    /// <summary>Whether it is a summon or an ally character given an action (docs/phase-3-completion-plan.md §3q).</summary>
    public FigureRole Role { get; init; } = FigureRole.HeroSummon;
}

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

    /// <summary>The part of <see cref="Damage"/> that traps and hazardous terrain on pushes' ways do (§3j, C7); null without any.</summary>
    public GroundShare? Ground { get; init; }

    /// <summary>What your summons did on their turns before this one (docs/phase-3-plan.md §3j, A6); the turn's figures include it.</summary>
    public ImmutableArray<CommandedPlay> Opening { get; init; } = [];

    /// <summary>
    /// The monsters still to act that will go for someone else once a figure of yours they were after is dead, of those the turn neither
    /// stops nor likely kills (docs/phase-3-completion-plan.md §3n, N6).
    /// </summary>
    public ImmutableArray<MonsterRedirect> Redirects { get; init; } = [];

    /// <summary>
    /// The cards the turn puts in the lost pile, those a character pays to keep its health from the ground of its own moves included: of two
    /// turns that score the same, the one that loses fewer is better.
    /// </summary>
    public int CardsLost => Halves.Count(half => half.Loses) + GroundCards;

    /// <summary>The cards a character pays to keep from losing all its health to the traps and hazardous terrain on its own moves (docs/phase-3-completion-plan.md §3y).</summary>
    public int GroundCards { get; init; }

    /// <summary>
    /// What the cards the turn loses cost, which <see cref="Score"/> has taken off (docs/phase-3-plan.md §3i, Step 3, item 16): the rounds
    /// they take from the character that the scenario would have used, at what a round of it is worth. 0 while the cards last, and for a
    /// half whose effects are not priced, which is not charged.
    /// </summary>
    public double StaminaCost { get; init; }

    /// <summary>
    /// The chance the retaliates the turn draws take all the character's health (docs/phase-3-plan.md §3i, D1). <see cref="Score"/> has
    /// taken off that chance at the price of one lost card, which <see cref="StaminaCost"/> does not include.
    /// </summary>
    public double ExhaustChance { get; init; }

    /// <summary>
    /// What <see cref="Score"/> has added for the player's seeing the draw before the second half (docs/phase-3-completion-plan.md §3t, T1):
    /// the second half weighed on both outcomes of a first half that may kill, less what it comes to on the likelier board alone. Less than
    /// nothing when the second half does less on the other board. 0 when no monster was in doubt, and for card choice, which keeps one board.
    /// </summary>
    public double Outcomes { get; init; }

    /// <summary>
    /// What the elements the turn leaves give your other characters this round, or what it takes from them (§3o), which
    /// <see cref="Score"/> includes; next round's part is in <see cref="NextRound"/>.
    /// </summary>
    public double ElementsNow { get; init; }

    /// <summary>The elements the turn leaves or takes that matter to your other characters.</summary>
    public ImmutableArray<ElementNote> ElementNotes { get; init; } = [];

    /// <summary>What each summon the turn places is worth over the rounds after, which <see cref="NextRound"/> includes (§3q).</summary>
    public ImmutableArray<SummonNote> SummonNotes { get; init; } = [];

    /// <summary>What the turn's Bless, curses and Strengthen on your own side are worth, one each (§3q).</summary>
    public ImmutableArray<AllyNote> AllyNotes { get; init; } = [];

    /// <summary>What each persistent bonus the turn leaves on the board is worth over the rounds after, which <see cref="NextRound"/> includes (docs/phase-4-plan.md §4g).</summary>
    public ImmutableArray<BonusNote> BonusNotes { get; init; } = [];

    /// <summary>The items with abilities of their own the turn uses once its halves are played, each with what it does (§3p).</summary>
    public ImmutableArray<ItemUse> AfterItems { get; init; } = [];

    /// <summary>The hexes the turn brings the character nearer where it is heading (§3s), which <see cref="Score"/> values; 0 when it heads nowhere.</summary>
    public int Progress { get; init; }

    /// <summary>The tile of the closed door the turn opens with the whole party at it (§3s); null when it opens none that way.</summary>
    public (int X, int Y)? Opens { get; init; }

    /// <summary>The items the turn uses, of its halves and after them.</summary>
    public int ItemsUsed => Halves.Sum(half => half.Value.Used.Length) + AfterItems.Length;

    /// <summary>The board and the shields the halves leave, which an item used after them starts from.</summary>
    internal (TurnState State, ImmutableDictionary<string, double> Shields)? End { get; init; }

    /// <summary>The songs the turn takes the place of; after the cards lost, fewer is better.</summary>
    public int SongsReplaced => Halves.Count(half => half.Value.Replaced != 0);

    /// <summary>The elements the turn uses up; of turns that tie on everything else, the one that leaves more is better (§3o).</summary>
    public int ElementsUsed => Halves.Sum(half => half.Value.Consumed?.Elements.Length ?? 0);
}

/// <summary>The turns that were weighed, best first, and how many of the turns the cards allow that was.</summary>
public sealed record RankedTurns(ImmutableArray<TurnOption> Options, int Weighed, int Possible)
{
    /// <summary>False when the time ran out first: the best turn may be one that was not weighed.</summary>
    public bool Complete => Weighed == Possible;

    /// <summary>
    /// Every finished turn the search weighed, the best of each card combination among them: what else could be done, such as hitting
    /// another of two equal targets (docs/phase-3-party-plan.md §3v, decision 4).
    /// </summary>
    public ImmutableArray<TurnOption> Variants { get; init; } = [];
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

    /// <summary>How many of the best turns have Ring of Haste weighed at their end, which plays one more half on each (§3p).</summary>
    private const int MostHastened = 2;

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
        var unasked = start.WithOwnPlacements();
        var promising = plans
            .Select(slots => (Slots: slots, Hope: Play(unasked, slots, deck, nobody, () => true, commands).Score))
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
        return new RankedTurns(WithHaste(options, deck, exposure, commands), options.Count, plans.Count);
    }

    /// <summary>The turns a question ends with, the best of them with Ring of Haste weighed at their end, best first (§3p).</summary>
    internal static ImmutableArray<TurnOption> WithHaste(
        List<TurnOption> options,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        CommandRules? commands)
    {
        var ranked = BestFirst(options, option => option).ToList();
        for (var index = 0; index < ranked.Count && index < MostHastened; index++)
            ranked[index] = ItemPlays.Hastened(ranked[index], deck, exposure, commands);
        return [.. BestFirst(ranked, option => option)];
    }

    /// <summary>
    /// Best first (docs/phase-3-plan.md §3i): the higher score; of scores that are the same, the one that keeps more, which is fewer lost cards,
    /// then fewer songs replaced, then fewer elements used, then fewer items used; and then the order they came in.
    /// </summary>
    internal static IOrderedEnumerable<T> BestFirst<T>(IEnumerable<T> items, Func<T, TurnOption> turnOf) =>
        items
            .OrderByDescending(item => Math.Round(turnOf(item).Score, ScoreDigits))
            .ThenBy(item => turnOf(item).CardsLost)
            .ThenBy(item => turnOf(item).SongsReplaced)
            .ThenBy(item => turnOf(item).ElementsUsed)
            .ThenBy(item => turnOf(item).ItemsUsed);

    /// <summary>Whether a turn weighed later is better than one already kept: it scores more, or the same while keeping more.</summary>
    internal static bool Beats(TurnOption later, TurnOption kept) =>
        later.Score > kept.Score + Tie
        || (later.Score >= kept.Score - Tie
            && (later.CardsLost, later.SongsReplaced, later.ElementsUsed, later.ItemsUsed)
                .CompareTo((kept.CardsLost, kept.SongsReplaced, kept.ElementsUsed, kept.ItemsUsed)) < 0);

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
        return new RankedTurns(WithHaste(options, deck, exposure, commands), options.Count, plans.Count);
    }

    internal sealed record Slot(AbilityCard Card, HalfSlot Which, bool IsDefault)
    {
        public ImmutableArray<CardEffect> Effects { get; } =
            IsDefault
                ? (Which == HalfSlot.Top ? LegalPlays.DefaultTop : LegalPlays.DefaultBottom)
                : CardEffects.Of(Which == HalfSlot.Top ? Card.Top : Card.Bottom, Card.Id);

        public bool Loses => !IsDefault && (Which == HalfSlot.Top ? Card.TopPile : Card.BottomPile) != CardPile.Discard;

        /// <summary>What the half may use elements for; the default action has none (§3o).</summary>
        public ImmutableArray<ElementConsume> Consumes => IsDefault ? [] : Printed.Consumes;

        /// <summary>The elements the half infuses; the default action infuses none.</summary>
        public ImmutableArray<string> Infusions => IsDefault ? [] : Printed.Infusions;

        private CardHalf Printed => Which == HalfSlot.Top ? Card.Top : Card.Bottom;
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
    /// <param name="outcomes">What the second half comes to more on both outcomes of the first than on the likelier board (§3t, T1), given the board the first half left; the second half is weighed on one board when null.</param>
    internal static TurnOption Play(
        TurnState start,
        Slot[] slots,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        Func<bool> hurry,
        CommandRules? commands,
        Func<Reached, double>? outcomes = null)
    {
        var state = start;
        var played = ImmutableArray.CreateBuilder<TurnHalf>();
        var shields = start.OpeningShields;
        var worth = 0.0;

        foreach (var slot in slots)
        {
            var (play, value) = BestPlay(state, [.. ElementPlays.Of(state, slot, deck)], exposure, shields, hurry);
            var reached = Advance(state, slot, play, value, shields, deck, exposure, commands);
            if (played.Count == 0 && outcomes is not null)
                worth = outcomes(reached);
            played.Add(reached.Half);
            (state, shields) = (reached.State, reached.Shields);
        }
        var option = Finish(played.ToImmutable(), state, shields, exposure, commands);
        return worth == 0.0 ? option : WithOutcomes(option, worth);
    }

    /// <summary>The turn with <paramref name="worth"/> added to its score for the second half's other outcome (§3t, T1).</summary>
    internal static TurnOption WithOutcomes(TurnOption option, double worth) => option with { Outcomes = worth, Score = option.Score + worth };

    /// <summary>A half that has been played, the board and the shields it leaves for the half after it, and the way its commands went.</summary>
    internal sealed record Reached(TurnHalf Half, TurnState State, ImmutableDictionary<string, double> Shields, CommandWay Way);

    /// <summary>
    /// Plays <paramref name="play"/> as the half in <paramref name="slot"/>: what it does, the board after it, and what the summons it commands
    /// then do, the best each can at that moment unless <paramref name="way"/> says how they go.
    /// </summary>
    internal static Reached Advance(
        TurnState state,
        Slot slot,
        Play play,
        PlayValue value,
        ImmutableDictionary<string, double> shields,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        CommandRules? commands,
        CommandWay? way = null)
    {
        var steps = Describe(state, play, value);
        var commanded = way ?? CommandedAfter(state, slot, value, shields, deck, exposure, commands);
        if (commands is not null && commanded.Moves.IsEmpty)
        {
            var instead = commanded.CommandsOthers ? "play the command as printed" : "command no one: nothing it can command is in reach";
            steps = [.. steps.Select(step => step == CommandStep ? instead : step)];
        }
        var half = new TurnHalf(slot.Card.Id, slot.Which, slot.IsDefault, slot.Loses, EffectsOf(slot, value), play, value, steps)
        {
            Commanded = [.. commanded.Moves.Select(Told)],
            CommandsOthers = commanded.CommandsOthers,
            CouldUse = [.. slot.Consumes.SelectMany(consume => consume.Elements).Where(state.Live.Elements.IsAvailable).Distinct()],
        };
        return new Reached(half, commanded.State, commanded.Shields, commanded);
    }

    /// <summary>What the summons the half commands do after its own abilities have made <paramref name="value"/>, each its best at that moment.</summary>
    internal static CommandWay CommandedAfter(
        TurnState state,
        Slot slot,
        PlayValue value,
        ImmutableDictionary<string, double> shields,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        CommandRules? commands) =>
        Commanded(HypotheticalBoard.Next(state, value), EffectsOf(slot, value), commands, deck, exposure, Shielded(shields, state, value));

    /// <summary>The half's abilities as the play performs them: with what it used elements (§3o) or an item (§3p) for, else as printed.</summary>
    internal static ImmutableArray<CardEffect> EffectsOf(Slot slot, PlayValue value) =>
        value.Consumed?.Effects
        ?? (value.Used.Select(use => use.Effects).FirstOrDefault(effects => !effects.IsDefault) is { IsDefault: false } changed ? changed : slot.Effects);

    /// <summary>A commanded summon's play, as the turn lists it.</summary>
    private static CommandedPlay Told(CommandedMove move) =>
        new(move.From.Actor.ClassId, TileText(move.From, move.From.ActorHex), move.Play, move.Value, Describe(move.From, move.Play, move.Value))
        {
            Role = move.From.Actor.Role,
        };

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
        // The items with abilities of their own used once the halves are played (§3p), each only when it is worth more than keeping it.
        var extras = ItemPlays.AtEnd(state, shields, exposure);
        // A curse turns some of the attacks still to come into misses, and with Poison it has hits left to come (docs/phase-3-plan.md §3h).
        // It answers the attacks as they land, those after a summon's death passed on (§3k), which is worked out only when there is one.
        var cursed = state.Applied.Values.Any(put => put.Contains(CardConditions.Curse));
        var conditions = ConditionPricing.OfTurn(state, cursed ? SongPricing.Landed(coming, state.Songs, state, shields) : coming);
        // What your summons did before the turn counts in its figures (§3j, A6).
        var values = state.Openings.Select(opening => opening.Value)
            .Concat(halves.SelectMany(half => half.Commanded.Select(commanded => commanded.Value).Prepend(half.Value)))
            .ToList();
        // A shield against attacks takes its part off what is coming (§3p, I6).
        var armour = ItemPlays.Armour(state, coming);
        // The retaliates the turn's attacks drew come after the shields, which do not take them off (docs/phase-3-plan.md §3i).
        // The cards' guards of this round take damage off what is coming and deal some back (§3q).
        var guarded = RoundGuards.Worth(coming, state, state.Guards, shields);
        // The summons the turn places draw some of the monsters off the party (§3q), judged on the board the turn started on.
        BoardFigure[] placed = [.. values.SelectMany(value => value.Summoned)];
        var placement = placed.Length == 0 ? null : SummonWorth.Of(state, placed, exposure.ComingAfter);
        var drawn = placement is null
            ? 0
            : SongPricing.Taken(placement.Before, placement.Start.Songs, placement.Start, shields)
                - SongPricing.Taken(placement.Coming, placement.Placed.Songs, placement.Placed, shields);
        var net = Math.Max(0, NetExposure(coming, state, shields) - conditions.ThisRound - guarded.Prevented - drawn - armour) + Retaliated(values, state);
        double damage = values.Sum(v => v.Damage) + guarded.Dealt, kills = values.Sum(v => v.Kills) + KilledByWounds(state);
        var healing = values.Sum(v => v.Healing) + extras.Sum(extra => extra.Value.Healing);
        var stops = Disables.On(state.Applied, _ => true).Any();
        if (state.Songs.HasChanged || stops)
        {
            var started = state.Songs.AtStart();
            // What the songs would have dealt had no monster been stopped, so that a stunned one's attacks into a retaliate are given up.
            var untouched = stops ? exposure.ComingAfter(state.WithApplied(Disables.WithoutAll(state.Applied))) : coming;
            damage += SongPricing.RetaliatedAsItLands(coming, state.Songs, state, shields) - SongPricing.RetaliatedAsItLands(untouched, started, state, shields)
                + SongPricing.Aided(coming, state.Songs, state, nextRound: false) - SongPricing.Aided(untouched, started, state, nextRound: false);
            healing += SongPricing.Healed(state.Songs, state) - SongPricing.Healed(started, state);
        }

        // The monsters it kills do nothing next round, and the songs it leaves up are the ones that act then (docs/phase-3-plan.md §3g, Step 2).
        int[] cards = [.. halves.Select(half => half.CardId)];
        var worth = state.Ahead.Worth(state, cards);
        // The elements the turn leaves, against those it started with, to your other characters (§3o).
        var elements = state.ElementWorth.Change(state.Start.Elements, state.Live.Elements);
        // What the summons' turns after this one come to (§3q).
        var summons = placement?.Notes ?? [];
        // Bless, Curse and Strengthen on your own side count on each figure's next attack (§3q).
        var allyNotes = AllyAttacks.Notes(state, values.SelectMany(value => value.Inflicted));
        var onAllies = allyNotes.Sum(note => note.Worth);
        // What the persistent bonuses the turn leaves up do on the rounds after it (docs/phase-4-plan.md §4g).
        var bonusNotes = BonusWorth.Of(state, coming, values.SelectMany(value => value.Bonuses));
        var later = worth + conditions.Later + elements.Later + summons.Sum(note => note.Worth) + onAllies + bonusNotes.Sum(note => note.Worth);

        // A command that was priced is not left out, and a summon that is not there has nothing to price; one that could pick a monster or another character is.
        var priced = commands is not null && !halves.Any(half => half.CommandsOthers);
        var unpriced = values.SelectMany(v => v.Unpriced).Distinct(StringComparer.Ordinal).Where(type => !priced || type != Command.Type);
        // A card the turn loses takes rounds from the character that the scenario would have used; a half the advisor cannot price is not charged.
        // A card a character pays to keep its health from a trap on its way is lost the same, and from the same piles (§3y, O3).
        var groundCards = values.Sum(value => value.GroundCards);
        // Lost cards a play brings back give rounds back (§3q), so they come off what the lost cards cost.
        var stamina = state.Stamina.Of(halves.Count(half => IsCharged(half, priced)) + groundCards) - state.Stamina.Recovered(values.Sum(value => value.Recovered));
        // A retaliate that would take all the character's health costs it a card to negate (D1): the chance of that, at the price of one.
        var exhaust = Exhausted(values, state);
        // An item's extra counts what it is worth over keeping it, its healing besides, which is in the figure already; the items the halves
        // used cost what keeping them was worth, and the discarded cards a potion brought back give rounds.
        var itemsAfter = extras.Sum(extra => extra.Gain - extra.Value.Healing);
        var kept = values.Sum(value => value.Kept);
        // Where the character is heading (§3s): the hexes gained, a door opened, a token picked up, and a song of speed for the others.
        var walked = state.Made.Worth + Walking.Picked(state) + Walking.Speed(state);
        var score = damage + healing - net + elements.Now + later - stamina - exhaust * state.Stamina.OfOne + itemsAfter - kept
            + state.Stamina.RecoveredFromDiscard(values.Sum(value => value.Discards)) + walked;
        return new TurnOption(halves, damage, kills, healing, net, score, [.. unpriced])
        {
            NextRound = later,
            ElementsNow = elements.Now,
            ElementNotes = state.ElementWorth.Notes(state.Start.Elements, state.Live.Elements, halves),
            SummonNotes = summons,
            AllyNotes = allyNotes,
            BonusNotes = bonusNotes,
            StaminaCost = stamina,
            Progress = state.Made.Hexes,
            Opens = state.Made.Door >= 0 && state.Goals is { Kind: GoalKind.Door, OthersAtDoor: true } ? state.Board.TileOf(state.Made.Door) : null,
            GroundCards = groundCards,
            ExhaustChance = exhaust,
            Savings = stops ? SavingsOf(state, shields, exposure, NetExposure(coming, state, shields), worth, cards) : [],
            Opening = state.Openings,
            AfterItems = [.. extras.SelectMany(extra => extra.Value.Used)],
            End = (state, shields),
            Ground = GroundShare.Sum(values.SelectMany(value => value.Hits).Select(hit => hit.Ground)),
            Redirects = coming.Redirects.IsEmpty ? [] : [.. coming.Redirects.Where(redirect => StillActs(state, redirect.Monster))],
        };
    }

    /// <summary>
    /// Whether what was said of the monster's plan before the turn's plays still holds: they put no Stun, Disarm or Immobilize on it and it
    /// is not more likely dead than not.
    /// </summary>
    private static bool StillActs(TurnState end, string monster) =>
        !Disables.MayChangeWhomItAttacks(end.Applied, monster) && !(end.Casualties.TryGetValue(monster, out var casualty) && casualty.Chance > 0.5);

    /// <summary>
    /// Whether the turn pays for the card of a half that sends it to the lost pile: not when the half does something the advisor cannot price
    /// (a summon, Bless), since every such card would then lose to doing nothing (docs/phase-3-plan.md §3i, decision 12). A command it prices does not count.
    /// </summary>
    private static bool IsCharged(TurnHalf half, bool commandsPriced) =>
        half.Loses && half.Value.Unpriced.All(type => commandsPriced && type == Command.Type);

    /// <summary>
    /// The chance the retaliates the turn draws take all the health a character had when it started (docs/phase-3-plan.md §3i, D1). A summon
    /// is not counted: it cannot pay a card to stay, so its retaliate death is in what it still does (§3j, A5).
    /// </summary>
    internal static double Exhausted(IReadOnlyList<PlayValue> values, TurnState end) =>
        end.Stamina.OfOne <= 0
            ? 0
            : values
                .Where(value => end.Live.Figures[value.Attacker].Role == FigureRole.Player)
                .GroupBy(value => value.Attacker)
                .Sum(attacker => PlayValues.ExhaustedBy(
                    attacker.SelectMany(value => value.Hits),
                    end.Start.Figures[attacker.Key].Health - (int)Math.Round(attacker.Sum(value => value.GroundTaken))));

    /// <summary>What the retaliates take off the party over the turn: each attacker's, capped at the most it had to lose (<see cref="MostToLose"/>).</summary>
    private static double Retaliated(IReadOnlyList<PlayValue> values, TurnState end) =>
        values
            .GroupBy(value => value.Attacker)
            .Sum(attacker => PlayValues.AtMost(attacker.Sum(value => value.RetaliateTaken + value.GroundTaken), MostToLose(end, attacker.Key)));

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
    private static CommandWay Commanded(
        TurnState state,
        ImmutableArray<CardEffect> effects,
        CommandRules? commands,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        ImmutableDictionary<string, double> shields)
    {
        var moves = ImmutableArray.CreateBuilder<CommandedMove>();
        if (commands is null)
            return new CommandWay([], state, shields, false);

        var character = state.ActorIndex;
        var others = false;
        foreach (var command in LegalPlays.PlayedBy(effects).Where(effect => effect.Type == Command.Type))
        {
            // Whom it can pick is settled before the first of them acts.
            var pick = commands.PickedBy(command, state.WithLive(state.Live, character));
            others |= pick.CanPickOthers;
            var waiting = pick.Figures.ToList();
            for (var taken = 0; taken < pick.Most && waiting.Count > 0; taken++)
            {
                var commanding = state.WithLive(state.Live, character);
                var chosen = waiting.Count <= pick.Most - taken
                    ? CommandedPlayOf(commanding, waiting[0], command, commands, deck, exposure, shields)
                    : waiting
                        .Select(index => CommandedPlayOf(commanding, index, command, commands, deck, exposure, shields))
                        .MaxBy(candidate => WorthNow(candidate.State, candidate.Value, exposure, shields));
                var (summonState, play, value) = chosen;
                waiting.Remove(summonState.ActorIndex);
                moves.Add(new CommandedMove(summonState, play, value, shields));
                shields = Shielded(shields, summonState, value);
                state = HypotheticalBoard.Next(summonState, value);
            }
        }
        return new CommandWay(moves.ToImmutable(), state.WithLive(state.Live, character), shields, others);
    }

    /// <summary>The best play of the figure at <paramref name="index"/> under the command, and the state it is made from.</summary>
    /// <param name="state">The board when the command is played, for the character who commands.</param>
    /// <param name="deck">The commanding character's modifier deck; an ally draws from its own.</param>
    private static (TurnState State, Play Play, PlayValue Value) CommandedPlayOf(
        TurnState state,
        int index,
        CardEffect command,
        CommandRules commands,
        ImmutableArray<DeckGroup> deck,
        ExposureCache exposure,
        ImmutableDictionary<string, double> shields)
    {
        var commanded = state.WithLive(state.Live, index);
        var nested = commands.PlayedBy(command, commanded.Actor);
        // A commanded figure's own safety is not asked of the monsters: a character can have five summons, and a forecast for each tile of
        // each would take the whole budget. What it does to the monsters is what the card is for, so ties are left to staying put.
        var (play, value) = BestPlay(commanded, nested, commands.DeckFor(state, index, deck), exposure, shields, hurry: () => true);
        return (commanded, play, value);
    }

    /// <summary><see cref="Benefit"/>, asking the monsters only when the play's worth rests on what they do.</summary>
    private static double WorthNow(TurnState state, PlayValue value, ExposureCache exposure, ImmutableDictionary<string, double> shields) =>
        Benefit(state, value, AsksTheMonsters(state, value) ? exposure.On(state.Live) : null, shields);

    /// <summary>What a play does, step by step, in words: where it moves to, and whom each ability is aimed at, by name and tile.</summary>
    internal static ImmutableArray<string> Describe(TurnState state, Play play, PlayValue value)
    {
        var at = state.ActorHex;
        // The value's hits of the attacks are in the order of the attacks, each in the order of its targets; a push alone has its own.
        var attackHits = value.Hits.Where(hit => !hit.ByPushAlone && !hit.Direct).ToList();
        var hits = 0;
        var now = state; // as the pushes so far leave it, which names a monster where it stands by then
        var walked = 0; // the health the ground of the moves so far took off a character
        var steps = ImmutableArray.CreateBuilder<string>();
        steps.AddRange(value.Used.Where(use => !use.Effects.IsDefault).Select(use => $"use {use.Name}: {use.What}"));
        foreach (var step in play.Steps)
        {
            switch (step)
            {
                case MoveStep move:
                    steps.Add(move.To == at ? "stay put" : $"move to {TileText(state, move.To)}{WalkText(state, move.Way, ref walked)}");
                    at = move.To;
                    break;
                case SwapStep { First: < 0 }:
                    steps.Add("skip the swap");
                    break;
                case SwapStep swap:
                    steps.Add($"swap {Named(now, [swap.First, swap.Second], "with")}");
                    break;
                case TargetStep { Type: "RecoverLostCards", Targets.IsEmpty: false } recovery:
                    steps.Add($"recover up to {recovery.Amount} lost cards");
                    break;
                case TargetStep { Type: "RemoveConditions", Targets.IsEmpty: false } cure:
                    steps.Add($"remove the conditions from {Named(now, cure.Targets)}");
                    break;
                // An enemy's move with no enemy to take it has its own words, further down.
                case TargetStep { Targets.IsEmpty: true } none when none.Type != Command.Type:
                    steps.Add($"skip the {none.Type.ToLowerInvariant()}");
                    break;
                case TargetStep { Type: "Attack" } attack:
                    var struck = attackHits.Skip(hits).Take(attack.Targets.Length).ToList();
                    hits += attack.Targets.Length;
                    // A summon's targets are listed in the order it attacks them in, which for the ones you pick is part of the advice.
                    var inOrder = attack with { Targets = [.. struck.Select(hit => hit.Figure)] };
                    var (attackPushes, pushedOn) = PushText(now, attack.Pushes, value);
                    var alsoPushed = attack.Pushes.Length switch
                    {
                        0 => "",
                        _ when attack.Targets.Length == 1 => $" and {Verb(attack.Pushes[0])} it to {attackPushes[0].Way}",
                        _ => $", and {Verb(attack.Pushes[0])} {string.Join(", then ", attackPushes.Select(push => $"the {push.Whom} to {push.Way}"))}",
                    };
                    steps.Add(Aimed(now, inOrder) + alsoPushed + RetaliateText(struck) + OtherKillText(now, inOrder.Targets));
                    now = pushedOn;
                    break;
                case SummonStep { Figures.IsEmpty: true }:
                    steps.Add("place no summon");
                    break;
                case SummonStep summon:
                    steps.Add($"summon {string.Join(" and ", summon.Figures.Select(figure => $"{now.NameOf(figure)} at {TileText(now, now.Board.HexOf(figure.X, figure.Y))}"))}");
                    break;
                case TargetStep { Type: "Retaliate" } answer:
                    steps.Add($"retaliate {answer.Amount} on {Named(now, answer.Targets)}");
                    break;
                case TargetStep { Type: "AttackersGainDisadvantage" } shy:
                    steps.Add($"attacks on {Named(now, shy.Targets)} have disadvantage");
                    break;
                case TargetStep { Type: "PreventDamage" } prevent:
                    steps.Add($"prevent the next {(prevent.Amount == 1 ? "damage" : $"{prevent.Amount} damages")} to {Named(now, prevent.Targets, "or")}");
                    break;
                case TargetStep { Type: "Damage" } harm:
                    steps.Add($"deal {harm.Amount} damage to {Named(now, harm.Targets)}");
                    break;
                case TargetStep { Type: "Kill" } kill:
                    steps.Add($"kill {Named(now, kill.Targets)}");
                    break;
                case TargetStep { Type: "Push" or "Pull" } shove:
                    var (shoves, shovedOn) = PushText(now, shove.Pushes, value);
                    steps.Add($"{shove.Type.ToLowerInvariant()} {string.Join(", then ", shoves.Select(push => $"{push.Whom} to {push.Way}"))}");
                    now = shovedOn;
                    break;
                case TargetStep { Type: Command.Type } steer:
                    var (walks, walkedOn) = PushText(now, steer.Pushes, value);
                    steps.Add(walks.Count == 0 ? "move no enemy" : $"move {string.Join(", then ", walks.Select(walk => $"{walk.Whom} to {walk.Way}"))}");
                    now = walkedOn;
                    break;
                case TargetStep aimed:
                    var (aimedPushes, aimedOn) = PushText(now, aimed.Pushes, value);
                    steps.Add(Aimed(now, aimed) + (aimedPushes.Count == 0
                        ? ""
                        : $", and {Verb(aimed.Pushes[0])} {string.Join(", then ", aimedPushes.Select(push => $"the {push.Whom} to {push.Way}"))}"));
                    now = aimedOn;
                    break;
                case UnchosenStep { Type: Command.Type }:
                    steps.Add(CommandStep);
                    break;
                case SongStep sung:
                    steps.Add(SongText.Of(sung));
                    break;
                case BonusStep bonus:
                    steps.Add(PersistentBonuses.Words(bonus.Bonus));
                    break;
                default:
                    steps.Add($"{step.Type} as printed");
                    break;
            }
        }
        return steps.ToImmutable();
    }

    private static string Verb(FigurePush push) => push.Pulls ? "pull" : "push";

    /// <summary>Each figure by name and tile, as an attack names its targets.</summary>
    private static string Named(TurnState state, ImmutableArray<int> targets, string joined = "and") =>
        string.Join($" {joined} ", targets.Select(target => $"{state.NameOf(target)} at {TileText(state, state.HexOf(target))}"));

    /// <summary>
    /// What a move of the acting figure's own goes through (docs/phase-3-completion-plan.md §3y, O4), as a push's way is said: " through a trap
    /// (3)". A character that would lose all its health to it is told that it costs a card, and <paramref name="walked"/> is the health the
    /// moves before it took, which it adds to when this one does not.
    /// </summary>
    private static string WalkText(TurnState state, GroundOnWay? way, ref int walked)
    {
        if (way is null)
            return "";
        var said = OnTheWay(way);
        if (state.Actor.Role != FigureRole.Player || state.Actor.Health <= 0)
            return said;
        if (way.Damage < state.Actor.Health - walked)
        {
            walked += way.Damage;
            return said;
        }
        return $"{said}, which costs a card: it would take all your health";
    }

    /// <summary>
    /// Each push in words, in the order made: whom, by name and the tile it is on then, and where to, with what is on the way (§3j, C7), as
    /// "(4,3) through a trap (8)". The board returned is as the pushes leave it, with the traps the play's likelier outcome sets off gone.
    /// </summary>
    private static (List<(string Whom, string Way)> Pushes, TurnState After) PushText(TurnState state, ImmutableArray<FigurePush> pushes, PlayValue value)
    {
        var said = new List<(string, string)>();
        var now = state;
        foreach (var push in pushes)
        {
            var whom = $"{now.NameOf(push.Figure)} at {TileText(now, now.HexOf(push.Figure))}";
            said.Add((whom, $"{TileText(now, push.To)}{OnTheWay(GroundOnWay.Of(now, push))}"));
            var sprung = value.Pushed.FirstOrDefault(done => done.Figure == push.Figure && done.To == push.To)?.Sprung ?? [];
            now = now.Pushed(push.Figure, push.To, sprung);
        }
        return (said, now);
    }

    /// <summary>" through a trap (8)": the traps and hazardous terrain on a push's way, and what they do to a figure that goes all of it.</summary>
    private static string OnTheWay(GroundOnWay ground)
    {
        var traps = ground.Entered.Count(one => one.Hit.IsTrap);
        var hazard = ground.Entered.Any(one => !one.Hit.IsTrap);
        if (traps == 0 && !hazard)
            return "";
        var trapped = traps == 1 ? "a trap" : $"{traps} traps";
        var through = (traps, hazard) switch
        {
            (0, _) => "hazardous terrain",
            (_, false) => trapped,
            _ => $"{trapped} and hazardous terrain",
        };
        return ground.Damage > 0 ? $" through {through} ({ground.Damage})" : $" through {through}";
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
        Func<bool> hurry) =>
        BestPlay(state, [.. PlayValues.OfEach(state, effects, deck)], exposure, shields, hurry);

    /// <summary>The same, of the plays already priced.</summary>
    private static (Play Play, PlayValue Value) BestPlay(
        TurnState state,
        List<(Play Play, PlayValue Value)> priced,
        ExposureCache exposure,
        ImmutableDictionary<string, double> shields,
        Func<bool> hurry)
    {
        // Only some plays need to know what is coming to be weighed, so the monsters are not asked about a half that has none.
        var weighing = new PlayWeighing(state, shields, new Lazy<Expected>(() => exposure.On(state.Live)));
        var candidates = priced.Select(pair => (pair.Play, pair.Value, Benefit: weighing.Of(pair.Value))).ToList();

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

        // Each question costs a forecast, so only the few likeliest are asked: staying, then the tiles farthest from the enemies. Plays that
        // push come after those that don't, so that the many ways of a push don't take the places of the tiles.
        var farFromFoes = FarFromFoes(state);
        var asked = tied
            .OrderBy(candidate => candidate.Value.Pushed.IsEmpty ? 0 : 1)
            .ThenBy(candidate => candidate.Play.EndHex == state.ActorHex ? 0 : 1)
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

    /// <summary>What one play does now, weighed on its own (<see cref="PlayWeighing"/>, which weighs the plays of a half together).</summary>
    /// <param name="expected">What the monsters are expected to do on the board the play is made from, or on the one before it; needed only when <see cref="AsksTheMonsters"/>.</param>
    internal static double Benefit(TurnState state, PlayValue value, Expected? expected, ImmutableDictionary<string, double> shields) =>
        new PlayWeighing(state, shields, new Lazy<Expected>(() => expected!)).Of(value);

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
        /// same key. Of the monsters' own conditions only Sleep is in it, the one a play changes on the board, by waking them. Who each
        /// monster is, is in it, since the reply names it, and a push can move one onto the tile another of its class stood on.
        /// </summary>
        public static string KeyOf(LiveBoard board) =>
            string.Join('|', board.Figures.Select(figure => $"{(int)figure.Role}:{figure.ClassId}:{figure.X},{figure.Y}:{figure.Health}{(figure.Shield > 0 ? $"+{figure.Shield}" : "")}{Who(figure)}{PartyConditions(figure)}"))
            + board.SprungKey()
            + board.Elements.Key();

        private static string Who(BoardFigure figure) =>
            figure.Role == FigureRole.Monster ? $":{figure.Id}{(figure.Has("Sleep") ? ":Sleep" : "")}" : "";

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
        public Expected On(LiveBoard board) => _expected.GetOrAdd(KeyOf(board), _ => new Expected(ReplyOf(board), board, ReplyOf));

        /// <summary>
        /// What the monsters are still expected to do after the plays of <paramref name="state"/>, with the conditions they put on monsters
        /// yet to act. A monster the plays may have killed counts for the chance it is alive, so the board is the one with every monster not
        /// surely dead on it. A reply that does not say which monster does what is asked of the board as the plays leave it, with the likelier
        /// outcome of each attack.
        /// </summary>
        public Coming ComingAfter(TurnState state)
        {
            if (state.Casualties.IsEmpty)
                return On(state.Live).With(state, state.Applied);

            var board = state.LiveWithCasualties();
            var reply = ReplyOf(board);
            if (reply.ByMonster is null)
                return On(state.Live).With(state, state.Applied);

            var dying = Wounds.DieBeforeActing(state.Live, state.Applied, state.Acted);
            Coming Made(MonsterReply from, LiveBoard on) => Coming.WeighedBy(
                Disables.Applied(from, state.Applied, monster => !state.Acted.Contains(monster)),
                on,
                monster => dying.Contains(monster) ? 0.0 : state.Casualties.TryGetValue(monster, out var casualty) ? casualty.CountedInReply : 1.0);

            return Made(reply, board).RemadeBy(figures =>
            {
                var rest = Coming.BoardWithout(board, figures);
                return Made(ReplyOf(rest), rest);
            });
        }
    }
}
