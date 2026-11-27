using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>
/// Compares the advisor's AI for summons with what the game's summons did on their own turns (docs/phase-3-plan.md §3j, A3). Each turn is
/// predicted as the advisor predicts it, from the live line before it, the songs that line shows and the summon's stats in the export, and
/// agrees when the hex the summon ended on and the monsters it attacked are among the plays the AI allows.
/// </summary>
public static class SummonAgreement
{
    private const int NoCard = 0;

    public static AgreementReport Run(IReadOnlyList<RecordedSummonTurn> turns, IReadOnlyList<JournalEvent> entries, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(turns);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(rules);
        return new AgreementReport(MonsterRules.Observed, [.. turns.Select(turn => Check(turn, entries, rules))]);
    }

    private static TurnResult Check(RecordedSummonTurn turn, IReadOnlyList<JournalEvent> entries, RulesDatabase rules)
    {
        TurnResult Skip(string why) => new(turn.Round, turn.ClassId, NoCard, TurnOutcome.Skipped, why, false);

        if (turn.Map is not { } map)
            return Skip("no map line before the turn");
        if (turn.After is not { } after)
            return Skip("journal ends inside the turn");
        if (!rules.Summons.TryGetValue(turn.ClassId, out var summon))
            return Skip($"summon {turn.ClassId} not in the rules export");

        var play = SummonTurn.Of(summon);
        if (play.NotCounted.Contains(SummonTurn.AttackName) || play.NotCounted.Contains(SummonTurn.MoveName))
            return Skip($"the advisor does not play the {turn.ClassId}'s {string.Join(" and ", play.NotCounted)}");

        var candidates = turn.Before.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(pair => pair.Figure.Role == FigureRole.HeroSummon && pair.Figure.ClassId == turn.ClassId)
            .ToList();
        if (candidates.Count == 0)
            return Skip("acting summon not in the live line");
        if (Resolve(turn, after, candidates, out var endTile, out var ambiguous) is not { Count: > 0 } actors)
            return Skip("could not tell which summon acted, or it did not survive its turn");

        var before = PlayedHistory.Before(entries, turn.EntriesBefore);
        var initiativeOf = SummonAi.MonsterInitiative(rules, MonsterDeckTracker.From(rules, before, turn.Round));
        var grid = BoardGrid.From(map, turn.Before.Figures.Select(figure => (figure.X, figure.Y)));
        var owner = OwnerOf(turn, rules);
        var bonus = SongsBefore(before, rules).BonusFor(turn.ClassId);
        var farthest = play.Move == 0 ? 0 : play.Move + bonus.Move;
        var reaching = play.Attack is { } printed ? LegalPlays.Boosted(printed, bonus) : null;

        // With two summons of a class standing still, either may have acted: the turn agrees if the AI agrees for one of them.
        (TurnOutcome Outcome, string Detail, string Board)? first = null;
        foreach (var (figure, index) in actors)
        {
            var idle = figure.Has("Stun") || figure.Has("Sleep");
            var move = idle || figure.Has("Immobilize") ? 0 : farthest;
            var attack = idle || figure.Has("Disarm") ? null : reaching;
            var action = SummonAi.ActionOf(figure, move, play.Flying, attack);
            var (built, plays, returns) = SummonAi.Turn(grid, turn.Before, index, action, initiativeOf, owner);
            var end = endTile ?? (figure.X, figure.Y);
            var (outcome, detail) = Compare(turn, built, figure, Made(action, returns), plays, end);
            if (outcome == TurnOutcome.Agree)
                return new TurnResult(turn.Round, turn.ClassId, NoCard, TurnOutcome.Agree, "", ambiguous);
            // The cards the monsters drew show only as they act, later in the round, so these are read from the rest of it too.
            IReadOnlyList<JournalEvent> wholeRound = [.. before, .. entries.Skip(turn.EntriesBefore).TakeWhile(entry => entry.Round < 1 || entry.Round == turn.Round)];
            var drawn = SummonAi.MonsterInitiative(rules, MonsterDeckTracker.From(rules, wholeRound, turn.Round));
            detail += Agrees(turn, grid, index, action, drawn, owner, end)
                ? " (agrees with the cards the monsters drew that round, which the advisor can't see before they act)"
                : Explanation(turn, grid, index, action, initiativeOf, owner, returns, end);
            first ??= (outcome, detail, SituationPrinter.Print(built, turn.Before));
        }
        return new TurnResult(turn.Round, turn.ClassId, NoCard, first!.Value.Outcome, first.Value.Detail, ambiguous, first.Value.Board);
    }

    /// <summary>The songs the last live line before the turn shows, which the advisor plays the summon with.</summary>
    private static SongBoard SongsBefore(IReadOnlyList<JournalEvent> before, RulesDatabase rules) =>
        before.LastOrDefault(entry => entry.Kind == JournalKind.Live) is { } live
            ? SongBoard.From(rules, LiveState.From(live).Players)
            : SongBoard.None;

    /// <summary>The place among the figures of the character whose summon acted; null when the export names none or they are not on the board.</summary>
    private static int? OwnerOf(RecordedSummonTurn turn, RulesDatabase rules)
    {
        if (!SummonOwners.Of(rules).TryGetValue(turn.ClassId, out var ownerClass))
            return null;
        for (var index = 0; index < turn.Before.Figures.Length; index++)
        {
            if (turn.Before.Figures[index] is { Role: FigureRole.Player } player && player.ClassId == ownerClass)
                return index;
        }
        return null;
    }

