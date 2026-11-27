using System.Text.Json;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The scenario's objectives for the live line (docs/phase-2-m5-plan.md §3.1). The fakes copy the member names found in the decompile
/// (<c>CObjective</c> and its subclasses, all auto-properties). Honest mode: only what the game's objective panel shows, and a kill
/// objective only as a fraction, because the panel draws a bar without the count.
/// </summary>
public sealed class ObjectivesSnapshotTests
{
    private const int HiddenMonsterCount = 3737;

    public enum FakeType { None, KillAllEnemies, KillAllBosses, ReachRound, ActorReachPosition, XCharactersDie, LootX, DestroyXObjects, CustomTrigger, AnyActorReachPosition }

    public enum FakeResult { None, Win, Lose }

    public class FakeObjective
    {
        public FakeType ObjectiveType { get; set; }
        public FakeResult Result { get; set; } = FakeResult.Win;
        public bool IsComplete { get; set; }
        public bool UnableToComplete { get; set; }
        public bool IsActive { get; set; } = true;
        public bool IsHidden { get; set; }
        public bool IsOptional { get; set; }
        public bool EnoughToWinAlone { get; set; }
        public bool WinsDespiteExhaustion { get; set; }
    }

    public sealed class FakeKill : FakeObjective
    {
        public FakeKill() => ObjectiveType = FakeType.KillAllEnemies;
        public bool CheckedEnemies { get; set; } = true;
        public int CurrentKills { get; set; }
        public int ValidTargets { get; set; }
    }

    public sealed class FakeReach : FakeObjective
    {
        public FakeReach() => ObjectiveType = FakeType.ReachRound;
        public int ReachRoundNumber { get; set; }
        public bool CountFromActivationRound { get; set; }
        public int RoundActivatedOn { get; set; }
    }

    public sealed class FakeLoot : FakeObjective
    {
        public FakeLoot() => ObjectiveType = FakeType.LootX;
        public List<int> LootAmount { get; set; } = [];
        public int CurrentLootedAmount { get; set; }
    }

    public sealed class FakeDestroy : FakeObjective
    {
        public FakeDestroy() => ObjectiveType = FakeType.DestroyXObjects;
        public List<int> DestroyAmount { get; set; } = [];
        public int CurrentObjectsDestroyed { get; set; }
    }

    public sealed class FakeCharactersDie : FakeObjective
    {
        public FakeCharactersDie() => ObjectiveType = FakeType.XCharactersDie;
        public List<int> KillAmount { get; set; } = [];
        public int CurrentKills { get; set; }
    }

    /// <summary>The game's <c>TileIndex</c>: two public fields.</summary>
    public sealed class FakeTileIndex(int x, int y)
    {
        public int X = x;
        public int Y = y;
    }

    /// <summary><c>CObjective_ActorReachPosition</c> and <c>CObjective_AnyActorReachPosition</c> have the same three members.</summary>
    public sealed class FakeReachPosition : FakeObjective
    {
        public FakeReachPosition(FakeType type = FakeType.ActorReachPosition) => ObjectiveType = type;
        public List<int> ReachPositionAmounts { get; set; } = [];
        public List<FakeTileIndex> ActorTargetPositions { get; set; } = [];
        public int CurrentReachedPosition { get; set; }
    }

    public sealed class FakeThrowing : FakeObjective
    {
        public new FakeType ObjectiveType => throw new InvalidOperationException("the game changed state");
    }

    public sealed class FakeState
    {
        public List<FakeObjective> WinObjectives { get; set; } = [];
        public List<FakeObjective> LoseObjectives { get; set; } = [];
        public List<object> Players { get; set; } = [new(), new()];
    }

    private static JsonElement[] Written(FakeState state) =>
        [.. JsonDocument.Parse(ObjectivesSnapshot.ToJson(state)!).RootElement.EnumerateArray().Select(e => e.Clone())];

    [Fact]
    public void Writes_win_objectives_then_lose_objectives_with_the_flags_the_game_keeps()
    {
        var state = new FakeState
        {
            WinObjectives = [new FakeObjective { ObjectiveType = FakeType.CustomTrigger, IsComplete = true, IsOptional = true, EnoughToWinAlone = true, WinsDespiteExhaustion = true }],
            LoseObjectives = [new FakeObjective { ObjectiveType = FakeType.CustomTrigger, Result = FakeResult.Lose, UnableToComplete = true }],
        };

        var objectives = Written(state);

        Assert.Equal(2, objectives.Length);
        Assert.Equal(("CustomTrigger", "win", true, false, true, true, true), (
            objectives[0].GetProperty("type").GetString(),
            objectives[0].GetProperty("result").GetString(),
            objectives[0].GetProperty("complete").GetBoolean(),
            objectives[0].GetProperty("unable").GetBoolean(),
            objectives[0].GetProperty("optional").GetBoolean(),
            objectives[0].GetProperty("enoughToWinAlone").GetBoolean(),
            objectives[0].GetProperty("winsDespiteExhaustion").GetBoolean()));
        Assert.Equal(("lose", true), (objectives[1].GetProperty("result").GetString(), objectives[1].GetProperty("unable").GetBoolean()));
    }

