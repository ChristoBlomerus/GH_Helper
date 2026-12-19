using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>One player set against another on the rooms and seeds both played.</summary>
/// <param name="Pairs">The pairs of a room start and a seed that both played to the end.</param>
/// <param name="OnlyWins">The pairs the first won and the other did not.</param>
/// <param name="P">The chance of at least that many of the pairs only one won going the first's way, were neither the better: a one-sided exact McNemar test.</param>
public sealed record Comparison(int Pairs, int Wins, int OtherWins, int OnlyWins, int OnlyOtherWins, double P)
{
    private const double Significant = 0.05;

    /// <summary>The exit gate (§3x, decision 5): more wins, and more than luck would give.</summary>
    public bool Met => Wins > OtherWins && P < Significant;
}

/// <summary>What self-play's episodes come to (docs/phase-3-party-plan.md §3x).</summary>
public static class SelfPlayReport
{
    public static Comparison Compare(IEnumerable<EpisodeRecord> records, SelfPlayKind player, SelfPlayKind other)
    {
        ArgumentNullException.ThrowIfNull(records);
        var finished = records.Where(record => record.Result is not null).ToList();
        var others = finished.Where(record => record.Player == other).ToDictionary(record => (record.Room, record.Seed), record => record.Result!.Won);
        var pairs = finished
            .Where(record => record.Player == player && others.ContainsKey((record.Room, record.Seed)))
            .Select(record => (Won: record.Result!.Won, Other: others[(record.Room, record.Seed)]))
            .ToList();
        var (only, onlyOther) = (pairs.Count(pair => pair.Won && !pair.Other), pairs.Count(pair => !pair.Won && pair.Other));
        return new Comparison(pairs.Count, pairs.Count(pair => pair.Won), pairs.Count(pair => pair.Other), only, onlyOther, OneSided(only, onlyOther));
    }

    /// <summary>The chance of <paramref name="ahead"/> or more heads in <paramref name="ahead"/> + <paramref name="behind"/> tosses of a fair coin.</summary>
    internal static double OneSided(int ahead, int behind)
    {
        var tosses = ahead + behind;
        var chance = Math.Pow(0.5, tosses);
        var tail = 0.0;
        for (var heads = 0; heads <= tosses; heads++)
        {
            if (heads >= ahead)
                tail += chance;
            chance *= (double)(tosses - heads) / (heads + 1);
        }
        return Math.Min(1, tail);
    }

    /// <summary>The report: each room, then every room together, then each player set against the advisor.</summary>
    public static string Text(ImmutableArray<EpisodeRecord> records)
    {
        var text = new StringBuilder();
        var players = records.Select(record => record.Player).Distinct().Order().ToList();
        foreach (var room in records.Select(record => record.Room).Distinct(StringComparer.Ordinal))
        {
            text.AppendLine(room);
            var inRoom = records.Where(record => record.Room == room).ToList();
            foreach (var player in players)
                text.AppendLine(Line(player, inRoom));
        }

        text.AppendLine("all rooms");
        foreach (var player in players)
            text.AppendLine(Line(player, records));

        var advisor = players.Contains(SelfPlayKind.Advisor) ? SelfPlayKind.Advisor : SelfPlayKind.AdvisorInFull;
        foreach (var other in players.Where(player => players.Contains(advisor) && player != advisor))
        {
            var compared = Compare(records, advisor, other);
            text.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{Name(advisor)} against {Name(other)}: {compared.Pairs} pairs, won {compared.Wins} to {compared.OtherWins}; only {Name(advisor)} won {compared.OnlyWins}, only {Name(other)} {compared.OnlyOtherWins}; one-sided p = {compared.P:G3}"));
            if (other == SelfPlayKind.Greedy)
                text.AppendLine(compared.Met ? "the exit gate is met" : "the exit gate is NOT met");
        }

        var broken = records.Where(record => record.Error is not null).ToList();
        if (broken.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{broken.Count} episodes broke; the first: {broken[0].Room}, {Name(broken[0].Player)}, seed {broken[0].Seed}");
            text.AppendLine(broken[0].Error);
        }
        return text.ToString();
    }

    public static string Name(SelfPlayKind player) => player switch
    {
        SelfPlayKind.Advisor => "advisor",
        SelfPlayKind.Greedy => "greedy",
        SelfPlayKind.GreedySearch => "greedy search",
        _ => "advisor in full",
    };

    private static string Line(SelfPlayKind player, IReadOnlyList<EpisodeRecord> records)
    {
        var results = records.Where(record => record.Player == player && record.Result is not null).Select(record => record.Result!).ToList();
        if (results.Count == 0)
            return $"  {Name(player),-15} nothing played";

        var won = results.Where(result => result.Won).ToList();
        var atWin = won.Count == 0
            ? ""
            : string.Create(
                CultureInfo.InvariantCulture,
                $"; at a win: {Median(won.Select(result => result.Rounds)):0.#} rounds, {won.Average(result => result.Health):0.#} health, {won.Average(result => result.Cards):0.#} cards");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"  {Name(player),-15} won {won.Count} of {results.Count}{atWin}; {results.Average(result => result.Exhausted):0.##} exhausted; {results.Average(result => result.Time.TotalSeconds):0.#} s an episode");
    }

    private static double Median(IEnumerable<int> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2.0;
    }
}
