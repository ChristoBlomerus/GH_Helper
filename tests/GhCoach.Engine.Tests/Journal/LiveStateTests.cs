using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>The typed view of a plugin <c>live</c> line (docs/journal-format.md §4). The shapes are the ones seen in the real journals; class IDs are invented.</summary>
public sealed class LiveStateTests
{
    private static LiveState Parse(string line) => LiveState.From(JournalReader.Read([line]).Events.Single());

    private const string Visible =
        "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":4,"
        + "\"players\":[{\"class\":\"AxeID\",\"health\":7,\"maxHealth\":12,\"level\":3,\"tile\":[1,2],\"conditions\":[],\"longResting\":true,"
        + "\"hand\":[1,2,3],\"round\":[4],\"modifierDeck\":{\"available\":{\"AMC_P1\":5,\"AMC_M1\":1},\"discarded\":{\"AMC_T0\":2}},\"discard\":[5,6],\"lost\":[7],\"active\":[8,9],\"activeLost\":[9]}],"
        + "\"monsters\":[{\"faction\":\"enemy\",\"class\":\"GuardID\",\"health\":3,\"maxHealth\":6,\"level\":2,\"tile\":[3,4],\"conditions\":[],\"summon\":false},"
        + "{\"faction\":\"ally\",\"class\":\"RatID\",\"health\":1,\"maxHealth\":2,\"level\":2,\"tile\":[5,6],\"conditions\":[],\"summon\":true}],"
        + "\"heroSummons\":[{\"class\":\"PupID\",\"health\":4,\"maxHealth\":9,\"level\":3,\"tile\":[2,2],\"conditions\":[]}],"
        + "\"elements\":{\"Fire\":\"Strong\",\"Ice\":\"Waning\",\"Air\":\"Inert\"}}";

    [Fact]
    public void Survives_duplicate_keys_in_a_deck_or_the_elements_with_the_last_one_winning()
    {
        var live = Parse(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":1,"
            + "\"players\":[{\"class\":\"AxeID\",\"modifierDeck\":{\"available\":{\"AMC_P1\":2,\"AMC_P1\":5},\"discarded\":{}}}],"
            + "\"monsters\":[],\"heroSummons\":[],\"elements\":{\"Fire\":\"Inert\",\"Fire\":\"Strong\"}}");

        Assert.Equal(5, live.Players.Single().ModifierDeck!.Available["AMC_P1"]);
        Assert.Equal("Strong", live.Elements["Fire"]);
    }

    private static LivePlayer Player(string fields) =>
        Parse($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"StartTurn\",\"round\":2,\"players\":[{{\"class\":\"AxeID\",{fields}}}]}}").Players.Single();

    [Fact]
    public void Reads_a_players_items_short_rest_and_initiative()
    {
        var player = Player("\"handCount\":6,\"items\":[[42,\"Useable\"],[100,\"Spent\"]],\"shortRested\":true,\"initiative\":27");

        Assert.Equal([new LiveItem(42, "Useable"), new LiveItem(100, "Spent")], player.Items!.Value);
        Assert.True(player.ShortRested);
        Assert.Equal(27, player.Initiative);
    }

    [Fact]
    public void A_line_from_before_those_fields_leaves_them_unknown()
    {
        var player = Parse(Visible).Players.Single();

        Assert.Null(player.Items);
        Assert.Null(player.ShortRested);
        Assert.Null(player.Initiative);
    }

    [Fact]
    public void A_character_with_no_items_has_an_empty_list_which_isnt_unknown()
    {
        var player = Player("\"items\":[],\"shortRested\":false");

        Assert.Empty(player.Items!.Value);
        Assert.False(player.ShortRested);
    }

    [Fact]
    public void Skips_an_item_entry_of_the_wrong_shape()
    {
        var player = Player("\"items\":[[42],[\"42\",\"Useable\"],[13,7],\"Useable\",[100,\"Spent\"]]");

        Assert.Equal([new LiveItem(100, "Spent")], player.Items!.Value);
    }

    [Fact]
    public void Reads_the_round_phase_and_every_group_of_actors()
    {
        var live = Parse(Visible);

        Assert.Equal((4, "Action"), (live.Round, live.Phase));
        Assert.Single(live.Players);
        Assert.Equal(2, live.Monsters.Length);
        Assert.Single(live.HeroSummons);
    }

    [Fact]
    public void Reads_a_player_with_its_cards_as_counts_and_its_modifier_deck_as_counts_per_card()
    {
        var player = Parse(Visible).Players.Single();

        Assert.Equal(("AxeID", 7, 12, true), (player.ClassId, player.Health, player.MaxHealth, player.LongResting));
        Assert.Equal((3, 1, 2, 1), (player.HandCount, player.RoundCount, player.DiscardCount, player.LostCount));
        Assert.Equal((2, 1), (player.ActiveCount, player.ActiveLostCount));
        Assert.False(player.CardsHidden);
        Assert.Equal(6, player.ModifierDeckCount);
        Assert.Equal(5, player.ModifierDeck!.Available["AMC_P1"]);
        Assert.Equal(2, player.ModifierDeck.Discarded["AMC_T0"]);
    }

