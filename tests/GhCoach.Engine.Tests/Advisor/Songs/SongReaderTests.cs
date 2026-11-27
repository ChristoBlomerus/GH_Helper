using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>
/// What a song card does, read from the export (docs/phase-3-plan.md §3g). The cards here are the real ones, cut down to the halves that
/// matter: a song is the one top half of its card, whatever type the export prints for it.
/// </summary>
public sealed class SongReaderTests
{
    private const string Header = """
        Parser: AbilityCard
        Character: SoothsingerID
        Level: 1
        Initiative: 9
        Discard: [Discard,Discard]
        """;

    private static AbilityCard Card(int id, string top, string bottom = "") =>
        AbilityCardParser.Parse(Samples.Root(
            $"{Header}\nName: $ABILITY_CARD_{id}$\nID: {id}\nData:\n    Top:\n        Abilities:\n{Indent(top)}\n    Bottom:\n        Abilities:\n{Indent(bottom == "" ? Move : bottom)}\n"));

    private const string Move = "BMove:\n    Move: 2";

    private static string Indent(string block) => string.Join('\n', block.ReplaceLineEndings("\n").Split('\n').Select(line => "            " + line));

    private static readonly AbilityCard DefensiveDitty = Card(349, """
        TPlaySong:
            Shield: 1
            Filter: Self
            ActiveBonus:
                Duration: Persistent
                OverrideAsSong: True
                Filter: Ally
            AnimOverload: PlaySongShield1
        """);

    private static readonly AbilityCard EchoingAria = Card(362, """
        TPlaySong:
            Retaliate: 2
            RetaliateRange: 2
            Filter: Self
            ActiveBonus:
                Duration: Persistent
                OverrideAsSong: True
                Filter: Ally
        """);

    private static readonly AbilityCard SoothingLullaby = Card(360, """
        TPlaySong:
            PlaySong: 1
            Filter: Self
            Song:
                Filter: Ally
                SongEffect:
                    Abilities:
                        THeal:
                            Heal: 1
                            Filter: Self
            ActiveBonus:
                Duration: Persistent
                Behaviour: StartTurnAbility
        """);

    private static readonly AbilityCard TranquilTrill = Card(372, """
        TPlaySong:
            PlaySong: 1
            Filter: Self
            Song:
                Filter: Ally
                SongEffect:
                    Abilities:
                        THeal:
                            Heal: 2
                            Filter: Self
            ActiveBonus:
                Duration: Persistent
                Behaviour: StartTurnAbility
        """);

    private static readonly AbilityCard DisorientingDirge = Card(364, """
        TPlaySong:
            PlaySong: 1
            Filter: Self
            Song:
                Filter: Enemy
                SongEffect:
                    AbilityType: Attack
                    AttackType: Attack
                    AbilityOverrides:
                        TSongAttackBuff:
                            ParentName: TSong
                            AttackHasDisadvantage: True
        """);

    private static readonly AbilityCard PowerBallad = Card(348, """
        TPlaySong:
            PlaySong: 1
            Filter: Self
            Song:
                Filter: Ally
                SongEffect:
                    AbilityType: Attack
                    AttackType: Attack
                    AbilityOverrides:
                        TSongAttackBuff:
                            ParentName: TSong
                            Strength: 1
        """);

    /// <summary>Writes <c>SongEffect</c> twice: a move bonus and a range bonus.</summary>
    private static readonly AbilityCard SongOfSpeed = Card(350, """
        TPlaySong:
            PlaySong: 1
            Filter: Self
            Song:
                Filter: Ally
                SongEffect:
                    AbilityType: Move
                    AbilityOverrides:
                        TSongAttackBuff:
                            ParentName: TSong
                            Strength: 1
                SongEffect:
                    AbilityType: Attack
                    AttackType: Ranged
                    AbilityOverrides:
                        TSongAttackBuff:
                            ParentName: TSong
                            Range: 1
        """);

    private static readonly AbilityCard PullTheStrings = Card(368, """
        TPlaySong:
            PlaySong: 1
            Filter: Self
            Song:
                Filter: Self
                SongEffect:
                    Abilities:
                        TControl:
                            ControlActor:
                                Abilities:
                                    EnemyWillDoThis:
                                        Move: 2
                            Range: 5
                            Filter: Enemy
            ActiveBonus:
                Duration: Persistent
                Behaviour: StartTurnAbility
        """);

    private static readonly AbilityCard MelodyAndHarmony = Card(366, """
        TAddSong:
            AddSong: 1
            Filter: Self
            ActiveBonusDuration: Persistent
        """);

    private static readonly AbilityCard Shield = Card(380, "TShield:\n    Shield: 2\n    Filter: Self");

    [Fact]
    public void Defensive_Ditty_is_a_shield_song_for_the_singers_allies()
    {
        var song = SongReader.Of(DefensiveDitty);

        Assert.Equal(new Song(349, SongKind.Shield, 1, 0, SongCover.Allies), song);
    }

    [Fact]
    public void Echoing_Aria_is_a_retaliate_song_that_reaches_as_far_as_it_says()
    {
        var song = SongReader.Of(EchoingAria);

        Assert.Equal(new Song(362, SongKind.Retaliate, 2, 2, SongCover.Allies), song);
    }

    [Fact]
    public void A_song_that_heals_at_the_start_of_each_turn_is_a_heal_song_with_the_amount_it_heals()
    {
        Assert.Equal(new Song(360, SongKind.Heal, 1, 0, SongCover.Allies), SongReader.Of(SoothingLullaby));
        Assert.Equal(new Song(372, SongKind.Heal, 2, 0, SongCover.Allies), SongReader.Of(TranquilTrill));
    }

