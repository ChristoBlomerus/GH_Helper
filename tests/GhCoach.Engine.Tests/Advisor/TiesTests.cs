using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Ties go to the play that keeps more (docs/phase-3-plan.md §3i, Step 1): fewer lost cards, then not replacing a song, then, between
/// pairs, the lower initiative. In an empty room every play is worth nothing, so the ties decide everything.
/// </summary>
public sealed class TiesTests
{
    private static readonly BoardMap Row = Map("..........");

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom, CardPile topPile = CardPile.Discard, CardPile bottomPile = CardPile.Discard) =>
        new(id, "KnightID", "$card$", "1", 10 * id, topPile, bottomPile, top, bottom);

    private static BoardFigure Knight(int x = 0) => Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    // Both cards' own halves go to the lost pile; the default actions lose nothing.
    private static readonly AbilityCard Lost1 = Card(1, Half("Move", 4), Half("Move", 4), CardPile.Lost, CardPile.Lost);
    private static readonly AbilityCard Lost2 = Card(2, Half("Move", 4), Half("Move", 4), CardPile.Lost, CardPile.Lost);

    [Fact]
    public void In_an_empty_room_the_turn_that_loses_no_card_comes_first()
    {
        var state = State(Row, Knight());

        var turns = TurnSearch.Rank(state, Lost1, Lost2, [], Nothing);

        Assert.Equal(0, turns[0].CardsLost);
        Assert.Equal(0.0, turns[0].Score, 9);
    }

    [Fact]
    public void The_greedy_baseline_also_keeps_the_cards_on_a_tie()
    {
        var state = State(Row, Knight());

        var turns = GreedyTurn.Rank(state, Lost1, Lost2, [], Nothing);

        Assert.Equal(0, turns[0].CardsLost);
    }

    [Fact]
    public void The_one_half_left_of_a_turn_keeps_its_card_on_a_tie()
    {
        var state = State(Row, Knight());

        var turns = GreedyTurn.RankHalf(state, Lost1, HalfSlot.Bottom, [], Nothing);

        Assert.True(turns[0].Halves[0].IsDefault);
    }

    [Fact]
    public void Between_pairs_that_score_the_same_the_one_that_loses_no_card_comes_before_the_quicker_one()
    {
        var state = State(Row, Knight(0), Monster("OozeID", 1) with { Health = 20, MaxHealth = 20 });
        // Both attacks of 3 beat the default 2; the quick card loses itself for it, the slow one does not.
        var quickLost = Card(1, Half("Attack", 3), Half("Move", 1), topPile: CardPile.Lost);
        var slowKept = Card(2, Half("Attack", 3), Half("Move", 1));
        var filler = Card(3, Half("Move", 1), Half("Move", 1));

        var ranked = CardSelection.RankWithin(state, [quickLost, slowKept, filler], [], Nothing, TimeSpan.MaxValue, workers: 1);

        var pairs = ranked.Pairs.Select(pair => (pair.First.Id, pair.Second.Id)).ToList();
        Assert.True(pairs.IndexOf((2, 3)) < pairs.IndexOf((1, 3)), $"Ranked {string.Join(", ", pairs)}");
        Assert.Equal(ranked.Pairs[pairs.IndexOf((2, 3))].Score, ranked.Pairs[pairs.IndexOf((1, 3))].Score, 9);
    }

    [Fact]
    public void A_tie_never_takes_the_place_of_a_song()
    {
        var aria = Effect(
            "Retaliate",
            2,
            filter: ["Self"],
            rawYaml: "RetaliateRange: 2\nActiveBonus:\n    Duration: Persistent\n    OverrideAsSong: True\n    Filter: Ally\n") with { CardId = 362 };
        var state = State(Row, Player("SoothsingerID", 0), Player("AxeID", 1)).WithSongs(SongBoard.Of([new BoardSong("SoothsingerID", SongReader.Of(aria)!)]));
        var ditty = new CardHalf(
            [
                new Ability(
                    "TPlaySong",
                    "Shield",
                    1,
                    YamlReader.Parse("Shield: 1\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    OverrideAsSong: True\n    Filter: Ally\n").Root),
            ],
            0,
            [],
            YMapping.Empty);
        var song = Card(349, ditty, Half("Move", 2), topPile: CardPile.Discard);
        var other = Card(350, Half("Move", 2), Half("Move", 2));

        var turns = TurnSearch.Rank(state, song, other, [], Nothing);

        Assert.Equal(0, turns[0].SongsReplaced);
    }
}
