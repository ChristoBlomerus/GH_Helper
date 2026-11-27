using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor;

/// <summary>A monster the plays so far may have killed, and the chance that they did.</summary>
/// <param name="Standing">The monster as it stands if it lived: where it is, and the health it has left (never below 1).</param>
/// <param name="Chance">The chance it is dead: the likeliest of the attacks that hit it, plus what summons' turns before yours gave it.</param>
/// <param name="OffBoard">The board shows it gone, because it is likelier dead than not: a later half can't aim at it.</param>
internal sealed record Casualty(BoardFigure Standing, double Chance, bool OffBoard)
{
    /// <summary>
    /// The part of <see cref="Chance"/> that summons' turns before yours gave it (docs/phase-3-plan.md §3j, A4). Every attack on it after them
    /// counts for the rest, the chance it is there.
    /// </summary>
    public double TakenBefore { get; init; }

    /// <summary>
    /// The part of <see cref="TakenBefore"/> that other characters' summons gave it (docs/phase-3-plan.md §3j, A7). Your attacks count it as
    /// they count the rest, but the monsters' reply is worked out as though their summons weren't there: whether one of them kills the monster
    /// first does not turn on what you do, so a lead that lets it act first neither gains nor loses by it there.
    /// </summary>
    public double Elsewhere { get; init; }

    /// <summary>
    /// The chance the monsters' reply counts it for: the chance it is there given that no other character's summon killed it, so a kill of
    /// yours, or of your summon's, saves what it would without theirs. A monster theirs surely killed counts in full.
    /// </summary>
    public double CountedInReply => Elsewhere >= 1 - 1e-9 ? 1 : (1 - Chance) / (1 - Elsewhere);
}

/// <summary>
/// The board a play leaves behind, for the next half of a turn to be played on (docs/phase-3-plan.md, P3-M4). It takes the most likely
/// outcome: a target loses its expected damage rounded, and is gone when the attack is more likely to have killed it than not. What the
/// board can't show, that a monster still alive on it may be dead and one gone from it may be alive, is kept in the state's
/// <see cref="TurnState.Casualties"/>, for the damage the monsters are still to do to be weighed by the chance each is there.
/// </summary>
public static class HypotheticalBoard
{
    private const double MoreLikelyThanNot = 0.5;
    private const double Certain = 1 - 1e-9;
    private const double Never = 1e-9;

    /// <summary>The state after the acting figure has made <paramref name="value"/>'s play. The state it is made from is left as it was.</summary>
    public static TurnState Next(TurnState state, PlayValue value) => Made(state, value, Strike);

    /// <summary>
    /// The state after a summon's turn that comes before yours has made <paramref name="value"/>'s play (docs/phase-3-plan.md §3j, A4). A
    /// monster it may have killed stays on the board unless it surely did: your plays come after, and you will know by then whether it is there.
    /// </summary>
    internal static TurnState NextBeforeYours(TurnState state, PlayValue value) => Made(state, value, StrikeBeforeYours);

    private static TurnState Made(
        TurnState state,
        PlayValue value,
        Action<ImmutableArray<BoardFigure>.Builder, HashSet<int>, ImmutableDictionary<string, Casualty>.Builder, AttackHit> strike)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(value);

        var figures = state.Live.Figures.ToBuilder();
        var (x, y) = state.Board.TileOf(value.EndHex);
        figures[state.ActorIndex] = figures[state.ActorIndex] with { X = x, Y = y };

        var gone = new HashSet<int>();
        var casualties = state.Casualties.ToBuilder();
        foreach (var hit in value.Hits)
            strike(figures, gone, casualties, hit);
        foreach (var cured in value.Cleansed)
            figures[cured] = figures[cured].WithoutPoisonOrWound();
        foreach (var heal in value.Heals)
            figures[heal.Figure] = Restored(figures[heal.Figure], heal);

        // What lands on the party goes on the board; what lands on a monster is kept apart, by where it stands, which no play changes.
        foreach (var put in value.Inflicted.Where(put => put.OnParty))
            figures[put.Figure] = With(figures[put.Figure], put.Condition);

