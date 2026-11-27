using System.Text.Json;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The live snapshot reads the game's running actors (<c>ScenarioManager.Scenario</c>), which update mid-round, unlike the saved
/// <c>ScenarioState</c> copy that only refreshes at round start. The fakes copy the member names found in the decompile.
/// </summary>
public sealed class LiveSnapshotTests
{
    private const string Secret = "SECRET-VALUE";

    public sealed class LClass { public string ID { get; set; } = ""; }

    public enum LPile { None, Discarded, Round, Hand, Activated, Lost, PermanentlyLost }

    public sealed class LAction { public LPile CardPile { get; set; } }

    public sealed class LCard
    {
        public int ID { get; set; }
        public int CardInstanceID { get; set; }
        public string ClassID { get; set; } = "";
        public LAction? SelectedAction { get; set; }
        public LAction? LastSelectedAction { get; set; }
    }

    public sealed class LModifier { public string Name { get; set; } = ""; }

    public sealed class LPositive { public StateSnapshotTests.FakeCondition PositiveCondition; public int RoundDuration; }

    public sealed class LTokens
    {
        public List<LPositive> CheckPositiveTokens { get; set; } = [];
        public List<StateSnapshotTests.FakeConditionPair> CheckNegativeTokens { get; set; } = [];
    }

    public sealed class LCharacterClass
    {
        public List<LCard> HandAbilityCards { get; set; } = [];
        public List<LCard> RoundAbilityCards { get; set; } = [];
        public List<LCard> DiscardedAbilityCards { get; set; } = [];
        public List<LCard> LostAbilityCards { get; set; } = [];
        public List<LCard> PermanentlyLostAbilityCards { get; set; } = [];
        public List<LCard> ActivatedAbilityCards { get; set; } = [];
        public List<LModifier> AttackModifierCards { get; set; } = [];
        public List<LModifier> DiscardedAttackModifierCards { get; set; } = [];
        public bool LongRest { get; set; }
    }

    public class LActor
    {
        public LClass Class { get; set; } = new();
        public int Health { get; set; }
        public int MaxHealth { get; set; }
        public int Level { get; set; } = 1;
        public StateSnapshotTests.FakeTile ArrayIndex { get; set; } = new() { X = 4, Y = 5 };
        public LTokens Tokens { get; set; } = new();
        public string ActorGuid { get; set; } = Secret;
    }

    public sealed class LPlayer : LActor
    {
        public LCharacterClass CharacterClass { get; set; } = new();
        public string CharacterName { get; set; } = Secret;
    }

    public sealed class LEnemy : LActor { public bool IsSummon { get; set; } }

    public sealed class LScenario
    {
        public List<LPlayer> PlayerActors { get; set; } = [];
        public List<LEnemy> Enemies { get; set; } = [];
        public List<LEnemy> AllyMonsters { get; set; } = [];
        public List<LActor> HeroSummons { get; set; } = [];
    }

    private static LPlayer Axe() => new()
    {
        Class = new LClass { ID = "AxeID" },
        Health = 7,
        MaxHealth = 10,
        Tokens = { CheckNegativeTokens = [new StateSnapshotTests.FakeConditionPair { NegativeCondition = StateSnapshotTests.FakeCondition.Poison, RoundDuration = 2 }] },
        CharacterClass =
        {
            HandAbilityCards = [new LCard { ID = 11 }, new LCard { ID = 12 }],
            RoundAbilityCards = [new LCard { ID = 17, CardInstanceID = 4 }],
            DiscardedAbilityCards = [new LCard { ID = 14 }],
            LostAbilityCards = [new LCard { ID = 15 }],
            PermanentlyLostAbilityCards = [new LCard { ID = 16 }],
            ActivatedAbilityCards =
            [
                new LCard { ID = 21, SelectedAction = new LAction { CardPile = LPile.Discarded } },
                new LCard { ID = 22, SelectedAction = new LAction { CardPile = LPile.Lost } },
                new LCard { ID = 23, SelectedAction = new LAction { CardPile = LPile.PermanentlyLost } },
                new LCard { ID = 24, LastSelectedAction = new LAction { CardPile = LPile.Lost } },
                new LCard { ID = 25 },
            ],
            AttackModifierCards = [new LModifier { Name = "Plus1" }, new LModifier { Name = "Zero" }, new LModifier { Name = "Plus1" }],
            DiscardedAttackModifierCards = [new LModifier { Name = "Minus1" }],
            LongRest = true,
        },
    };

