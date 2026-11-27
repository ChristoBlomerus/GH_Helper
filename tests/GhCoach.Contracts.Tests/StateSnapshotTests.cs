using System.Text.Json;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The scenario-state snapshot is a whitelist: only named members are read, so a hidden or personal field can't leak by being added to the game.
/// The fakes copy the shapes in docs/game-internals.md §4.1–4.2 (auto-properties with private setters, a field-based tile index, tuples for card pairs).
/// </summary>
public sealed class StateSnapshotTests
{
    private const string Secret = "SECRET-VALUE";

    public sealed class FakeTile { public int X; public int Y; }

    public enum FakeCondition { Stun, Poison }

    public sealed class FakeConditionPair { public FakeCondition NegativeCondition; public int RoundDuration; }

    public class FakeActor
    {
        public string ClassID { get; set; } = "";
        public int Health { get; set; }
        public int MaxHealth { get; set; }
        public int Level { get; set; }
        public FakeTile Location { get; set; } = new() { X = 1, Y = 2 };
        public List<FakeConditionPair> NegativeConditions { get; set; } = [];
        public bool PlayedThisRound { get; set; }
        public string ActorGuid { get; set; } = Secret;
        public bool IsRevealed { get; set; } = true;
    }

    public sealed class LeakyCard { public override string ToString() => Secret; }

    public sealed class LeakyDeck { public List<object> AttackModifierCardsAvailable { get; set; } = [new LeakyCard()]; }

    public sealed class LeakyPlayer : FakeActor { public LeakyDeck AttackModifierDeck { get; set; } = new(); }

    public sealed class LeakyState { public List<LeakyPlayer> Players { get; set; } = [new LeakyPlayer { ClassID = "AxeID" }]; }

    public sealed class HashState { public HashSet<FakePlayer> Players { get; set; } = [Axe()]; }

    public sealed class LongState { public long RoundNumber { get; set; } = 5; }

    public sealed class FakeModifierDeck
    {
        public List<string> AttackModifierCardsAvailable { get; set; } = [];
        public List<string> AttackModifierCardsDiscarded { get; set; } = [];
    }

    public sealed class FakeAbilityDeck
    {
        public List<Tuple<int, int>> HandAbilityCardIDsAndInstanceIDs { get; set; } = [];
        public List<Tuple<int, int>> SelectedAbilityCardIDsAndInstanceIDs { get; set; } = [];
        public List<Tuple<int, int>> RoundAbilityCardIDsAndInstanceID { get; set; } = [];
        public List<int> DiscardedAbilityCardIDs { get; set; } = [];
        public List<int> LostAbilityCardIDs { get; set; } = [];
        public List<int> PermaLostAbilityCardIDs { get; set; } = [];
    }

    public sealed class FakePlayer : FakeActor
    {
        public string CharacterName { get; set; } = Secret;
        public bool IsLongResting { get; set; }
        public FakeAbilityDeck AbilityDeck { get; set; } = new();
        public FakeModifierDeck AttackModifierDeck { get; set; } = new();
    }

    public sealed class FakeEnemy : FakeActor
    {
        public int ID { get; set; }
        public bool IsSummon { get; set; }
    }

    public sealed class FakeState
    {
        public int RoundNumber { get; set; } = 3;
        public int Level { get; set; } = 2;
        public string Name { get; set; } = Secret;
        public int Seed { get; set; } = 987654;
        public string ScenarioRNGState { get; set; } = Secret;
        public List<FakePlayer> Players { get; set; } = [];
        public List<FakeEnemy> Monsters { get; set; } = [];
        public List<FakeEnemy> AllyMonsters { get; set; } = [];
        public FakeElement[] ElementColumn { get; set; } = [FakeElement.Inert, FakeElement.Full];
    }

    public enum FakeElement { Inert, Full }

    private static FakePlayer Axe() => new()
    {
        ClassID = "AxeID",
        Health = 7,
        MaxHealth = 10,
        Level = 2,
        NegativeConditions = [new FakeConditionPair { NegativeCondition = FakeCondition.Poison, RoundDuration = 2 }],
        AbilityDeck =
        {
            HandAbilityCardIDsAndInstanceIDs = [Tuple.Create(11, 1), Tuple.Create(12, 2)],
            SelectedAbilityCardIDsAndInstanceIDs = [Tuple.Create(13, 3)],
            RoundAbilityCardIDsAndInstanceID = [Tuple.Create(17, 4), Tuple.Create(18, 5)],
            DiscardedAbilityCardIDs = [14],
            LostAbilityCardIDs = [15],
            PermaLostAbilityCardIDs = [16],
        },
        AttackModifierDeck =
        {
            AttackModifierCardsAvailable = ["Plus1", "Zero", "Plus1", "Miss"],
            AttackModifierCardsDiscarded = ["Minus1"],
        },
    };

