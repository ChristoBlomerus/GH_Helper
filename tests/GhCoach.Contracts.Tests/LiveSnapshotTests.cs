using System.Text.Json;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The live snapshot reads the game's running actors (<c>ScenarioManager.Scenario</c>), which update mid-round, unlike the saved
/// <c>ScenarioState</c> copy that only refreshes at round start. The fakes copy the member names found in the decompile.
/// </summary>
public sealed class LiveSnapshotTests
{
    private const string Secret = "SECRET-VALUE";

    /// <summary>
    /// Stands in for <c>CClass</c>; a monster's is <c>CMonsterClass</c>, whose <c>RoundAbilityCard</c> getter gives an elite class its normal
    /// variant's card (<c>CMonsterClass.cs:92-111</c>).
    /// </summary>
    public sealed class LClass
    {
        private LCard? _roundAbilityCard;

        public string ID { get; set; } = "";
        public LClass? NonEliteVariant { get; set; }

        public LCard? RoundAbilityCard
        {
            get => NonEliteVariant != null ? NonEliteVariant.RoundAbilityCard : _roundAbilityCard;
            set => _roundAbilityCard = value;
        }
    }

    public enum LPile { None, Discarded, Round, Hand, Activated, Lost, PermanentlyLost }

    public sealed class LAction { public LPile CardPile { get; set; } }

    public sealed class LCard
    {
        public int ID { get; set; }
        public int CardInstanceID { get; set; }
        public int Initiative { get; set; }
        public string ClassID { get; set; } = "";
        public LAction? SelectedAction { get; set; }
        public LAction? LastSelectedAction { get; set; }
    }

    public enum LSlotState { None, Equipped, Useable, Selected, Locked, Consumed, Spent, Active }

    public sealed class LItem
    {
        public int ID { get; set; }
        public LSlotState SlotState { get; set; }
        public string ItemGuid { get; set; } = Secret;
    }

    /// <summary>The slots of <c>CInventory</c> (<c>CInventory.cs:11-23</c>); an empty slot is null.</summary>
    public sealed class LInventory
    {
        public LItem? HeadSlot { get; set; }
        public LItem? BodySlot { get; set; }
        public LItem? LegSlot { get; set; }
        public LItem? TwoHandSlot { get; set; }
        public LItem?[] OneHandSlots { get; set; } = new LItem?[2];
        public LItem?[] SmallItemSlots { get; set; } = new LItem?[3];
        public LItem?[] QuestItemSlots { get; set; } = new LItem?[2];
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
        public bool HasShortRested { get; set; }
        public LCard? InitiativeAbilityCard { get; set; }
        public int InitiativeBonus { get; set; }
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
        public LInventory? Inventory { get; set; }
        public bool IsUnderMyControl { get; set; }
    }

    public sealed class LEnemy : LActor
    {
        public bool IsSummon { get; set; }
        public int StandeeID { get; set; }
    }

    /// <summary><c>CHeroSummonActor</c>; a plain <see cref="LActor"/> stands for an actor with no standee number to read.</summary>
    public sealed class LSummon : LActor { public int StandeeID { get; set; } }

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

    // What the plugin change of docs/phase-4-plan.md §4c adds to the live line: what was shared, and whose each character is.

    private static JsonElement SharedSnapshot(CardSharing? sharing, Func<string, bool>? isYours) =>
        JsonDocument.Parse(LiveSnapshot.ToJson(
            new LScenario { PlayerActors = [Axe(), new LPlayer { Class = new LClass { ID = "BearID" } }] },
            "Action", 3, null, (_, _) => true, null, sharing: sharing, isYours: isYours)!).RootElement;

    [Theory]
    [InlineData(CardSharing.Yours, "yours")]
    [InlineData(CardSharing.All, "all")]
    [InlineData(CardSharing.None, "none")]
    public void Says_what_is_shared(CardSharing sharing, string expected) =>
        Assert.Equal(expected, SharedSnapshot(sharing, null).GetProperty("sharing").GetString());

    [Fact]
    public void Leaves_out_what_is_shared_when_it_is_not_told() =>
        Assert.False(SharedSnapshot(null, null).TryGetProperty("sharing", out _));

    [Fact]
    public void Says_whose_each_character_is()
    {
        var players = SharedSnapshot(CardSharing.All, classId => classId == "AxeID").GetProperty("players");

        Assert.True(players[0].GetProperty("yours").GetBoolean());
        Assert.False(players[1].GetProperty("yours").GetBoolean());
    }

