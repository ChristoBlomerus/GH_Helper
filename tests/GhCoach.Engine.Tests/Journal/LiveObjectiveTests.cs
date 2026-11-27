using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// The objectives in a <c>live</c> line (docs/phase-2-m5-plan.md §3.1). A journal written before the plugin sent them has none, which is
/// "not known", not "no objectives": the model then assumes the usual kill-everything win.
/// </summary>
public sealed class LiveObjectiveTests
{
    private static JournalEvent Live(string? objectives) =>
        JournalReader.Read([$"{{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":2,\"players\":[],\"monsters\":[]{(objectives is null ? "" : $",\"objectives\":{objectives}")}}}"]).Events.Single();

    private const string Flags = "\"complete\":false,\"unable\":false,\"optional\":false,\"enoughToWinAlone\":false,\"winsDespiteExhaustion\":false";

    [Fact]
    public void A_line_without_the_field_does_not_know_its_objectives()
    {
        Assert.Null(LiveObjectives.From(Live(null)));
    }

    [Fact]
    public void An_empty_list_means_no_objectives()
    {
        Assert.Empty(LiveObjectives.From(Live("[]"))!);
    }

    [Fact]
    public void Reads_the_common_flags_and_the_side()
    {
        var objectives = LiveObjectives.From(Live("[{\"type\":\"CustomTrigger\",\"result\":\"lose\",\"complete\":true,\"unable\":true,\"optional\":true,\"enoughToWinAlone\":true,\"winsDespiteExhaustion\":true}]"))!;

        var objective = Assert.Single(objectives);
        Assert.Equal(("CustomTrigger", false, true, true, true, true, true), (objective.Type, objective.IsWin, objective.Complete, objective.Unable, objective.Optional, objective.EnoughToWinAlone, objective.WinsDespiteExhaustion));
    }

    [Fact]
    public void Reads_a_kill_fraction()
    {
        var objective = LiveObjectives.From(Live($"[{{\"type\":\"KillAllEnemies\",\"result\":\"win\",{Flags},\"fraction\":0.375}}]"))!.Single();

        Assert.Equal((true, 0.375), (objective.IsWin, objective.Fraction));
    }

    [Fact]
    public void Reads_a_reach_round_objective()
    {
        var objective = LiveObjectives.From(Live($"[{{\"type\":\"ReachRound\",\"result\":\"win\",{Flags},\"reachRound\":10,\"countFromActivation\":true,\"roundActivatedOn\":4}}]"))!.Single();

        Assert.Equal((10, true, 4), (objective.ReachRound, objective.CountFromActivation, objective.RoundActivatedOn));
    }

    [Fact]
    public void Reads_progress_and_target()
    {
        var objective = LiveObjectives.From(Live($"[{{\"type\":\"LootX\",\"result\":\"win\",{Flags},\"current\":2,\"target\":6}}]"))!.Single();

        Assert.Equal((2, 6), (objective.Current, objective.Target));
    }

    [Fact]
    public void Reads_a_reach_position_objective_with_its_revealed_goal_hexes()
    {
        var objective = LiveObjectives.From(Live($"[{{\"type\":\"AnyActorReachPosition\",\"result\":\"win\",{Flags},\"current\":1,\"target\":2,\"positions\":[[3,4],[3,5]]}}]"))!.Single();

        Assert.Equal((1, 2), (objective.Current, objective.Target));
        Assert.Equal([(3, 4), (3, 5)], objective.Positions);
    }

    [Fact]
    public void Skips_a_goal_hex_that_is_not_two_numbers_and_has_none_without_the_field()
    {
        var objectives = LiveObjectives.From(Live(
            $"[{{\"type\":\"ActorReachPosition\",\"result\":\"win\",{Flags},\"positions\":[[1],[2,\"x\"],7,[6,8]]}},{{\"type\":\"LootX\",\"result\":\"win\",{Flags}}}]"))!;

        Assert.Equal([(6, 8)], objectives[0].Positions);
        Assert.Empty(objectives[1].Positions);
    }

    [Fact]
    public void A_field_the_line_does_not_have_is_null()
    {
        var objective = LiveObjectives.From(Live($"[{{\"type\":\"KillAllBosses\",\"result\":\"win\",{Flags}}}]"))!.Single();

        Assert.Equal((null, null, null, null), (objective.Fraction, objective.ReachRound, objective.Current, objective.Target));
    }

    [Fact]
    public void An_entry_with_no_type_or_a_result_that_is_neither_win_nor_lose_is_skipped()
    {
        var objectives = LiveObjectives.From(Live($"[{{\"result\":\"win\",{Flags}}},{{\"type\":\"ReachRound\",\"result\":\"maybe\",{Flags}}},{{\"type\":\"KillAllEnemies\",\"result\":\"win\",{Flags}}}]"))!;

        Assert.Equal(["KillAllEnemies"], objectives.Select(o => o.Type));
    }

    [Fact]
    public void A_field_of_the_wrong_kind_is_ignored_instead_of_failing()
    {
        Assert.Null(LiveObjectives.From(Live("\"soon\"")));
    }

    [Fact]
    public void Rejects_a_line_that_is_not_live()
    {
        var phase = JournalReader.Read(["{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":1}"]).Events.Single();

        Assert.Throws<ArgumentException>(() => LiveObjectives.From(phase));
    }
}