    [Fact]
    public void A_song_that_gives_the_enemies_disadvantage_covers_the_enemies()
    {
        var song = SongReader.Of(DisorientingDirge);

        Assert.Equal(new Song(364, SongKind.Disadvantage, 0, 0, SongCover.Enemies), song);
    }

    [Fact]
    public void The_songs_that_add_to_an_attack_or_a_move_are_songs_that_are_not_priced()
    {
        var ballad = SongReader.Of(PowerBallad);
        var speed = SongReader.Of(SongOfSpeed);

        Assert.Equal(new Song(348, SongKind.Other, 0, 0, SongCover.Allies), ballad);
        Assert.Equal(new Song(350, SongKind.Other, 0, 0, SongCover.Allies) { MoveBonus = 1, RangeBonus = 1 }, speed);
        Assert.False(ballad!.IsPriced);
        Assert.False(speed!.IsPriced);
    }

    [Fact]
    public void A_song_that_gives_an_extra_move_before_an_attack_adds_nothing_to_moves()
    {
        var measure = Card(367, """
            TPlaySong:
                PlaySong: 1
                Filter: Self
                Song:
                    Filter: Ally
                    SongEffect:
                        ActivationType: ActionStart
                        AbilityType: Attack
                        AttackType: Attack
                        Abilities:
                            TSongMove:
                                Move: 1
            """);

        Assert.Equal(new Song(367, SongKind.Other, 0, 0, SongCover.Allies), SongReader.Of(measure));
    }

    [Fact]
    public void A_song_on_the_singer_herself_covers_her_alone()
    {
        var song = SongReader.Of(PullTheStrings);

        Assert.Equal(new Song(368, SongKind.Other, 0, 0, SongCover.Self), song);
    }

    [Fact]
    public void A_card_with_no_song_has_none_and_a_plain_shield_is_not_one()
    {
        Assert.Null(SongReader.Of(Shield));
        Assert.False(SongReader.IsSong(Assert.Single(CardEffects.Of(Shield.Top))));
    }

    [Fact]
    public void Every_song_half_is_a_song_whatever_type_the_export_prints_for_it()
    {
        foreach (var card in new[] { DefensiveDitty, EchoingAria, SoothingLullaby, DisorientingDirge, PowerBallad })
            Assert.True(SongReader.IsSong(Assert.Single(CardEffects.Of(card.Top))), $"card {card.Id}");
    }

    [Fact]
    public void The_card_that_gives_a_second_song_slot_is_no_song_and_says_how_many_it_gives()
    {
        Assert.Null(SongReader.Of(MelodyAndHarmony));
        Assert.Equal(1, SongReader.SlotsGiven(MelodyAndHarmony));
        Assert.Equal(0, SongReader.SlotsGiven(DefensiveDitty));
    }

    [Fact]
    public void The_song_of_an_effect_carries_the_card_it_came_from()
    {
        var effect = Assert.Single(CardEffects.Of(DefensiveDitty.Top)) with { CardId = 349 };

        Assert.Equal(349, SongReader.Of(effect)!.CardId);
    }
}

/// <summary>The twelve songs of the real export, and the card that adds a slot. Skipped unless GHCOACH_EXPORT_DIR is set.</summary>
public sealed class SongReaderRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private static readonly (int Card, SongKind Kind, int Amount, int Range, SongCover Covers)[] Expected =
    [
        (348, SongKind.Other, 0, 0, SongCover.Allies),
        (349, SongKind.Shield, 1, 0, SongCover.Allies),
        (350, SongKind.Other, 0, 0, SongCover.Allies),
        (357, SongKind.Other, 0, 0, SongCover.Allies),
        (360, SongKind.Heal, 1, 0, SongCover.Allies),
        (362, SongKind.Retaliate, 2, 2, SongCover.Allies),
        (364, SongKind.Disadvantage, 0, 0, SongCover.Enemies),
        (367, SongKind.Other, 0, 0, SongCover.Allies),
        (368, SongKind.Other, 0, 0, SongCover.Self),
        (370, SongKind.Other, 0, 0, SongCover.Self),
        (372, SongKind.Heal, 2, 0, SongCover.Allies),
        (374, SongKind.Other, 0, 0, SongCover.Allies),
    ];

    [Fact]
    public void Exactly_the_twelve_soothsinger_songs_are_songs_with_the_kinds_the_plan_gives_them()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var songs = fixture.Database!.AbilityCards.Values
            .Select(card => (Card: card, Song: SongReader.Of(card)))
            .Where(pair => pair.Song is not null)
            .OrderBy(pair => pair.Card.Id)
            .Select(pair => (pair.Card.Id, pair.Song!.Kind, pair.Song.Amount, pair.Song.Range, pair.Song.Covers))
            .ToList();

        Assert.Equal(Expected, songs);
    }

    [Fact]
    public void Only_Song_of_Speed_adds_to_moves_and_ranged_attacks()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var givers = fixture.Database!.AbilityCards.Values
            .Select(card => (card.Id, Song: SongReader.Of(card)))
            .Where(pair => pair.Song is { } song && (song.MoveBonus != 0 || song.RangeBonus != 0))
            .Select(pair => (pair.Id, pair.Song!.MoveBonus, pair.Song.RangeBonus))
            .OrderBy(found => found.Id)
            .ToList();

        Assert.Equal([(350, 1, 1)], givers);
    }

    [Fact]
    public void One_card_adds_a_song_slot_and_it_is_melody_and_harmony()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var givers = fixture.Database!.AbilityCards.Values.Where(card => SongReader.SlotsGiven(card) > 0).Select(card => (card.Id, SongReader.SlotsGiven(card))).ToList();

        Assert.Equal([(366, 1)], givers);
    }
}
