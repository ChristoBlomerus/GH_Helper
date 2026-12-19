using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Where a character is heading in a room with nothing to hit, and what getting nearer is worth (docs/phase-3-completion-plan.md §3s).</summary>
public sealed class ProgressTests
{
    private const string Knight = "KnightID";
    private const string Bow = "BowID";
    private const string Axe = "AxeID";
    private const string Cat = "CatID";

    private const int Stride = 31;
    private const int March = 32;
    private const int Trot = 33;

    private const double Round = 6;

    private static string J(string text) => text.Replace('\'', '"');

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    /// <summary>A card that moves 3, so a character holding it usually moves 3.</summary>
    private static AbilityCard Card(int id, string classId) =>
        new(id, classId, $"$card{id}$", "1", id, CardPile.Discard, CardPile.Discard, Half("Move", 3), Half("Move", 3));

    private static readonly RulesDatabase Rules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty,
        AbilityCards: new[] { Card(Stride, Knight), Card(March, Knight), Card(Trot, Knight) }.ToImmutableDictionary(card => card.Id),
        SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
        Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
        ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
        Perks: ImmutableDictionary<string, Perk>.Empty,
        Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
        MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
        Summons: ImmutableDictionary<string, HeroSummon>.Empty,
        Items: ImmutableDictionary<string, ItemCard>.Empty,
        Difficulties: [],
        Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
        Text: LocalizationTable.Empty,
        Diagnostics: new ImportDiagnostics(0, []));

    private static string Objective(string type, string positions, int target, int current = 0) =>
        $"{{'type':'{type}','result':'win','complete':false,'positions':{positions},'current':{current},'target':{target}}}";

    private static string LiveLine(string objectives, params (string Class, int X)[] players) => J(
        "{'v':1,'kind':'live','phase':'ActionSelection','round':1,'players':["
        + string.Join(',', players.Select(player => $"{{'class':'{player.Class}','health':8,'maxHealth':8,'tile':[{player.X},0],'hand':[31,32,33],'round':[],'modifierDeck':{{'available':{{}},'discarded':{{}}}},'discard':[]}}"))
        + $"],'heroSummons':[],'monsters':[],'objectives':[{objectives}]}}");

    private static string MapLine(BoardMap map, string loot = "[]") => J(
        $"{{'v':1,'kind':'map','round':1,'width':{map.Width},'height':{map.Height},'houseRules':'FrosthavenLOS','hexes':["
        + string.Join(',', map.Hexes.Select(hex => $"[{hex.X},{hex.Y},{hex.Flags},{hex.Room},{hex.SecondRoom}]"))
        + $"],'props':[],'loot':{loot}}}");

    private static ImmutableArray<JournalEvent> Lines(params string[] lines) => JournalReader.Read(lines).Events;

    private static ImmutableArray<LivePlayer> Players(params (string Class, int X)[] players) =>
        [.. players.Select(player => new LivePlayer(player.Class, 8, 8, false, 3, 0, 0, 0, new LiveModifierDeck(ImmutableDictionary<string, int>.Empty, ImmutableDictionary<string, int>.Empty), 0) { HandCards = [Stride, March, Trot] })];

    private static ProgressGoals? GoalsFor(BoardMap map, string actor, ImmutableArray<JournalEvent> before, params (string Class, int X)[] players)
    {
        var figures = players.Select(player => Player(player.Class, player.X)).ToArray();
        var state = TurnState.For(map, new LiveBoard(1, "ActionSelection", [.. figures]), Array.FindIndex(figures, figure => figure.ClassId == actor));
        return ProgressSetup.For(state, Rules, Players(players), before, Round);
    }

    private static int At(BoardMap map, int x) => BoardGrid.From(map, []).HexOf(x, 0);

    [Fact]
    public void Each_character_takes_its_own_goal_hex_for_the_fewest_steps_in_all()
    {
        var map = Map("...........");
        (string, int)[] party = [(Knight, 2), (Bow, 6)];
        var before = Lines(LiveLine(Objective("ActorReachPosition", "[[0,0],[10,0]]", 2), party));

        var knight = GoalsFor(map, Knight, before, party)!;
        var bow = GoalsFor(map, Bow, before, party)!;

        Assert.Equal((GoalKind.GoalHex, 3), (knight.Kind, knight.Move));
        // Six steps in all with the knight going left; the other way round it would be fourteen.
        Assert.Equal((1, -1), (knight.Hexes(At(map, 2), At(map, 1)), knight.Hexes(At(map, 2), At(map, 3))));
        Assert.Equal((1, -1), (bow.Hexes(At(map, 6), At(map, 7)), bow.Hexes(At(map, 6), At(map, 5))));
        Assert.Equal(Round / 3, knight.PerHex, 6);
    }

    [Fact]
    public void A_character_on_its_goal_hex_loses_the_way_it_gives_up_by_leaving()
    {
        var map = Map("...........");
        (string, int)[] party = [(Knight, 0)];
        var goals = GoalsFor(map, Knight, Lines(LiveLine(Objective("ActorReachPosition", "[[0,0]]", 1), party)), party)!;

        Assert.Equal(-1, goals.Hexes(At(map, 0), At(map, 1)));
        Assert.True(goals.Worth(At(map, 0), At(map, 1), BoardGrid.From(map, [])) < 0);
    }

    [Fact]
    public void Only_as_many_characters_as_are_still_needed_get_a_goal()
    {
        var map = Map("...........");
        (string, int)[] party = [(Knight, 1), (Bow, 6)];
        var before = Lines(LiveLine(Objective("AnyActorReachPosition", "[[0,0],[10,0]]", 1), party));

        Assert.NotNull(GoalsFor(map, Knight, before, party));
        Assert.Null(GoalsFor(map, Bow, before, party));
    }

    [Fact]
    public void With_no_goal_the_party_goes_to_the_door_with_the_fewest_steps_in_all()
    {
        var map = Map("+........+");
        (string, int)[] party = [(Knight, 7), (Bow, 6)];
        var before = Lines(LiveLine("", party));

        var goals = GoalsFor(map, Knight, before, party)!;

        Assert.Equal(GoalKind.Door, goals.Kind);
        // Already within its move of the door on the right, so going on gains nothing; heading for the left one gives ground up.
        Assert.Equal((0, -3), (goals.Hexes(At(map, 7), At(map, 8)), goals.Hexes(At(map, 7), At(map, 3))));
    }

    [Fact]
    public void Of_two_doors_as_near_the_lower_hex_is_taken()
    {
        var map = Map("+.......+");
        (string, int)[] party = [(Knight, 4)];
        var goals = GoalsFor(map, Knight, Lines(LiveLine("", party)), party)!;

        Assert.Equal(1, goals.Hexes(At(map, 4), At(map, 3)));
    }

    [Fact]
    public void A_character_within_its_move_of_the_door_gains_nothing_by_closing_on_it()
    {
        var map = Map("+.........");
        (string, int)[] party = [(Knight, 3)];
        var goals = GoalsFor(map, Knight, Lines(LiveLine("", party)), party)!;

        Assert.Equal(0, goals.Hexes(At(map, 3), At(map, 1)));
        Assert.Equal(-2, goals.Hexes(At(map, 3), At(map, 5)));
    }

    [Fact]
    public void Opening_the_door_is_worth_a_round_only_with_everyone_at_it()
    {
        var map = Map("+..........");
        var board = BoardGrid.From(map, []);

        (string, int)[] together = [(Knight, 1), (Bow, 2)];
        var ready = GoalsFor(map, Knight, Lines(LiveLine("", together)), together)!;
        (string, int)[] apart = [(Knight, 1), (Bow, 9)];
        var early = GoalsFor(map, Knight, Lines(LiveLine("", apart)), apart)!;

        Assert.True(ready.Opens(At(map, 1), At(map, 0), board));
        Assert.Equal(Round, ready.Worth(At(map, 1), At(map, 0), board), 6);
        Assert.False(early.Opens(At(map, 1), At(map, 0), board));
        // Less than staying, so a tie never opens the door early.
        Assert.True(early.Worth(At(map, 1), At(map, 0), board) < 0);
    }

    [Fact]
    public void The_door_a_move_ends_on_is_remembered_with_what_it_was_worth()
    {
        var map = Map("+..........");
        var board = BoardGrid.From(map, []);
        (string, int)[] party = [(Knight, 1)];
        var goals = GoalsFor(map, Knight, Lines(LiveLine("", party)), party)!;

        var made = ProgressMade.None.Moved(goals, At(map, 1), At(map, 0), board);

        Assert.Equal((At(map, 0), Round), (made.Door, made.Worth));
        Assert.Equal(-1, ProgressMade.None.Moved(goals, At(map, 1), At(map, 2), board).Door);
    }

    [Fact]
    public void A_room_with_an_enemy_in_view_has_no_door_to_walk_to()
    {
        var map = Map("+.........");
        var state = State(map, Player(Knight, 5), Monster("OozeID", 9));
        var before = Lines(LiveLine("", (Knight, 5)));

        Assert.Null(ProgressSetup.For(state, Rules, Players((Knight, 5)), before, Round));
    }

    [Fact]
    public void With_only_sleeping_enemies_in_view_a_character_heads_for_the_nearest()
    {
        // A sleeping monster never comes to the party, so standing still would never finish the room.
        var map = Map("+..........");
        var state = State(map, Player(Knight, 4), Monster("OozeID", 9, conditions: "Sleep"));

        var goals = ProgressSetup.For(state, Rules, Players((Knight, 4)), Lines(LiveLine("", (Knight, 4))), Round)!;

        Assert.Equal(GoalKind.Waiting, goals.Kind);
        Assert.Equal((1, -1), (goals.Hexes(At(map, 4), At(map, 5)), goals.Hexes(At(map, 4), At(map, 3))));
        // Beside it is where it wakes, so the walk is paid up to there and no further.
        Assert.Equal((1, -1), (goals.Hexes(At(map, 7), At(map, 8)), goals.Hexes(At(map, 8), At(map, 7))));
        Assert.False(goals.Opens(At(map, 1), At(map, 0), BoardGrid.From(map, [])));
    }

    [Fact]
    public void With_only_enemies_that_never_move_a_character_heads_for_the_nearest()
    {
        // Ancient Artillery has a move of 0: like a sleeper, it never comes to the party.
        var rules = Rules with { Monsters = ImmutableDictionary<string, MonsterClass>.Empty.Add("CannonID", WithMove("CannonID", 0)) };
        var map = Map("..........");
        var state = State(map, Player(Knight, 0), Monster("CannonID", 9));

        var goals = ProgressSetup.For(state, rules, Players((Knight, 0)), Lines(LiveLine("", (Knight, 0))), Round)!;

        Assert.Equal(GoalKind.Waiting, goals.Kind);
        // It shoots already, so the walk ends where a move of 3 and an attack beside it reach: four steps off. Closing further gains nothing.
        Assert.Equal((2, 3, 0), (goals.Hexes(At(map, 0), At(map, 2)), goals.Hexes(At(map, 2), At(map, 5)), goals.Hexes(At(map, 5), At(map, 8))));
    }

    [Fact]
    public void A_sleeper_beside_one_that_never_moves_is_still_walked_up_to()
    {
        var rules = Rules with { Monsters = ImmutableDictionary<string, MonsterClass>.Empty.Add("CannonID", WithMove("CannonID", 0)) };
        var map = Map("............");
        var state = State(map, Player(Knight, 0), Monster("CannonID", 11), Monster("OozeID", 6, conditions: "Sleep"));

        var goals = ProgressSetup.For(state, rules, Players((Knight, 0)), Lines(LiveLine("", (Knight, 0))), Round)!;

        Assert.Equal(GoalKind.Waiting, goals.Kind);
        Assert.Equal((1, -1), (goals.Hexes(At(map, 4), At(map, 5)), goals.Hexes(At(map, 5), At(map, 4))));
    }

    [Fact]
    public void One_enemy_that_can_come_keeps_the_room_for_the_enemies()
    {
        var rules = Rules with
        {
            Monsters = ImmutableDictionary<string, MonsterClass>.Empty.Add("CannonID", WithMove("CannonID", 0)).Add("OozeID", WithMove("OozeID", 1)),
        };
        var map = Map("+..........");
        var state = State(map, Player(Knight, 4), Monster("CannonID", 9), Monster("OozeID", 1));

        Assert.Null(ProgressSetup.For(state, rules, Players((Knight, 4)), Lines(LiveLine("", (Knight, 4))), Round));
    }

    /// <summary>A monster class with this move at level 1, the level of every figure sketched here.</summary>
    private static MonsterClass WithMove(string classId, int move) => new(
        classId,
        classId,
        MonsterKind.Monster,
        6,
        null,
        [],
        ImmutableSortedDictionary<int, MonsterStats>.Empty.Add(
            1,
            new MonsterStats(
                1, 10, move, 3, 4, 1, 0, 0, 0, 0, false, [], [], ImmutableDictionary<string, StatFormula>.Empty, YMapping.Empty)));

    [Fact]
    public void With_only_a_sleeping_enemy_far_off_the_best_play_walks_towards_it()
    {
        var map = Map("..........");
        var line = LiveLine("", (Knight, 1))
            .Replace("ActionSelection", ScenarioSegmenter.CardSelection, StringComparison.Ordinal)
            .Replace(
                J("'monsters':[]"),
                J("'monsters':[{'class':'OozeID','faction':'enemy','health':5,'maxHealth':5,'tile':[9,0],'conditions':['Sleep']}]"),
                StringComparison.Ordinal);

        var answer = LiveAdvisor.Ask(Lines(MapLine(map), line), Rules, TimeSpan.FromSeconds(5), _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.True(best.Progress > 0, $"{best.Title}: {best.Why}");
    }

    [Fact]
    public void A_summon_is_given_nowhere_to_go()
    {
        var map = Map("+.........");
        var figures = ImmutableArray.Create(Summon(Cat, 5), Player(Knight, 4));
        var state = TurnState.For(map, new LiveBoard(1, "ActionSelection", figures), 0);

        Assert.Null(ProgressSetup.For(state, Rules, Players((Knight, 4)), Lines(LiveLine("", (Knight, 4))), Round));
    }

    [Fact]
    public void A_loot_objective_walks_to_the_nearest_token_and_counts_the_one_stood_on()
    {
        var map = Map("..........");
        (string, int)[] party = [(Knight, 4)];
        var objective = "{'type':'LootX','result':'win','complete':false,'current':0,'target':3}";
        var before = Lines(MapLine(map, "[[1,0,'GoldPile'],[9,0,'GoldPile']]"), LiveLine(objective, party));

        var goals = GoalsFor(map, Knight, before, party)!;

        Assert.Equal((GoalKind.Loot, 2), (goals.Kind, goals.Tokens.Count));
        Assert.True(goals.Worth(At(map, 4), At(map, 2), BoardGrid.From(map, [])) > 0);
        var onToken = TurnState.For(map, new LiveBoard(1, "ActionSelection", [Player(Knight, 1)]), 0).WithGoals(goals);
        Assert.Equal(Round, Walking.Picked(onToken));
    }

    [Theory]
    [InlineData(new[] { 5, 7, 3, 9 }, 3)]
    [InlineData(new[] { 1, 1, 1, 10 }, 4)]
    [InlineData(new[] { 0, 0, 0, 0 }, 0)]
    public void A_reach_objective_needs_the_rounds_of_the_character_furthest_from_its_goal(int[] away, int rounds)
    {
        // Four characters ten hexes apart, each nearest to its own goal; each usually moves 3.
        var map = Map(new string('.', 44));
        string[] classes = [Knight, Bow, Axe, "CallerID"];
        var party = classes.Select((classId, index) => (classId, index * 10)).ToArray();
        var positions = "[" + string.Join(',', away.Select((hexes, index) => $"[{(index * 10) + hexes},0]")) + "]";
        var objective = Objective("ActorReachPosition", positions, 4);
        var live = Lines(LiveLine(objective, party))[0];

        var needed = ProgressSetup.RoundsToReach(
            map, LiveBoard.From(live), Rules, Players(party), ProgressSetup.ReachObjective(LiveObjectives.From(live))!);

        Assert.Equal(rounds, needed);
    }

    [Fact]
    public void A_goal_still_out_of_view_leaves_the_rounds_unknown()
    {
        var map = Map("..........");
        (string, int)[] party = [(Knight, 1), (Bow, 2)];
        var live = Lines(LiveLine(Objective("ActorReachPosition", "[[9,0]]", 2), party))[0];

        Assert.Null(ProgressSetup.RoundsToReach(
            map, LiveBoard.From(live), Rules, Players(party), ProgressSetup.ReachObjective(LiveObjectives.From(live))!));
    }

    [Fact]
    public void In_a_room_with_no_enemy_the_best_plays_walk_to_the_door_and_say_so()
    {
        var map = Map("+..........");
        (string, int)[] party = [(Knight, 8)];
        var lines = new[]
        {
            MapLine(map),
            LiveLine("", party).Replace("ActionSelection", ScenarioSegmenter.CardSelection, StringComparison.Ordinal),
        };

        var answer = LiveAdvisor.Ask(Lines(lines), Rules, TimeSpan.FromSeconds(5), _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.True(best.Progress > 0, $"{best.Title}: {best.Why}");
        Assert.Contains("closer", best.Why);
        Assert.False(best.OpensDoor);
    }

    [Fact]
    public void With_everyone_at_the_door_the_best_play_opens_it_and_says_what_that_does()
    {
        var map = Map("+..........");
        (string, int)[] party = [(Knight, 2)];
        var lines = new[]
        {
            MapLine(map),
            LiveLine("", party).Replace("ActionSelection", ScenarioSegmenter.CardSelection, StringComparison.Ordinal),
        };

        var answer = LiveAdvisor.Ask(Lines(lines), Rules, TimeSpan.FromSeconds(5), _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.True(best.OpensDoor, $"{best.Title}: {best.Why}");
        Assert.StartsWith("Best on the way: opens the door", best.Why);
        Assert.Contains(best.Steps, step => step.Contains("Open the door at (0,0)", StringComparison.Ordinal));
    }
}