    private static JsonElement Snapshot(object? state, Func<string, bool>? showHandOf = null)
    {
        var json = StateSnapshot.ToJson(state!, "Action", showHandOf);
        Assert.NotNull(json);
        return JsonDocument.Parse(json!).RootElement;
    }

    [Fact]
    public void Writes_round_level_and_phase()
    {
        var root = Snapshot(new FakeState());

        Assert.Equal("snapshot", root.GetProperty("kind").GetString());
        Assert.Equal("Action", root.GetProperty("phase").GetString());
        Assert.Equal(3, root.GetProperty("round").GetInt32());
        Assert.Equal(2, root.GetProperty("level").GetInt32());
    }

    [Fact]
    public void Writes_a_player_with_conditions_tile_and_card_piles()
    {
        var root = Snapshot(new FakeState { Players = [Axe()] });

        var player = root.GetProperty("players")[0];
        Assert.Equal("AxeID", player.GetProperty("class").GetString());
        Assert.Equal((7, 10), (player.GetProperty("health").GetInt32(), player.GetProperty("maxHealth").GetInt32()));
        Assert.Equal(new[] { 1, 2 }, new[] { player.GetProperty("tile")[0].GetInt32(), player.GetProperty("tile")[1].GetInt32() });
        Assert.Equal("Poison", player.GetProperty("conditions")[0].GetProperty("name").GetString());
        Assert.Equal(2, player.GetProperty("conditions")[0].GetProperty("rounds").GetInt32());
        Assert.Equal(new[] { 11, 12 }, player.GetProperty("hand").EnumerateArray().Select(card => card.GetInt32()));
        Assert.Equal(new[] { 13 }, player.GetProperty("selected").EnumerateArray().Select(card => card.GetInt32()));
        Assert.Equal(new[] { 17, 18 }, player.GetProperty("round").EnumerateArray().Select(card => card.GetInt32()));
        Assert.Equal(new[] { 14 }, player.GetProperty("discard").EnumerateArray().Select(card => card.GetInt32()));
        Assert.Equal(new[] { 15, 16 }, player.GetProperty("lost").EnumerateArray().Select(card => card.GetInt32()));
    }

    [Fact]
    public void Writes_the_modifier_deck_as_counts_never_as_an_order()
    {
        var root = Snapshot(new FakeState { Players = [Axe()] });

        var deck = root.GetProperty("players")[0].GetProperty("modifierDeck");
        var available = deck.GetProperty("available").EnumerateObject().Select(pair => (pair.Name, pair.Value.GetInt32())).ToArray();
        Assert.Equal(new[] { ("Miss", 1), ("Plus1", 2), ("Zero", 1) }, available);
        Assert.Equal(1, deck.GetProperty("discarded").GetProperty("Minus1").GetInt32());
    }

    [Fact]
    public void Writes_the_same_deck_whatever_order_the_game_holds_it_in()
    {
        var first = Axe();
        var second = Axe();
        second.AttackModifierDeck.AttackModifierCardsAvailable = ["Miss", "Plus1", "Zero", "Plus1"];

        Assert.Equal(
            StateSnapshot.ToJson(new FakeState { Players = [first] }, "Action"),
            StateSnapshot.ToJson(new FakeState { Players = [second] }, "Action"));
    }

    [Fact]
    public void Hides_the_cards_of_players_the_caller_does_not_show_but_keeps_counts()
    {
        var other = Axe();
        other.ClassID = "DocID";

        var root = Snapshot(new FakeState { Players = [Axe(), other] }, classId => classId == "AxeID");

        var shown = root.GetProperty("players")[0];
        var hidden = root.GetProperty("players")[1];
        Assert.True(shown.TryGetProperty("hand", out _));
        Assert.False(hidden.TryGetProperty("hand", out _));
        Assert.False(hidden.TryGetProperty("selected", out _));
        Assert.False(hidden.TryGetProperty("round", out _));
        Assert.Equal(2, hidden.GetProperty("roundCount").GetInt32());
        Assert.False(hidden.TryGetProperty("modifierDeck", out _));
        Assert.Equal(2, hidden.GetProperty("handCount").GetInt32());
        Assert.Equal(4, hidden.GetProperty("modifierDeckCount").GetInt32());
    }