    [Fact]
    public void Every_character_is_yours_when_the_check_says_so()
    {
        var players = SharedSnapshot(CardSharing.Yours, _ => true).GetProperty("players");

        Assert.True(players[0].GetProperty("yours").GetBoolean());
        Assert.True(players[1].GetProperty("yours").GetBoolean());
    }

    [Fact]
    public void Leaves_out_whose_each_character_is_when_it_cant_be_told()
    {
        var players = SharedSnapshot(CardSharing.Yours, null).GetProperty("players");

        Assert.False(players[0].TryGetProperty("yours", out _));
        Assert.False(players[1].TryGetProperty("yours", out _));
    }

    // What the plugin change of docs/phase-3-completion-plan.md §3m adds to the live line.

    private static JsonElement SnapshotAt(object scenario, string phase, Func<string, bool>? showCardsOf = null) =>
        JsonDocument.Parse(LiveSnapshot.ToJson(scenario, phase, 3, showCardsOf, (_, _) => true, null)!).RootElement;

    private static LScenario OneMonster(LClass monsterClass) => new() { Enemies = [new LEnemy { Class = monsterClass, StandeeID = 3 }] };

    private static LClass Rat() => new() { ID = "RatID", RoundAbilityCard = new LCard { ID = 587 } };

    [Fact]
    public void Writes_a_standee_number_for_monsters_and_hero_summons()
    {
        var scenario = OneMonster(Rat());
        scenario.HeroSummons = [new LSummon { Class = new LClass { ID = "BearID" }, StandeeID = 1 }];

        var root = Snapshot(scenario);

        Assert.Equal(3, root.GetProperty("monsters")[0].GetProperty("standee").GetInt32());
        Assert.Equal(1, root.GetProperty("heroSummons")[0].GetProperty("standee").GetInt32());
    }

    [Fact]
    public void Leaves_out_a_standee_number_it_cant_read()
    {
        var root = Snapshot(new LScenario { HeroSummons = [new LActor { Class = new LClass { ID = "BearID" } }] });

        Assert.False(root.GetProperty("heroSummons")[0].TryGetProperty("standee", out _));
    }

    [Theory]
    [InlineData("CheckForInitiativeAdjustments")]
    [InlineData("CheckForForgoActionActiveBonuses")]
    [InlineData("StartTurn")]
    [InlineData("ActionSelection")]
    [InlineData("Action")]
    [InlineData("EndTurnLoot")]
    [InlineData("EndTurn")]
    [InlineData("EndRound")]
    public void Writes_a_monsters_drawn_card_once_the_monsters_have_drawn(string phase)
    {
        var monster = SnapshotAt(OneMonster(Rat()), phase).GetProperty("monsters")[0];

        Assert.Equal(587, monster.GetProperty("card").GetInt32());
    }

    // Before the draw the card is last round's or not drawn yet; StartRoundEffects sorts after EndRound in the game's enum but starts a round.
    [Theory]
    [InlineData("SelectAbilityCardsOrLongRest")]
    [InlineData("StartRoundEffects")]
    [InlineData("MonsterClassesSelectAbilityCards")]
    [InlineData("PlayerExhausted")]
    [InlineData("StartScenarioEffects")]
    [InlineData("Autosave")]
    [InlineData("")]
    public void Leaves_out_a_monsters_card_before_the_draw_and_between_rounds(string phase)
    {
        var monster = SnapshotAt(OneMonster(Rat()), phase).GetProperty("monsters")[0];

        Assert.False(monster.TryGetProperty("card", out _));
    }

    [Fact]
    public void An_elites_card_is_the_one_its_normal_class_drew()
    {
        var elite = new LClass { ID = "RatEliteID", NonEliteVariant = Rat() };

        var monster = SnapshotAt(OneMonster(elite), "StartTurn").GetProperty("monsters")[0];

        Assert.Equal(587, monster.GetProperty("card").GetInt32());
    }

    [Fact]
    public void Leaves_out_the_card_of_a_class_that_has_drawn_none()
    {
        var monster = SnapshotAt(OneMonster(new LClass { ID = "RatID" }), "StartTurn").GetProperty("monsters")[0];

        Assert.False(monster.TryGetProperty("card", out _));
    }

    private static LInventory SomeItems() => new()
    {
        HeadSlot = new LItem { ID = 6, SlotState = LSlotState.Spent },
        LegSlot = new LItem { ID = 36, SlotState = LSlotState.Useable },
        OneHandSlots = [new LItem { ID = 100, SlotState = LSlotState.Equipped }, null],
        SmallItemSlots = [new LItem { ID = 42, SlotState = LSlotState.Useable }, null, new LItem { ID = 13, SlotState = LSlotState.Consumed }],
    };

