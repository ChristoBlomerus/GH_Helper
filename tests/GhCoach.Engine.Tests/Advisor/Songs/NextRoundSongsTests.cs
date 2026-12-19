using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.Songs.SongCards;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>
/// What a song is worth the round after this one (docs/phase-3-plan.md §3g, Step 2): next round's reply is made once on the board as it
/// stands, and a song the turn sings, or the one it replaces, or a slot it takes, is priced against it with every monster acting.
/// </summary>
public sealed class NextRoundSongsTests
{
    private const int FillerId = 2;
    private const int MelodyId = 366;

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static readonly AbilityCard Filler = Card(FillerId, Half("Attack", 1), Half("Move", 1));

    /// <summary>Melody and Harmony: its top gives her a second song slot.</summary>
    private static readonly AbilityCard Melody = Card(MelodyId, Half("AddSong", 1), Half("Move", 1));

    private static BoardFigure SingerAt() => BoardSketch.Player(Singer, 1) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Axe(int health = 8) => BoardSketch.Player("AxeID", 2) with { Health = health, MaxHealth = 8, CardsPlayed = [30, 31] };

    private static BoardFigure Bow(int health = 8) => BoardSketch.Player("BowID", 3) with { Health = health, MaxHealth = 8 };

    private static BoardFigure Ooze() => BoardSketch.Monster("OozeID", 0) with { Health = 9, MaxHealth = 9 };

    private static readonly string OozeKey = MonsterReply.KeyOf(Ooze());

    private static BoardSong Up(AbilityCard card) => new(Singer, SongReader.Of(card)!);

    /// <summary>
    /// The singer's board with Axe and Bow behind her and the ooze next to her: the songs up, her song slots, and the songs in her hand,
    /// with next round's reply as given. No reply for next round when it is null, which is every question before Step 2.
    /// </summary>
    private static TurnState Board(
        Func<LiveBoard, MonsterReply>? next,
        BoardSong[]? up = null,
        AbilityCard[]? hand = null,
        int slots = 1,
        BoardFigure? axe = null,
        BoardFigure? bow = null,
        BoardFigure? ooze = null)
    {
        var songs = SongBoard.Of(up ?? [], new Dictionary<string, int> { [Singer] = slots });
        var state = BoardSketch.State(Row, SingerAt(), axe ?? Axe(), bow ?? Bow(), ooze ?? Ooze()).WithSongs(songs);
        return next is null
            ? state
            : state.WithAhead(new RoundAhead(next, state.Live, [.. (hand ?? []).Select(card => SongReader.Of(card)!)]));
    }

    /// <summary>The ooze makes <paramref name="attacks"/> attacks on each ally, from <paramref name="distance"/> hexes, for <paramref name="damage"/> in all.</summary>
    private static MonsterReply Attacked(double damage, double attacks, int distance) =>
        new(ImmutableDictionary<string, double>.Empty.Add("AxeID", damage).Add("BowID", damage))
        {
            ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty
                .Add(OozeKey, ImmutableDictionary<string, double>.Empty.Add("AxeID", damage).Add("BowID", damage)),
            Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty
                .Add(OozeKey, ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty
                    .Add("AxeID", ImmutableDictionary<int, double>.Empty.Add(distance, attacks))
                    .Add("BowID", ImmutableDictionary<int, double>.Empty.Add(distance, attacks))),
        };

    /// <summary>Each ally takes 4 over two attacks from next to it, next round.</summary>
    private static MonsterReply EachAllyAttackedTwice(LiveBoard board) => Attacked(4.0, 2.0, 1);

    /// <summary>The same, but with every enemy muddled the damage is half.</summary>
    private static MonsterReply MuddledHalvesIt(LiveBoard board) =>
        Attacked(board.Figures.Any(figure => figure.Role == FigureRole.Monster && figure.Has("Muddle")) ? 2.0 : 4.0, 2.0, 1);

    private static MonsterReply Nothing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static SongStep? SongOf(TurnOption turn, int card) =>
        turn.Halves.Where(half => half.CardId == card && !half.IsDefault).SelectMany(half => half.Play.Steps).OfType<SongStep>().FirstOrDefault();

