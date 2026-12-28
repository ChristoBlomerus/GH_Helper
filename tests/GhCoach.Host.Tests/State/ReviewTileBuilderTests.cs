using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The Review tile: the judged moments as rows, the latest round first, and the scenario's line (docs/phase-4-plan.md §4f).</summary>
public sealed class ReviewTileBuilderTests
{
    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static ReviewSide Side(string title, double score, params PlayCard[] cards) =>
        new(title, [.. cards], cards.Length > 0 ? new PlayLead(cards[0].CardId, 30) : null, null, score);

    private static ReviewMoment Moment(int round, string classId, string kind, double advised, double? played) =>
        ReviewMoments.Judge(
            new MomentKey(round, classId, kind),
            Side("advice", advised, new PlayCard(11, "top", 1, false, false, null), new PlayCard(12, "bottom", 2, false, true, null)),
            played is { } score ? Side("played", score, new PlayCard(12, "top", 1, false, false, null)) : null,
            2,
            4);

    private static ReviewSnapshot Snapshot(int pending, params ReviewMoment[] moments) => new([.. moments], pending);

    [Fact]
    public void Without_the_rules_the_tile_says_what_stops_it_and_has_no_rows()
    {
        var tile = ReviewTileBuilder.Build(null, RulesState.Loading, Snapshot(0, Moment(1, "KnightID", ReviewKind.Choice, 2, 1)));

        Assert.Equal((RulesState.Loading.ToUnavailableWire(), 0), (tile.Availability, tile.Rows.Length));
        Assert.Null(tile.Line);
    }

    [Fact]
    public void A_review_with_nothing_judged_is_ok_with_no_line_and_the_pending_count()
    {
        var tile = ReviewTileBuilder.Build(Rules(), RulesState.Loaded, Snapshot(3));

        Assert.Equal(("ok", 3), (tile.Availability, tile.Pending));
        Assert.Empty(tile.Rows);
        Assert.Null(tile.Line);
    }

    [Fact]
    public void Rows_are_the_latest_round_first_then_the_characters_with_the_choice_before_the_turn()
    {
        var tile = ReviewTileBuilder.Build(
            Rules(),
            RulesState.Loaded,
            Snapshot(
                0,
                Moment(1, "KnightID", ReviewKind.Turn, 2, 1),
                Moment(2, "MageID", ReviewKind.Choice, 2, 1),
                Moment(1, "KnightID", ReviewKind.Choice, 2, 1),
                Moment(2, "KnightID", ReviewKind.Turn, 2, 1),
                Moment(2, "KnightID", ReviewKind.Choice, 2, 1)));

        Assert.Equal(
            [(2, "KnightID", "choice"), (2, "KnightID", "turn"), (2, "MageID", "choice"), (1, "KnightID", "choice"), (1, "KnightID", "turn")],
            tile.Rows.Select(row => (row.Round, row.ClassId, row.Kind)));
    }

    [Fact]
    public void A_row_carries_both_plays_the_gap_and_the_rank_the_advisor_gave_what_was_played()
    {
        var tile = ReviewTileBuilder.Build(Rules(), RulesState.Loaded, Snapshot(0, Moment(4, "KnightID", ReviewKind.Choice, 3.456, 1.1)));

        var row = Assert.Single(tile.Rows);
        Assert.Equal(("KnightID", "advice", 2.36, 2, 4), (row.Name, row.Verdict, row.Gap, row.Rank, row.Of));
        Assert.Equal([11, 12], row.Advised.Cards.Select(card => card.CardId));
        Assert.Equal(("bottom", true), (row.Advised.Cards[1].Slot, row.Advised.Cards[1].Loses));
        Assert.Equal(3.46, row.Advised.Score);
        Assert.Equal(new GhCoach.Host.Protocol.AdviceLead(11, 30), row.Advised.Lead);
        Assert.Equal([12], row.Played!.Cards.Select(card => card.CardId));
    }

    [Fact]
    public void A_row_carries_what_the_play_was_expected_to_do_and_what_the_character_did_to_a_tenth()
    {
        var measured = Moment(2, "KnightID", ReviewKind.Turn, 3, 2.5) with
        {
            Predicted = new ReviewFigures(5.43, 1.24, 0, 2.06),
            Actual = new ReviewFigures(7, 1, 2, 3),
        };

        var tile = ReviewTileBuilder.Build(Rules(), RulesState.Loaded, Snapshot(0, measured));

        var row = Assert.Single(tile.Rows);
        Assert.Equal(new GhCoach.Host.Protocol.ReviewResults(5.4, 1.2, 0, 2.1), row.Predicted);
        Assert.Equal(new GhCoach.Host.Protocol.ReviewResults(7, 1, 2, 3), row.Actual);
    }

    [Fact]
    public void A_row_without_figures_has_none()
    {
        var tile = ReviewTileBuilder.Build(Rules(), RulesState.Loaded, Snapshot(0, Moment(1, "KnightID", ReviewKind.Choice, 2, 1)));

        var row = Assert.Single(tile.Rows);
        Assert.Null(row.Predicted);
        Assert.Null(row.Actual);
    }

    [Fact]
    public void The_line_totals_the_figures_of_the_turns_that_have_both()
    {
        var turn = Moment(1, "KnightID", ReviewKind.Turn, 2, 2) with
        {
            Predicted = new ReviewFigures(4.04, 1, 0, 1),
            Actual = new ReviewFigures(6, 2, 0, 0),
        };

        var tile = ReviewTileBuilder.Build(Rules(), RulesState.Loaded, Snapshot(0, turn));

        Assert.Equal(new GhCoach.Host.Protocol.ReviewResults(4.0, 1, 0, 1), tile.Line!.Predicted);
        Assert.Equal(new GhCoach.Host.Protocol.ReviewResults(6, 2, 0, 0), tile.Line.Actual);
    }

    [Fact]
    public void A_play_the_advisor_never_weighed_has_no_played_side()
    {
        var tile = ReviewTileBuilder.Build(Rules(), RulesState.Loaded, Snapshot(0, Moment(1, "KnightID", ReviewKind.Choice, 2, null)));

        var row = Assert.Single(tile.Rows);
        Assert.Equal(("unweighed", 0, 0.0), (row.Verdict, row.Rank, row.Gap));
        Assert.Null(row.Played);
    }

    [Fact]
    public void The_line_counts_every_verdict_and_totals_how_far_ahead_the_advice_was()
    {
        var tile = ReviewTileBuilder.Build(
            Rules(),
            RulesState.Loaded,
            Snapshot(
                1,
                Moment(1, "KnightID", ReviewKind.Choice, 3, 3),
                Moment(2, "KnightID", ReviewKind.Choice, 3, 2),
                Moment(3, "KnightID", ReviewKind.Choice, 5, 1),
                Moment(4, "KnightID", ReviewKind.Choice, 1, 2),
                Moment(5, "KnightID", ReviewKind.Choice, 1, null)));

        Assert.Equal(new GhCoach.Host.Protocol.ReviewLine(5, 1, 2, 1, 1, 5.0, 4.0, 3), tile.Line);
        Assert.Equal(1, tile.Pending);
    }
}