    [Fact]
    public void Leaves_out_objectives_the_panel_does_not_show()
    {
        var state = new FakeState
        {
            WinObjectives =
            [
                new FakeObjective { ObjectiveType = FakeType.CustomTrigger, IsHidden = true },
                new FakeObjective { ObjectiveType = FakeType.CustomTrigger, IsActive = false },
                new FakeObjective { ObjectiveType = FakeType.ReachRound },
            ],
        };

        Assert.Equal(["ReachRound"], Written(state).Select(o => o.GetProperty("type").GetString()));
    }

    [Fact]
    public void A_kill_objective_is_written_as_a_fraction_and_never_as_counts()
    {
        var state = new FakeState { WinObjectives = [new FakeKill { CurrentKills = 3, ValidTargets = HiddenMonsterCount }] };

        var json = ObjectivesSnapshot.ToJson(state)!;

        Assert.Equal(0.001, Written(state)[0].GetProperty("fraction").GetDouble(), precision: 3);
        Assert.DoesNotContain(HiddenMonsterCount.ToString(), json);
        Assert.DoesNotContain("alidTargets", json);
        Assert.DoesNotContain("urrentKills", json);
    }

    [Fact]
    public void A_kill_fraction_is_rounded_to_three_places_and_never_above_one()
    {
        var state = new FakeState
        {
            WinObjectives = [new FakeKill { CurrentKills = 1, ValidTargets = 3 }, new FakeKill { CurrentKills = 9, ValidTargets = 4 }],
        };

        var fractions = Written(state).Select(o => o.GetProperty("fraction").GetDouble()).ToArray();

        Assert.Equal([0.333, 1.0], fractions);
    }

    [Fact]
    public void A_kill_objective_with_nothing_counted_yet_has_no_fraction()
    {
        var state = new FakeState
        {
            WinObjectives = [new FakeKill { CheckedEnemies = false, ValidTargets = 5 }, new FakeKill { ValidTargets = 0 }],
        };

        Assert.All(Written(state), objective => Assert.False(objective.TryGetProperty("fraction", out _)));
    }

