using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>
/// The Team synergy tile's journal half (docs/phase-4-play-plan.md §4p, part B): what each character did for the others, from the stats, and what the
/// journal shows one character may have left another unable to do. Pure, like the rest of the state: it finds everything again from the whole
/// segment each time. The advisor's judgement of each turn (part A, kept in <see cref="TeamStore"/> as the background service gets to them)
/// fills the percentages and the turns; before any turn is judged they are empty.
/// </summary>
internal static class TeamTileBuilder
{
    private const string PlayerType = "Player";

    /// <summary>Gains and costs are shown to a hundredth: the review's own figure for a score.</summary>
    private const int Digits = 2;

    /// <param name="characters">The party's characters, each once, in order.</param>
    /// <param name="characterName">A character's name from its class id.</param>
    /// <param name="monsterName">A monster's name from its class id.</param>
    /// <param name="team">The turns judged for the team so far; none when the caller has none to show.</param>
    public static TeamTile Build(
        ScenarioSegment segment,
        ScenarioReport report,
        RulesDatabase? rules,
        ImmutableArray<string> characters,
        Func<string, string> characterName,
        Func<string, string> monsterName,
        TeamSnapshot? team = null)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(report);

        var found = TeamEvidence.HeldBackIn(segment.Lines, RecordedHalfExtractor.Extract(segment.Lines), rules);
        // A turn of a character that is not in the party's list (a summon's owner is, but a journal can name one that left) has no row to sit in.
        var judged = (team ?? TeamSnapshot.Empty).Judgements.Where(judgement => characters.Contains(judgement.ClassId)).ToImmutableArray();
        ImmutableArray<TeamLine> evidence = [.. found.Select(line => Line(line, characterName, monsterName))];
        ImmutableArray<TeamRow> rows = [.. characters.Select(classId => Row(classId, report, found, judged, characterName))];
        ImmutableArray<TeamTurn> turns =
        [
            .. judged
                .OrderBy(judgement => judgement.Round)
                .ThenBy(judgement => characters.IndexOf(judgement.ClassId))
                .Select(judgement => Turn(judgement, characterName)),
        ];
        return new TeamTile("ok", TeamScoring.Share(judged), judged.Length, rows, evidence, turns, (team ?? TeamSnapshot.Empty).Pending);
    }

    private static TeamTurn Turn(TeamJudgement judgement, Func<string, string> characterName) => new(
        judgement.Round,
        judgement.ClassId,
        characterName(judgement.ClassId),
        judgement.Played,
        judgement.BestForTeam,
        Math.Round(judgement.Gain, Digits),
        Math.Round(judgement.Cost, Digits),
        judgement.Selfish,
        Math.Round(judgement.OwnGain, Digits),
        judgement.AimMatched);

    /// <summary>The sentence for a character's costliest selfish turn: what it gained for itself and what the team gave up.</summary>
    private static string Selfish(TeamJudgement judgement) =>
        $"Round {judgement.Round}: gained {Figure(judgement.OwnGain)} more for itself, and the team gave up {Figure(judgement.Cost)}";

    private static string Figure(double value) => Math.Round(value, 1).ToString("0.#", CultureInfo.InvariantCulture);

    private static TeamRow Row(string classId, ScenarioReport report, ImmutableArray<HeldBack> found, ImmutableArray<TeamJudgement> judged, Func<string, string> characterName)
    {
        var key = new ActorKey(classId, PlayerType);
        var stats = report.Actors.TryGetValue(key, out var own) ? own : ActorStats.None(key);
        // The damage of the monsters this character controlled is its own help to the others, though the stats keep it under the monster.
        var controlled = report.Controllers
            .Where(pair => pair.Value == classId)
            .Sum(pair => report.Actors.TryGetValue(pair.Key, out var monster) ? monster.EffectiveDamage : 0);
        var helped = new TeamHelped(stats.HealingGiven, stats.ShieldAssist, stats.DamageAssist, stats.HealAssist, stats.CleanseAssist, stats.RecoverAssist, controlled, stats.KillsBeforeAct);
        var turns = judged.Where(judgement => judgement.ClassId == classId).ToImmutableArray();
        var selfish = turns.Where(judgement => judgement.Selfish).MaxBy(judgement => judgement.Cost);
        return new TeamRow(
            classId,
            characterName(classId),
            TeamScoring.Share(turns),
            turns.Length,
            turns.Count(judgement => judgement.Selfish),
            helped,
            found.Count(line => line.Actor == classId),
            selfish is null ? null : Selfish(selfish));
    }

    private static TeamLine Line(HeldBack found, Func<string, string> characterName, Func<string, string> monsterName)
    {
        var actor = characterName(found.Actor);
        var other = characterName(found.Other);
        return found.Kind switch
        {
            HeldBackKind.NoTargetLeft => new TeamLine(
                "no-target",
                found.Round,
                found.Actor,
                found.Other,
                $"{actor} killed the {monsterName(found.Subject)}, and then {other}'s attack was not made: {other} may have been left without a target"),
            _ => new TeamLine(
                "element",
                found.Round,
                found.Actor,
                found.Other,
                $"{actor} used up {found.Subject.ToLowerInvariant()} before {other}, whose card could have used it"),
        };
    }
}
