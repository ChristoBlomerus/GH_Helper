using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Review;

/// <summary>A moment that can be reviewed, and how: <paramref name="Compute"/> is told how long the advisor may take (its own budget when null).</summary>
public sealed record DueMoment(MomentKey Key, Func<TimeSpan?, ReviewMoment?> Compute);

/// <summary>
/// Predicted against played (docs/phase-4-plan.md §4f). A choice of cards is advised the way F10 advises it, on the live line the choice was
/// made on, and the pair taken is looked up in the ranked list; a turn is advised the same way and the turn played is the first option with the
/// cards and halves it played. What is compared is the choice of cards and halves, not the aim: an option is the best way to play its halves,
/// so a half played with a worse target or move scores as its best version (the review assumes your aim was good).
/// </summary>
public static class ReviewMoments
{
    /// <summary>What a gap must exceed to count as a difference, in health: the tolerance the offline report reads ties with.</summary>
    public const double Tie = 0.05;

    private const int CardsInATurn = 2;

    /// <summary>
    /// Every choice and turn of your characters that the journal has recorded: the ones that are over, since what was played is read from
    /// the lines after them. Characters whose cards are not yours (an ally a sharing choice lists) are not reviewed.
    /// </summary>
    public static ImmutableArray<DueMoment> Due(IReadOnlyList<JournalEvent> events, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(rules);

        var due = ImmutableArray.CreateBuilder<DueMoment>();
        var turns = RecordedTurns.Of(RecordedHalfExtractor.Extract(events));
        foreach (var selection in RecordedSelections.Of(events))
        {
            var players = LiveState.From(selection.Line).Players;
            var choices = selection.Chosen.Select(pair => (ClassId: pair.Key, Chosen: pair.Value))
                .Concat(selection.Rested.Select(classId => (ClassId: classId, Chosen: ImmutableArray<int>.Empty)));
            foreach (var (classId, chosen) in choices)
            {
                if (!players.Any(player => player.ClassId == classId && player.IsMine))
                    continue;
                var (taken, key) = (selection, new MomentKey(selection.Round, classId, ReviewKind.Choice));
                var shortRested = selection.ShortRested.Contains(classId);
                // The character's turn of the round, if it had one: what it did is counted from there.
                int? turnFrom = turns.LastOrDefault(turn => turn.Round == taken.Round && turn.Actor == classId)?.Start.EntriesBefore;
                due.Add(new DueMoment(key, budget => Choice(taken, classId, chosen, rules, events, budget, shortRested: shortRested, turnFrom: turnFrom)));
            }
        }

        foreach (var turn in turns)
        {
            if (turn.Halves.Length != CardsInATurn || turn.Start.BeforeLine is not { } line)
                continue;
            if (!LiveState.From(line).Players.Any(player => player.ClassId == turn.Actor && player.IsMine))
                continue;
            var played = turn;
            due.Add(new DueMoment(new MomentKey(turn.Round, turn.Actor, ReviewKind.Turn), budget => Turn(played, rules, events, budget)));
        }
        return LastOfEach(due.ToImmutable());
    }

    /// <summary>
    /// The game can go back to card selection after a turn has started (an undo, a reload), so a round may be chosen twice, and a character's
    /// turn found twice. The later one is what stood, and a moment is told apart by its key alone, so only it is kept.
    /// </summary>
    private static ImmutableArray<DueMoment> LastOfEach(ImmutableArray<DueMoment> due) =>
        [.. due.GroupBy(moment => moment.Key).Select(group => group.Last())];

    /// <summary>A card choice set against the advice for it; null when there was no advice (the hand was not listed, no map line).</summary>
    /// <param name="chosen">The two cards taken, the first being the one whose initiative counts; empty for a long rest.</param>
    /// <param name="shortRested">The character short rested first, so the pair is looked up among the pairs a short rest opened (from the hand and the discard pile together), not among the hand's.</param>
    /// <param name="turnFrom">The journal line the character's turn of the round opened on; what it did is counted from there. Null when it had no turn.</param>
    public static ReviewMoment? Choice(
        RecordedSelection selection,
        string classId,
        ImmutableArray<int> chosen,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> events,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? monstersReply = null,
        bool shortRested = false,
        int? turnFrom = null)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(events);

        var advice = CardSelectionAdvisor.For(selection, classId, rules, events, monstersReply, budget);
        var choices = advice.Ranked.Choices;
        if (advice.Unavailable is not null || choices.IsEmpty)
            return null;
        if (LiveState.From(selection.Line).Players.FirstOrDefault(player => player.ClassId == classId) is not { } player)
            return null;

