using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// The two moments that showed what the health cap got wrong (docs/phase-3-plan.md §3j, "The health cap"; §3k, K7), on that journal with the
/// real export. Skipped unless GHCOACH_JOURNAL_DIR holds the journal and GHCOACH_EXPORT_DIR the export.
/// </summary>
public sealed class LaterAttacksRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string JournalFile = "2026-11-21-journal-13808.ndjson";
    private const string Summoner = "SummonerID";
    private const string BeastTyrant = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";

    /// <summary>The figures are pinned to two decimals.</summary>
    private const double Pinned = 0.005;

    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;

    /// <summary>The design worked these out without songs: the cap counted (8,5) as 8.00 and (9,4) as 10.75.</summary>
    [Fact]
    public void Without_the_songs_the_tile_that_draws_both_attacks_onto_the_bear_ties_with_the_one_beside_it()
    {
        var turn = TurnAt(9, Summoner);
        var quiet = turn with { State = turn.State.WithSongs(SongBoard.None) };
        Assert.Equal(1, quiet.State.Live.Figures.Single(figure => figure.ClassId == Bear).Health);

        Assert.Equal(10.75, TakenEndingOn(quiet, 8, 5), Pinned);
        Assert.Equal(10.75, TakenEndingOn(quiet, 9, 4), Pinned);
    }

    /// <summary>
    /// With her Shield song up the average attack on the Bear is 1.68 against its 1 health, which the half-attack rule (§3k, decision 4) takes
    /// as 1.1 attacks to kill it: a little less than one attack is passed on, so (8,5) counts 0.13 less. The cap counted it 1.35 less.
    /// </summary>
    [Fact]
    public void With_the_songs_the_tile_that_draws_both_attacks_onto_the_bear_counts_only_a_little_less()
    {
        var turn = TurnAt(9, Summoner);

        Assert.Equal(5.58, TakenEndingOn(turn, 8, 5), Pinned);
        Assert.Equal(5.71, TakenEndingOn(turn, 9, 4), Pinned);
    }

    /// <summary>The Bear has 4 health; the cap counted its 4 and the 5.00 the monsters had for the Summoner, 9.00.</summary>
    [Fact]
    public void With_the_beast_tyrant_staying_put_the_attacks_after_the_bears_death_are_counted_on_the_summoner()
    {
        var turn = TurnAt(12, BeastTyrant);
        var quiet = turn.State.WithSongs(SongBoard.None);

        var without = Counted(turn.Exposure, quiet);
        var with = Counted(turn.Exposure, turn.State);

        Assert.Equal(4.00, without[Bear], Pinned);
        Assert.Equal(18.50, without[Summoner], Pinned);
        Assert.Equal(4.00, with[Bear], Pinned);
        Assert.Equal(8.44, with[Summoner], Pinned);
    }

    private static Dictionary<string, double> Counted(GreedyTurn.ExposureCache exposure, TurnState state) =>
        SongPricing.TakenByClass(exposure.ComingAfter(state), state.Songs, state, NoShields).ToDictionary(of => of.ClassId, of => of.Taken);

    /// <summary>The damage still to take if the acting character did nothing but end on a tile.</summary>
    private static double TakenEndingOn(Turn turn, int x, int y)
    {
        var state = turn.State;
        var figures = state.Live.Figures;
        var moved = state.WithLive(state.Live with { Figures = figures.SetItem(state.ActorIndex, figures[state.ActorIndex] with { X = x, Y = y }) }, state.ActorIndex);
        return GreedyTurn.NetExposure(turn.Exposure.ComingAfter(moved), moved, NoShields);
    }

    private sealed record Turn(TurnState State, GreedyTurn.ExposureCache Exposure);

    /// <summary>The start of a recorded turn as <see cref="TurnAdvisor.For"/> weighs it, with the summons that act before you played.</summary>
    private Turn TurnAt(int round, string actorClass)
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        var path = string.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, JournalFile);
        Assert.SkipWhen(path is null || !File.Exists(path), $"Set {JournalVariable} to a folder holding {JournalFile} to run this test.");

        var rules = fixture.Database!;
        var events = JournalReader.Read(File.ReadLines(path!)).Events;
        var start = RecordedTurns.Of(RecordedHalfExtractor.Extract(events)).Single(turn => turn.Round == round && turn.Actor == actorClass).Start;
        var actor = start.Before.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == actorClass);
        var cards = start.Before.Figures[actor].CardsPlayed.Select(id => rules.AbilityCards[id]).ToList();
        var players = LiveState.From(start.BeforeLine!).Players;
        var before = PlayedHistory.Before(events, start.EntriesBefore);
        var commands = CommandRules.From(rules);

        var (state, others, reply) = TurnAdvisor.StartOfTurn(
            TurnState.For(start.Map!, start.Before, actor), rules, players, commands,
            TurnAdvisor.MonstersReply(rules, start.Map!, before, start.Round), TurnAdvisor.RoundReply(rules, start.Map!, before, start.Round),
            before, start.Round, cards[0].Initiative);
        state = OtherSummons.Before(state, others, TurnAdvisor.FirstInTurn(rules, start.Before, actor));
        state = OpeningSummons.Play(
            state, OpeningSummons.BeforeTurn(state, commands, before, start.Round), commands,
            TurnAdvisor.DeckOf(rules, players, actorClass), new GreedyTurn.ExposureCache(reply));
        return new Turn(state, new GreedyTurn.ExposureCache(reply));
    }
}
