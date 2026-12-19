using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A round played figure by figure in the game's order (docs/phase-3-party-plan.md §3u), on a straight corridor.</summary>
public sealed class RoundPlayoutTests
{
    internal const string Knight = "KnightID";
    internal const string Bow = "BowID";
    internal const string Singer = "SoothsingerID";
    internal const string Pup = "PupID";
    internal const string Rat = "RatID";
    internal const string Ooze = "OozeID";

    /// <summary>A monster card's initiative is its id less 850.</summary>
    internal const int RatCard = 865;
    internal const int OozeCard = 880;

    private static readonly TimeSpan Unhurried = TimeSpan.FromSeconds(5);

    private const string CorridorLine = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    internal static BoardMap Corridor() => BoardMap.From(JournalReader.Read([CorridorLine]).Events.Single());

    internal static CardHalf Half(string type, int amount, params string[] infuses) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [.. infuses], YMapping.Empty);

    internal static CardHalf Burning(int amount) =>
        Half("Attack", amount) with
        {
            Consumes = [new ElementConsume("C", ["Fire"], [new AbilityOverride("B", "A", YamlReader.Parse("Strength: 2").Root)], [], [])],
        };

    internal static AbilityCard Card(int id, string classId, int initiative, CardHalf top, CardHalf? bottom = null) =>
        new(id, classId, $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom ?? Half("Move", 0));

    internal static readonly AbilityCard QuickStrike = Card(11, Knight, 10, Half("Attack", 3));
    internal static readonly AbilityCard SlowStrike = Card(12, Knight, 50, Half("Attack", 3));
    internal static readonly AbilityCard KnightWait = Card(13, Knight, 60, Half("Move", 0));
    internal static readonly AbilityCard Fiery = Card(14, Knight, 40, Burning(2));
    internal static readonly AbilityCard Shot = Card(21, Bow, 20, Half("Attack", 3));
    internal static readonly AbilityCard BowWait = Card(22, Bow, 70, Half("Move", 0));
    internal static readonly AbilityCard Kindle = Card(23, Bow, 20, Half("Attack", 3, "Fire"));
    internal static readonly AbilityCard Stoke = Card(24, Bow, 70, Burning(1));

    /// <summary>Defensive Ditty's shield of 1 for allies, sung at initiative 20.</summary>
    internal static readonly AbilityCard Ditty = Card(
        31,
        Singer,
        20,
        new CardHalf(
            [new Ability("TPlaySong", "Shield", 1, YamlReader.Parse("Filter: Self\nActiveBonus:\n    Duration: Persistent\n    OverrideAsSong: True\n    Filter: Ally\n").Root)],
            0,
            [],
            YMapping.Empty));

    internal static readonly AbilityCard Hum = Card(32, Singer, 30, Half("Move", 0));
    internal static readonly AbilityCard Silence = Card(33, Singer, 20, Half("Move", 0));

    private static MonsterClass Monster(string id, int card) => MonsterParser.Parse(YamlReader.Parse(
        $"Parser: Enemy\nID: {id}\nLocKey: ${id}$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [{card}, 990]\nLevel1:\n    Health: 6\n    Move: 3\n    Attack: 2\n    Range: 0\n    Target: 1\n").Root);

    private static MonsterAbilityCard MonsterCard(int id) => MonsterCardParser.Parse(YamlReader.Parse(
        $"Parser: EnemyCard\nID: {id}\nInitiative: {id - 850}\nShuffle: False\nData:\n    Abilities:\n        Move1:\n            Move: 0\n        Attack1:\n            Attack: 0\n").Root);

    internal static readonly RulesDatabase Rules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty.Add(Knight, new CharacterClass(Knight, "$Knight$", 10, [], null, Pup)),
        AbilityCards: new[] { QuickStrike, SlowStrike, KnightWait, Fiery, Shot, BowWait, Kindle, Stoke, Ditty, Hum, Silence }.ToImmutableDictionary(card => card.Id),
        SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
        Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
        ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
        Perks: ImmutableDictionary<string, Perk>.Empty,
        Monsters: new[] { Monster(Rat, RatCard), Monster(Ooze, OozeCard) }.ToImmutableDictionary(monster => monster.Id),
        MonsterCards: new[] { MonsterCard(RatCard), MonsterCard(OozeCard), MonsterCard(990) }.ToImmutableDictionary(card => card.Id),
        Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add(Pup, new HeroSummon(Pup, "$pup$", [], 5, 2, 1, 0, YMapping.Empty)),
        Items: ImmutableDictionary<string, ItemCard>.Empty,
        Difficulties: [],
        Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
        Text: LocalizationTable.Empty,
        Diagnostics: new ImportDiagnostics(0, []));

    internal static BoardFigure Player(string classId, int x, int health = 8) =>
        new(FigureRole.Player, classId, "", x, 0, 1, [], false, [], "", health) { MaxHealth = 8 };

    internal static BoardFigure Foe(string classId, int x, int health) =>
        new(FigureRole.Monster, classId, "enemy", x, 0, 1, [], false, [], $"{classId}{x}", health) { MaxHealth = health, Standee = 1 };

    internal static LivePlayer Listed(string classId) => new(classId, 8, 8, false, 0, 2, 0, 0, null, 0);

    private static PlayoutResult Play(
        IEnumerable<BoardFigure> figures,
        Dictionary<string, RoundChoice> choices,
        Dictionary<string, int> cards,
        Random? dice = null)
    {
        var board = new LiveBoard(1, "ActionSelection", [.. figures]);
        var players = board.Figures.Where(figure => figure.Role == FigureRole.Player).Select(figure => Listed(figure.ClassId)).ToList();
        return new RoundPlayout(new PlayoutRound(Corridor(), board, Rules, players, []), Unhurried).Play(choices, cards, dice: dice);
    }

    [Fact]
    public void A_monster_killed_before_its_turn_does_nothing()
    {
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(QuickStrike, KnightWait) };

        var result = Play([Player(Knight, 0), Foe(Ooze, 1, 3)], choices, new() { [Ooze] = OozeCard });

        Assert.Empty(result.Taken);
        Assert.DoesNotContain(result.End.Figures, figure => figure.Role == FigureRole.Monster);
        Assert.Equal(3.0, result.Value, precision: 6);
    }

    [Fact]
    public void A_monster_that_acts_first_does_its_damage_before_it_is_killed()
    {
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(SlowStrike, KnightWait) };

        var result = Play([Player(Knight, 0), Foe(Ooze, 1, 3)], choices, new() { [Ooze] = OozeCard });

        Assert.Equal(2.0, result.Taken[Knight], precision: 6);
        Assert.Equal(1.0, result.Value, precision: 6);
    }

    [Fact]
    public void A_summon_acts_just_before_its_owner()
    {
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(SlowStrike, KnightWait), [Bow] = new(Shot, BowWait) };
        var pup = new BoardFigure(FigureRole.HeroSummon, Pup, "", 6, 0, 1, [], false, [], "", 5) { MaxHealth = 5 };

        var result = Play([Player(Knight, 0), Player(Bow, 2), pup, Foe(Ooze, 1, 6)], choices, new() { [Ooze] = OozeCard });

        Assert.Equal([Bow, Ooze, Pup, Knight], result.Turns.Select(turn => turn.ClassId));
    }

    [Fact]
    public void A_shield_song_counts_against_the_attacks_after_it_and_not_before()
    {
        // The knight stands between the rat, which acts at 15, and the ooze, which acts at 30; the song is sung at 20.
        var figures = new[] { Player(Singer, 6), Player(Knight, 1), Foe(Rat, 0, 6), Foe(Ooze, 2, 6) };
        var cards = new Dictionary<string, int> { [Rat] = RatCard, [Ooze] = OozeCard };

        var sung = Play(figures, new() { [Singer] = new(Ditty, Hum) }, cards);
        var quiet = Play(figures, new() { [Singer] = new(Silence, Hum) }, cards);

        Assert.Equal(4.0, quiet.Taken[Knight], precision: 6);
        Assert.Equal(3.0, sung.Taken[Knight], precision: 6);
    }

    [Fact]
    public void A_monster_two_characters_damage_has_its_health_counted_once()
    {
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(QuickStrike, KnightWait), [Bow] = new(Shot, BowWait) };

        var result = Play([Player(Knight, 0), Player(Bow, 2), Foe(Ooze, 1, 5)], choices, new() { [Ooze] = OozeCard });

        Assert.Equal(5.0, result.Value, precision: 6);
        Assert.DoesNotContain(result.End.Figures, figure => figure.Role == FigureRole.Monster);
    }

    [Fact]
    public void An_element_infused_in_one_turn_serves_the_next_but_not_the_turn_that_made_it()
    {
        var choices = new Dictionary<string, RoundChoice> { [Bow] = new(Kindle, Stoke), [Knight] = new(Fiery, KnightWait) };

        var result = Play([Player(Knight, 0), Player(Bow, 2), Foe(Ooze, 1, 20)], choices, new() { [Ooze] = OozeCard });

        static IEnumerable<string> Used(TurnOption turn) => turn.Halves.SelectMany(half => half.Value.Consumed?.Elements ?? []);
        Assert.Empty(Used(result.Chosen[Bow]));
        Assert.Equal(["Fire"], Used(result.Chosen[Knight]));
    }

    private static MonsterDraws Draws(RulesDatabase rules, params BoardFigure[] figures)
    {
        var board = new LiveBoard(1, "ActionSelection", [.. figures]);
        return MonsterDraws.From(rules, MonsterDeckTracker.From(rules, [], 1), board);
    }

    [Fact]
    public void A_deck_is_drawn_from_what_it_has_left_and_a_shuffle_card_brings_it_all_back()
    {
        var shuffling = Rules with { MonsterCards = Rules.MonsterCards.SetItem(990, Rules.MonsterCards[990] with { Shuffle = true }) };
        var draws = Draws(shuffling, Foe(Ooze, 1, 6));

        Assert.Equal([OozeCard, 990], draws.Left[Ooze]);
        Assert.Equal([990], draws.After(new Dictionary<string, int> { [Ooze] = OozeCard }).Left[Ooze]);
        Assert.Equal([OozeCard, 990], draws.After(new Dictionary<string, int> { [Ooze] = 990 }).Left[Ooze]);
        // The last card drawn brings them back too.
        var one = draws.After(new Dictionary<string, int> { [Ooze] = OozeCard });
        Assert.Equal([OozeCard, 990], one.After(new Dictionary<string, int> { [Ooze] = 990 }).Left[Ooze]);
    }

    [Fact]
    public void A_card_choices_draws_are_the_same_for_one_seed_and_differ_for_another()
    {
        var draws = Draws(Rules, Foe(Ooze, 1, 6), Foe(Rat, 2, 6));

        var three = draws.Samples(3, seed: 5);

        Assert.Equal(3, three.Length);
        Assert.All(three, cards => Assert.Contains(cards[Ooze], draws.Left[Ooze]));
        Assert.Equal(three.Select(cards => cards[Ooze]), draws.Samples(3, seed: 5).Select(cards => cards[Ooze]));
        Assert.Contains(Enumerable.Range(0, 20), seed => !draws.Samples(3, seed).Select(cards => cards[Ooze]).SequenceEqual(three.Select(cards => cards[Ooze])));
    }

    [Fact]
    public void A_character_who_long_rests_heals_at_the_end_of_the_round()
    {
        var result = Play([Player(Knight, 0, health: 5), Foe(Ooze, 4, 6)], new() { [Knight] = RoundChoice.LongRest }, new());

        Assert.Equal(7, result.End.Figures.Single(figure => figure.ClassId == Knight).Health);
    }

    [Fact]
    public void Rolled_rounds_with_the_same_seed_come_out_the_same()
    {
        var choices = new Dictionary<string, RoundChoice> { [Knight] = new(SlowStrike, KnightWait) };
        var figures = new[] { Player(Knight, 0), Foe(Ooze, 1, 6) };
        var cards = new Dictionary<string, int> { [Ooze] = OozeCard };

        var first = Play(figures, choices, cards, new Random(7));
        var again = Play(figures, choices, cards, new Random(7));

        static IEnumerable<(string, int, int)> Standing(PlayoutResult result) => result.End.Figures.Select(figure => (figure.Id, figure.X, figure.Health));
        Assert.Equal(first.Value, again.Value);
        Assert.Equal(Standing(first), Standing(again));
    }
}
