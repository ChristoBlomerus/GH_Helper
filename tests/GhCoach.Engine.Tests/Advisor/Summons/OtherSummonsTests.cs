using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// Other characters' summons (docs/phase-3-plan.md §3j, A7): one that acts before you can only take targets away. Each monster it may kill
/// counts on your attacks for the chance it is still there, weighed by the chance the summon acts first. Its damage is not yours, nothing
/// moves for it, and the monsters' reply is worked out as though it weren't there: its kill happens whatever you do.
/// </summary>
public sealed class OtherSummonsTests
{
    private const string Mage = "MageID"; // the character advised
    private const string Tyrant = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";
    private const string Rat = "RatSwarmID";
    private const string Wisp = "MageWispID"; // the Mage's own

    private static readonly BoardMap Row = Map("........");

    /// <summary>13 cards that add nothing and 7 that miss: an attack 2 kills a monster on 2 health 65 times in 100.</summary>
    private static readonly ImmutableArray<DeckGroup> MostlyHits =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 13),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 7),
    ];

    /// <summary>The weak monster does 10 to the Mage.</summary>
    private static readonly MonsterReply FromTheWeak = new(ImmutableDictionary<string, double>.Empty.Add(Mage, 10.0))
    {
        ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty
            .Add("WeakID@1,0", ImmutableDictionary<string, double>.Empty.Add(Mage, 10.0)),
    };

    private static HeroSummon Stats(string stats) =>
        CatalogueParser.ParseHeroSummon(Samples.Root($"""
            Parser: HeroSummon
            ID: BeastID
            LocKey: $Beast$
            Model: Beast
            Health: 8
            {stats}
            """));

    private static CommandRules Rules() =>
        new(
            new Dictionary<string, HeroSummon>
            {
                [Bear] = Stats("Move: 3\nAttack: 2\nRange: 1"),
                [Rat] = Stats("Move: 2\nAttack: 2\nRange: 2"),
                [Wisp] = Stats("Move: 2\nAttack: 2\nRange: 2"),
            },
            new Dictionary<string, string> { [Bear] = Tyrant, [Rat] = Tyrant, [Wisp] = Mage });

    private static BoardFigure Hero(string classId, int x) => Player(classId, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Beast(string classId, int x) => Summon(classId, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Foe(string classId, int x, int health) => Monster(classId, x) with { Health = health, MaxHealth = health };

    /// <summary>The weak monster on 1 is next to the Mage on 0 and to the Bear on 2; the Bear's owner is out of the way.</summary>
    private static TurnState Facing() => State(Row, Hero(Mage, 0), Hero(Tyrant, 7), Beast(Bear, 2), Foe("WeakID", 1, 2));

    private static GreedyTurn.ExposureCache Quiet() => new(_ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

    private static ImmutableArray<OtherTurn> TheirTurns(TurnState state, ImmutableArray<DeckGroup> deck) =>
        OtherSummons.Played(state, OtherSummons.AtChoice(state, Rules()), Rules(), _ => deck, Quiet());

    private static TurnState AfterTheirs(TurnState state, double chanceFirst, ImmutableArray<DeckGroup> deck) =>
        OtherSummons.Before(state, TheirTurns(state, deck), _ => chanceFirst);

    private static int IndexOf(TurnState state, string classId) => state.Live.Figures.ToList().FindIndex(figure => figure.ClassId == classId);

    private static PlayValue Attack(TurnState state, int amount, ImmutableArray<DeckGroup> deck = default) =>
        PlayValues.Of(
            state,
            [Effect("Attack", amount)],
            new Play([new TargetStep("Attack", amount, [IndexOf(state, "WeakID")])], state.ActorHex),
            deck.IsDefault ? [] : deck);

    private static double ComingOn(TurnState state) => new GreedyTurn.ExposureCache(_ => FromTheWeak).ComingAfter(state).Damage[Mage];

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static JournalEvent AtChoice(int round, params string[] summons)
    {
        var listed = string.Join(',', summons.Select((classId, index) => $"{{\"class\":\"{classId}\",\"tile\":[{index},0]}}"));
        return Line($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"SelectAbilityCardsOrLongRest\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[{listed}],\"elements\":{{}}}}");
    }

    private static JournalEvent Started(string actorType, string classId, int round) =>
        Line($"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"SEventAbilityMove\",\"AbilitySubType\":\"AbilityStart\",\"ActorType\":\"{actorType}\",\"ActorClassID\":\"{classId}\",\"Round\":{round}}}}}");

    // ---- which summons ----

    [Fact]
    public void Another_characters_summons_are_those_on_the_board_that_are_not_yours()
    {
        var state = State(Row, Hero(Mage, 0), Hero(Tyrant, 7), Beast(Bear, 2), Beast(Wisp, 3));

        Assert.Equal([2], OtherSummons.AtChoice(state, Rules()));
    }

    [Theory]
    [InlineData("Player", Tyrant, 2, false)] // its owner has started its turn, so the summon has had its own
    [InlineData("HeroSummon", Bear, 2, false)] // it has had its turn
    [InlineData("Player", Tyrant, 1, true)] // that was last round
    [InlineData("Player", Mage, 2, true)] // your own start says nothing about theirs
    public void In_a_turn_another_summon_is_still_to_act_only_before_it_or_its_owner_has_started(string actorType, string classId, int round, bool waits)
    {
        var state = State(Row, Hero(Mage, 0), Hero(Tyrant, 7), Beast(Bear, 2));

        var waiting = OtherSummons.InTurn(state, Rules(), [AtChoice(2, Bear), Started(actorType, classId, round)], 2);

        Assert.Equal(waits ? [2] : [], waiting);
    }

    [Fact]
    public void In_a_turn_another_characters_summon_made_this_round_does_not_act()
    {
        var state = State(Row, Hero(Mage, 0), Hero(Tyrant, 7), Beast(Bear, 2), Beast(Rat, 4));

        Assert.Equal([2], OtherSummons.InTurn(state, Rules(), [AtChoice(2, Bear)], 2));
    }

    // ---- the chance it acts before you ----

    [Theory]
    [InlineData(new[] { 10, 20, 30, 40, 50, 60 }, 35, 0.5)]
    [InlineData(new[] { 10, 20, 30 }, 20, 0.5)] // one below, and the equal one counts half
    [InlineData(new int[0], 20, 0.5)] // a hand that is not listed
    [InlineData(new[] { 10, 12 }, 20, 1.0)]
    [InlineData(new[] { 40 }, 20, 0.0)]
    public void At_a_card_choice_it_acts_first_as_often_as_its_owners_hand_is_below_your_lead(int[] hand, int lead, double chance)
    {
        Assert.Equal(chance, OtherSummons.ChanceFirstAtChoice(hand, lead), precision: 9);
    }

    // ---- what its turn takes ----

    [Theory]
    [InlineData(1.0, 0.65)]
    [InlineData(0.5, 0.325)]
    public void Another_summons_turn_takes_only_the_chance_of_its_kill(double chanceFirst, double taken)
    {
        var state = Facing();

        var after = AfterTheirs(state, chanceFirst, MostlyHits);

        var casualty = Assert.Single(after.Casualties).Value;
        Assert.Equal(taken, casualty.Chance, precision: 9);
        Assert.Equal(taken, casualty.TakenBefore, precision: 9);
        Assert.Equal(taken, casualty.Elsewhere, precision: 9);
        Assert.Equal(state.Live, after.Live); // no figure moves or loses health for it
        Assert.Empty(after.Openings); // and it gives no figures
        Assert.Empty(after.Wear);
    }

    [Fact]
    public void A_summon_that_cannot_act_first_takes_nothing()
    {
        Assert.Empty(AfterTheirs(Facing(), 0.0, MostlyHits).Casualties);
    }

    [Theory]
    [InlineData(1.0, 0.8775)] // 1 - 0.35 * 0.35
    [InlineData(0.5, 0.544375)] // 1 - 0.675 * 0.675
    public void On_one_monster_the_chances_it_lives_multiply(double chanceFirst, double taken)
    {
        var state = State(Row, Hero(Mage, 0), Hero(Tyrant, 7), Beast(Bear, 2), Beast(Rat, 3), Foe("WeakID", 1, 2));

        var after = AfterTheirs(state, chanceFirst, MostlyHits);

        Assert.Equal(taken, Assert.Single(after.Casualties).Value.TakenBefore, precision: 9);
    }

    [Fact]
    public void Your_attack_counts_only_for_the_chance_the_monster_is_still_there()
    {
        var attack = Attack(AfterTheirs(Facing(), 1.0, MostlyHits), 4);

        Assert.Equal(0.35, attack.Kills, precision: 9);
        Assert.Equal(0.7, attack.Damage, precision: 9);
    }

    // ---- the reply is worked out as though theirs weren't there ----

    [Fact]
    public void Their_kill_takes_nothing_off_what_the_monsters_are_still_to_do()
    {
        Assert.Equal(10.0, ComingOn(AfterTheirs(Facing(), 1.0, MostlyHits)), precision: 9);
    }

    [Theory]
    [InlineData(4, 0.0)] // yours kills whenever it is there
    [InlineData(1, 10.0)] // no kill
    public void Your_kill_saves_what_it_would_save_without_their_summons(int amount, double coming)
    {
        var after = AfterTheirs(Facing(), 1.0, MostlyHits);

        var struck = HypotheticalBoard.Next(after, Attack(after, amount));

        Assert.Equal(coming, ComingOn(struck), precision: 9);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void Whether_their_summon_may_act_first_or_not_your_kill_saves_the_same(double chanceFirst)
    {
        var after = AfterTheirs(Facing(), chanceFirst, MostlyHits);

        var struck = HypotheticalBoard.Next(after, Attack(after, 4, MostlyHits)); // yours kills 65 times in 100 it is there

        Assert.Equal(3.5, ComingOn(struck), precision: 9);
    }

    [Fact]
    public void Next_round_too_their_kill_is_not_yours()
    {
        var facing = Facing();
        facing = facing.WithAhead(new RoundAhead(_ => FromTheWeak, facing.Live));
        var after = AfterTheirs(facing, 1.0, MostlyHits);

        var struck = HypotheticalBoard.Next(after, Attack(after, 4));

        Assert.Equal(0.0, after.Ahead.Worth(after, []), precision: 9);
        Assert.Equal(10.0, struck.Ahead.Worth(struck, []), precision: 9);
    }

    [Fact]
    public void A_monster_they_surely_kill_stays_where_it_is_and_your_attack_on_it_counts_nothing()
    {
        var after = AfterTheirs(Facing(), 1.0, []); // with no modifier deck an attack 2 always kills

        var attack = Attack(after, 4);
        var struck = HypotheticalBoard.Next(after, attack);

        Assert.Equal((0.0, 0.0), (attack.Damage, attack.Kills));
        Assert.Contains(struck.Live.Figures, figure => figure.ClassId == "WeakID");
        Assert.Equal(10.0, ComingOn(struck), precision: 9);
    }

    // ---- the step says who may kill it first ----

    [Theory]
    [InlineData(1.0, 65)]
    [InlineData(0.5, 33)] // 32.5, rounded away from zero
    public void An_attack_on_a_monster_another_summon_may_kill_first_says_so(double chanceFirst, int percent)
    {
        var after = AfterTheirs(Facing(), chanceFirst, MostlyHits);
        var play = new Play([new TargetStep("Attack", 4, [IndexOf(after, "WeakID")])], after.ActorHex);

        var step = Assert.Single(GreedyTurn.Describe(after, play, Attack(after, 4)));

        Assert.Equal($"attack WeakID at (1,0); the {Bear} may kill it first ({percent}%)", step);
    }

    [Fact]
    public void With_two_targets_the_step_names_the_one_that_may_be_killed_first_and_every_summon_that_may()
    {
        var state = State(Row, Hero(Mage, 3), Hero(Tyrant, 7), Beast(Bear, 2), Foe("WeakID", 1, 2), Foe("StrongID", 4, 10));
        var after = AfterTheirs(state, 1.0, MostlyHits);
        var weak = IndexOf(after, "WeakID");
        var strong = IndexOf(after, "StrongID");
        var play = new Play([new TargetStep("Attack", 1, [strong, weak])], after.ActorHex);
        var value = PlayValues.Of(after, [Effect("Attack", 1)], play, []);

        var step = Assert.Single(GreedyTurn.Describe(after, play, value));

        Assert.EndsWith($"; the {Bear} may kill the WeakID at (1,0) first (65%)", step, StringComparison.Ordinal);
    }

    // ---- then your own summons ----

    /// <summary>The Mage's wisp on 3 reaches the weak monster from where it is, after the Bear.</summary>
    private static TurnState WithWisp() => State(Row, Hero(Mage, 0), Hero(Tyrant, 7), Beast(Bear, 2), Beast(Wisp, 3), Foe("WeakID", 1, 2));

    private static TurnState ThenYours(TurnState state, ImmutableArray<DeckGroup> yourDeck) =>
        OpeningSummons.Play(state, OpeningSummons.BeforeChoice(state, Rules()), Rules(), yourDeck, Quiet());

    [Fact]
    public void Your_summon_acts_after_theirs_and_its_kill_counts_only_for_what_they_left()
    {
        var after = ThenYours(AfterTheirs(WithWisp(), 1.0, MostlyHits), MostlyHits);

        var casualty = Assert.Single(after.Casualties).Value;
        Assert.Equal(0.8775, casualty.TakenBefore, precision: 9);
        Assert.Equal(0.65, casualty.Elsewhere, precision: 9);
        Assert.Equal(3.5, ComingOn(after), precision: 9); // the reply as though theirs weren't there: yours kills 65 times in 100
    }

    [Fact]
    public void A_monster_your_summon_surely_finishes_leaves_the_board_and_is_not_in_the_reply()
    {
        var after = ThenYours(AfterTheirs(WithWisp(), 1.0, MostlyHits), []);

        Assert.DoesNotContain(after.Live.Figures, figure => figure.ClassId == "WeakID");
        Assert.Equal(0.0, ComingOn(after), precision: 9);
    }

    // ---- at a card choice the lead says how likely ----

    private static AbilityCard Card(int id, (string Type, int Amount) top, (string Type, int Amount) bottom)
    {
        static CardHalf Half((string Type, int Amount) half) => new([new Ability("A", half.Type, half.Amount, YMapping.Empty)], 0, [], YMapping.Empty);

        return new(id, Mage, $"$card{id}$", "1", 10 * id, CardPile.Discard, CardPile.Discard, Half(top), Half(bottom));
    }

    [Fact]
    public void Each_pair_is_weighed_from_the_board_its_lead_gives()
    {
        var early = Facing();
        var late = AfterTheirs(early, 1.0, MostlyHits);
        ImmutableArray<AbilityCard> hand =
        [
            Card(1, ("Attack", 4), ("Heal", 1)),
            Card(2, ("Attack", 4), ("Heal", 1)),
            Card(3, ("Shield", 1), ("Heal", 1)),
        ];
        var asked = new ConcurrentBag<int>();

        var ranked = CardSelection.RankWithin(
            lead =>
            {
                asked.Add(lead);
                return lead >= 20 ? late : early;
            },
            hand,
            [],
            _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty),
            TimeSpan.MaxValue,
            Rules());

        double ScoreOf(int first, int second) => ranked.Pairs.Single(pair => pair.First.Id == first && pair.Second.Id == second).Score;
        Assert.Equal([10, 10, 20], asked.Order());
        Assert.Equal(2.0, ScoreOf(1, 3), precision: 9);
        Assert.Equal(0.7, ScoreOf(2, 3), precision: 9);
    }
}