        var rested = chosen.IsEmpty;
        var taken = choices.ToList().FindIndex(choice => Took(choice, chosen, rested, shortRested));
        var moment = Judge(
            new MomentKey(selection.Round, classId, ReviewKind.Choice),
            Side(choices[0], player, rules),
            taken < 0 ? null : Side(choices[taken], player, rules),
            taken + 1,
            choices.Length);
        // A rest plays no halves, so there is nothing to predict for it; a short rest does.
        var predicted = taken >= 0 && !choices[taken].Best.Halves.IsEmpty ? ReviewActuals.Predicted(choices[taken].Best) : null;
        var actual = turnFrom is { } from ? ReviewActuals.Of(events, from, selection.Round, classId) : null;
        return moment with { Predicted = predicted, Actual = actual };
    }

    /// <summary>A turn set against the advice for it; null when there was no advice.</summary>
    public static ReviewMoment? Turn(
        RecordedTurn turn,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> events,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? monstersReply = null)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(events);

        var advice = TurnAdvisor.For(turn, rules, events, monstersReply, budget);
        if (advice.Unavailable is not null || advice.Options.IsEmpty || turn.Start.BeforeLine is not { } line)
            return null;
        if (LiveState.From(line).Players.FirstOrDefault(player => player.ClassId == turn.Actor) is not { } player)
            return null;

        var slots = turn.Halves.Select(half => RecordedHalfCheck.SlotPlayed(half, rules)).ToList();
        var taken = slots.Contains(null) ? -1 : advice.Options.ToList().FindIndex(option => Matches(option, turn, slots));
        var moment = Judge(
            new MomentKey(turn.Round, turn.Actor, ReviewKind.Turn),
            Side(advice.Options[0], advice, player, rules),
            taken < 0 ? null : Side(advice.Options[taken], advice, player, rules),
            taken + 1,
            advice.Options.Length);
        return moment with
        {
            Predicted = taken < 0 ? null : ReviewActuals.Predicted(advice.Options[taken]),
            Actual = ReviewActuals.Of(events, turn.Start.EntriesBefore, turn.Round, turn.Actor),
        };
    }

    /// <summary>The verdict on a moment, and its gap.</summary>
    public static ReviewMoment Judge(MomentKey key, ReviewSide advised, ReviewSide? played, int rank, int of)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(advised);

        if (played is null)
            return new ReviewMoment(key, advised, null, 0, of, 0, ReviewVerdict.Unweighed);
        var gap = advised.Score - played.Score;
        var verdict = Math.Abs(gap) <= Tie ? ReviewVerdict.Same : gap > 0 ? ReviewVerdict.Advice : ReviewVerdict.Yours;
        return new ReviewMoment(key, advised, played, rank, of, gap, verdict);
    }

    /// <summary>A scenario's moments in one line's figures.</summary>
    public static ReviewSummary Summarize(IEnumerable<ReviewMoment> moments)
    {
        ArgumentNullException.ThrowIfNull(moments);

        var all = moments.ToList();
        var ahead = all.Where(moment => moment.Verdict == ReviewVerdict.Advice).ToList();
        var largest = ahead.MaxBy(moment => moment.Gap);
        // Only turns, where both figures are known: a choice is the same turn seen from the card choice, and counting it too would count it twice.
        var measured = all.Where(moment => moment.Key.Kind == ReviewKind.Turn && moment.Predicted is not null && moment.Actual is not null).ToList();
        return new ReviewSummary(
            all.Count,
            all.Count(moment => moment.Verdict == ReviewVerdict.Same),
            ahead.Count,
            all.Count(moment => moment.Verdict == ReviewVerdict.Yours),
            all.Count(moment => moment.Verdict == ReviewVerdict.Unweighed),
            ahead.Sum(moment => moment.Gap),
            largest?.Gap ?? 0,
            largest?.Round ?? 0)
        {
            PlayedPredicted = measured.Count == 0 ? null : measured.Select(moment => moment.Predicted!).Aggregate((sum, next) => sum.Plus(next)),
            PlayedActual = measured.Count == 0 ? null : measured.Select(moment => moment.Actual!).Aggregate((sum, next) => sum.Plus(next)),
        };
    }

    private static ReviewSide Side(CardChoiceOption choice, LivePlayer player, RulesDatabase rules)
    {
        var play = choice.Rest is { } rest ? LiveAdvisor.RestPlay(rest, player, rules) : LiveAdvisor.PairPlay(choice.Pair!, player, rules);
        return new ReviewSide(play.Title, play.Cards, play.Lead, play.Rest, choice.Best.Score);
    }

    private static ReviewSide Side(TurnOption option, TurnAdvice advice, LivePlayer player, RulesDatabase rules)
    {
        var title = string.Join(", then ", option.Halves.Select(half => PlayText.HalfName(rules, advice.Cards, half)));
        var play = LiveAdvisor.Play(option, advice.Cards, player, rules, title);
        return new ReviewSide(play.Title, play.Cards, play.Lead, play.Rest, option.Score);
    }

    /// <summary>Whether the option is what was done: a long rest, a short rest and the pair it opened, or a pair from the hand.</summary>
    private static bool Took(CardChoiceOption choice, ImmutableArray<int> chosen, bool longRested, bool shortRested)
    {
        if (longRested)
            return choice.Rest?.Kind == RestKind.Long;
        if (shortRested)
            return choice.Rest is { Kind: RestKind.Short, Pair: { } opened } && IsPair(opened, chosen);
        return choice.Rest is null && choice.Pair is { } pair && IsPair(pair, chosen);
    }

    private static bool IsPair(CardPair pair, ImmutableArray<int> chosen) =>
        chosen.Length == CardsInATurn && new[] { pair.First.Id, pair.Second.Id }.Order().SequenceEqual(chosen.Order());

    /// <summary>The option plays the cards the turn played, the halves it played, in the order it played them.</summary>
    internal static bool Matches(TurnOption option, RecordedTurn turn, IReadOnlyList<HalfSlot?> slots) =>
        option.Halves.Length == turn.Halves.Length
        && option.Halves.Select((half, index) => half.CardId == turn.Halves[index].CardId && half.Slot == slots[index]).All(same => same);
}