    private static bool Sings(TurnOption turn, int card) => SongOf(turn, card)?.Sings ?? false;

    private static bool PlaysTopOf(TurnOption turn, int card) =>
        turn.Halves.Any(half => half.CardId == card && half.Slot == HalfSlot.Top && !half.IsDefault);

    private static bool PlaysBottomOf(TurnOption turn, int card) =>
        turn.Halves.Any(half => half.CardId == card && half.Slot == HalfSlot.Bottom && !half.IsDefault);

    // ---- singing ----

    [Fact]
    public void A_shield_song_sung_takes_its_amount_off_every_attack_of_next_round()
    {
        var best = GreedyTurn.Rank(Board(EachAllyAttackedTwice), Ditty, Filler, [], Nothing)[0];

        Assert.True(Sings(best, DittyId));
        Assert.Equal(4.0, best.NextRound, 9); // 4 and 4 to take; with 1 off each of two attacks it is 2 and 2
    }

    [Fact]
    public void A_song_that_replaces_another_takes_the_one_it_replaces_away_from_next_round()
    {
        var best = GreedyTurn.Rank(Board(_ => Attacked(4.0, 1.0, 1), [Up(Aria)]), Wall, Filler, [], Nothing)[0];

        var step = SongOf(best, DittyId)!;
        Assert.True(step.Sings);
        Assert.Equal(AriaId, step.Replaces);
        Assert.Equal(4.0, best.NextRound, 9); // the shield takes the 8 off; Echoing Aria would have dealt 2 on each of the two attacks
    }

    [Fact]
    public void A_song_that_would_replace_a_better_one_next_round_is_left_out()
    {
        // Four attacks from next to the allies: Echoing Aria answers each with 2 (8, which is all the ooze has); Defensive Ditty takes 1 off each (4).
        var options = GreedyTurn.Rank(Board(EachAllyAttackedTwice, [Up(Aria)]), Ditty, Filler, [], Nothing);

        var turn = options.First(option => PlaysTopOf(option, DittyId));
        Assert.NotNull(SongOf(turn, DittyId));
        Assert.False(Sings(turn, DittyId));
        Assert.Equal(0.0, turn.NextRound, 9);
    }

    [Fact]
    public void A_heal_song_heals_every_ally_missing_health_next_round_whether_or_not_it_has_a_turn_left_this_one()
    {
        var lullaby = Card(LullabyId, HealSong(3), Half("Move", 1));

        var best = GreedyTurn.Rank(Board(Nothing, axe: Axe(5), bow: Bow(6)), lullaby, Filler, [], Nothing)[0];

        Assert.True(Sings(best, LullabyId));
        Assert.Equal(3.0, best.Healing, 9); // this round only Axe has cards left to play
        Assert.Equal(5.0, best.NextRound, 9); // next round Axe is missing 3 and Bow 2, and both have a turn
    }

    [Fact]
    public void A_disadvantage_song_takes_its_share_off_next_rounds_damage()
    {
        var dirge = Card(DirgeId, DisadvantageSong(), Half("Move", 1));

        var best = GreedyTurn.Rank(Board(MuddledHalvesIt), dirge, Filler, [], Nothing)[0];

        Assert.True(Sings(best, DirgeId));
        Assert.Equal(4.0, best.NextRound, 9); // 8 to take, 4 with every enemy muddled
    }

    [Fact]
    public void A_song_that_stays_up_untouched_adds_nothing()
    {
        var other = Card(4, Half("Attack", 1), Half("Move", 1));

        var best = GreedyTurn.Rank(Board(EachAllyAttackedTwice, [Up(Ditty)]), Filler, other, [], Nothing)[0];

        Assert.Equal(0.0, best.NextRound, 9);
    }

    // ---- the slot ----

    [Fact]
    public void Taking_the_slot_is_worth_the_lesser_of_the_worst_song_up_and_the_best_song_in_hand()
    {
        // Echoing Aria is worth 8 next round (four attacks answered with 2) and Defensive Ditty 4 (1 off each of the four).
        var state = Board(EachAllyAttackedTwice, [Up(Aria)], [Ditty]);

        var best = GreedyTurn.Rank(state, Melody, Filler, [], Nothing)[0];

        Assert.Contains(best.Halves, half => half.CardId == MelodyId && half.Play.Steps.OfType<SongStep>().Any(step => step.SlotsAdded > 0));
        Assert.Equal(4.0, best.NextRound, 9);
    }

