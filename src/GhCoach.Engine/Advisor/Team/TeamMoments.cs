using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Team;

/// <summary>A turn judged for the team, or why it was not: nothing was judged when <paramref name="Judgement"/> is null.</summary>
public sealed record TeamOutcome(TeamJudgement? Judgement, string? Why)
{
    /// <summary>How long the advisor took to find the turns, which the review pays as well.</summary>
    public TimeSpan Search { get; init; }

    /// <summary>How long the turns weighed took to play out with the allies after them, which is what judging for the team adds.</summary>
    public TimeSpan Playout { get; init; }

    public static TeamOutcome Not(string why) => new(null, why);
}

/// <summary>A turn that can be judged for the team: <paramref name="Judge"/> is told how long the advisor may take over its search (its own budget when null).</summary>
public sealed record DueTeamTurn(MomentKey Key, Func<TimeSpan?, TeamOutcome> Judge)
{
    /// <summary>The judgement, or null when there was none to make.</summary>
    public TeamJudgement? Compute(TimeSpan? budget) => Judge(budget).Judgement;
}

/// <summary>
/// The turns of every character whose cards are listed, judged for the team (docs/phase-4-play-plan.md §4p, part A). The review (§4f) sets
/// the turns of yours against the advice; this takes the same turns, and the allies' as well, and plays each candidate out with the allies
/// still to act after it (<see cref="PartyTurn.Rank"/>), so what a turn did for the others shows in what the round comes to. It judges turns
/// only, not card choices, and a turn only when it can see the whole round after it.
/// </summary>
public static class TeamMoments
{
    private const int CardsInATurn = 2;

    /// <summary>
    /// The time a character yet to act may take to search its turn in a playout. The live advice gives 100 ms (<see cref="PartyFollowUp.TurnBudget"/>),
    /// which is too little for a figure to stand on: on the saved journals 6 of 87 turns judged three times gave costs that differed by more than
    /// half a point of health, 1 at 400 ms and none at 1,000 ms. The playouts' p95 was 432, 859 and 987 ms, so 400 ms is kept for the
    /// background judging, which can wait.
    /// </summary>
    public static readonly TimeSpan DefaultPlayoutBudget = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Every turn the journal has recorded that can be judged: the character's cards are listed, and so are the round cards of every character
    /// that acts after it. A turn that would leave an ally out of the playout is not judged, since the figure would be wrong; a character
    /// whose hand is hidden has no turn here, and its figures stay empty.
    /// </summary>
    public static ImmutableArray<DueTeamTurn> Due(IReadOnlyList<JournalEvent> events, RulesDatabase rules, TimeSpan? playoutBudget = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(rules);

        var turns = RecordedTurns.Of(RecordedHalfExtractor.Extract(events));
        var due = new List<DueTeamTurn>();
        foreach (var turn in turns)
        {
            if (turn.Halves.Length != CardsInATurn || turn.Start.BeforeLine is not { } line)
                continue;
            if (!CanSeeTheRound(turn, turns, LiveState.From(line).Players, rules))
                continue;
            var played = turn;
            due.Add(new DueTeamTurn(new MomentKey(turn.Round, turn.Actor, ReviewKind.Turn), budget => Judge(played, rules, events, budget, playoutBudget: playoutBudget)));
        }

        // The game can go back to card selection after a turn has started, so a turn can be found twice: the later one is what stood.
        return [.. due.GroupBy(moment => moment.Key).Select(group => group.Last())];
    }

    /// <summary>The character's own cards are on the line, and so are those of every character whose turn comes after it this round.</summary>
    private static bool CanSeeTheRound(RecordedTurn turn, IReadOnlyList<RecordedTurn> turns, ImmutableArray<LivePlayer> players, RulesDatabase rules)
    {
        bool Listed(string classId) =>
            players.FirstOrDefault(player => player.ClassId == classId) is { } player
            && player.RoundCards.Length == CardsInATurn
            && player.RoundCards.All(rules.AbilityCards.ContainsKey);

        var after = turns
            .Where(other => other.Round == turn.Round && other.Actor != turn.Actor && other.Start.EntriesBefore > turn.Start.EntriesBefore)
            .Select(other => other.Actor)
            .Distinct();
        return Listed(turn.Actor) && after.All(Listed);
    }

