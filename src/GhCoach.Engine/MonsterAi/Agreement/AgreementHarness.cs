using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi.Agreement;

public enum TurnOutcome
{
    /// <summary>The recorded move and targets are among the solver's plays.</summary>
    Agree,

    /// <summary>The monster ended on a hex no play allows (its targets match one that does not, or it attacked nobody).</summary>
    MoveDiffers,

    /// <summary>The monster ended where a play allows, but it hit other targets.</summary>
    TargetsDiffer,

    MoveAndTargetsDiffer,

    /// <summary>The harness does not model this card (summons, pushes, a second attack) or the data was incomplete; nothing was compared.</summary>
    Skipped,
}

/// <param name="Detail">Why it was skipped, or what the solver predicted against what happened.</param>
/// <param name="Ambiguous">The acting monster could not be told apart from others of its class standing still; the best matching candidate was used.</param>
/// <param name="Board">The board the solver saw, drawn as text, for a turn that did not agree.</param>
public sealed record TurnResult(int Round, string ClassId, int CardId, TurnOutcome Outcome, string Detail, bool Ambiguous, string? Board = null);

public sealed record AgreementReport(MonsterRules Rules, ImmutableArray<TurnResult> Turns)
{
    public int Compared => Turns.Count(t => t.Outcome != TurnOutcome.Skipped);

    public int Agreed => Turns.Count(t => t.Outcome == TurnOutcome.Agree);

    /// <summary>Agreeing turns whose actor was a guess among identical monsters standing still: they count as agreed, but could hide a miss.</summary>
    public int AgreedAmbiguously => Turns.Count(t => t.Outcome == TurnOutcome.Agree && t.Ambiguous);

    /// <summary>Share of compared turns that agree, 0 to 1; 0 when nothing was compared.</summary>
    public double Agreement => Compared == 0 ? 0 : (double)Agreed / Compared;

    /// <summary>Share of compared turns where the actor was certain and the solver agreed.</summary>
    public double StrictAgreement => Compared == 0 ? 0 : (double)(Agreed - AgreedAmbiguously) / Compared;
}

/// <summary>
/// Compares the monster-AI port with what the game's monsters did: for each recorded enemy turn it rebuilds the board from the
/// <c>map</c> line and the <c>live</c> line before the turn, solves it, and checks that the hex the monster ended on and the characters
/// it attacked are among the solver's plays.
/// </summary>
public static class AgreementHarness
{
    public static AgreementReport Run(IReadOnlyList<RecordedMonsterTurn> turns, RulesDatabase rules, MonsterRules ai)
    {
        ArgumentNullException.ThrowIfNull(turns);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(ai);
        return new AgreementReport(ai, [.. turns.Select(turn => Check(turn, rules, ai))]);
    }

    private static TurnResult Check(RecordedMonsterTurn turn, RulesDatabase rules, MonsterRules ai)
    {
        TurnResult Skip(string why) => new(turn.Round, turn.ClassId, turn.CardId, TurnOutcome.Skipped, why, false);

        if (turn.Map is null)
            return Skip("no map line before the turn");
        if (turn.After is null)
            return Skip("journal ends inside the turn");

        var candidates = turn.Before.Figures
            .Select((figure, index) => (figure, index))
            .Where(pair => pair.figure.Role == FigureRole.Monster && pair.figure.ClassId == turn.ClassId && pair.figure.Faction == "enemy")
            .ToList();
        if (candidates.Count == 0)
            return Skip("acting monster not in the live line");

        var actors = Resolve(turn, candidates, out var endTile, out var ambiguous);
        if (actors.Count == 0)
            return Skip("could not tell which monster acted");

        // With identical monsters standing still, any of them may have acted: the turn agrees if the solver agrees for one of them.
        (TurnOutcome Outcome, string Detail, string Board)? first = null;
        foreach (var (figure, index) in actors)
        {
            var action = MonsterActionBuilder.Build(rules, figure, turn.CardId, turn.MoveStrength);
            if (action.Action is null)
                return Skip(action.Unsupported!);

            var built = SituationBuilder.Build(turn.Map, turn.Before, index, action.Action, ai, other => FigureInitiative.Of(rules, turn.Before.Figures, other));
            var plays = MonsterSolver.Solve(built.Situation);
            var (outcome, detail) = Compare(turn, built, figure, plays, endTile ?? (figure.X, figure.Y));
            if (outcome == TurnOutcome.Agree)
                return new TurnResult(turn.Round, turn.ClassId, turn.CardId, TurnOutcome.Agree, "", ambiguous);
            first ??= (outcome, detail, SituationPrinter.Print(built, turn.Before));
        }
        return new TurnResult(turn.Round, turn.ClassId, turn.CardId, first!.Value.Outcome, first.Value.Detail, ambiguous, first.Value.Board);
    }