    [Fact]
    public void The_slot_is_worth_nothing_while_she_has_a_free_one()
    {
        var state = Board(EachAllyAttackedTwice, [Up(Aria)], [Ditty], slots: 2);

        var turn = GreedyTurn.Rank(state, Melody, Filler, [], Nothing).First(option => PlaysTopOf(option, MelodyId));

        Assert.Equal(0.0, turn.NextRound, 9);
    }

    [Fact]
    public void The_slot_is_worth_nothing_with_no_song_in_hand_to_sing_into_it()
    {
        var state = Board(EachAllyAttackedTwice, [Up(Aria)], []);

        var turn = GreedyTurn.Rank(state, Melody, Filler, [], Nothing).First(option => PlaysTopOf(option, MelodyId));

        Assert.Equal(0.0, turn.NextRound, 9);
    }

    [Fact]
    public void A_song_card_played_in_the_turn_is_not_one_left_in_hand()
    {
        // Defensive Ditty is played for its bottom here, so it is gone for next round and there is nothing to sing into the slot.
        var state = Board(EachAllyAttackedTwice, [Up(Aria)], [Ditty]);

        var turn = GreedyTurn.Rank(state, Melody, Ditty, [], Nothing).First(option => PlaysTopOf(option, MelodyId) && PlaysBottomOf(option, DittyId));

        Assert.Equal(0.0, turn.NextRound, 9);
    }

    // ---- damage a song would have dealt anyway ----

    [Fact]
    public void Damage_a_retaliate_song_would_have_dealt_anyway_is_taken_off_next_round()
    {
        // Echoing Aria answers each of the ooze's four attacks with 2: 8, which is more than the 6 it has. A point of damage now is a point
        // the song no longer has to deal, so what the turn's damage adds this round it takes off the next.
        var weak = BoardSketch.Monster("OozeID", 0) with { Health = 6, MaxHealth = 9 };
        var other = Card(4, Half("Attack", 1), Half("Move", 1));
        var state = Board(EachAllyAttackedTwice, [Up(Aria)], ooze: weak);

        var turn = GreedyTurn.Rank(state, Filler, other, [], Nothing).MaxBy(option => option.Damage)!;

        Assert.True(turn.Damage > 0);
        Assert.Equal(-turn.Damage, turn.NextRound, 9);
        Assert.Equal(0.0, turn.Score, 9);
    }

    [Fact]
    public void Damage_to_a_monster_with_more_health_than_the_song_can_deal_takes_nothing_off_next_round()
    {
        // The same song and attacks, against an ooze with 20 to lose: the song has 8 to deal either way.
        var sturdy = BoardSketch.Monster("OozeID", 0) with { Health = 20, MaxHealth = 20 };
        var other = Card(4, Half("Attack", 1), Half("Move", 1));
        var state = Board(EachAllyAttackedTwice, [Up(Aria)], ooze: sturdy);

        var turn = GreedyTurn.Rank(state, Filler, other, [], Nothing).MaxBy(option => option.Damage)!;

        Assert.True(turn.Damage > 0);
        Assert.Equal(0.0, turn.NextRound, 9);
    }

    // ---- where it counts ----

    [Fact]
    public void The_score_is_the_health_traded_this_round_and_the_next()
    {
        var best = GreedyTurn.Rank(Board(EachAllyAttackedTwice), Ditty, Filler, [], Nothing)[0];

        Assert.Equal(best.Damage + best.Healing - best.Exposure + best.NextRound, best.Score, 9);
    }

    [Fact]
    public void A_turn_with_no_reply_for_next_round_prices_no_song_for_it()
    {
        var best = GreedyTurn.Rank(Board(null), Ditty, Filler, [], Nothing)[0];

        Assert.Equal(0.0, best.NextRound, 9);
    }

