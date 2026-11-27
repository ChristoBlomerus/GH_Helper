using System.Text;
using System.Text.Json;
using GhCoach.Host.Journal;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// A journal arrives in whatever pieces the file system gives us, splitting lines and even single characters. Fed in seeded random
/// byte chunks, a synthetic journal must end in exactly the state reading it whole gives (docs/phase-1-plan.md M2 tests).
/// </summary>
public sealed class ChunkingPropertyTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";
    private const int Rounds = 12;

    /// <summary>Several scenarios' worth of lines with multi-byte characters in class IDs, and a few lines that aren't valid.</summary>
    private static byte[] SyntheticJournal()
    {
        var lines = new List<string> { "{\"v\":1,\"kind\":\"start\",\"plugin\":\"0.2.0\",\"t\":1000}" };
        for (var round = 1; round <= Rounds; round++)
        {
            lines.Add($"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{Select}\",\"round\":{round},\"t\":{1000 + round}}}");
            lines.Add($"{{\"v\":1,\"kind\":\"event\",\"t\":{2000 + round},\"data\":{{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"Gärde⚔ID\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"g{round}\",\"ActedOnByClassID\":\"Äxe-ID\",\"ActedOnType\":\"Player\",\"DamageTaken\":{round + 2},\"Health\":{(round % 3 == 0 ? -1 : 4)},\"CauseOfDamage\":\"EnemyAttack\",\"PlayedThisRound\":{(round % 2 == 0 ? "true" : "false")},\"Round\":{round}}}}}");
            lines.Add($"{{\"v\":1,\"kind\":\"event\",\"t\":{3000 + round},\"data\":{{\"$type\":\"SEventActorEarnedAbilityXP\",\"ActorClassID\":\"Äxe-ID\",\"ActorType\":\"Player\",\"XPEarned\":1,\"Round\":{round}}}}}");
            lines.Add($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":{round},\"players\":[{{\"class\":\"Äxe-ID\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"hand\":[1,2,3],\"round\":[],\"modifierDeck\":{{\"available\":{{\"P0\":{round}}},\"discarded\":{{}}}},\"discard\":[4],\"lost\":[]}}],\"monsters\":[{{\"faction\":\"enemy\",\"class\":\"Gärde⚔ID\",\"health\":{round},\"maxHealth\":9,\"summon\":false}}],\"heroSummons\":[],\"elements\":{{\"Fire\":\"Strong\"}}}}");
            if (round % 5 == 0)
                lines.Add("this line is not json");
        }
        lines.Add($"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{Select}\",\"round\":1,\"t\":9000}}"); // the round drops: a second scenario
        lines.Add("{\"v\":1,\"kind\":\"event\",\"t\":9001,\"data\":{\"$type\":\"SEventActorFinishedScenario\",\"Round\":1}}");
        return Encoding.UTF8.GetBytes(string.Join("\r\n", lines) + "\r\n");
    }

    private static string StateAfter(byte[] journal, IEnumerable<int> chunkSizes)
    {
        var time = new FakeTimeProvider(DateTimeOffset.FromUnixTimeMilliseconds(10_000));
        var pipeline = new JournalPipeline(new RulesHolder(), new SessionDumper(Path.Combine(Path.GetTempPath(), "ghcoach-chunking-never-written"), TextWriter.Null), time);
        var splitter = new LineSplitter();
        pipeline.FileOpened("journal-1.ndjson");

        var offset = 0;
        foreach (var size in chunkSizes)
        {
            var take = Math.Min(size, journal.Length - offset);
            var lines = splitter.Append(journal.AsSpan(offset, take));
            if (lines.Count > 0)
                pipeline.LinesRead(lines);
            offset += take;
        }

        Assert.True(pipeline.TryBuildState(out var state, out var lag));
        var status = pipeline.Status;
        var message = new StateMessage(1, "state", 1, state!.Scenario, state.Tiles);
        return JsonSerializer.Serialize(message, ProtocolJson.Default.StateMessage) + $" lines={status.Lines} bad={status.BadLines} lag={lag}";
    }

    [Fact]
    public void Chunks_of_any_size_give_the_same_state_as_reading_the_whole_journal()
    {
        var journal = SyntheticJournal();
        var whole = StateAfter(journal, [journal.Length]);

        foreach (var seed in Enumerable.Range(1, 40))
        {
            var random = new Random(seed);
            var sizes = Enumerable.Range(0, journal.Length).Select(_ => random.Next(1, 400)); // more sizes than needed; the loop stops at the end
            Assert.Equal(whole, StateAfter(journal, sizes.TakeWhile(WithinBytes(journal.Length))));
        }
    }

    [Fact]
    public void One_byte_at_a_time_gives_the_same_state_too()
    {
        var journal = SyntheticJournal();

        Assert.Equal(StateAfter(journal, [journal.Length]), StateAfter(journal, Enumerable.Repeat(1, journal.Length)));
    }

    [Fact]
    public void The_synthetic_journal_is_rich_enough_to_mean_something()
    {
        var state = StateAfter(SyntheticJournal(), [int.MaxValue]);

        Assert.Contains("\"segment\":2", state);
        Assert.Contains("\"finished\":true", state);
        Assert.Contains("bad=2", state);
        Assert.Contains("lag=", state);
    }

    /// <summary>Stops a sequence of chunk sizes once it has covered the whole journal.</summary>
    private static Func<int, bool> WithinBytes(int total)
    {
        var used = 0;
        return size =>
        {
            var more = used < total;
            used += size;
            return more;
        };
    }
}
