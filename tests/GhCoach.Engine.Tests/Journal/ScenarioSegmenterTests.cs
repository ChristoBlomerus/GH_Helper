using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>Splitting one game launch's journal into scenarios (docs/phase-1-plan.md §4.3), including the quirks seen in the real journals.</summary>
public sealed class ScenarioSegmenterTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static JournalEvent Start() => Line("{\"v\":1,\"kind\":\"start\"}");

    private static JournalEvent Phase(string name, int round) => Line($"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round}}}");

    private static JournalEvent Event(string type, int round) => Line($"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"{type}\",\"Round\":{round}}}}}");

    private static JournalEvent Snapshot(int round) => Line($"{{\"v\":1,\"kind\":\"snapshot\",\"phase\":\"{Select}\",\"round\":{round},\"players\":[]}}");

    private static JournalEvent Live(int round, string phase = "Action") => Line($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{phase}\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[],\"elements\":{{}}}}");

    private static (ScenarioSegmenter Segmenter, List<ScenarioSegment> Closed) Feed(params JournalEvent[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        var closed = new List<ScenarioSegment>();
        foreach (var line in lines)
        {
            if (segmenter.Add(line) is { } done)
                closed.Add(done);
        }
        return (segmenter, closed);
    }

    private static JournalEvent Map(int round, int width = 8) => Line($"{{\"v\":1,\"kind\":\"map\",\"round\":{round},\"width\":{width},\"height\":1,\"houseRules\":\"\",\"hexes\":[],\"props\":[]}}");

    private static JournalEvent Result(int round, string outcome) => Line($"{{\"v\":1,\"kind\":\"result\",\"result\":\"{outcome}\",\"round\":{round}}}");

    [Fact]
    public void A_result_line_finishes_the_scenario_and_keeps_the_outcome()
    {
        var (segmenter, _) = Feed(Start(), Phase(Select, 1), Live(4), Result(4, "win"));

        Assert.Equal(("win", true), (segmenter.Current!.Result, segmenter.Current.Finished));
    }

    private static JournalEvent Finished(string? scenarioResult, int round) =>
        Line("{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventActorFinishedScenario\"" + (scenarioResult is null ? "" : $",\"ScenarioResult\":\"{scenarioResult}\"") + $",\"ActorClassID\":\"AxeID\",\"Round\":{round}}}}}");

    [Theory]
    [InlineData("Win", "win")]
    [InlineData("Lose", "lose")]
    [InlineData("Resign", "resign")]
    public void The_games_own_finished_event_says_how_the_scenario_ended(string scenarioResult, string expected)
    {
        var (segmenter, _) = Feed(Start(), Phase(Select, 1), Finished(scenarioResult, 4));

        Assert.Equal((expected, true), (segmenter.Current!.Result, segmenter.Current.Finished));
    }

    [Fact]
    public void A_finished_event_without_a_known_result_finishes_the_scenario_but_gives_no_outcome()
    {
        var (segmenter, _) = Feed(Start(), Phase(Select, 1), Finished(null, 4), Finished("Maybe", 4));

        Assert.Equal((null, true), (segmenter.Current!.Result, segmenter.Current.Finished));
    }

    [Fact]
    public void The_games_event_outranks_the_plugins_result_line_whichever_comes_first()
    {
        var (eventFirst, _) = Feed(Start(), Phase(Select, 1), Finished("Win", 4), Result(4, "lose"));
        var (lineFirst, _) = Feed(Start(), Phase(Select, 1), Result(4, "lose"), Finished("Win", 4));

        Assert.Equal(("win", "win"), (eventFirst.Current!.Result, lineFirst.Current!.Result));
    }

    [Fact]
    public void A_scenario_without_a_result_line_has_no_outcome()
    {
        var (segmenter, _) = Feed(Start(), Phase(Select, 1), Live(1));

        Assert.Null(segmenter.Current!.Result);
    }

    [Fact]
    public void The_next_card_selection_after_a_result_starts_a_new_scenario()
    {
        var (segmenter, closed) = Feed(Start(), Phase(Select, 1), Result(1, "lose"), Phase(Select, 1));

        Assert.Equal("lose", Assert.Single(closed).Result);
        Assert.Null(segmenter.Current!.Result);
    }

    [Fact]
    public void Remembers_the_first_live_line_of_card_selection_in_each_round()
    {
        var (segmenter, _) = Feed(
            Start(), Live(1, "StartRoundEffects"), Live(1, Select), Event("SEventActor", 1), Live(1, Select), Live(1, "Action"),
            Event("SEventActor", 1), Live(2, "StartRoundEffects"), Live(2, Select));

        var starts = segmenter.Current!.RoundStarts;

        Assert.Equal([(1, 0, Select), (2, 2, Select)], starts.Select(s => (s.Round, s.EventCount, s.Live.Phase)));
    }

    [Fact]
    public void A_round_start_carries_the_map_line_that_was_current_then()
    {
        var first = Map(1, width: 8);
        var second = Map(2, width: 9);
        var (segmenter, _) = Feed(Start(), first, Live(1, Select), Event("SEventActor", 1), second, Live(2, Select), Live(3, Select));

        var starts = segmenter.Current!.RoundStarts;

        Assert.Equal([first, second, second], starts.Select(s => s.Map));
    }

    [Fact]
    public void A_round_start_before_any_map_line_has_no_map()
    {
        var (segmenter, _) = Feed(Start(), Live(1, Select));

        Assert.Null(Assert.Single(segmenter.Current!.RoundStarts).Map);
    }

    [Fact]
    public void A_journal_that_begins_mid_round_starts_from_its_first_live_line()
    {
        var (segmenter, _) = Feed(Start(), Live(3, "Action"), Live(3, "EndTurn"), Live(4, Select));

        Assert.Equal([(3, "Action"), (4, Select)], segmenter.Current!.RoundStarts.Select(s => (s.Round, s.Live.Phase)));
    }

    [Fact]
    public void A_segment_keeps_the_latest_map_line()
    {
        var (segmenter, _) = Feed(Start(), Phase("StartRoundEffects", 1), Map(1, width: 8), Phase(Select, 1), Map(1, width: 9));

        Assert.Equal(9, segmenter.Current!.Map!.Data.GetProperty("width").GetInt32());
    }

    [Fact]
    public void A_new_scenario_starts_without_the_old_ones_map()
    {
        var (segmenter, closed) = Feed(Start(), Phase(Select, 1), Map(1), Phase(Select, 2), Phase("StartScenarioEffects", 1));

        Assert.Single(closed);
        Assert.NotNull(closed[0].Map);
        Assert.Null(segmenter.Current!.Map);
    }

    [Fact]
    public void Has_no_segment_before_the_first_line()
    {
        Assert.Null(new ScenarioSegmenter().Current);
    }

    private static JournalEvent LiveWithActive(int round, string activeOfFirst, string activeOfSecond = "[]") =>
        Line($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":{round},\"players\":[{{\"class\":\"AxeID\",\"active\":{activeOfFirst}}},{{\"class\":\"DocID\",\"active\":{activeOfSecond}}}],\"monsters\":[],\"heroSummons\":[]}}");

    [Fact]
    public void Notes_which_cards_are_on_the_board_each_time_that_changes_and_how_many_events_had_happened()
    {
        var (segmenter, _) = Feed(
            Start(),
            Event("SEventRound", 1),
            LiveWithActive(1, "[]"),
            Event("SEventAbilityTargeting", 1),
            LiveWithActive(1, "[360]"),
            LiveWithActive(1, "[360]"), // unchanged: not noted again
            Event("SEventActorHealed", 1),
            LiveWithActive(2, "[360]", "[441, 7]"));

        // Nothing on the board is the starting state, so the first empty line adds nothing.
        var board = segmenter.Current!.ActiveCards;
        Assert.Equal([(2, 1), (3, 3)], board.Select(stamp => (stamp.EventCount, stamp.Cards.Count)));
        Assert.Contains(360, board[0].Cards);
        Assert.True(board[1].Cards.SetEquals([360, 441, 7]));
    }

    [Fact]
    public void A_card_leaving_the_board_is_noted_as_an_empty_set()
    {
        var (segmenter, _) = Feed(Start(), Event("SEventRound", 1), LiveWithActive(1, "[360]"), Event("SEventRound", 2), LiveWithActive(2, "[]"));

        Assert.Equal([(1, 1), (2, 0)], segmenter.Current!.ActiveCards.Select(stamp => (stamp.EventCount, stamp.Cards.Count)));
    }

    [Fact]
    public void A_live_line_without_an_active_list_means_nothing_is_on_the_board()
    {
        var (segmenter, _) = Feed(Start(), Event("SEventRound", 1), Live(1));

        Assert.Empty(segmenter.Current!.ActiveCards);
    }

    [Fact]
    public void Keeps_one_scenario_together_and_tracks_its_round_phase_and_events()
    {
        var (segmenter, closed) = Feed(Start(), Phase("StartScenarioEffects", 1), Phase(Select, 1), Event("SEventRound", 1), Phase("Action", 2), Event("SEventRound", 2));

        var current = segmenter.Current!;
        Assert.Empty(closed);
        Assert.Equal((1, 2, "Action"), (current.Index, current.Round, current.Phase));
        Assert.Equal(2, current.Events.Count);
        Assert.Null(current.ResumedAtRound);
        Assert.False(current.Finished);
    }

    [Fact]
    public void Marks_a_journal_that_starts_mid_scenario_as_resumed_at_that_round()
    {
        var (segmenter, _) = Feed(Start(), Event("SEventPhase", 3), Phase(Select, 3), Phase("Action", 3));

        Assert.Equal(3, segmenter.Current!.ResumedAtRound);
    }

    [Fact]
    public void Ignores_lines_that_have_no_round_yet()
    {
        var (segmenter, closed) = Feed(Start(), Phase("Autosave", -1), Phase(Select, 4), Phase("Autosave", -1), Event("SEventRound", 4));

        Assert.Empty(closed);
        Assert.Equal(4, segmenter.Current!.Round);
        Assert.Equal(4, segmenter.Current.ResumedAtRound);
    }

    [Fact]
    public void Starts_a_new_scenario_when_the_round_drops_after_the_last_one_got_going()
    {
        var (segmenter, closed) = Feed(Start(), Phase(Select, 5), Event("SEventRound", 5), Phase(Select, 6), Event("SEventRound", 1), Phase(Select, 1));

        var finished = Assert.Single(closed);
        Assert.Equal((1, 6), (finished.Index, finished.Round));
        Assert.Equal((2, 1), (segmenter.Current!.Index, segmenter.Current.Round));
        Assert.Single(segmenter.Current.Events); // the line that revealed the drop belongs to the new scenario
    }

    [Fact]
    public void Does_not_split_on_a_round_drop_before_the_scenario_has_reached_card_selection()
    {
        var (segmenter, closed) = Feed(Start(), Event("SEventPhase", 6), Event("SEventPhase", 1), Event("SEventPhase", 1));

        Assert.Empty(closed);
        Assert.Equal(1, segmenter.Current!.Index);
    }

    [Fact]
    public void Splits_the_real_pattern_once_a_finished_scenario_is_followed_by_a_restart_at_round_one()
    {
        // Seen in a real journal: round 6 at card selection, four finish events, then round 1 events, and three phase lines later StartScenarioEffects.
        var (segmenter, closed) = Feed(
            Start(),
            Event("SEventPhase", 6),
            Phase(Select, 6),
            Event("SEventActorFinishedScenario", 6),
            Event("SEventActorFinishedScenario", 6),
            Event("SEventPhase", 1),
            Phase("PlayerExhausted", 1),
            Phase("StartRoundEffects", 1),
            Phase("StartScenarioEffects", 1),
            Phase("Autosave", 1));

        var first = Assert.Single(closed);
        Assert.True(first.Finished);
        Assert.Equal(6, first.ResumedAtRound);
        Assert.Equal(2, segmenter.Current!.Index);
        Assert.False(segmenter.Current.Finished);
        Assert.Null(segmenter.Current.ResumedAtRound);
    }

    [Fact]
    public void Starts_a_new_scenario_at_the_next_card_selection_after_one_has_finished_even_without_a_round_drop()
    {
        var (segmenter, closed) = Feed(Start(), Phase(Select, 4), Event("SEventActorFinishedScenario", 4), Phase(Select, 4));

        Assert.Single(closed);
        Assert.Equal(2, segmenter.Current!.Index);
        Assert.False(segmenter.Current.Finished);
    }

    [Fact]
    public void Starts_a_new_scenario_at_StartScenarioEffects_once_the_old_one_was_under_way()
    {
        var (segmenter, closed) = Feed(Start(), Phase(Select, 3), Phase("Action", 3), Phase("StartScenarioEffects", 1));

        Assert.Single(closed);
        Assert.Equal(2, segmenter.Current!.Index);
    }

    [Fact]
    public void Uses_snapshot_and_live_lines_to_notice_a_round_drop_too()
    {
        var (_, closedBySnapshot) = Feed(Start(), Phase(Select, 5), Snapshot(1));
        var (_, closedByLive) = Feed(Start(), Phase(Select, 5), Live(1));

        Assert.Single(closedBySnapshot);
        Assert.Single(closedByLive);
    }

    [Fact]
    public void Remembers_the_latest_live_line_and_the_phase_it_reported()
    {
        var (segmenter, _) = Feed(Start(), Phase(Select, 2), Live(2, "StartTurn"), Event("SEventRound", 2), Live(2, "Action"));

        var live = segmenter.Current!.Live!;
        Assert.Equal((JournalKind.Live, "Action"), (live.Kind, live.Phase));
        Assert.Equal("Action", segmenter.Current.Phase);
    }

    [Fact]
    public void Starting_a_new_journal_closes_the_current_scenario_and_forgets_the_old_rounds()
    {
        var segmenter = new ScenarioSegmenter();
        segmenter.Add(Phase(Select, 6));

        var closed = segmenter.StartNewJournal();

        Assert.Equal(1, closed!.Index);
        Assert.Null(segmenter.Current);
        Assert.Null(segmenter.Add(Phase(Select, 2))); // round 2 after round 6 is not a drop: it's a different launch
        Assert.Equal((1, 2), (segmenter.Current!.Index, segmenter.Current.ResumedAtRound));
    }

    [Fact]
    public void Starting_a_new_journal_with_nothing_read_closes_nothing()
    {
        Assert.Null(new ScenarioSegmenter().StartNewJournal());
    }

    [Fact]
    public void Keeps_the_live_line_that_was_current_at_each_modifier_draw()
    {
        var first = Live(2);
        var second = Live(2, "Action");
        var draw = Event("SEventAttackModifier", 2);
        var later = Event("SEventAttackModifier", 2);

        var (segmenter, _) = Feed(Start(), Phase(Select, 2), draw, first, later, second, Event("SEventActorDamaged", 2));

        var draws = segmenter.Current!.ModifierDraws;
        Assert.Equal(2, draws.Count);
        Assert.Null(draws[0].Live); // no live line had been written yet
        Assert.Same(first, draws[1].Live); // the latest one at that moment, not the one that came after
    }

    // ---- a round played again: the game reloads the save it made at the round's start ----

    [Fact]
    public void A_round_played_again_leaves_only_the_second_try()
    {
        var kept = Event("SEventKept", 2);
        var again = Live(2, Select);
        var redraw = Event("SEventAttackModifier", 2);
        var (segmenter, closed) = Feed(
            Start(), Phase(Select, 1), Live(1, Select), Event("SEventRound", 1), Live(1, "Action"),
            Phase(Select, 2), Live(2, Select), Event("SEventTried", 2), Event("SEventAttackModifier", 2), LiveWithActive(2, "[360]"),
            again, redraw, kept);

        var current = segmenter.Current!;
        Assert.Empty(closed);
        Assert.Equal(["SEventRound", "SEventAttackModifier", "SEventKept"], current.Events.Select(entry => entry.Type));
        Assert.Same(redraw, Assert.Single(current.ModifierDraws).Attack);
        Assert.Empty(current.ActiveCards);
        Assert.Equal([(1, 0), (2, 1)], current.RoundStarts.Select(start => (start.Round, start.EventCount)));
        Assert.Same(again, current.RoundStarts[1].Live);
        Assert.Same(again, current.Live);
    }

    [Fact]
    public void The_lines_are_the_events_live_lines_and_maps_in_order_and_a_round_played_again_leaves_only_its_second_try()
    {
        var map = Map(1, width: 8);
        var tried = Event("SEventTried", 2);
        var tryLive = Live(2, "Action");
        var again = Live(2, Select);
        var kept = Event("SEventKept", 2);
        var (segmenter, _) = Feed(
            Start(), Phase(Select, 1), Live(1, Select), map, Event("SEventRound", 1),
            Phase(Select, 2), Live(2, Select), tried, tryLive,
            again, kept);

        var lines = segmenter.Current!.Lines;

        // The phase lines are not kept, and nothing of the first try at round 2 is: the replay went back to where the round began.
        Assert.Equal(["live", "map", "event", "live", "event"], lines.Select(line => line.Kind.ToString().ToLowerInvariant()));
        Assert.Same(kept, lines[^1]);
        Assert.DoesNotContain(tried, lines);
        Assert.DoesNotContain(tryLive, lines);
    }

    [Fact]
    public void A_round_played_again_gets_back_the_map_and_board_it_started_with()
    {
        var atStart = Map(1, width: 8);
        var (segmenter, _) = Feed(
            Start(), Phase(Select, 1), atStart, Live(1, "Action"),
            Phase(Select, 2), Live(2, "Action"), Map(2, width: 9), Event("SEventTried", 2),
            Phase(Select, 2));

        var current = segmenter.Current!;
        Assert.Same(atStart, current.Map);
        Assert.Equal(1, current.Live!.Round);
    }

    [Fact]
    public void Rejects_a_missing_entry()
    {
        Assert.Throws<ArgumentNullException>(() => new ScenarioSegmenter().Add(null!));
    }
}