    [Fact]
    public void The_search_sings_it_too_and_never_does_worse_than_the_greedy_turn()
    {
        var searched = TurnSearch.Rank(Board(EachAllyAttackedTwice), Ditty, Filler, [], Nothing)[0];
        var greedy = GreedyTurn.Rank(Board(EachAllyAttackedTwice), Ditty, Filler, [], Nothing)[0];

        Assert.True(Sings(searched, DittyId));
        Assert.Equal(4.0, searched.NextRound, 9);
        Assert.True(searched.Score >= greedy.Score - 1e-9);
    }

    [Fact]
    public void The_half_left_of_a_turn_sings_it_too()
    {
        var best = GreedyTurn.RankHalf(Board(EachAllyAttackedTwice), Ditty, HalfSlot.Top, [], Nothing)[0];

        Assert.True(Sings(best, DittyId));
        Assert.Equal(4.0, best.NextRound, 9);
    }

    [Fact]
    public void A_hand_with_a_shield_song_ranks_a_pair_with_it_first_when_only_next_round_is_attacked()
    {
        var other = Card(4, Half("Attack", 1), Half("Move", 1));
        var hand = new[] { Filler, other, Ditty };

        var ranked = CardSelection.RankWithin(Board(EachAllyAttackedTwice), hand, [], Nothing, TimeSpan.MaxValue, workers: 1);

        Assert.Contains(DittyId, new[] { ranked.Pairs[0].First.Id, ranked.Pairs[0].Second.Id });
        Assert.Equal(4.0, ranked.Pairs[0].Best.NextRound, 9);
    }

    // ---- a room with no enemy (§3s) ----

    private static readonly Song SongOfSpeed = new(350, SongKind.Other, 0, 0, SongCover.Allies) { MoveBonus = 1, RangeBonus = 1 };

    /// <summary>A round of the singer worth 6, over a usual move of 3: a hex is worth 2.</summary>
    private static ProgressGoals ToTheDoor(TurnState state) =>
        new(GoalKind.Door, Singer, [.. Enumerable.Repeat(0, state.Grid.Size)], 0, 3, 6);

    private static TurnState Heading(SongBoard songs, params BoardFigure[] others)
    {
        var state = BoardSketch.State(Row, [SingerAt(), Axe(), Bow(), .. others]);
        return state.WithGoals(ToTheDoor(state)).WithSongs(songs);
    }

    [Fact]
    public void A_song_of_speed_sung_in_an_empty_room_is_worth_a_hex_for_each_allys_move_still_to_come()
    {
        // Axe has a turn this round and next; Bow has had theirs, so only next round's.
        var sung = Heading(SongBoard.None.Sung(Singer, SongOfSpeed, 0));

        Assert.Equal(3 * 2.0, Walking.Speed(sung), 9);
    }

    [Fact]
    public void A_song_of_speed_left_as_it_was_or_sung_with_an_enemy_in_view_adds_no_walking()
    {
        var up = SongBoard.Of([new BoardSong(Singer, SongOfSpeed)]);

        Assert.Equal(0.0, Walking.Speed(Heading(up)));
        Assert.Equal(0.0, Walking.Speed(Heading(SongBoard.None.Sung(Singer, SongOfSpeed, 0), Ooze())));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_song_slot_in_an_empty_room_is_worth_the_song_it_adds_against_the_enemies_last_seen(bool seen)
    {
        // Song of Speed is up for the walk and does nothing against monsters; the slot still lets her sing the shield song too.
        var room = BoardSketch.State(Row, SingerAt(), Axe(), Bow())
            .WithSongs(SongBoard.Of([new BoardSong(Singer, SongOfSpeed)], new Dictionary<string, int> { [Singer] = 1 }));
        var fought = BoardSketch.State(Row, SingerAt(), Axe(), Bow(), Ooze()).Live;
        MonsterReply Reply(LiveBoard board) =>
            board.Figures.Any(figure => figure.Role == FigureRole.Monster) ? Attacked(4.0, 2.0, 1) : Nothing(board);
        var ahead = new RoundAhead(Reply, room.Live, [SongReader.Of(Ditty)!], fought: seen ? fought : null);
        var end = room.WithAhead(ahead).WithSongs(room.Songs.WithSlots(Singer, 1));

        var worth = ahead.Worth(end, []);

        Assert.Equal(seen, worth > 0);
    }
}