    [Fact]
    public void Reads_which_cards_are_in_hand_and_which_are_chosen_for_the_round()
    {
        var player = Parse(Visible).Players.Single();

        Assert.Equal([1, 2, 3], player.HandCards);
        Assert.Equal([4], player.RoundCards);
    }

    [Fact]
    public void Reads_which_cards_are_on_the_board()
    {
        var player = Parse(Visible).Players.Single();
        var without = Parse(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"AxeID\"}],\"monsters\":[],\"heroSummons\":[],\"elements\":{}}")
            .Players.Single();
        var damaged = Parse(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"AxeID\",\"active\":[8,\"nine\",9.5,10]}],\"monsters\":[],\"heroSummons\":[],\"elements\":{}}")
            .Players.Single();

        Assert.Equal([8, 9], player.ActiveCards);
        Assert.Empty(without.ActiveCards); // a journal from before the field was written
        Assert.Equal([8, 10], damaged.ActiveCards);
    }

    [Fact]
    public void The_hidden_form_and_a_damaged_list_give_no_card_ids()
    {
        var hidden = Parse(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"AxeID\",\"handCount\":8,\"roundCount\":0,\"modifierDeckCount\":20}],\"monsters\":[],\"heroSummons\":[],\"elements\":{}}")
            .Players.Single();
        var damaged = Parse(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"AxeID\",\"hand\":[1,\"two\",3.5,4],\"round\":\"x\"}],\"monsters\":[],\"heroSummons\":[],\"elements\":{}}")
            .Players.Single();

        Assert.Empty(hidden.HandCards);
        Assert.Empty(hidden.RoundCards);
        Assert.Equal([1, 4], damaged.HandCards); // only whole numbers are card ids; the count still says four
        Assert.Equal(4, damaged.HandCount);
        Assert.Empty(damaged.RoundCards);
    }

    [Fact]
    public void Reads_monsters_and_summons_and_the_element_board()
    {
        var live = Parse(Visible);

        Assert.Equal(("enemy", "GuardID", 3, 6, false), (live.Monsters[0].Faction, live.Monsters[0].ClassId, live.Monsters[0].Health, live.Monsters[0].MaxHealth, live.Monsters[0].Summon));
        Assert.True(live.Monsters[1].Summon);
        Assert.Equal(("PupID", 4, 9), (live.HeroSummons[0].ClassId, live.HeroSummons[0].Health, live.HeroSummons[0].MaxHealth));
        Assert.Equal("Strong", live.Elements["Fire"]);
        Assert.Equal(3, live.Elements.Count);
    }

    [Fact]
    public void Reads_the_hidden_form_used_in_co_op_where_only_counts_are_written()
    {
        var live = Parse(
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[{\"class\":\"AxeID\",\"health\":7,\"maxHealth\":12,\"longResting\":false,"
            + "\"handCount\":8,\"roundCount\":0,\"modifierDeckCount\":20,\"discard\":[1],\"lost\":[]}],\"monsters\":[],\"heroSummons\":[],\"elements\":{}}");

        var player = live.Players.Single();
        Assert.True(player.CardsHidden);
        Assert.Null(player.ModifierDeck);
        Assert.Equal((8, 0, 20, 1, 0), (player.HandCount, player.RoundCount, player.ModifierDeckCount, player.DiscardCount, player.LostCount));
    }

    [Fact]
    public void A_journal_from_before_active_cards_were_written_has_none()
    {
        var player = Parse(Visible.Replace(",\"active\":[8,9],\"activeLost\":[9]", "", StringComparison.Ordinal)).Players.Single();

        Assert.Equal((0, 0), (player.ActiveCount, player.ActiveLostCount));
    }

    [Fact]
    public void Counts_a_card_id_that_appears_twice_on_the_board_twice()
    {
        var player = Parse(Visible.Replace("\"active\":[8,9],\"activeLost\":[9]", "\"active\":[9,9],\"activeLost\":[9,9]", StringComparison.Ordinal)).Players.Single();

        Assert.Equal((2, 2), (player.ActiveCount, player.ActiveLostCount));
    }

    [Fact]
    public void Gives_defaults_for_missing_or_wrongly_typed_fields_instead_of_throwing()
    {
        var live = Parse("{\"v\":1,\"kind\":\"live\",\"round\":\"x\",\"players\":[{\"class\":5,\"hand\":\"no\"},7],\"monsters\":{\"a\":1},\"elements\":[]}");

        Assert.Equal(-1, live.Round);
        Assert.Null(live.Phase);
        var player = live.Players.Single();
        Assert.Equal(("", 0, 0, false), (player.ClassId, player.HandCount, player.Health, player.LongResting));
        Assert.Empty(live.Monsters);
        Assert.Empty(live.Elements);
    }

    [Fact]
    public void Rejects_an_entry_that_is_not_a_live_line()
    {
        var phase = JournalReader.Read(["{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":1}"]).Events.Single();

        Assert.Throws<ArgumentException>(() => LiveState.From(phase));
        Assert.Throws<ArgumentNullException>(() => LiveState.From(null!));
    }
}
