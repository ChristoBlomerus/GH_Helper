using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What a play does now, for the plays made from one state with the same shields up: its damage and healing, the damage still to take that its
/// shields, its song, its cures and the conditions it puts on monsters take off (and the Poison it puts on the party and the health it gives a
/// summon add), what the song it sings deals or heals more than the one it replaces, what the song or the conditions do for next round, and
/// what the Poison and curses it puts on monsters are worth. A kill's next round is not here: a half is chosen by what it does, and the turn is
/// scored with it (<see cref="GreedyTurn.Finish"/>).
/// </summary>
/// <remarks>
/// What the monsters' reply makes of a play rests only on what the play does that they answer to (<see cref="SameToTheMonsters"/>), and many
/// plays share that, differing in where the figure walks and how hard it hits. A search weighs thousands, so that part is worked out once for
/// each, and what they are all compared with (the state as it is) once in all. For one thread at a time.
/// </remarks>
/// <param name="expected">What the monsters are expected to do on the board the plays are made from, or on the one before it; asked only for a play that <see cref="GreedyTurn.AsksTheMonsters"/>.</param>
internal sealed class PlayWeighing(TurnState state, ImmutableDictionary<string, double> shields, Lazy<Expected> expected)
{
    private readonly Dictionary<PlayValue, Answer> _answers = new(SameToTheMonsters.Instance);
    private AsItIs? _asItIs;

    /// <param name="Cursed">What is coming as a curse of the play answers it.</param>
    /// <param name="Absorbed">The damage still to take that the play takes off.</param>
    /// <param name="Sung">What the songs then deal and heal more.</param>
    /// <param name="NextRound">What the play does for the round after this one.</param>
    private sealed record Answer(Coming Cursed, double Absorbed, double Sung, double NextRound);

    /// <summary>The state before any of the plays: what is still to take on it, and what its songs deal and heal.</summary>
    private sealed record AsItIs(double Taken, double Retaliated, double Healed);

    public double Of(PlayValue value)
    {
        // What a target retaliates with is damage taken, so a play that is worth less than it costs is not taken for free.
        if (!GreedyTurn.AsksTheMonsters(state, value))
            return Done(value, null) + Summoned(value);

        if (!_answers.TryGetValue(value, out var answer))
            _answers[value] = answer = AnswerTo(value);
        return Done(value, answer.Cursed) + answer.Absorbed + answer.Sung + answer.NextRound + Summoned(value) + Guarded(value);
    }

    /// <summary>What the guards the play puts up add to those already up, against the attacks still to come (§3q).</summary>
    private double Guarded(PlayValue value)
    {
        if (value.Guards.IsEmpty)
            return 0;

        var coming = expected.Value.With(state, state.Applied);
        var covered = GreedyTurn.Shielded(shields, state, value);
        return RoundGuards.Worth(coming, state, state.Guards.AddRange(value.Guards), covered).Total
            - RoundGuards.Worth(coming, state, state.Guards, covered).Total;
    }

    /// <summary>
    /// What the summons the play places do: what they keep off the party this round (or add, when the monsters reach them and no one else),
    /// and their turns after it (§3q).
    /// </summary>
    private double Summoned(PlayValue value)
    {
        if (value.Summoned.IsEmpty)
            return 0;

        var placement = SummonWorth.Of(state, value.Summoned, board => expected.Value.OnBoard(board.Live).With(board, board.Applied));
        return SongPricing.Taken(placement.Before, placement.Start.Songs, placement.Start, shields)
            - SongPricing.Taken(placement.Coming, placement.Placed.Songs, placement.Placed, shields)
            + placement.Notes.Sum(note => note.Worth);
    }

    /// <summary>What the play does whatever the monsters then do, but for a curse's share of their attacks.</summary>
    private double Done(PlayValue value, Coming? cursed) =>
        value.Damage + value.Healing + ConditionPricing.OfPlay(state, value, cursed) + AllyAttacks.Worth(state, value.Inflicted) + Elemental(value)
            + state.Stamina.Recovered(value.Recovered) + state.Stamina.RecoveredFromDiscard(value.Discards)
            + state.ProgressOf(value.EndHex) - value.Kept - value.RetaliateTaken - Grounded(value) - Exhausting(value);

    /// <summary>
    /// What the elements the play uses and infuses give your other characters or take from them, and what they let the monsters do or keep
    /// them from (§3o).
    /// </summary>
    private double Elemental(PlayValue value)
    {
        if (value.Consumed is null && value.Infused.IsEmpty)
            return 0;

        var after = HypotheticalBoard.ElementsAfter(state.Live.Elements, value);
        var (now, later) = state.ElementWorth.Change(state.Live.Elements, after);
        return now + later + KeptOff(state.Live.Elements, after);
    }

    /// <summary>The damage still to take with the elements as they are, less with them as the play leaves them.</summary>
    private double KeptOff(ElementBoard before, ElementBoard after)
    {
        var was = expected.Value.On(before);
        var left = expected.Value.On(after);
        return SongPricing.Taken(was.With(state, state.Applied), state.Songs, state, shields)
            - SongPricing.Taken(left.With(state, state.Applied), state.Songs, state, shields);
    }

