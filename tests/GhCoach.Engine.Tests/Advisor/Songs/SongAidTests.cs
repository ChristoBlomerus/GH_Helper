using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>The songs that add to the allies' attacks, and the one that curses each turn (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class SongAidTests
{
    private const string Singer = "SoothsingerID";

    private static readonly BoardMap Row = Map("..........");

    private static BoardFigure Hero(string classId, int x, params int[] cards) =>
        Player(classId, x) with { Health = 10, MaxHealth = 10, CardsPlayed = [.. cards] };

    private static BoardFigure Ooze(int x, int health) => Monster("OozeID", x) with { Health = health, MaxHealth = 9 };

    private static BoardSong Ballad() => new(Singer, new Song(348, SongKind.AttackBonus, 1, 0, SongCover.Allies) { OncePerTurn = true });

    private static BoardSong Performance() => new(Singer, new Song(374, SongKind.AttackBonus, 1, 0, SongCover.Allies));

    private static BoardSong Wounding() => new(Singer, new Song(357, SongKind.Wounding, 0, 0, SongCover.Allies));

    private static BoardSong Serenade() => new(Singer, new Song(370, SongKind.Cursing, 0, 0, SongCover.Self));

    /// <summary>The singer, an ally still to act who attacks twice a turn, one who has had its turn, and two Oozes.</summary>
    private static TurnState Start() =>
        State(Row, Hero(Singer, 0, 1, 2), Hero("AxeID", 1, 3, 4), Hero("BowID", 2), Ooze(7, 9), Ooze(8, 1))
            .WithAttacks(figure => new AttackProfile(3, 3, 4) { PerTurn = figure.ClassId == Singer ? 1 : 2 });

    private static Coming Nothing() => Coming.Of(MonsterReply.Total(ImmutableDictionary<string, double>.Empty), Start().Live);

    private static double Aided(BoardSong song, bool nextRound = false, TurnState? state = null) =>
        SongPricing.Aided(Nothing(), SongBoard.Of([song]), state ?? Start(), nextRound);

    [Fact]
    public void An_attack_bonus_counts_each_attack_of_the_allies_still_to_act()
    {
        Assert.Equal(2.0, Aided(Performance()), precision: 9);
    }

    [Fact]
    public void A_bonus_that_comes_once_a_turn_counts_one_attack_of_each()
    {
        Assert.Equal(1.0, Aided(Ballad()), precision: 9);
    }

    [Fact]
    public void Next_round_every_ally_is_counted_and_never_the_singer()
    {
        Assert.Equal(4.0, Aided(Performance(), nextRound: true), precision: 9);
    }

    [Fact]
    public void A_wounding_song_wounds_one_enemy_for_each_attack_never_more_than_it_has()
    {
        // Two attacks this round: the Ooze with 9 and the one with 1, for min(health, the ticks priced) each.
        Assert.Equal(Math.Min(9, Wounds.TicksPriced(false)) + 1.0, Aided(Wounding()), precision: 9);
    }

    [Fact]
    public void A_wounding_song_wounds_no_enemy_twice()
    {
        // Both Oozes are wounded this round already, so next round adds nothing.
        Assert.Equal(0.0, Aided(Wounding(), nextRound: true), precision: 9);
    }

    [Fact]
    public void A_curse_each_turn_is_worth_nothing_this_round_and_one_curse_next_round()
    {
        var state = Start().WithConditionRules(ConditionRules.None);
        var coming = Coming.Of(MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add("AxeID", 30)), state.Live);
        var songs = SongBoard.Of([Serenade()]);

        Assert.Equal(0.0, SongPricing.Aided(coming, songs, state, nextRound: false), precision: 9);
        Assert.True(SongPricing.Aided(coming, songs, state, nextRound: true) > 0);
    }
}