    /// <summary>
    /// Finds the acting monster among the live line's monsters of its class: the one whose tile is gone from the live line after the
    /// turn. A monster that stayed put can be any of them, so all are returned and the one that fits is used.
    /// </summary>
    internal static List<(BoardFigure Figure, int Index)> Resolve(
        RecordedMonsterTurn turn,
        List<(BoardFigure Figure, int Index)> candidates,
        out (int X, int Y)? endTile,
        out bool ambiguous)
    {
        endTile = null;
        ambiguous = false;

        // A journal written with monster ids names the acting monster exactly.
        if (turn.Guid.Length > 0 && candidates.Where(c => c.Figure.Guid == turn.Guid).ToList() is { Count: 1 } named)
        {
            var landed = turn.After!.Figures.FirstOrDefault(f => f.Guid == turn.Guid);
            if (landed is null)
                return [];
            endTile = (landed.X, landed.Y);
            return named;
        }

        var after = turn.After!.Figures
            .Where(f => f.Role == FigureRole.Monster && f.ClassId == turn.ClassId && f.Faction == "enemy")
            .Select(f => (f.X, f.Y))
            .ToList();
        var before = candidates.Select(c => (c.Figure.X, c.Figure.Y)).ToList();

        var removed = before.ToList();
        foreach (var tile in after)
            removed.Remove(tile);
        var added = after.ToList();
        foreach (var tile in before)
            added.Remove(tile);

        if (removed.Count == 1 && added.Count == 1)
        {
            endTile = added[0];
            return [.. candidates.Where(c => (c.Figure.X, c.Figure.Y) == removed[0])];
        }
        if (removed.Count == 0 && added.Count == 0)
        {
            ambiguous = candidates.Count > 1;
            return candidates;
        }
        return [];
    }

    private static (TurnOutcome Outcome, string Detail) Compare(
        RecordedMonsterTurn turn,
        BuiltSituation built,
        BoardFigure actor,
        IReadOnlyList<MonsterMove> plays,
        (int X, int Y) endTile)
    {
        var endHex = built.HexOf(endTile.X, endTile.Y);
        var actual = turn.TargetsHit.Distinct().Order().ToList();

        var figureByHex = turn.Before.Figures
            .GroupBy(f => built.HexOf(f.X, f.Y))
            .ToDictionary(g => g.Key, g => g.First().ClassId);

        List<string> NamesOf(HexSet targets) =>
            [.. targets.Select(hex => figureByHex.GetValueOrDefault(hex, "?")).Distinct().Order()];

        var landing = plays.Where(p => p.Destinations.Contains(endHex)).ToList();
        if (landing.Count > 0 && landing.Any(p => NamesOf(p.Targets).SequenceEqual(actual)))
            return (TurnOutcome.Agree, "");

        string Where(IEnumerable<int> hexes) => string.Join(" ", hexes.Select(hex => Tile(built, hex)));
        var predicted = string.Join(" or ", plays.Select(p =>
            $"to {string.Join("/", p.Destinations.Select(h => Tile(built, h)))} hitting [{string.Join(",", NamesOf(p.Targets))}] at {Where(p.Targets)}"
            + (p.AoePatterns.Count > 0 ? $" area {string.Join(" | ", p.AoePatterns.Select(pattern => Where(pattern)))}" : "")));
        var action = built.Situation.Monster;
        var conditions = actor.Conditions.Length == 0 ? "" : $" [{string.Join(",", actor.Conditions)}]";
        var detail = $"{actor.ClassId}{conditions} move {action.Move} range {action.Range} targets {action.Targets}{(action.IsAoe ? " area" : "")}: went to {endTile} hitting [{string.Join(",", actual)}]; solver: {predicted}";
        if (landing.Count == 0)
            return (actual.Count == 0 || plays.Any(p => NamesOf(p.Targets).SequenceEqual(actual)) ? TurnOutcome.MoveDiffers : TurnOutcome.MoveAndTargetsDiffer, detail);
        return (TurnOutcome.TargetsDiffer, detail);
    }

    private static string Tile(BuiltSituation built, int hex)
    {
        var (x, y) = built.TileOf(hex);
        return $"({x},{y})";
    }
}
