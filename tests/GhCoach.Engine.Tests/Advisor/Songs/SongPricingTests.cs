using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>What the songs on the board are worth against what the monsters are expected to do (docs/phase-3-plan.md §3g, "How each kind is priced").</summary>
public sealed class SongPricingTests
{
    private const string Singer = "SoothsingerID";
    private static readonly BoardMap Row = Map("......");
    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;

    private static BoardSong Ditty(int amount = 1) => new(Singer, new Song(349, SongKind.Shield, amount, 0, SongCover.Allies));

    private static BoardSong Aria(int amount = 2, int range = 2) => new(Singer, new Song(362, SongKind.Retaliate, amount, range, SongCover.Allies));

    private static BoardSong Lullaby(int amount = 1) => new(Singer, new Song(360, SongKind.Heal, amount, 0, SongCover.Allies));

    private static BoardSong Dirge() => new(Singer, new Song(364, SongKind.Disadvantage, 0, 0, SongCover.Enemies));

    private static BoardFigure Hero(string classId, int x, int health = 10, params int[] cards) =>
        Player(classId, x) with { Health = health, MaxHealth = 10, CardsPlayed = [.. cards] };

    private static BoardFigure Ooze(int x = 5, int health = 4) => Monster("OozeID", x) with { Health = health, MaxHealth = 8 };

    private static TurnState Fight(params BoardFigure[] more) =>
        State(Row, [Hero(Singer, 0, 10, 1, 2), Hero("AxeID", 1, 7, 3, 4), Hero("BowID", 2, 10), Ooze(), .. more]);

    /// <summary>A reply that says what each monster does to each class: the damage, and how many attacks from how far.</summary>
    private static MonsterReply Reply(params (string Monster, string Class, double Damage, (int Distance, double Count)[] Attacks)[] hits) =>
        new(hits.GroupBy(hit => hit.Class).ToImmutableDictionary(group => group.Key, group => group.Sum(hit => hit.Damage)))
        {
            ByMonster = hits.GroupBy(hit => hit.Monster).ToImmutableDictionary(group => group.Key, group => group.ToImmutableDictionary(hit => hit.Class, hit => hit.Damage)),
            Attacks = hits.GroupBy(hit => hit.Monster).ToImmutableDictionary(
                group => group.Key,
                group => group.ToImmutableDictionary(hit => hit.Class, hit => hit.Attacks.ToImmutableDictionary(attack => attack.Distance, attack => attack.Count))),
        };

    private static string Ooze5 => MonsterReply.KeyOf(Ooze());

    private static ImmutableDictionary<string, Casualty> MayBeDead(double chance) =>
        ImmutableDictionary<string, Casualty>.Empty.Add(Ooze5, new Casualty(Ooze(), chance, false));

    // ---- what is coming ----

    [Fact]
    public void Damage_and_attacks_count_each_monster_for_the_chance_it_is_still_there()
    {
        var state = Fight();
        var reply = Reply((Ooze5, "AxeID", 4.0, [(1, 2.0)]));

        var coming = Coming.Of(reply, state.Live, MayBeDead(0.25));

        Assert.Equal(3.0, coming.Damage["AxeID"], 9);
        Assert.Equal(1.5, coming.AttacksOn("AxeID"), 9);
    }

    [Fact]
    public void A_reply_that_does_not_name_the_monsters_is_taken_as_it_is()
    {
        var state = Fight();
        var reply = MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add("AxeID", 4.0));

        var coming = Coming.Of(reply, state.Live, MayBeDead(0.25));

