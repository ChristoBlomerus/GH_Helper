using System.Collections.Immutable;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// The Win chance tile (docs/phase-2-m5-plan.md §3.5): the chance now, the objectives it is judged against, the chance at each round
/// start for the sparkline, and what the number rests on. The maths is <see cref="ScenarioOutlook"/>; this only shapes it for the overlay.
/// </summary>
internal static class WinTileBuilder
{
    private const int RatioDigits = 4;
    private const int RateDigits = 3;

    /// <param name="nameOf">A character's display name from its class ID.</param>
    public static WinTile Build(ScenarioSegment segment, RulesDatabase? rules, RulesState rulesState, Func<string, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(nameOf);
        var round = segment.Round;

        WinTile Without(string availability) => new(availability, round, null, segment.Result, false, 0, [], [], null);
        if (segment.Live is null)
            return Without("no-live");
        if (rules is null)
            return segment.Result is { } known ? Over(round, known) : Without(rulesState.ToUnavailableWire());
        if (ScenarioOutlook.Now(segment, rules) is not { } point)
            return Without("no-live");

        var points = ScenarioOutlook.RoundPoints(segment, rules);
        var (first, byRound) = Series([.. points.Select(start => new RoundChance(start.Round, start.Point.Outlook.Chance))]);
        double? chance = segment.Result switch
        {
            "win" => 1.0,
            "lose" => 0.0,
            "resign" => null,
            _ => Round(point.Outlook.Chance, RatioDigits),
        };
        var availability = segment.Result is not null ? "over" : chance is null ? "unmodelled" : "ok";
        var objectives = point.Assessment.Statuses.Select(status => new ObjectiveRow(
            status.Type,
            status.IsWin ? "win" : "lose",
            status.Complete,
            status.Optional,
            Round(status.Progress, RatioDigits),
            status.Detail,
            status.Modelled));
        var tile = new WinTile(availability, round, chance, segment.Result, point.ObjectivesKnown, first, byRound, [.. objectives], point.Outlook.Chance is null ? null : DriversOf(point.Outlook, nameOf));
        if (segment.Result is not null || point.Outlook.Chance is null)
            return tile;

        // The latest round start before this round, so that "since round 3" compares the board now with how it stood then.
        var earlier = points.LastOrDefault(start => start.Round < round);
        var why = WinReasons.Of(point, earlier, OutlookSettings.Default, nameOf);
        var levers = WinLevers.Of(point, OutlookSettings.Default, nameOf, classId => GhCoach.Engine.Advisor.ActorNames.OfMonster(rules, classId));
        return tile with
        {
            Why = why is null ? null : new WinWhyRow(why.Need, why.Ends, why.Change),
            Levers = [.. levers.Select(lever => new WinLeverRow(lever.Text, lever.Gain))],
        };
    }

    /// <summary>The game has said how it ended but there are no rules to say anything more. A surrender has no chance to show.</summary>
    private static WinTile Over(int round, string result) =>
        new("over", round, result switch { "win" => 1.0, "lose" => 0.0, _ => null }, result, false, 0, [], [], null);

    private static WinDrivers DriversOf(WinOutlook outlook, Func<string, string> nameOf) =>
        new(
            Round(outlook.DamageNeeded, RateDigits),
            Round(outlook.RoundsToSurvive, RateDigits),
            Math.Round(outlook.DamagePerRound, RateDigits),
            Round(outlook.RoundsNeeded, RateDigits),
            Math.Round(outlook.RoundsLeft, RateDigits),
            outlook.LimitKind,
            outlook.LimitedBy,
            outlook.LimitedBy is { } id ? nameOf(id) : null);

    /// <summary>
    /// The chance at each round start from the first round that has one; a round without one (an objective that was not modelled then)
    /// repeats the one before, so the values line up with their rounds.
    /// </summary>
    private static (int FirstRound, ImmutableArray<double> Values) Series(ImmutableArray<RoundChance> chances)
    {
        var known = chances.Where(c => c.Chance is not null).ToList();
        if (known.Count == 0)
            return (0, []);

        var byRound = chances.ToDictionary(c => c.Round, c => c.Chance);
        var first = known[0].Round;
        var values = ImmutableArray.CreateBuilder<double>();
        var latest = Math.Round(known[0].Chance!.Value, RatioDigits);
        for (var round = first; round <= chances[^1].Round; round++)
        {
            if (byRound.GetValueOrDefault(round) is { } chance)
                latest = Math.Round(chance, RatioDigits);
            values.Add(latest);
        }
        return (first, values.ToImmutable());
    }

    private static double? Round(double? value, int digits) => value is { } number ? Math.Round(number, digits) : null;
}
