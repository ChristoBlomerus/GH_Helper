using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>How a song is played: sung, in the place of one she has up, or left out; and how the plays are marked (docs/phase-3-plan.md §3g).</summary>
public sealed class SongPlaysTests
{
    private const string Singer = "SoothsingerID";
    private const int DittyCard = 349;
    private const int AriaCard = 362;
    private const int DirgeCard = 364;

    private static readonly BoardMap Row = Map("......");

    /// <summary>Defensive Ditty's top as the export prints it: a shield that overrides itself as a song, for her allies.</summary>
    private static CardEffect Ditty(int card = DittyCard) =>
        Effect("Shield", 1, filter: ["Self"], rawYaml: "ActiveBonus:\n    Duration: Persistent\n    OverrideAsSong: True\n    Filter: Ally\n") with { CardId = card };

    private static CardEffect Aria(int card = AriaCard) =>
        Effect("Retaliate", 2, filter: ["Self"], rawYaml: "RetaliateRange: 2\nActiveBonus:\n    Duration: Persistent\n    OverrideAsSong: True\n    Filter: Ally\n") with { CardId = card };

    /// <summary>A song the advisor does not price (a bonus to the allies' attacks).</summary>
    private static CardEffect PowerBallad() =>
        Effect("PlaySong", 1, filter: ["Self"], rawYaml: "PlaySong: 1\nSong:\n    Filter: Ally\n    SongEffect:\n        AbilityType: Attack\n") with { CardId = 348 };

    private static BoardSong Up(CardEffect effect) => new(Singer, SongReader.Of(effect)!);

    private static TurnState Singing(params BoardSong[] up) =>
        State(Row, Player(Singer, 0), Player("AxeID", 1), Player("BowID", 2), Monster("OozeID", 5)).WithSongs(SongBoard.Of(up));

    private static ImmutableArray<SongStep> Steps(ImmutableArray<Play> plays) =>
        [.. plays.Select(play => Assert.IsType<SongStep>(Assert.Single(play.Steps)))];

    // ---- plays ----

    [Fact]
    public void A_song_is_offered_sung_first_and_left_out_last_and_is_not_a_shield_on_the_singer()
    {
        var state = Singing();

        var steps = Steps(LegalPlays.Of(state, [Ditty()]));

        Assert.Equal(2, steps.Length);
        Assert.Equal((DittyCard, 0), (steps[0].Sung!.CardId, steps[0].Replaces));
        Assert.Null(steps[1].Sung);
        Assert.False(steps[1].Sings);
    }

    [Fact]
    public void With_her_only_slot_full_a_new_song_takes_the_place_of_the_song_up()
    {
        var state = Singing(Up(Aria()));

        var steps = Steps(LegalPlays.Of(state, [Ditty()]));

        // Leaving it out is offered first, so a song that would replace one is taken only when it is strictly better.
        Assert.Equal([0, AriaCard], steps.Select(step => step.Replaces));
        Assert.Equal([false, true], steps.Select(step => step.Sings));
    }

    [Fact]
    public void With_two_slots_full_each_song_up_may_be_the_one_replaced()
    {
        var slots = new Dictionary<string, int> { [Singer] = 2 };
        var state = Singing().WithSongs(SongBoard.Of([Up(Aria()), Up(PowerBallad())], slots));

        var steps = Steps(LegalPlays.Of(state, [Ditty()]));

        Assert.Equal([0, AriaCard, 348], steps.Select(step => step.Replaces));
    }

    [Fact]
    public void A_free_slot_takes_the_new_song_and_replaces_nothing()
    {
        var slots = new Dictionary<string, int> { [Singer] = 2 };
        var state = Singing().WithSongs(SongBoard.Of([Up(Aria())], slots));

        var steps = Steps(LegalPlays.Of(state, [Ditty()]));

        Assert.Equal([0, 0], steps.Select(step => step.Replaces));
        Assert.Equal([true, false], steps.Select(step => step.Sings));
    }

    [Fact]
    public void Only_her_own_songs_can_be_replaced()
    {
        var state = Singing().WithSongs(SongBoard.Of([new BoardSong("OtherSingerID", SongReader.Of(Aria())!)]));

        var steps = Steps(LegalPlays.Of(state, [Ditty()]));

        Assert.Equal([0, 0], steps.Select(step => step.Replaces));
    }

    [Fact]
    public void A_song_whose_card_is_already_up_is_not_sung_again()
    {
        var state = Singing(Up(Ditty()));

        var steps = Steps(LegalPlays.Of(state, [Ditty()]));

        var only = Assert.Single(steps);
        Assert.False(only.Sings);
    }

    [Fact]
    public void A_stunned_singer_sings_nothing()
    {
        var state = State(Row, Player(Singer, 0, 0, "Stun"), Player("AxeID", 1)).WithSongs(SongBoard.None);

        var plays = LegalPlays.Of(state, [Ditty()]);

        Assert.Empty(Assert.Single(plays).Steps);
    }

    [Fact]
    public void A_slot_is_taken_or_left_out()
    {
        var state = Singing();
        var slot = Effect("AddSong", 1, filter: ["Self"]);

        var steps = Steps(LegalPlays.Of(state, [slot]));

        Assert.Equal([1, 0], steps.Select(step => step.SlotsAdded));
        Assert.Equal([true, false], steps.Select(step => step.Sings));
    }

    // ---- auras ----

