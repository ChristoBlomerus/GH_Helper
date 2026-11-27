using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// The lines of a journal that stand at a moment: those of the scenario it is in, without a try at a round that was then played again. The
/// game reloads the save it made at the round's start, and the journal shows the round's card selection once more.
/// </summary>
public sealed class PlayedHistoryTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static JournalEvent Phase(string name, int round) => Line($"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round}}}");

    private static JournalEvent Live(string phase, int round) =>
        Line($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{phase}\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[],\"elements\":{{}}}}");

    private static JournalEvent Event(string type, int round) => Line($"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"{type}\",\"Round\":{round}}}}}");

    /// <summary>What the lines are, in a few words each: an event by its type, any other line by its kind, phase and round.</summary>
    private static string[] Named(IReadOnlyList<JournalEvent> lines) =>
        [.. lines.Select(line => line.Kind == JournalKind.Event ? line.Type! : $"{line.Kind} {line.Phase} {line.Round}")];

    /// <summary>Round 1, then round 2 tried once and played again.</summary>
    private static readonly JournalEvent[] Replayed =
    [
        Phase(Select, 1), Event("One", 1), Phase("ActionSelection", 1),
        Phase(Select, 2), Event("Tried", 2), Live("ActionSelection", 2), Event("TriedToo", 2),
        Live(Select, 2), Event("Kept", 2), Live("ActionSelection", 2),
    ];

    [Fact]
    public void A_round_played_again_drops_the_first_try()
    {
        var stands = PlayedHistory.Before(Replayed, Replayed.Length);

        Assert.Equal(
            [$"Phase {Select} 1", "One", "Phase ActionSelection 1", $"Live {Select} 2", "Kept", "Live ActionSelection 2"],
            Named(stands));
    }

    [Fact]
    public void The_card_selection_that_starts_the_round_again_already_ends_the_first_try()
    {
        var stands = PlayedHistory.Before(Replayed, 7);

        Assert.Equal([$"Phase {Select} 1", "One", "Phase ActionSelection 1"], Named(stands));
    }

    [Fact]
    public void A_moment_in_the_first_try_sees_it_as_it_stood_then()
    {
        // The replay comes later, so it says nothing about what stood while the first try was on.
        var stands = PlayedHistory.Before(Replayed, 6);

        Assert.Equal(
            [$"Phase {Select} 1", "One", "Phase ActionSelection 1", $"Phase {Select} 2", "Tried", "Live ActionSelection 2"],
            Named(stands));
    }

    [Fact]
    public void Card_selection_lines_repeated_while_the_cards_are_chosen_are_not_a_replay()
    {
        JournalEvent[] lines = [Phase(Select, 2), Event("Chosen", 2), Live(Select, 2), Event("ChosenToo", 2), Live(Select, 2)];

        Assert.Equal(lines.Length, PlayedHistory.Before(lines, lines.Length).Count);
    }

    [Fact]
    public void Only_the_scenario_the_moment_is_in_is_kept()
    {
        JournalEvent[] lines =
        [
            Phase(Select, 1), Event("Earlier", 1), Phase(Select, 2), Event("EarlierToo", 2),
            Phase("StartScenarioEffects", 1), Phase(Select, 1), Event("Now", 1),
        ];

        var stands = PlayedHistory.Before(lines, lines.Length);

        Assert.Equal(["Phase StartScenarioEffects 1", $"Phase {Select} 1", "Now"], Named(stands));
    }

    [Fact]
    public void Lines_after_the_moment_are_not_read()
    {
        JournalEvent[] lines = [Phase(Select, 1), Event("Before", 1), Event("After", 1), Phase("StartScenarioEffects", 1)];

        Assert.Equal([$"Phase {Select} 1", "Before"], Named(PlayedHistory.Before(lines, 2)));
    }
}
