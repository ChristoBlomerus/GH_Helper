using System.Text.Json;
using static GhCoach.Contracts.Tests.LiveSnapshotTests;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// Whose cards the journal may list (docs/phase-3-completion-plan.md §3m, decision 3): offline everyone's; online only the characters under
/// your control, now and at the last card choice, because a character you control only for a moment is marked as yours meanwhile
/// (<c>GameState.cs:3440-3475</c>); with the setting off nobody's; and whatever can't be told counts as online and not yours.
/// </summary>
public sealed class CardPrivacyTests
{
    private const string Choice = "SelectAbilityCardsOrLongRest";

    private static LPlayer Player(string classId, bool mine) => new() { Class = new LClass { ID = classId }, IsUnderMyControl = mine };

    private static LScenario Party(bool soothsinger = true, bool beastTyrant = false) =>
        new() { PlayerActors = [Player("SoothsingerID", soothsinger), Player("BeastTyrantID", beastTyrant)] };

    private static string[] Shown(Func<string, bool>? showCardsOf) =>
        new[] { "SoothsingerID", "BeastTyrantID" }.Where(id => showCardsOf == null || showCardsOf(id)).ToArray();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_the_setting_off_nobodys_cards_are_listed(bool online)
    {
        var shown = new CardPrivacy().ShowCardsOf(CardSharing.None, online, Choice, Party(beastTyrant: true));

        Assert.NotNull(shown);
        Assert.Empty(Shown(shown));
    }

    [Fact]
    public void Offline_everyones_cards_are_listed()
    {
        Assert.Null(new CardPrivacy().ShowCardsOf(CardSharing.Yours, false, "Action", Party()));
    }