    [Fact]
    public void An_aura_reaches_the_allies_it_names_within_its_range_and_not_the_one_who_plays_it()
    {
        // Echoing Aria's bottom: Shield 2, range 3, on every ally in range (Filter: Self is only where it is played from).
        var state = State(Row, Player(Singer, 0), Player("AxeID", 2), Player("BowID", 5));
        var aura = Effect("Shield", 2, range: 3, targets: -1, filter: ["Self"], rawYaml: "ActiveBonus:\n    Duration: Round\n    IsAura: True\n    AuraFilter: [Ally]\n");

        var plays = LegalPlays.Of(state, [aura]);

        var shielded = plays.Select(play => string.Join(",", play.Steps.OfType<TargetStep>().Single().Targets)).Order();
        Assert.Equal(["", "1"], shielded);
    }

    [Fact]
    public void An_aura_that_names_self_and_ally_reaches_the_one_who_plays_it_too()
    {
        var state = State(Row, Player(Singer, 0), Player("AxeID", 1));
        var aura = Effect("Shield", 1, range: 1, targets: -1, filter: ["Self"], rawYaml: "ActiveBonus:\n    Duration: Round\n    IsAura: True\n    AuraFilter: [Self, Ally]\n");

        var plays = LegalPlays.Of(state, [aura]);

        Assert.Contains(plays, play => play.Steps.OfType<TargetStep>().Single().Targets.SequenceEqual([0, 1]));
    }

    [Fact]
    public void A_shield_that_is_not_an_aura_is_aimed_by_its_own_filter()
    {
        var state = State(Row, Player(Singer, 0), Player("AxeID", 1));

        var plays = LegalPlays.Of(state, [Effect("Shield", 1, range: 1, filter: ["Self"])]);

        Assert.Contains(plays, play => play.Steps.OfType<TargetStep>().Single().Targets.SequenceEqual([0]));
        Assert.DoesNotContain(plays, play => play.Steps.OfType<TargetStep>().Single().Targets.Contains(1));
    }

    // ---- values ----

    [Fact]
    public void A_play_that_sings_says_which_song_and_which_it_replaced()
    {
        var state = Singing(Up(Aria()));
        var half = ImmutableArray.Create(Ditty());
        var sings = LegalPlays.Of(state, half).Single(play => play.Steps.OfType<SongStep>().Single().Sings);

        var value = PlayValues.Of(state, half, sings, []);

        Assert.Equal(DittyCard, value.Sung!.CardId);
        Assert.Equal(AriaCard, value.Replaced);
        Assert.True(value.ChangesSongs);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_song_left_out_changes_nothing()
    {
        var state = Singing();
        var half = ImmutableArray.Create(Ditty());
        var leaves = LegalPlays.Of(state, half).Last();

        var value = PlayValues.Of(state, half, leaves, []);

        Assert.Null(value.Sung);
        Assert.False(value.ChangesSongs);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_song_that_is_not_priced_is_listed_as_a_song()
    {
        var state = Singing();
        var half = ImmutableArray.Create(PowerBallad());
        var sings = LegalPlays.Of(state, half).First();

        var value = PlayValues.Of(state, half, sings, []);

        Assert.Equal(["Song"], value.Unpriced);
        Assert.Equal(348, value.Sung!.CardId);
    }

    [Fact]
    public void A_slot_taken_is_listed_as_a_song_slot_and_counted()
    {
        var state = Singing();
        var half = ImmutableArray.Create(Effect("AddSong", 1, filter: ["Self"]));
        var takes = LegalPlays.Of(state, half).First();

        var value = PlayValues.Of(state, half, takes, []);

        Assert.Equal(["Song slot"], value.Unpriced);
        Assert.Equal(1, value.SlotsAdded);
    }

    // ---- the board ----

    [Fact]
    public void A_board_after_a_song_has_it_up_and_the_one_replaced_gone_and_remembers_how_it_started()
    {
        var board = SongBoard.Of([Up(Aria())]);

        var next = board.Sung(Singer, SongReader.Of(Ditty())!, AriaCard);

        Assert.Equal([DittyCard], next.Up.Select(song => song.Song.CardId));
        Assert.Equal([AriaCard], next.Started.Select(song => song.Song.CardId));
        Assert.Equal([AriaCard], board.Up.Select(song => song.Song.CardId));
    }

    [Fact]
    public void A_state_keeps_its_songs_when_it_moves_and_when_it_takes_the_next_board()
    {
        var state = Singing(Up(Aria()));

        var moved = state.MovedTo(state.ActorHex + 1);
        var next = HypotheticalBoard.Next(state, new PlayValue([], [], [], state.ActorHex, []));

        Assert.Equal([AriaCard], moved.Songs.Up.Select(song => song.Song.CardId));
        Assert.Equal([AriaCard], next.Songs.Up.Select(song => song.Song.CardId));
    }

    [Fact]
    public void A_state_after_a_sung_song_has_the_song_up_and_the_slot_given()
    {
        var state = Singing();
        var sings = new PlayValue([], [], [], state.ActorHex, []) { Sung = SongReader.Of(Ditty())!, SlotsAdded = 1 };

        var next = HypotheticalBoard.Next(state, sings);

        Assert.Equal([DittyCard], next.Songs.Up.Select(song => song.Song.CardId));
        Assert.Equal(2, next.Songs.SlotsOf(Singer));
        Assert.Empty(state.Songs.Up);
    }

    [Fact]
    public void A_dirge_has_no_card_id_collision_with_another_song()
    {
        var dirge = new BoardSong(Singer, new Song(DirgeCard, SongKind.Disadvantage, 0, 0, SongCover.Enemies));
        var board = SongBoard.Of([dirge]);

        Assert.True(board.IsUp(DirgeCard));
        Assert.False(board.IsUp(0));
        Assert.False(board.IsUp(DittyCard));
    }
}