    private static (int Id, string State)[] ItemsOf(JsonElement player) =>
        player.GetProperty("items").EnumerateArray().Select(item => (item[0].GetInt32(), item[1].GetString()!)).ToArray();

    [Fact]
    public void Writes_each_filled_item_slot_with_its_state_in_the_games_slot_order()
    {
        var axe = Axe();
        axe.Inventory = SomeItems();

        var player = Snapshot(new LScenario { PlayerActors = [axe] }).GetProperty("players")[0];

        // Head, body, legs, two hands, one hand, small items, quest items (CInventory.AllItems).
        Assert.Equal([(6, "Spent"), (36, "Useable"), (100, "Equipped"), (42, "Useable"), (13, "Consumed")], ItemsOf(player));
    }

    [Fact]
    public void Writes_items_even_when_the_players_cards_are_hidden()
    {
        var axe = Axe();
        axe.Inventory = SomeItems();

        var player = SnapshotAt(new LScenario { PlayerActors = [axe] }, "Action", _ => false).GetProperty("players")[0];

        Assert.Equal(5, ItemsOf(player).Length);
    }

    [Fact]
    public void Writes_an_empty_item_list_for_a_character_that_carries_nothing()
    {
        var axe = Axe();
        axe.Inventory = new LInventory();

        var player = Snapshot(new LScenario { PlayerActors = [axe] }).GetProperty("players")[0];

        Assert.Equal(0, player.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public void Writes_whether_the_character_has_short_rested_this_round()
    {
        var rested = Axe();
        rested.CharacterClass.HasShortRested = true;

        var players = Snapshot(new LScenario { PlayerActors = [rested, Axe()] }).GetProperty("players");

        Assert.True(players[0].GetProperty("shortRested").GetBoolean());
        Assert.False(players[1].GetProperty("shortRested").GetBoolean());
    }

    [Fact]
    public void Leaves_out_the_new_player_fields_it_cant_read()
    {
        var scenario = new { PlayerActors = new object[] { new { Class = new LClass { ID = "BareID" } } } };

        var player = SnapshotAt(scenario, "StartTurn", _ => false).GetProperty("players")[0];

        Assert.False(player.TryGetProperty("items", out _));
        Assert.False(player.TryGetProperty("shortRested", out _));
        Assert.False(player.TryGetProperty("initiative", out _));
    }

    private static JsonElement HiddenPlayer(LPlayer player, string phase = "StartTurn") =>
        SnapshotAt(new LScenario { PlayerActors = [player] }, phase, _ => false).GetProperty("players")[0];

    private static LPlayer WithInitiativeCard(int initiative, int bonus = 0)
    {
        var axe = Axe();
        axe.CharacterClass.LongRest = false;
        axe.CharacterClass.InitiativeAbilityCard = new LCard { ID = 99, Initiative = initiative };
        axe.CharacterClass.InitiativeBonus = bonus;
        return axe;
    }

    [Theory]
    [InlineData(27, 0, 27)]
    [InlineData(27, -5, 22)]
    [InlineData(20, -50, 1)] // a bonus never takes it below 1 (CPlayerActor.cs:191-194)
    public void Writes_a_hidden_players_initiative_once_the_cards_are_revealed(int card, int bonus, int expected)
    {
        Assert.Equal(expected, HiddenPlayer(WithInitiativeCard(card, bonus)).GetProperty("initiative").GetInt32());
    }

    [Fact]
    public void A_long_resting_hidden_player_acts_at_99()
    {
        var axe = Axe();
        axe.CharacterClass.LongRest = true;

        Assert.Equal(99, HiddenPlayer(axe).GetProperty("initiative").GetInt32());
    }

    [Theory]
    [InlineData("SelectAbilityCardsOrLongRest")]
    [InlineData("StartRoundEffects")]
    [InlineData("MonsterClassesSelectAbilityCards")]
    public void Never_writes_a_hidden_players_initiative_before_the_reveal(string phase)
    {
        Assert.False(HiddenPlayer(WithInitiativeCard(27), phase).TryGetProperty("initiative", out _));
    }

    [Fact]
    public void A_shown_players_line_has_no_separate_initiative()
    {
        var player = SnapshotAt(new LScenario { PlayerActors = [WithInitiativeCard(27)] }, "StartTurn").GetProperty("players")[0];

        Assert.False(player.TryGetProperty("initiative", out _));
    }
}