    /// <summary>The action as it was made: a summon on its way back to its owner attacks nobody.</summary>
    private static MonsterAction Made(MonsterAction action, bool returns) => returns ? action with { Targets = 0 } : action;

    /// <summary>
    /// What would have made the turn agree, to follow a miss: the move the game logged, or refusing the return to its owner, which the game
    /// asks the player about and the advisor takes as accepted. Empty when neither would.
    /// </summary>
    private static string Explanation(
        RecordedSummonTurn turn,
        BoardGrid grid,
        int index,
        MonsterAction action,
        Func<BoardFigure, int> initiativeOf,
        int? owner,
        bool returns,
        (int X, int Y) end)
    {
        var logged = turn.MoveStrength ?? action.Move;
        if (logged != action.Move && Agrees(turn, grid, index, action with { Move = logged }, initiativeOf, owner, end))
            return " (agrees with the logged move)";

        var figure = turn.Before.Figures[index];
        return returns && turn.TargetsHit.IsEmpty && end == (figure.X, figure.Y)
            ? " (agrees if you skipped the return, keeping it where it is)"
            : "";
    }

    private static bool Agrees(RecordedSummonTurn turn, BoardGrid grid, int index, MonsterAction action, Func<BoardFigure, int> initiativeOf, int? owner, (int X, int Y) end)
    {
        var (built, plays, returns) = SummonAi.Turn(grid, turn.Before, index, action, initiativeOf, owner);
        return Compare(turn, built, turn.Before.Figures[index], Made(action, returns), plays, end).Outcome == TurnOutcome.Agree;
    }

    /// <summary>
    /// Which summon of the class acted: the one whose tile is gone from the live line after the turn. One that stayed put can be any of
    /// them, so all are returned. None when a summon of the class is gone, since where it ended is not known.
    /// </summary>
    private static List<(BoardFigure Figure, int Index)>? Resolve(
        RecordedSummonTurn turn,
        LiveBoard after,
        List<(BoardFigure Figure, int Index)> candidates,
        out (int X, int Y)? endTile,
        out bool ambiguous)
    {
        endTile = null;
        ambiguous = false;
        var landed = after.Figures
            .Where(figure => figure.Role == FigureRole.HeroSummon && figure.ClassId == turn.ClassId)
            .Select(figure => (figure.X, figure.Y))
            .ToList();
        if (landed.Count != candidates.Count)
            return null;

        var removed = candidates.Select(candidate => (candidate.Figure.X, candidate.Figure.Y)).ToList();
        foreach (var tile in landed)
            removed.Remove(tile);
        var added = landed.ToList();
        foreach (var candidate in candidates)
            added.Remove((candidate.Figure.X, candidate.Figure.Y));

        if (removed.Count == 1 && added.Count == 1)
        {
            endTile = added[0];
            return [.. candidates.Where(candidate => (candidate.Figure.X, candidate.Figure.Y) == removed[0])];
        }
        if (removed.Count != 0 || added.Count != 0)
            return null;
        ambiguous = candidates.Count > 1;
        return candidates;
    }

    private static (TurnOutcome Outcome, string Detail) Compare(
        RecordedSummonTurn turn,
        BuiltSituation built,
        BoardFigure summon,
        MonsterAction action,
        IReadOnlyList<MonsterMove> plays,
        (int X, int Y) endTile)
    {
        var endHex = built.HexOf(endTile.X, endTile.Y);
        var actual = turn.TargetsHit.Distinct().Order().ToList();
        var figureByHex = turn.Before.Figures
            .GroupBy(figure => built.HexOf(figure.X, figure.Y))
            .ToDictionary(group => group.Key, group => group.First().ClassId);

        // A summon with no attack makes none, whatever the AI would have aimed at to choose where to go.
        List<string> NamesOf(MonsterMove move) =>
            action.Targets == 0 ? [] : [.. move.Targets.Select(hex => figureByHex.GetValueOrDefault(hex, "?")).Distinct().Order()];

        var landing = plays.Where(move => move.Destinations.Contains(endHex)).ToList();
        if (landing.Any(move => NamesOf(move).SequenceEqual(actual)))
            return (TurnOutcome.Agree, "");

        string Tile(int hex)
        {
            var (x, y) = built.TileOf(hex);
            return $"({x},{y})";
        }

        var predicted = string.Join(" or ", plays.Select(move => $"to {string.Join("/", move.Destinations.Select(Tile))} hitting [{string.Join(",", NamesOf(move))}]"));
        var conditions = summon.Conditions.IsDefaultOrEmpty ? "" : $" [{string.Join(",", summon.Conditions)}]";
        var logged = turn.MoveStrength is { } strength && strength != action.Move ? $" (the game logged a move of {strength})" : "";
        var detail = $"{summon.ClassId}{conditions} move {action.Move}{logged} range {action.Range}: went from ({summon.X},{summon.Y}) to ({endTile.X},{endTile.Y}) hitting [{string.Join(",", actual)}]; AI: {predicted}";
        if (landing.Count == 0)
            return (actual.Count == 0 || plays.Any(move => NamesOf(move).SequenceEqual(actual)) ? TurnOutcome.MoveDiffers : TurnOutcome.MoveAndTargetsDiffer, detail);
        return (TurnOutcome.TargetsDiffer, detail);
    }
}