    [Fact]
    public void Writes_monsters_by_faction_with_summon_flag()
    {
        var state = new FakeState
        {
            Monsters = [new FakeEnemy { ClassID = "RatID", ID = 4, Health = 3, MaxHealth = 5, IsSummon = true }],
            AllyMonsters = [new FakeEnemy { ClassID = "GuardID", ID = 1, Health = 9, MaxHealth = 9 }],
        };

        var monsters = Snapshot(state).GetProperty("monsters");

        Assert.Equal(2, monsters.GetArrayLength());
        Assert.Equal(("enemy", "RatID", 4, true), (monsters[0].GetProperty("faction").GetString(), monsters[0].GetProperty("class").GetString(), monsters[0].GetProperty("id").GetInt32(), monsters[0].GetProperty("summon").GetBoolean()));
        Assert.Equal("ally", monsters[1].GetProperty("faction").GetString());
    }

    [Fact]
    public void Leaves_out_monsters_the_player_has_not_revealed_yet()
    {
        var state = new FakeState
        {
            Monsters = [new FakeEnemy { ClassID = "SeenID" }, new FakeEnemy { ClassID = "HiddenBehindDoorID", IsRevealed = false }],
        };

        var json = StateSnapshot.ToJson(state, "Action")!;

        Assert.Contains("SeenID", json);
        Assert.DoesNotContain("HiddenBehindDoorID", json);
    }

    [Fact]
    public void Writes_only_text_modifier_cards_so_a_game_object_cannot_leak_through_ToString()
    {
        var json = StateSnapshot.ToJson(new LeakyState(), "Action")!;

        Assert.DoesNotContain(Secret, json);
        Assert.Contains("\"available\":{}", json);
    }

    [Fact]
    public void Keeps_hidden_cards_out_of_the_text_but_still_shows_the_public_piles()
    {
        var json = StateSnapshot.ToJson(new FakeState { Players = [Axe()] }, "Action", _ => false)!;

        Assert.DoesNotContain("Plus1", json);
        Assert.DoesNotContain("17", json);
        Assert.DoesNotContain("18", json);
        Assert.DoesNotContain("11", json.Replace("\"discard\":[14]", ""));
        Assert.Contains("\"discard\":[14]", json);
        Assert.Contains("\"lost\":[15,16]", json);
    }

    [Fact]
    public void Reads_players_from_any_collection_type_and_numbers_of_any_integer_type()
    {
        Assert.Equal(1, Snapshot(new HashState()).GetProperty("players").GetArrayLength());
        Assert.Equal(5, Snapshot(new LongState()).GetProperty("round").GetInt32());
    }

    [Fact]
    public void Cuts_a_list_at_64_items()
    {
        var state = new FakeState { Monsters = Enumerable.Range(0, 100).Select(i => new FakeEnemy { ClassID = "RatID", ID = i }).ToList() };

        Assert.Equal(64, Snapshot(state).GetProperty("monsters").GetArrayLength());
    }

    [Fact]
    public void Leaves_out_monsters_that_do_not_say_they_are_revealed()
    {
        var state = new LooseState { Monsters = [new object()] };

        var json = StateSnapshot.ToJson(state, "Action")!;

        Assert.Equal(0, JsonDocument.Parse(json).RootElement.GetProperty("monsters").GetArrayLength());
    }

    public sealed class LooseState { public List<object> Monsters { get; set; } = []; }

    [Fact]
    public void Writes_the_element_board_by_name()
    {
        var elements = Snapshot(new FakeState()).GetProperty("elements");

        Assert.Equal(new[] { "Inert", "Full" }, elements.EnumerateArray().Select(element => element.GetString()));
    }

    [Fact]
    public void Never_writes_names_ids_seeds_or_random_state()
    {
        var json = StateSnapshot.ToJson(new FakeState { Players = [Axe()], Monsters = [new FakeEnemy { ClassID = "RatID" }] }, "Action");

        Assert.DoesNotContain(Secret, json);
        Assert.DoesNotContain("987654", json);
        Assert.DoesNotContain("Name", json);
        Assert.DoesNotContain("Seed", json);
    }

    [Fact]
    public void Tolerates_a_state_that_lacks_the_expected_members()
    {
        var root = Snapshot(new object());

        Assert.Equal("snapshot", root.GetProperty("kind").GetString());
        Assert.Equal(-1, root.GetProperty("round").GetInt32());
        Assert.Equal(0, root.GetProperty("players").GetArrayLength());
    }

    [Fact]
    public void Returns_null_without_a_state() =>
        Assert.Null(StateSnapshot.ToJson(null!, "Action"));

    [Fact]
    public void Escapes_the_phase_name()
    {
        var root = JsonDocument.Parse(StateSnapshot.ToJson(new FakeState(), "A\"b")!).RootElement;

        Assert.Equal("A\"b", root.GetProperty("phase").GetString());
    }
}