    /// <summary>A turn judged for the team; null when it cannot be (see <see cref="Judge"/> for why).</summary>
    public static TeamJudgement? Turn(
        RecordedTurn turn,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> events,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? monstersReply = null) =>
        Judge(turn, rules, events, budget, monstersReply).Judgement;

    /// <summary>
    /// A turn judged for the team, or the reason it was not: there was no advice, the play is not one the advisor weighed or can read, there
    /// was only one turn to weigh, or there was no team choice in the turn (every turn weighed came to the same for the others).
    /// </summary>
    public static TeamOutcome Judge(
        RecordedTurn turn,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> events,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? monstersReply = null,
        TimeSpan? playoutBudget = null)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(events);

        var clock = Stopwatch.StartNew();
        var advice = TurnAdvisor.For(turn, rules, events, monstersReply, budget);
        var search = clock.Elapsed;
        if (advice.Unavailable is { } unavailable)
            return TeamOutcome.Not($"no advice: {unavailable}") with { Search = search };
        if (advice.Options.IsEmpty || turn.Start.BeforeLine is not { } line || turn.Start.Map is not { } map)
            return TeamOutcome.Not("no turn was weighed") with { Search = search };

        var slots = turn.Halves.Select(half => RecordedHalfCheck.SlotPlayed(half, rules)).ToList();
        if (slots.Contains(null))
            return TeamOutcome.Not("the play is not one the advisor can read") with { Search = search };
        if (PlayedOption(advice, turn, slots) is not var (playedOption, aimMatched) || playedOption.End is null)
            return TeamOutcome.Not("the advisor did not weigh the turn that was played") with { Search = search };

        var ask = new PartyAsk(map, turn.Start.Before, turn.Round, rules, LiveState.From(line).Players, PlayedHistory.Before(events, turn.Start.EntriesBefore));
        var candidates = PartyTurn.Candidates(advice.Options, advice.Variants);
        var weighed = candidates.Contains(playedOption) ? candidates : candidates.Add(playedOption);
        if (weighed.Length < 2)
            return TeamOutcome.Not("only one turn to weigh") with { Search = search };