    [Fact]
    public void A_boss_objective_carries_only_the_common_fields()
    {
        var state = new FakeState { WinObjectives = [new FakeObjective { ObjectiveType = FakeType.KillAllBosses }] };

        Assert.Equal(["type", "result", "complete", "unable", "optional", "enoughToWinAlone", "winsDespiteExhaustion"], Written(state)[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void A_reach_round_objective_says_which_round_and_how_it_is_counted()
    {
        var state = new FakeState { LoseObjectives = [new FakeReach { Result = FakeResult.Lose, ReachRoundNumber = 10, CountFromActivationRound = true, RoundActivatedOn = 4 }] };

        var objective = Written(state)[0];

        Assert.Equal((10, true, 4), (objective.GetProperty("reachRound").GetInt32(), objective.GetProperty("countFromActivation").GetBoolean(), objective.GetProperty("roundActivatedOn").GetInt32()));
    }

    [Fact]
    public void Loot_destroy_and_character_deaths_take_their_target_from_the_party_size_entry()
    {
        var state = new FakeState
        {
            Players = [new(), new(), new()],
            WinObjectives =
            [
                new FakeLoot { LootAmount = [2, 4, 6, 8], CurrentLootedAmount = 1 },
                new FakeDestroy { DestroyAmount = [1, 2, 3, 4], CurrentObjectsDestroyed = 2 },
            ],
            LoseObjectives = [new FakeCharactersDie { Result = FakeResult.Lose, KillAmount = [1, 2, 3, 4], CurrentKills = 1 }],
        };

        var objectives = Written(state);

        Assert.Equal([(1, 6), (2, 3), (1, 3)], objectives.Select(o => (o.GetProperty("current").GetInt32(), o.GetProperty("target").GetInt32())));
    }

    [Fact]
    public void A_party_of_nobody_uses_the_first_entry()
    {
        var state = new FakeState { Players = [], WinObjectives = [new FakeLoot { LootAmount = [5, 7] }] };

        Assert.Equal(5, Written(state)[0].GetProperty("target").GetInt32());
    }

    [Fact]
    public void A_target_list_too_short_for_the_party_leaves_the_target_out()
    {
        var state = new FakeState { Players = [new(), new(), new()], WinObjectives = [new FakeLoot { LootAmount = [5] }] };

        Assert.False(Written(state)[0].TryGetProperty("target", out _));
    }

    private static (int X, int Y)[] Positions(JsonElement objective) =>
        [.. objective.GetProperty("positions").EnumerateArray().Select(p => (p[0].GetInt32(), p[1].GetInt32()))];

    [Theory]
    [InlineData(FakeType.ActorReachPosition)]
    [InlineData(FakeType.AnyActorReachPosition)]
    public void A_reach_position_objective_gives_its_progress_and_the_goal_hexes_that_are_revealed(FakeType type)
    {
        var state = new FakeState
        {
            WinObjectives =
            [
                new FakeReachPosition(type)
                {
                    ReachPositionAmounts = [1, 2, 3, 4],
                    ActorTargetPositions = [new(3, 4), new(9, 9), new(3, 5)],
                    CurrentReachedPosition = 1,
                },
            ],
        };

        var objective = Assert.Single(JsonDocument.Parse(ObjectivesSnapshot.ToJson(state, (x, _) => x < 9)!).RootElement.EnumerateArray());

        Assert.Equal((1, 2), (objective.GetProperty("current").GetInt32(), objective.GetProperty("target").GetInt32()));
        Assert.Equal([(3, 4), (3, 5)], Positions(objective));
    }

    [Fact]
    public void Goal_hexes_are_withheld_when_the_reveal_check_is_missing_unknown_or_fails()
    {
        FakeState State() => new() { WinObjectives = [new FakeReachPosition { ReachPositionAmounts = [1], ActorTargetPositions = [new(1, 1), new(2, 2)] }] };
        JsonElement Only(string json) => JsonDocument.Parse(json).RootElement[0];

        var missing = Only(ObjectivesSnapshot.ToJson(State())!);
        var unknown = Only(ObjectivesSnapshot.ToJson(State(), (_, _) => null)!);
        var failing = Only(ObjectivesSnapshot.ToJson(State(), (x, _) => x == 1 ? throw new InvalidOperationException("no") : true)!);

        Assert.Empty(Positions(missing));
        Assert.Empty(Positions(unknown));
        Assert.Equal([(2, 2)], Positions(failing));
    }

    [Fact]
    public void The_live_line_passes_its_reveal_check_on_to_the_goal_hexes()
    {
        var state = new FakeState { WinObjectives = [new FakeReachPosition { ReachPositionAmounts = [1], ActorTargetPositions = [new(1, 1), new(2, 2)] }] };

        var live = JsonDocument.Parse(LiveSnapshot.ToJson(new object(), "Action", 2, null, (x, _) => x == 2, null, scenarioState: state)!).RootElement;

        Assert.Equal([(2, 2)], Positions(live.GetProperty("objectives")[0]));
    }

    [Fact]
    public void An_objective_whose_members_cannot_be_read_is_skipped_and_the_rest_are_kept()
    {
        var state = new FakeState { WinObjectives = [new FakeThrowing(), new FakeObjective { ObjectiveType = FakeType.ReachRound }] };

        Assert.Equal(["ReachRound"], Written(state).Select(o => o.GetProperty("type").GetString()));
    }

    [Fact]
    public void No_state_gives_nothing_and_a_state_without_objectives_gives_an_empty_list()
    {
        Assert.Null(ObjectivesSnapshot.ToJson(null));
        Assert.Equal("[]", ObjectivesSnapshot.ToJson(new object()));
    }

    [Fact]
    public void The_live_line_carries_the_objectives_only_when_it_is_given_the_state()
    {
        var state = new FakeState { WinObjectives = [new FakeObjective { ObjectiveType = FakeType.ReachRound }] };

        var with = JsonDocument.Parse(LiveSnapshot.ToJson(new object(), "Action", 2, null, null, null, scenarioState: state)!).RootElement;
        var without = JsonDocument.Parse(LiveSnapshot.ToJson(new object(), "Action", 2, null, null, null)!).RootElement;

        Assert.Equal("ReachRound", with.GetProperty("objectives")[0].GetProperty("type").GetString());
        Assert.False(without.TryGetProperty("objectives", out _));
    }
}