        Assert.Equal(4.0, coming.Damage["AxeID"], 9);
        Assert.Equal(1.0, coming.AttacksOn("AxeID"), 9);
        Assert.Equal(1.0, coming.AttacksOn("BowID"), 9);
    }

    // ---- shields, disadvantage ----

    [Fact]
    public void A_shield_song_takes_its_amount_off_each_attack_on_the_allies_it_covers()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 4.0, [(1, 2.0)])), state.Live);

        var taken = SongPricing.Taken(coming, SongBoard.Of([Ditty(1)]), state, NoShields);

        Assert.Equal(2.0, taken, 9);
    }

    [Fact]
    public void A_song_does_not_cover_the_one_who_sings_it()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, Singer, 3.0, [(1, 1.0)])), state.Live);

        var taken = SongPricing.Taken(coming, SongBoard.Of([Ditty(1)]), state, NoShields);

        Assert.Equal(3.0, taken, 9);
    }

    [Fact]
    public void A_shield_takes_no_more_than_the_damage_there_is()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 1.0, [(1, 2.0)])), state.Live);

        var taken = SongPricing.Taken(coming, SongBoard.Of([Ditty(2)]), state, NoShields);

        Assert.Equal(0.0, taken, 9);
    }

    [Fact]
    public void A_song_shield_and_a_card_shield_add_up_on_each_attack()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 6.0, [(1, 3.0)])), state.Live);
        var cardShield = NoShields.Add("AxeID", 1);

        var taken = SongPricing.Taken(coming, SongBoard.Of([Ditty(1)]), state, cardShield);

        Assert.Equal(0.0, taken, 9); // 6 - (1 + 1) x 3
        Assert.Equal(3.0, SongPricing.Taken(coming, SongBoard.None, state, cardShield), 9); // 6 - 1 x 3
    }

    [Fact]
    public void Two_shield_songs_add_up()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 8.0, [(1, 2.0)])), state.Live);
        var second = new BoardSong(Singer, new Song(350, SongKind.Shield, 1, 0, SongCover.Allies));

        var taken = SongPricing.Taken(coming, SongBoard.Of([Ditty(1), second]), state, NoShields);

        Assert.Equal(4.0, taken, 9);
    }

    [Fact]
    public void A_reply_without_attack_counts_counts_one_attack_a_class_which_is_the_old_rule()
    {
        var state = Fight();
        var coming = Coming.Of(MonsterReply.Total(NoShields.Add("AxeID", 4.0)), state.Live);

        var taken = SongPricing.Taken(coming, SongBoard.None, state, NoShields.Add("AxeID", 3));

        Assert.Equal(1.0, taken, 9);
    }

    [Fact]
    public void With_the_enemies_disoriented_each_class_takes_the_share_of_the_damage_the_ratio_says()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 4.0, [(1, 2.0)])), state.Live);
        var ratios = ImmutableDictionary<string, double>.Empty.Add("AxeID", 0.5);

        var taken = SongPricing.Taken(coming, SongBoard.Of([Dirge()], ratios: () => ratios), state, NoShields);

        Assert.Equal(2.0, taken, 9);
    }

    [Fact]
    public void The_ratios_are_not_worked_out_for_a_board_with_no_disadvantage_song()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 4.0, [(1, 2.0)])), state.Live);
        var asked = false;
        var songs = SongBoard.Of([Ditty(0)], ratios: () =>
        {
            asked = true;
            return ImmutableDictionary<string, double>.Empty;
        });

        SongPricing.Taken(coming, songs, state, NoShields);

        Assert.False(asked);
    }

    // ---- retaliate ----

    [Fact]
    public void Retaliate_answers_each_attack_made_from_within_its_range()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 6.0, [(1, 2.0), (3, 1.0)])), state.Live);

        var dealt = SongPricing.Retaliated(coming, SongBoard.Of([Aria(2, range: 2)]), state);

        Assert.Equal(4.0, dealt, 9); // two attacks from 1 hex, the one from 3 hexes is out of range
    }

    [Fact]
    public void Retaliate_cannot_take_more_than_the_monster_has_left()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 9.0, [(1, 3.0)])), state.Live);

        var dealt = SongPricing.Retaliated(coming, SongBoard.Of([Aria(2, range: 2)]), state);

        Assert.Equal(4.0, dealt, 9); // 6 retaliated, the ooze has 4
    }

    [Fact]
    public void Retaliate_counts_a_monster_for_the_chance_it_is_alive_and_not_the_attacks_on_the_one_who_sings()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 2.0, [(1, 1.0)]), (Ooze5, Singer, 2.0, [(1, 5.0)])), state.Live, MayBeDead(0.5));

        var dealt = SongPricing.Retaliated(coming, SongBoard.Of([Aria(2, range: 2)]), state);

        Assert.Equal(1.0, dealt, 9); // one attack on Axe x 2, weighed by 0.5; the singer's own are not covered
    }

    // ---- heal ----

    [Fact]
    public void A_heal_song_heals_the_allies_whose_turn_is_to_come_by_what_they_are_missing()
    {
        var state = Fight(); // Axe has cards to play and is missing 3; Bow has none left and is full

        var healed = SongPricing.Healed(SongBoard.Of([Lullaby(2)]), state);

        Assert.Equal(2.0, healed, 9);
    }

    [Fact]
    public void A_heal_song_heals_no_more_than_is_missing()
    {
        var state = Fight();

        var healed = SongPricing.Healed(SongBoard.Of([Lullaby(5)]), state);

        Assert.Equal(3.0, healed, 9);
    }

    [Fact]
    public void An_ally_who_has_acted_is_not_healed_by_a_song_that_heals_at_the_start_of_a_turn()
    {
        var state = State(Row, Hero(Singer, 0, 10, 1, 2), Hero("AxeID", 1, 7), Ooze());

        Assert.Equal(0.0, SongPricing.Healed(SongBoard.Of([Lullaby(2)]), state), 9);
    }

    [Fact]
    public void In_the_card_selection_phase_every_ally_has_a_turn_to_come_but_the_singer_herself()
    {
        var figures = new[] { Hero(Singer, 0, 5), Hero("AxeID", 1, 7), Hero("BowID", 2, 9), Ooze() };
        var state = TurnState.For(Row, new LiveBoard(1, ScenarioSegmenter.CardSelection, [.. figures]), 0);

        var healed = SongPricing.Healed(SongBoard.Of([Lullaby(2)]), state);

        Assert.Equal(3.0, healed, 9); // Axe 2 and Bow 1; she is not covered by her own song and her next turn is not this round's
    }

    [Fact]
    public void A_summon_takes_its_turn_with_its_owner()
    {
        var owners = new Dictionary<string, string> { ["BearID"] = "AxeID" };
        var bear = Summon("BearID", 3) with { Health = 4, MaxHealth = 10 };
        var withCards = State(Row, Hero(Singer, 0, 10, 1, 2), Hero("AxeID", 1, 10, 3, 4), bear, Ooze());
        var acted = State(Row, Hero(Singer, 0, 10, 1, 2), Hero("AxeID", 1, 10), bear, Ooze());
        var songs = SongBoard.Of([Lullaby(2)], summonOwners: owners);

        Assert.Equal(2.0, SongPricing.Healed(songs, withCards), 9);
        Assert.Equal(0.0, SongPricing.Healed(songs, acted), 9);
    }

    [Fact]
    public void The_songs_a_question_started_with_can_be_priced_apart_from_the_ones_it_ends_with()
    {
        var state = Fight();
        var coming = Coming.Of(Reply((Ooze5, "AxeID", 4.0, [(1, 2.0)])), state.Live);
        var board = SongBoard.Of([Aria()]).Sung(Singer, new Song(349, SongKind.Shield, 1, 0, SongCover.Allies), 362);

        Assert.Equal(0.0, SongPricing.Retaliated(coming, board, state), 9);
        Assert.Equal(4.0, SongPricing.Retaliated(coming, board.AtStart(), state), 9);
    }
}