        clock.Restart();
        var playout = new RoundPlayout(new PlayoutRound(map, ask.Board, rules, ask.Players, ask.Before), playoutBudget ?? DefaultPlayoutBudget);
        var ranked = PartyTurn.Rank(playout, turn.Actor, advice.Cards[0].Initiative, weighed, PartyFollowUp.Allies(ask, turn.Actor), PartyFollowUp.DrawnCards(ask.Board));
        var ranking = clock.Elapsed;
        var titles = Titles(ranked.Select(entry => entry.Option).ToList(), advice, turn.Start.Before.Figures, rules, playedOption);
        var scored = ranked
            .Select((entry, index) => new TeamCandidate(titles[index], Own(entry.Option), entry.Value, ReferenceEquals(entry.Option, playedOption)))
            .ToList();
        var times = new TeamOutcome(null, null) { Search = search, Playout = ranking };
        return TeamScoring.Judge(new MomentKey(turn.Round, turn.Actor, ReviewKind.Turn), scored, aimMatched) is { } judgement
            ? times with { Judgement = judgement }
            : times with { Why = "no team choice in the turn" };
    }

    /// <summary>
    /// The turn the advisor weighed that is the one that was played: the one with its cards and halves that hit the monsters the journal shows
    /// were damaged in the turn (told apart by their guids). With none of them matching, the best with those halves stands in, and the turn is
    /// marked so. Null when the advisor weighed no turn with those halves.
    /// </summary>
    internal static (TurnOption Option, bool AimMatched)? PlayedOption(TurnAdvice advice, RecordedTurn turn, IReadOnlyList<HalfSlot?> slots)
    {
        var same = advice.Options.Concat(advice.Variants).Where(option => ReviewMoments.Matches(option, turn, slots)).ToList();
        if (same.Count == 0)
            return null;

        var aimed = turn.Halves.SelectMany(half => half.Victims).Select(victim => victim.Guid).ToHashSet(StringComparer.Ordinal);
        var figures = turn.Start.Before.Figures;
        var exact = same.Where(option => Hit(option, figures).SetEquals(aimed)).ToList();
        return exact.Count > 0 ? (exact.MaxBy(option => option.Score)!, true) : (same.MaxBy(option => option.Score)!, false);
    }

    /// <summary>The guids of the monsters the turn's attacks are expected to damage.</summary>
    private static HashSet<string> Hit(TurnOption option, ImmutableArray<BoardFigure> figures) =>
        option.Halves
            .SelectMany(half => half.Value.Hits)
            .Where(hit => !hit.ByPushAlone && hit.Damage > 0 && hit.Figure >= 0 && hit.Figure < figures.Length)
            .Select(hit => figures[hit.Figure].Guid)
            .Where(guid => guid.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The character's own part of a turn, in health: the damage its halves deal (the health the targets lose, so never more than they had)
    /// and what they heal on the character itself. What it does for the others is the rest of what the round comes to.
    /// </summary>
    internal static double Own(TurnOption option) =>
        option.Halves.Sum(half => half.Value.Damage + half.Value.Heals.Where(heal => heal.Figure == half.Value.Attacker).Sum(heal => heal.Amount * heal.Share));

    /// <summary>
    /// The turns' names, as the Review names a play. Two turns weighed can be the same cards and halves played differently, which the name
    /// does not say: those are told apart by the monsters they hit and the tile the character ends on, so that a line that reads "best for the
    /// team: the same turn" can say what differed.
    /// </summary>
    private static List<string> Titles(IReadOnlyList<TurnOption> options, TurnAdvice advice, ImmutableArray<BoardFigure> figures, RulesDatabase rules, TurnOption played)
    {
        var names = options.Select(option => string.Join(", then ", option.Halves.Select(half => PlayText.HalfName(rules, advice.Cards, half)))).ToList();
        var shared = names.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var titles = names.Select((name, index) => shared.Contains(name) ? $"{name} ({Played(options[index], figures, rules)})" : name).ToList();
        return Untied(titles, [.. options.Select(option => ReferenceEquals(option, played))]);
    }

    /// <summary>
    /// Titles that are still the same after the monsters hit and the tile ended on: two turns can differ in what no title says (the path walked,
    /// where a summon was put). The one played says so and the others are numbered, so a line never reads "best for the team: the same turn".
    /// </summary>
    internal static List<string> Untied(IReadOnlyList<string> titles, IReadOnlyList<bool> played)
    {
        var result = titles.ToList();
        foreach (var group in titles.Select((title, index) => (Title: title, Index: index)).GroupBy(entry => entry.Title).Where(group => group.Count() > 1))
        {
            var others = group.Count(entry => !played[entry.Index]);
            var number = 0;
            foreach (var (title, index) in group)
                result[index] = played[index] ? $"{title} (as played)" : others > 1 ? $"{title} (another way {++number})" : $"{title} (another way)";
        }
        return result;
    }

    /// <summary>What a turn did that its name does not say: the monsters it hit, and the tile its character ends on.</summary>
    private static string Played(TurnOption option, ImmutableArray<BoardFigure> figures, RulesDatabase rules)
    {
        var parts = new List<string>();
        var hit = option.Halves
            .SelectMany(half => half.Value.Hits)
            .Where(blow => !blow.ByPushAlone && blow.Damage > 0 && blow.Figure >= 0 && blow.Figure < figures.Length)
            .Select(blow => figures[blow.Figure])
            .DistinctBy(figure => figure.Id)
            .Select(figure => $"the {ActorNames.OfMonster(rules, figure.ClassId)} at ({figure.X},{figure.Y})")
            .ToList();
        if (hit.Count > 0)
            parts.Add($"hitting {string.Join(" and ", hit)}");
        if (option.End is { } end)
            parts.Add($"ending at ({end.State.Actor.X},{end.State.Actor.Y})");
        return parts.Count == 0 ? "another way" : string.Join(", ", parts);
    }
}