    [Fact]
    public void Online_only_your_characters_are_listed_at_the_card_choice_and_after_it()
    {
        var privacy = new CardPrivacy();

        Assert.Equal(["SoothsingerID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party())));
        Assert.Equal(["SoothsingerID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, "Action", Party())));
    }

    [Fact]
    public void Online_nobodys_cards_are_listed_before_the_first_card_choice()
    {
        Assert.Empty(Shown(new CardPrivacy().ShowCardsOf(CardSharing.Yours, true, "StartScenarioEffects", Party())));
    }

    [Fact]
    public void A_character_you_control_only_for_the_moment_stays_hidden()
    {
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party());

        // Mid-turn, your Soothsinger commands an ally's Beast Tyrant: the game marks it as yours until the action ends.
        Assert.Equal(["SoothsingerID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, "Action", Party(beastTyrant: true))));
    }

    [Fact]
    public void A_character_you_gave_up_is_hidden_at_once()
    {
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party(beastTyrant: true));

        Assert.Equal(["SoothsingerID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, "Action", Party())));
    }

    [Fact]
    public void A_character_you_are_given_is_listed_from_the_next_card_choice()
    {
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party());

        Assert.Equal(["SoothsingerID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, "Action", Party(beastTyrant: true))));
        Assert.Equal(["SoothsingerID", "BeastTyrantID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party(beastTyrant: true))));
    }

    [Fact]
    public void When_it_cant_tell_whether_the_game_is_online_it_acts_as_if_it_is()
    {
        Assert.Equal(["SoothsingerID"], Shown(new CardPrivacy().ShowCardsOf(CardSharing.Yours, null, Choice, Party())));
    }

    [Fact]
    public void A_character_whose_control_cant_be_read_is_hidden()
    {
        var scenario = new { PlayerActors = new object[] { new { Class = new LClass { ID = "SoothsingerID" } } } };

        Assert.Empty(Shown(new CardPrivacy().ShowCardsOf(CardSharing.Yours, true, Choice, scenario)));
    }

    [Fact]
    public void Without_a_scenario_to_read_nobodys_cards_are_listed_online()
    {
        Assert.Empty(Shown(new CardPrivacy().ShowCardsOf(CardSharing.Yours, true, Choice, null)));
    }

    [Fact]
    public void Going_offline_forgets_the_last_card_choice()
    {
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party());
        privacy.ShowCardsOf(CardSharing.Yours, false, "Action", Party()); // a solo game in between

        Assert.Empty(Shown(privacy.ShowCardsOf(CardSharing.Yours, true, "StartScenarioEffects", Party())));
    }

    [Fact]
    public void With_everyones_cards_shared_every_character_is_listed_online_and_before_the_first_card_choice()
    {
        var privacy = new CardPrivacy();

        Assert.Null(privacy.ShowCardsOf(CardSharing.All, true, "StartScenarioEffects", Party()));
        Assert.Null(privacy.ShowCardsOf(CardSharing.All, true, Choice, Party()));
        Assert.Null(privacy.ShowCardsOf(CardSharing.All, true, "Action", Party(beastTyrant: true)));
    }

    [Fact]
    public void With_everyones_cards_shared_it_lists_everyone_when_it_cant_tell_whether_the_game_is_online()
    {
        Assert.Null(new CardPrivacy().ShowCardsOf(CardSharing.All, null, Choice, Party()));
    }

    [Fact]
    public void With_everyones_cards_shared_it_still_says_whose_characters_are_yours()
    {
        var privacy = new CardPrivacy();

        privacy.ShowCardsOf(CardSharing.All, true, Choice, Party(), out var isYours);

        Assert.True(isYours("SoothsingerID"));
        Assert.False(isYours("BeastTyrantID"));
    }

    [Fact]
    public void Online_a_character_is_yours_when_it_was_at_the_card_choice_and_still_is()
    {
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party(), out _);

        // Mid-turn the Soothsinger commands the ally's Beast Tyrant: marked as yours for the moment, but it is not yours.
        privacy.ShowCardsOf(CardSharing.Yours, true, "Action", Party(beastTyrant: true), out var isYours);

        Assert.True(isYours("SoothsingerID"));
        Assert.False(isYours("BeastTyrantID"));
    }

    [Theory]
    [InlineData(CardSharing.Yours)]
    [InlineData(CardSharing.All)]
    [InlineData(CardSharing.None)]
    public void Offline_every_character_is_yours_whatever_is_shared(CardSharing sharing)
    {
        new CardPrivacy().ShowCardsOf(sharing, false, "Action", Party(), out var isYours);

        Assert.True(isYours("SoothsingerID"));
        Assert.True(isYours("BeastTyrantID"));
    }

    [Fact]
    public void With_nothing_shared_it_still_says_whose_characters_are_yours()
    {
        var privacy = new CardPrivacy();

        var shown = privacy.ShowCardsOf(CardSharing.None, true, Choice, Party(), out var isYours);

        Assert.Empty(Shown(shown));
        Assert.True(isYours("SoothsingerID"));
        Assert.False(isYours("BeastTyrantID"));
    }

    [Fact]
    public void Going_back_from_everyones_cards_to_yours_keeps_the_last_card_choice()
    {
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.All, true, Choice, Party());

        // The switch was flipped in the middle of the round: your own character is still listed, the ally's is not.
        Assert.Equal(["SoothsingerID"], Shown(privacy.ShowCardsOf(CardSharing.Yours, true, "Action", Party())));
    }

    [Theory]
    [InlineData("yours", CardSharing.Yours)]
    [InlineData("ALL", CardSharing.All)]
    [InlineData(" None ", CardSharing.None)]
    public void A_sharing_name_is_read_in_any_case(string text, CardSharing expected)
    {
        Assert.True(CardSharingNames.TryParse(text, out var sharing));
        Assert.Equal(expected, sharing);
        Assert.Equal(text.Trim().ToLowerInvariant(), CardSharingNames.Of(sharing));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("everyone")]
    [InlineData("1")]
    public void Anything_that_is_not_a_sharing_name_is_refused_and_never_turns_sharing_on(string? text)
    {
        Assert.False(CardSharingNames.TryParse(text, out var sharing));
        Assert.Equal(CardSharing.Yours, sharing);
    }

    private static JsonElement[] LivePlayers(LScenario scenario, Func<string, bool>? showCardsOf) =>
        JsonDocument.Parse(LiveSnapshot.ToJson(scenario, "StartTurn", 2, showCardsOf, (_, _) => true, null)!).RootElement.GetProperty("players").EnumerateArray().ToArray();

    [Fact]
    public void The_live_line_lists_your_cards_and_gives_an_allys_counts_and_initiative()
    {
        var party = Party();
        foreach (var player in party.PlayerActors)
            player.CharacterClass.InitiativeAbilityCard = new LCard { ID = 5, Initiative = 27 };
        var privacy = new CardPrivacy();
        privacy.ShowCardsOf(CardSharing.Yours, true, Choice, party);

        var players = LivePlayers(party, privacy.ShowCardsOf(CardSharing.Yours, true, "StartTurn", party));

        Assert.True(players[0].TryGetProperty("hand", out _));
        Assert.False(players[0].TryGetProperty("initiative", out _));
        Assert.False(players[1].TryGetProperty("hand", out _));
        Assert.Equal(0, players[1].GetProperty("handCount").GetInt32());
        Assert.Equal(27, players[1].GetProperty("initiative").GetInt32());
    }

    [Fact]
    public void The_saved_state_line_follows_the_same_rule()
    {
        var privacy = new CardPrivacy();
        var showCardsOf = privacy.ShowCardsOf(CardSharing.Yours, true, Choice, Party());
        var state = new StateSnapshotTests.FakeState
        {
            Players = [new StateSnapshotTests.FakePlayer { ClassID = "SoothsingerID" }, new StateSnapshotTests.FakePlayer { ClassID = "BeastTyrantID" }],
        };

        var players = JsonDocument.Parse(StateSnapshot.ToJson(state, Choice, showCardsOf)!).RootElement.GetProperty("players");

        Assert.True(players[0].TryGetProperty("hand", out _));
        Assert.False(players[1].TryGetProperty("hand", out _));
    }
}