    private Answer AnswerTo(PlayValue value)
    {
        var applied = value.HindersMonsters ? HypotheticalBoard.AppliedAfter(state, value) : state.Applied;
        var coming = expected.Value.With(state, applied);
        var before = expected.Value.With(state, state.Applied);
        var asItIs = _asItIs ??= new AsItIs(
            SongPricing.Taken(before, state.Songs, state, shields),
            SongPricing.RetaliatedAsItLands(before, state.Songs, state, shields),
            SongPricing.Healed(state.Songs, state));
        var covered = GreedyTurn.Shielded(shields, state, value);
        var songs = state.Songs.After(value, state.Actor.ClassId);
        var after = HypotheticalBoard.WithPartyConditions(HypotheticalBoard.Cured(state.Live, value.Cleansed), value.Inflicted);
        // The forecast in hand was made before the play, so Poison's 1 comes off whoever it cures and goes on whoever it poisons.
        IReadOnlyList<string> cured = [.. HypotheticalBoard.PoisonTakenOff(state.Live, after), .. SongPricing.CuredBySongs(songs, state, after)];
        var poisoned = HypotheticalBoard.PoisonPutOn(state.Live, after);
        var healed = HypotheticalBoard.Healed(state.Live, value.Heals);
        // A curse and a retaliate song answer the attacks as they land after the play, those after a summon's death passed on (§3k).
        var curses = value.Inflicted.Any(put => !put.OnParty && put.Condition == CardConditions.Curse);
        var cursed = curses ? SongPricing.Landed(coming, songs, state, covered, cured: cured, poisoned: poisoned, summonsOn: healed) : coming;
        var absorbed = asItIs.Taken - SongPricing.Taken(coming, songs, state, covered, cured: cured, poisoned: poisoned, summonsOn: healed);
        var sung = value.ChangesSongs || value.HindersMonsters
            ? SongPricing.RetaliatedAsItLands(coming, songs, state, covered, cured: cured, poisoned: poisoned, summonsOn: healed)
                - asItIs.Retaliated
                + SongPricing.Healed(songs, state) - asItIs.Healed
                + SongPricing.Aided(coming, songs, state, nextRound: false) - SongPricing.Aided(before, state.Songs, state, nextRound: false)
            : 0.0;
        var changesNextRound = value.ChangesSongs || !value.Cleansed.IsEmpty || value.PoisonsParty || value.WoundsParty || value.HindersMonsters;
        return new Answer(cursed, absorbed, sung, changesNextRound ? state.Ahead.Change(state, songs, after, applied) : 0.0);
    }

    /// <summary>
    /// What the ground of the play's own moves costs on its own (docs/phase-3-completion-plan.md §3y, O3): the health it takes, and the cards
    /// a character pays to keep the rest. The turn's cards are priced together in <see cref="GreedyTurn.Finish"/>.
    /// </summary>
    private double Grounded(PlayValue value) =>
        value.GroundTaken + (value.GroundCards > 0 ? value.GroundCards * state.Stamina.OfOne : 0.0);

    /// <summary>What the retaliates of one play cost in a card on their own (D1): the turn's are worked out together in <see cref="GreedyTurn.Finish"/>.</summary>
    private double Exhausting(PlayValue value) =>
        value.Hits.Any(hit => hit.RetaliateAmount > 0) ? GreedyTurn.Exhausted([value], state) * state.Stamina.OfOne : 0.0;

    /// <summary>
    /// Whether two plays from one state do the same that the monsters answer to: the same conditions, shields, heals and cures, and the same
    /// song and song slots. Where they walk and what they hit for is not compared.
    /// </summary>
    internal sealed class SameToTheMonsters : IEqualityComparer<PlayValue>
    {
        public static SameToTheMonsters Instance { get; } = new();

        public bool Equals(PlayValue? x, PlayValue? y) =>
            ReferenceEquals(x, y)
            || (x is not null && y is not null
                && x.Replaced == y.Replaced
                && x.SlotsAdded == y.SlotsAdded
                && object.Equals(x.Sung, y.Sung)
                && x.Inflicted.AsSpan().SequenceEqual(y.Inflicted.AsSpan())
                && x.Shields.AsSpan().SequenceEqual(y.Shields.AsSpan())
                && x.Heals.AsSpan().SequenceEqual(y.Heals.AsSpan())
                && x.Cleansed.AsSpan().SequenceEqual(y.Cleansed.AsSpan())
                && x.Guards.AsSpan().SequenceEqual(y.Guards.AsSpan()));

        public int GetHashCode([DisallowNull] PlayValue obj)
        {
            var hash = new HashCode();
            hash.Add(obj.Replaced);
            hash.Add(obj.SlotsAdded);
            hash.Add(obj.Sung);
            foreach (var put in obj.Inflicted)
                hash.Add(put);
            foreach (var shield in obj.Shields)
                hash.Add(shield);
            foreach (var heal in obj.Heals)
                hash.Add(heal);
            foreach (var figure in obj.Cleansed)
                hash.Add(figure);
            return hash.ToHashCode();
        }
    }
}