        var kept = Enumerable.Range(0, figures.Count).Where(index => !gone.Contains(index)).ToList();
        var live = state.Live with { Figures = [.. kept.Select(index => figures[index])] };
        var songs = state.Songs.After(value, state.Actor.ClassId);
        var wear = value.Wear is { } worn ? state.Wear.SetItem(state.ActorIndex, worn) : state.Wear;
        return state.WithLive(live, kept.IndexOf(state.ActorIndex))
            .WithCasualties(casualties.ToImmutable())
            .WithSongs(songs)
            .WithApplied(AppliedAfter(state, value))
            .WithWear(Moved(wear, kept));
    }

    /// <summary>The wear by where each summon is listed once the monsters that are gone are taken out; no summon is ever among them.</summary>
    private static ImmutableDictionary<int, SummonWear> Moved(ImmutableDictionary<int, SummonWear> wear, List<int> kept) =>
        wear.IsEmpty ? wear : wear.Where(pair => kept.Contains(pair.Key)).ToImmutableDictionary(pair => kept.IndexOf(pair.Key), pair => pair.Value);

    /// <summary>The conditions on monsters after the play: what the plays before it put on them, and what it puts on them.</summary>
    internal static ImmutableDictionary<string, ImmutableArray<string>> AppliedAfter(TurnState state, PlayValue value)
    {
        var applied = state.Applied;
        foreach (var put in value.Inflicted.Where(put => !put.OnParty))
        {
            var monster = MonsterReply.KeyOf(state.Live.Figures[put.Figure]);
            applied = applied.SetItem(monster, (applied.TryGetValue(monster, out var held) ? held : []).Add(put.Condition));
        }
        return applied;
    }

    /// <summary>The board with the health the heals give added, rounded as the next state has it, and nothing else changed; the board itself when none are given.</summary>
    internal static LiveBoard Healed(LiveBoard board, ImmutableArray<Gain> heals) =>
        heals.IsEmpty
            ? board
            : board with { Figures = [.. board.Figures.Select((figure, index) => heals.Where(heal => heal.Figure == index).Aggregate(figure, Restored))] };

    private static BoardFigure Restored(BoardFigure figure, Gain heal) =>
        figure with { Health = figure.Health + (int)Math.Round(heal.Amount * heal.Share, MidpointRounding.AwayFromZero) };

    /// <summary>The board with the figures at <paramref name="cured"/> cured of Poison and Wound, and nothing else changed; the board itself when none are.</summary>
    internal static LiveBoard Cured(LiveBoard board, ImmutableArray<int> cured) =>
        cured.IsEmpty ? board : board with { Figures = [.. board.Figures.Select((figure, index) => cured.Contains(index) ? figure.WithoutPoisonOrWound() : figure)] };

    /// <summary>The board with the conditions a play puts on the party added, and nothing else changed; the board itself when it puts none.</summary>
    internal static LiveBoard WithPartyConditions(LiveBoard board, ImmutableArray<ConditionPut> puts) =>
        puts.Any(put => put.OnParty)
            ? board with { Figures = [.. board.Figures.Select((figure, index) => puts.Where(put => put.OnParty && put.Figure == index).Aggregate(figure, (with, put) => With(with, put.Condition)))] }
            : board;

    private static BoardFigure With(BoardFigure figure, string condition) =>
        figure.Has(condition) ? figure : figure with { Conditions = figure.Conditions.Add(condition) };

    /// <summary>The party figures poisoned on <paramref name="after"/> and not on <paramref name="before"/>, counted as <see cref="PoisonTakenOff"/> counts the cured.</summary>
    internal static IReadOnlyList<string> PoisonPutOn(LiveBoard before, LiveBoard after) => PoisonTakenOff(after, before);

    /// <summary>
    /// The party figures that are poisoned on <paramref name="before"/> and not on <paramref name="after"/>, one class id for each. The two are
    /// compared by how many of a class are poisoned: a figure may have moved between them, and no play takes a party figure off the board.
    /// </summary>
    internal static IReadOnlyList<string> PoisonTakenOff(LiveBoard before, LiveBoard after)
    {
        var still = Poisoned(after).ToList();
        return [.. Poisoned(before).Where(classId => !still.Remove(classId))];

        static IEnumerable<string> Poisoned(LiveBoard board) =>
            board.Figures.Where(figure => SituationBuilder.IsTarget(figure) && figure.IsPoisoned).Select(figure => figure.ClassId);
    }

    private static void Strike(ImmutableArray<BoardFigure>.Builder figures, HashSet<int> gone, ImmutableDictionary<string, Casualty>.Builder casualties, AttackHit hit)
    {
        var target = figures[hit.Figure];
        if (target.Health <= 0)
            return; // The line does not give its health, so there is nothing to take the damage from.

        // The hit is already counted for the chance summons before your turn left the monster there. What it does to a monster that is there
        // says whether it is taken off the board.
        var key = MonsterReply.KeyOf(target);
        var takenBefore = casualties.TryGetValue(key, out var known) ? known.TakenBefore : 0;
        var there = 1 - takenBefore;
        if (there <= Never)
            return; // another's summon surely killed it first, so the hit counted nothing and does nothing
        var left = target.Health - (int)Math.Round(hit.Damage / there, MidpointRounding.AwayFromZero);
        var standing = target with { Health = Math.Max(1, left) };
        var removed = hit.KillChance / there > MoreLikelyThanNot || left <= 0;
        if (removed)
            gone.Add(hit.Figure);
        else
            figures[hit.Figure] = standing;

        Remember(casualties, key, standing, takenBefore + hit.KillChance, removed);
    }

    private static void StrikeBeforeYours(ImmutableArray<BoardFigure>.Builder figures, HashSet<int> gone, ImmutableDictionary<string, Casualty>.Builder casualties, AttackHit hit)
    {
        var target = figures[hit.Figure];
        if (target.Health <= 0)
            return;

        var key = MonsterReply.KeyOf(target);
        var earlier = casualties.GetValueOrDefault(key);
        var taken = (earlier?.TakenBefore ?? 0) + hit.KillChance;
        var elsewhere = earlier?.Elsewhere ?? 0;
        if (taken >= Certain)
        {
            gone.Add(hit.Figure);
            // It stays on record when another's summon had a part in it, for the reply to be worked out without theirs.
            if (elsewhere > 0)
                casualties[key] = new Casualty(earlier!.Standing, 1, true) { TakenBefore = 1, Elsewhere = elsewhere };
            else
                casualties.Remove(key);
            return;
        }

        // What it loses when it lives: the damage expected, less what the kills took of it, over the chance it lives.
        var lost = Math.Max(0, (hit.Damage - target.Health * hit.KillChance) / (1 - taken));
        var standing = target with { Health = Math.Max(1, target.Health - (int)Math.Round(lost, MidpointRounding.AwayFromZero)) };
        figures[hit.Figure] = standing;
        if (taken > 0)
            casualties[key] = new Casualty(standing, taken, false) { TakenBefore = taken, Elsewhere = elsewhere };
    }

    /// <summary>
    /// A kill that is certain or out of the question leaves nothing in doubt, unless another's summon had a part in it; anything between is
    /// kept, at the likeliest of the attacks that hit.
    /// </summary>
    private static void Remember(ImmutableDictionary<string, Casualty>.Builder casualties, string key, BoardFigure standing, double killChance, bool removed)
    {
        var earlier = casualties.GetValueOrDefault(key);
        var elsewhere = earlier?.Elsewhere ?? 0;
        if (killChance >= Certain && elsewhere <= 0)
        {
            casualties.Remove(key);
            return;
        }
        var chance = Math.Min(1, Math.Max(killChance, earlier?.Chance ?? 0));
        if (chance <= 0)
            return;
        casualties[key] = new Casualty(standing, chance, removed || (earlier?.OffBoard ?? false)) { TakenBefore = earlier?.TakenBefore ?? 0, Elsewhere = elsewhere };
    }
}
