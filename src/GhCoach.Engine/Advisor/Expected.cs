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
internal sealed class Expected(MonsterReply reply, LiveBoard board)
{
    // The same few sets of conditions are asked about again and again; the pairs of a hand are weighed on several threads that share this.
    private readonly ConcurrentDictionary<string, Coming> _known = new(StringComparer.Ordinal);

    /// <param name="state">The state asking, which says which monsters have had their turn.</param>
    /// <param name="applied">The conditions on monsters to take into account.</param>
    public Coming With(TurnState state, ImmutableDictionary<string, ImmutableArray<string>> applied)
    {
        bool YetToAct(string monster) => !state.Acted.Contains(monster);
        var dying = Wounds.DieBeforeActing(board, applied, state.Acted);
        return _known.GetOrAdd(
            Disables.KeyOf(applied, YetToAct) + Wounds.KeyOf(dying),
            _ => Coming.WeighedBy(Disables.Applied(reply, applied, YetToAct), board, dying.IsEmpty ? null : monster => dying.Contains(monster) ? 0.0 : 1.0));
    }
}
