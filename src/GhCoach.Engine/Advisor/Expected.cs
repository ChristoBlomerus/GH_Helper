using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What the monsters are expected to do on one board this round, asked about with whatever conditions the plays put on them
/// (docs/phase-3-plan.md §3h). Only a monster yet to act is changed: one that has had its turn does nothing more this round. A wounded
/// monster on 1 health that is yet to act dies before it does anything (<see cref="Wounds"/>).
/// </summary>
/// <param name="reply">What the monsters are expected to do on <paramref name="board"/>.</param>
/// <param name="board">The board asked about.</param>
/// <param name="replyOn">What they are expected to do on another board, for the forecast to be made again without a summon (§3k); null when it can't be.</param>
internal sealed class Expected(MonsterReply reply, LiveBoard board, Func<LiveBoard, MonsterReply>? replyOn = null)
{
    // The same few sets of conditions are asked about again and again; the pairs of a hand are weighed on several threads that share this.
    private readonly ConcurrentDictionary<string, Coming> _known = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Expected> _onElements = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Expected> _onBoards = new(StringComparer.Ordinal);

    /// <summary>
    /// The same asked about another board, such as one with a summon a play places on it (§3q); this one when the forecast can't be made
    /// again.
    /// </summary>
    public Expected OnBoard(LiveBoard other) =>
        replyOn is null
            ? this
            : _onBoards.GetOrAdd(GreedyTurn.ExposureCache.KeyOf(other), _ => new Expected(replyOn(other), other, replyOn));

    /// <summary>
    /// The same with other elements on the board, which changes what a monster that takes one does (docs/phase-3-completion-plan.md §3o);
    /// this one when the elements are the same, or the forecast can't be made again.
    /// </summary>
    public Expected On(ElementBoard elements) =>
        replyOn is null || elements == board.Elements
            ? this
            : _onElements.GetOrAdd(
                elements.Key(),
                _ =>
                {
                    var other = board with { Elements = elements };
                    return new Expected(replyOn(other), other, replyOn);
                });

    /// <param name="state">The state asking, which says which monsters have had their turn.</param>
    /// <param name="applied">The conditions on monsters to take into account.</param>
    public Coming With(TurnState state, ImmutableDictionary<string, ImmutableArray<string>> applied)
    {
        var acted = state.Acted;
        var dying = Wounds.DieBeforeActing(board, applied, acted);
        return _known.GetOrAdd(
            Disables.KeyOf(applied, monster => !acted.Contains(monster)) + Wounds.KeyOf(dying),
            _ => Made(reply, board, applied, acted, dying));
    }

    /// <summary>The forecast made from <paramref name="from"/>, the reply for <paramref name="on"/>, which can be made again without figures.</summary>
    private Coming Made(
        MonsterReply from,
        LiveBoard on,
        ImmutableDictionary<string, ImmutableArray<string>> applied,
        ImmutableHashSet<string> acted,
        ImmutableHashSet<string> dying)
    {
        var coming = Coming.WeighedBy(
            Disables.Applied(from, applied, monster => !acted.Contains(monster)),
            on,
            dying.IsEmpty ? null : monster => dying.Contains(monster) ? 0.0 : 1.0);
        return replyOn is null
            ? coming
            : coming.RemadeBy(figures =>
            {
                var rest = Coming.BoardWithout(on, figures);
                return Made(replyOn(rest), rest, applied, acted, dying);
            });
    }
}
