using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Journal.Moments;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// The Key moments tile (docs/phase-4-review-plan.md §4k): the moments the events show (<see cref="MomentFinder"/>), sized by what they changed in the
/// win chance (<see cref="MomentImpact"/>), the top three of them, the latest, and every one for the timeline. Pure, like the rest of the state: it
/// finds them again from the whole segment each time.
/// </summary>
internal static class MomentsTileBuilder
{
    private const int TopCount = 3;
    private const int SizeDigits = 1;
    private const int ChanceDigits = 3;

    /// <summary>The latest moment is shown as new while it is from this round or the one before.</summary>
    private const int NewRounds = 1;

    /// <param name="characterName">A character's or summon's name from its class id.</param>
    /// <param name="monsterName">A monster's name from its class id.</param>
    public static MomentsTile Build(ScenarioSegment segment, RulesDatabase? rules, RulesState rulesState, Func<string, string> characterName, Func<string, string> monsterName)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var found = MomentFinder.Find(segment.Events);
        var points = rules is null ? [] : ScenarioOutlook.RoundPoints(segment, rules);
        var sized = MomentImpact.Size(found, points);

        ImmutableArray<MomentRow> all = [.. sized.Select(moment => Row(moment, characterName, monsterName))];
        ImmutableArray<MomentRow> top = [.. MomentImpact.Ranked(sized).Take(TopCount).Select(moment => Row(moment, characterName, monsterName))];
        var newest = sized.Length > 0 && sized[^1].Round >= segment.Round - NewRounds ? all[^1] : null;
        ImmutableArray<MomentChance> series = [.. points.Select(point => new MomentChance(point.Round, point.Point.Outlook.Chance is { } chance ? Math.Round(chance, ChanceDigits) : null))];
        return new MomentsTile(rules is null ? rulesState.ToUnavailableWire() : "ok", top, newest, all, series);
    }

    private static MomentRow Row(KeyMoment moment, Func<string, string> characterName, Func<string, string> monsterName)
    {
        var unit = moment.Unit == MomentUnit.Points ? "points" : "health";
        return new MomentRow(KindOf(moment.Kind), moment.Round, TextOf(moment, characterName, monsterName), Math.Round(moment.Size, SizeDigits), unit, moment.Actor ?? moment.Subject);
    }

    private static string KindOf(MomentKind kind) => kind switch
    {
        MomentKind.KeptIn => "kept-in",
        MomentKind.KillBeforeAct => "kill",
        MomentKind.ShieldSaved => "shield",
        MomentKind.CardsLost => "cards",
        MomentKind.Exhaustion => "exhaustion",
        _ => "swing",
    };

    private static string TextOf(KeyMoment moment, Func<string, string> characterName, Func<string, string> monsterName)
    {
        var actor = moment.Actor is { } by ? characterName(by) : "";
        var subject = moment.Subject is { } target ? (moment.Kind == MomentKind.KillBeforeAct ? monsterName(target) : characterName(target)) : "";
        var amount = moment.Amount.ToString("0.#", CultureInfo.InvariantCulture);
        return moment.Kind switch
        {
            MomentKind.KeptIn => KeptIn(moment, actor, subject, amount),
            MomentKind.KillBeforeAct => $"{actor} killed the {subject} before it acted: {amount} damage was expected of it",
            MomentKind.ShieldSaved => $"A shield took {amount} off a hit that would have downed {subject}",
            MomentKind.CardsLost => $"{subject} lost cards to avoid {amount} damage that would have downed them",
            MomentKind.Exhaustion => $"{subject} was exhausted{(moment.Detail switch { "NoMoreCards" => ": out of cards", "Damage" => " by damage", _ => "" })}",
            _ => string.Create(CultureInfo.InvariantCulture, $"Round {moment.Round} moved the win chance from {Percent(moment.ChanceBefore)}% to {Percent(moment.ChanceAfter)}%"),
        };
    }

    private static string KeptIn(KeyMoment moment, string actor, string subject, string amount)
    {
        var later = moment.Later is > 0 ? $": {subject} dealt {moment.Later} after" : "";
        return moment.Actor == moment.Subject
            ? $"{subject} healed themself for {amount} and stayed in{later}"
            : $"{actor} healed {subject} for {amount}, which kept them in{later}";
    }

    private static string Percent(double? chance) => Math.Round((chance ?? 0) * 100).ToString("0", CultureInfo.InvariantCulture);
}
