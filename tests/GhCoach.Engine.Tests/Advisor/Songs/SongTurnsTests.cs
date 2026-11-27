using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.Songs.SongCards;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>Turns that sing: whether the search sings, what it gives up to, and what a shield is worth once it counts per attack (docs/phase-3-plan.md §3g).</summary>
public sealed class SongTurnsTests
{
    private const int FillerId = 2;

    private static readonly BoardMap Row = BoardSketch.Map("........");

    // The ooze stands next to her; the two allies stand behind her.
    private static BoardFigure SingerAt(int x = 1) => BoardSketch.Player(Singer, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Axe(int health = 8) => BoardSketch.Player("AxeID", 2) with { Health = health, MaxHealth = 8, CardsPlayed = [30, 31] };

    private static BoardFigure Bow() => BoardSketch.Player("BowID", 3) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze() => BoardSketch.Monster("OozeID", 0) with { Health = 9, MaxHealth = 9 };

    private static readonly string OozeKey = MonsterReply.KeyOf(Ooze());

    private static TurnState Fight(params BoardSong[] up) =>
        BoardSketch.State(Row, SingerAt(), Axe(), Bow(), Ooze()).WithSongs(SongBoard.Of(up));

    private static readonly AbilityCard Filler = Card(FillerId, Half("Attack", 1), Half("Move", 1));

    private static BoardSong Up(AbilityCard card) => new(Singer, SongReader.Of(card)!);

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

    /// <summary>Each ally takes 4 over two attacks, from next to it.</summary>
    private static MonsterReply TwoAlliesAttacked(LiveBoard board) => Attacked(4.0, 2.0, 1);

    private static MonsterReply Nothing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static SongStep? SongOf(TurnOption turn, int card) =>
        turn.Halves.Where(half => half.CardId == card && !half.IsDefault).SelectMany(half => half.Play.Steps).OfType<SongStep>().FirstOrDefault();

    private static bool Sings(TurnOption turn, int card) => SongOf(turn, card)?.Sings ?? false;

    // ---- singing ----

    [Fact]
    public void A_turn_that_sings_a_shield_song_beats_the_default_attack_when_two_allies_are_attacked()
    {
        var best = GreedyTurn.Rank(Fight(), Ditty, Filler, [], TwoAlliesAttacked)[0];

        Assert.True(Sings(best, DittyId));
        Assert.Equal(4.0, best.Exposure, 9); // Axe and Bow each take 4 less 1 x 2 attacks
        Assert.Equal(-4.0, best.Score, 9);
    }

    [Fact]
    public void The_search_sings_it_too_and_never_does_worse_than_the_greedy_turn()
    {
        var searched = TurnSearch.Rank(Fight(), Ditty, Filler, [], TwoAlliesAttacked)[0];
        var greedy = GreedyTurn.Rank(Fight(), Ditty, Filler, [], TwoAlliesAttacked)[0];

        Assert.True(Sings(searched, DittyId));
        Assert.True(searched.Score >= greedy.Score - 1e-9);
    }

    [Fact]
    public void A_song_with_nothing_to_shield_does_not_stop_the_turn_attacking()
    {
        var best = GreedyTurn.Rank(Fight(), Ditty, Filler, [], Nothing)[0];

        Assert.False(Sings(best, DittyId));
        Assert.Equal(2.0, best.Damage, 9);
    }

    [Fact]
    public void Singing_a_song_that_would_replace_a_better_one_loses_to_leaving_it_out()
    {
        // Echoing Aria answers four attacks from next to the allies with 2 each (8); Defensive Ditty would only take 1 off each (4).
        var best = GreedyTurn.Rank(Fight(Up(Aria)), Ditty, Filler, [], TwoAlliesAttacked)[0];

        Assert.False(Sings(best, DittyId));
    }

    [Fact]
    public void A_song_that_replaces_one_with_nothing_to_answer_is_sung_and_names_the_one_it_replaces()
    {
        // The attacks are made from 3 hexes, out of Echoing Aria's range of 2: she answers none of them.
        var best = GreedyTurn.Rank(Fight(Up(Aria)), Ditty, Filler, [], _ => Attacked(4.0, 2.0, 3))[0];

        var step = SongOf(best, DittyId)!;
        Assert.True(step.Sings);
        Assert.Equal(AriaId, step.Replaces);
        Assert.Equal(0.0, best.Damage, 9);
    }

    [Fact]
    public void The_damage_of_a_turn_counts_what_the_song_it_replaces_would_have_dealt()
    {
        // One attack on each ally from next to it: Echoing Aria answers both (4). A shield of 4 takes both attacks whole (8), so it replaces her.
        var best = GreedyTurn.Rank(Fight(Up(Aria)), Wall, Filler, [], _ => Attacked(4.0, 1.0, 1))[0];

        var step = SongOf(best, DittyId)!;
        Assert.True(step.Sings);
        Assert.Equal(AriaId, step.Replaces);
        Assert.Equal(-4.0, best.Damage, 9);
        Assert.Equal(0.0, best.Exposure, 9);
    }

    // ---- shields count per attack ----

    [Fact]
    public void Two_shields_on_one_class_add_up_on_every_attack()
    {
        var knight = BoardSketch.Player("KnightID", 1) with { Health = 8, MaxHealth = 8 };
        var state = BoardSketch.State(Row, knight, Ooze());
        var shields = new AbilityCard(11, "KnightID", "$card$", "1", 110, CardPile.Discard, CardPile.Discard, Half("Shield", 1), Half("Shield", 1));
        var more = new AbilityCard(12, "KnightID", "$card$", "1", 120, CardPile.Discard, CardPile.Discard, Half("Shield", 1), Half("Shield", 1));
        MonsterReply Three(LiveBoard board) =>
            new(ImmutableDictionary<string, double>.Empty.Add("KnightID", 6.0))
            {
                ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty.Add(OozeKey, ImmutableDictionary<string, double>.Empty.Add("KnightID", 6.0)),
                Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty
                    .Add(OozeKey, ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty.Add("KnightID", ImmutableDictionary<int, double>.Empty.Add(1, 3.0))),
            };

        var best = GreedyTurn.Rank(state, shields, more, [], Three)[0];

        Assert.Equal(0.0, best.Exposure, 9); // 6 less (1 + 1) x 3 attacks
    }

    // ---- heal, retaliate, disadvantage ----

    [Fact]
    public void A_heal_song_is_sung_for_the_health_it_gives_the_allies_who_have_a_turn_to_come()
    {
        var lullaby = Card(LullabyId, HealSong(3), Half("Move", 1));
        var state = BoardSketch.State(Row, SingerAt(), Axe(5), Bow(), Ooze()).WithSongs(SongBoard.None);

        var best = GreedyTurn.Rank(state, lullaby, Filler, [], Nothing)[0];

        Assert.True(Sings(best, LullabyId));
        Assert.Equal(3.0, best.Healing, 9); // Axe is missing 3 and has cards left; Bow is full and has none
    }

    [Fact]
    public void A_retaliate_song_is_sung_for_the_damage_it_deals_to_the_monsters_that_attack_the_allies()
    {
        var best = GreedyTurn.Rank(Fight(), Aria, Filler, [], TwoAlliesAttacked)[0];

        Assert.True(Sings(best, AriaId));
        Assert.Equal(8.0, best.Damage, 9); // four attacks from next to them, 2 each
    }

    [Fact]
    public void A_disadvantage_song_is_sung_for_the_share_of_the_damage_it_takes_off()
    {
        var dirge = Card(DirgeId, DisadvantageSong(), Half("Move", 1));
        var ratios = ImmutableDictionary<string, double>.Empty.Add("AxeID", 0.5).Add("BowID", 0.5);
        var state = BoardSketch.State(Row, SingerAt(), Axe(), Bow(), Ooze()).WithSongs(SongBoard.Of([], ratios: () => ratios));

        var best = GreedyTurn.Rank(state, dirge, Filler, [], TwoAlliesAttacked)[0];

        Assert.True(Sings(best, DirgeId));
        Assert.Equal(4.0, best.Exposure, 9);
    }

    // ---- the turns around it ----

    [Fact]
    public void A_song_taking_a_free_slot_replaces_nothing()
    {
        var slots = new Dictionary<string, int> { [Singer] = 2 };
        var state = Fight().WithSongs(SongBoard.Of([Up(Aria)], slots));

        var best = GreedyTurn.Rank(state, Ditty, Filler, [], TwoAlliesAttacked)[0];

        var step = SongOf(best, DittyId)!;
        Assert.True(step.Sings);
        Assert.Equal(0, step.Replaces);
    }

    [Fact]
    public void The_half_left_of_a_turn_sings_it_too()
    {
        var best = GreedyTurn.RankHalf(Fight(), Ditty, HalfSlot.Top, [], TwoAlliesAttacked)[0];

        Assert.True(Sings(best, DittyId));
    }

    [Fact]
    public void A_hand_with_a_shield_song_ranks_a_pair_with_it_first_when_the_allies_are_attacked()
    {
        var other = Card(4, Half("Attack", 1), Half("Move", 1));
        var hand = new[] { Filler, other, Ditty };

        var ranked = CardSelection.RankWithin(Fight(), hand, [], TwoAlliesAttacked, TimeSpan.MaxValue, workers: 1);

        Assert.Contains(DittyId, new[] { ranked.Pairs[0].First.Id, ranked.Pairs[0].Second.Id });
    }
}