    private static JsonElement Snapshot(object? scenario, Func<string, bool>? showCardsOf = null, Func<int, int, bool?>? isTileRevealed = null, IEnumerable<KeyValuePair<string, string>>? elements = null)
    {
        var json = LiveSnapshot.ToJson(scenario!, "Action", 3, showCardsOf, isTileRevealed ?? ((_, _) => true), elements);
        Assert.NotNull(json);
        return JsonDocument.Parse(json!).RootElement;
    }

    [Fact]
    public void Writes_header_round_and_phase()
    {
        var root = Snapshot(new LScenario());

        Assert.Equal("live", root.GetProperty("kind").GetString());
        Assert.Equal("Action", root.GetProperty("phase").GetString());
        Assert.Equal(3, root.GetProperty("round").GetInt32());
    }

    [Fact]
    public void Writes_a_player_from_the_live_members()
    {
        var player = Snapshot(new LScenario { PlayerActors = [Axe()] }).GetProperty("players")[0];

        Assert.Equal("AxeID", player.GetProperty("class").GetString());
        Assert.Equal((7, 10), (player.GetProperty("health").GetInt32(), player.GetProperty("maxHealth").GetInt32()));
        Assert.Equal(new[] { 4, 5 }, player.GetProperty("tile").EnumerateArray().Select(n => n.GetInt32()));
        Assert.Equal("Poison", player.GetProperty("conditions")[0].GetProperty("name").GetString());
        Assert.True(player.GetProperty("longResting").GetBoolean());
        Assert.Equal(new[] { 11, 12 }, player.GetProperty("hand").EnumerateArray().Select(n => n.GetInt32()));
        Assert.Equal(new[] { 17 }, player.GetProperty("round").EnumerateArray().Select(n => n.GetInt32()));
        Assert.Equal(new[] { 14 }, player.GetProperty("discard").EnumerateArray().Select(n => n.GetInt32()));
        Assert.Equal(new[] { 15, 16 }, player.GetProperty("lost").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Writes_the_cards_on_the_board_and_which_of_them_are_lost_when_they_end()
    {
        var player = Snapshot(new LScenario { PlayerActors = [Axe()] }).GetProperty("players")[0];

        Assert.Equal(new[] { 21, 22, 23, 24, 25 }, player.GetProperty("active").EnumerateArray().Select(n => n.GetInt32()));
        // The played half's destination: lost and permanently lost count, the last action stands in when none is selected, and an unknown one is not lost.
        Assert.Equal(new[] { 22, 23, 24 }, player.GetProperty("activeLost").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Writes_the_cards_on_the_board_even_when_the_players_hand_is_hidden()
    {
        var json = LiveSnapshot.ToJson(new LScenario { PlayerActors = [Axe()] }, "Action", 3, _ => false, null, null)!;
        var player = JsonDocument.Parse(json).RootElement.GetProperty("players")[0];

        Assert.False(player.TryGetProperty("hand", out _));
        Assert.Equal(new[] { 21, 22, 23, 24, 25 }, player.GetProperty("active").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Credits_a_card_on_an_allys_board_to_the_character_whose_deck_it_belongs_to()
    {
        // The Sawbones' Research the Cure, given to an ally: it sits on the ally's board but goes to the Sawbones' lost pile when it ends.
        var holder = Axe();
        holder.CharacterClass.ActivatedAbilityCards =
        [
            new LCard { ID = 31, ClassID = "BowID", SelectedAction = new LAction { CardPile = LPile.Lost } },
            new LCard { ID = 32, ClassID = "AxeID", SelectedAction = new LAction { CardPile = LPile.Discarded } },
            new LCard { ID = 33 },
        ];
        var owner = new LPlayer { Class = new LClass { ID = "BowID" } };

        var players = Snapshot(new LScenario { PlayerActors = [holder, owner] }).GetProperty("players");

        Assert.Equal(new[] { 32, 33 }, players[0].GetProperty("active").EnumerateArray().Select(n => n.GetInt32()));
        Assert.Equal(0, players[0].GetProperty("activeLost").GetArrayLength());
        Assert.Equal(new[] { 31 }, players[1].GetProperty("active").EnumerateArray().Select(n => n.GetInt32()));
        Assert.Equal(new[] { 31 }, players[1].GetProperty("activeLost").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Keeps_a_card_with_an_unknown_owner_on_the_board_it_is_found_on()
    {
        var holder = Axe();
        holder.CharacterClass.ActivatedAbilityCards = [new LCard { ID = 41, ClassID = "NobodyID" }];

        var player = Snapshot(new LScenario { PlayerActors = [holder] }).GetProperty("players")[0];

        Assert.Equal(new[] { 41 }, player.GetProperty("active").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Writes_empty_lists_when_the_game_has_no_cards_on_the_board()
    {
        var axe = Axe();
        axe.CharacterClass.ActivatedAbilityCards = [];

        var player = Snapshot(new LScenario { PlayerActors = [axe] }).GetProperty("players")[0];

        Assert.Equal(0, player.GetProperty("active").GetArrayLength());
        Assert.Equal(0, player.GetProperty("activeLost").GetArrayLength());
    }

    [Fact]
    public void Writes_the_modifier_deck_as_counts_in_name_order()
    {
        var deck = Snapshot(new LScenario { PlayerActors = [Axe()] }).GetProperty("players")[0].GetProperty("modifierDeck");

        Assert.Equal(new[] { ("Plus1", 2), ("Zero", 1) }, deck.GetProperty("available").EnumerateObject().Select(p => (p.Name, p.Value.GetInt32())));
        Assert.Equal(1, deck.GetProperty("discarded").GetProperty("Minus1").GetInt32());
    }

    [Fact]
    public void Writes_only_counts_for_players_whose_cards_are_not_shown()
    {
        var json = LiveSnapshot.ToJson(new LScenario { PlayerActors = [Axe()] }, "Action", 3, _ => false, null, null)!;

        Assert.DoesNotContain("Plus1", json);
        Assert.DoesNotContain("11", json);
        Assert.DoesNotContain("17", json);
        var player = JsonDocument.Parse(json).RootElement.GetProperty("players")[0];
        Assert.Equal((2, 1, 3), (player.GetProperty("handCount").GetInt32(), player.GetProperty("roundCount").GetInt32(), player.GetProperty("modifierDeckCount").GetInt32()));
        Assert.Equal(new[] { 14 }, player.GetProperty("discard").EnumerateArray().Select(n => n.GetInt32()));
    }

    [Fact]
    public void Writes_monsters_by_faction_and_hero_summons()
    {
        var scenario = new LScenario
        {
            Enemies = [new LEnemy { Class = new LClass { ID = "RatID" }, Health = 3, MaxHealth = 5, IsSummon = true }],
            AllyMonsters = [new LEnemy { Class = new LClass { ID = "GuardID" }, Health = 9 }],
            HeroSummons = [new LActor { Class = new LClass { ID = "BearID" }, Health = 8, MaxHealth = 22 }],
        };

        var root = Snapshot(scenario);

        Assert.Equal(("enemy", "RatID", true), (root.GetProperty("monsters")[0].GetProperty("faction").GetString(), root.GetProperty("monsters")[0].GetProperty("class").GetString(), root.GetProperty("monsters")[0].GetProperty("summon").GetBoolean()));
        Assert.Equal("ally", root.GetProperty("monsters")[1].GetProperty("faction").GetString());
        Assert.Equal("BearID", root.GetProperty("heroSummons")[0].GetProperty("class").GetString());
        Assert.False(root.TryGetProperty("hiddenMonsters", out _));
    }

    [Fact]
    public void Withholds_monsters_on_unrevealed_tiles_and_reports_the_count_only_to_the_caller()
    {
        var scenario = new LScenario
        {
            Enemies =
            [
                new LEnemy { Class = new LClass { ID = "SeenID" }, ArrayIndex = new() { X = 1, Y = 1 } },
                new LEnemy { Class = new LClass { ID = "BehindDoorID" }, ArrayIndex = new() { X = 2, Y = 2 } },
                new LEnemy { Class = new LClass { ID = "UnknownID" }, ArrayIndex = new() { X = 3, Y = 3 } },
            ],
        };
        var hidden = -1;

        var json = LiveSnapshot.ToJson(scenario, "Action", 1, null, (x, y) => x == 1 ? true : x == 2 ? false : null, null, count => hidden = count)!;

        Assert.Contains("SeenID", json);
        Assert.DoesNotContain("BehindDoorID", json);
        Assert.DoesNotContain("UnknownID", json);
        Assert.DoesNotContain("hidden", json);
        Assert.Equal(2, hidden);
    }

    [Fact]
    public void Hides_every_monster_when_no_reveal_check_is_given()
    {
        var scenario = new LScenario { Enemies = [new LEnemy { Class = new LClass { ID = "RatID" } }] };

        var json = LiveSnapshot.ToJson(scenario, "Action", 1, null, null, null)!;

        Assert.DoesNotContain("RatID", json);
    }

    [Fact]
    public void Hides_a_monster_whose_reveal_check_throws_and_keeps_the_rest_of_the_snapshot()
    {
        var scenario = new LScenario
        {
            PlayerActors = [Axe()],
            Enemies = [new LEnemy { Class = new LClass { ID = "RatID" } }],
        };

        var json = LiveSnapshot.ToJson(scenario, "Action", 1, null, (_, _) => throw new InvalidCastException(), null)!;

        Assert.DoesNotContain("RatID", json);
        Assert.Contains("AxeID", json);
    }

    [Fact]
    public void Writes_the_element_board_by_element_name()
    {
        var elements = Snapshot(new LScenario(), elements: [new("Fire", "Inert"), new("Air", "Waning")]).GetProperty("elements");

        Assert.Equal("Waning", elements.GetProperty("Air").GetString());
        Assert.Equal("Inert", elements.GetProperty("Fire").GetString());
    }

    [Fact]
    public void Never_writes_names_or_the_guids_of_players_and_summons()
    {
        var json = LiveSnapshot.ToJson(new LScenario { PlayerActors = [Axe()], HeroSummons = [new LActor { Class = new LClass { ID = "BearID" } }] }, "Action", 1, null, (_, _) => true, null)!;

        Assert.DoesNotContain(Secret, json);
    }

    [Fact]
    public void Writes_a_monsters_guid_so_a_recorded_turn_can_be_matched_to_the_monster()
    {
        // The turn events already carry the acting monster's GUID; without it here, identical monsters standing still cannot be told apart.
        var scenario = new LScenario
        {
            Enemies = [new LEnemy { Class = new LClass { ID = "RatID" }, ActorGuid = "11111111-aaaa" }],
            AllyMonsters = [new LEnemy { Class = new LClass { ID = "GuardID" }, ActorGuid = "22222222-bbbb" }],
        };

        var root = Snapshot(scenario);

        Assert.Equal("11111111-aaaa", root.GetProperty("monsters")[0].GetProperty("guid").GetString());
        Assert.Equal("22222222-bbbb", root.GetProperty("monsters")[1].GetProperty("guid").GetString());
    }

    [Fact]
    public void Tolerates_a_scenario_that_lacks_the_expected_members()
    {
        var root = Snapshot(new object());

        Assert.Equal(0, root.GetProperty("players").GetArrayLength());
        Assert.Equal(0, root.GetProperty("monsters").GetArrayLength());
    }

    [Fact]
    public void Returns_null_without_a_scenario() =>
        Assert.Null(LiveSnapshot.ToJson(null!, "Action", 1, null, null, null));
}
