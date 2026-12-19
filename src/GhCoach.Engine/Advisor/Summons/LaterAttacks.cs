using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>A summon the monsters' attacks take out before they have all come.</summary>
/// <param name="Figure">Its place among the figures.</param>
/// <param name="ClassId">Its class.</param>
/// <param name="OfClass">How many summons of its class are on the board: the forecast tells them apart by class alone, so each has its share of the attacks on the class.</param>
/// <param name="Lives">The share of its attacks that come while it lives (<see cref="SummonWear.LivingShare"/>), below all of them.</param>
internal readonly record struct DoomedSummon(int Figure, string ClassId, int OfClass, double Lives);

/// <summary>
/// What the monsters do once a summon they go for has died (docs/phase-3-plan.md §3k). Only the part of the killing attack over the summon's
/// health is lost; the monsters that attack after it pick someone else, as they would on a board without it. So each monster is the one on
/// the board for the share of its attacks on the doomed summons that come while they live, and the one on the board without them, which is
/// the forecast made again, for the rest. A monster that attacks none of them keeps its plan. The order the monsters act in is not weighed.
/// </summary>
internal static class LaterAttacks
{
    /// <summary>
    /// The forecast as it lands, with the attacks that come after each doomed summon's death passed on. It is the same forecast, with nothing
    /// asked about the board without them, when there is nothing to pass on or the forecast can't be made again.
    /// </summary>
    public static Coming Landed(Coming coming, IReadOnlyList<DoomedSummon> doomed)
    {
        ArgumentNullException.ThrowIfNull(coming);
        ArgumentNullException.ThrowIfNull(doomed);
        if (doomed.Count == 0)
            return coming;

        var weights = coming.Monsters.Select(monster => PassedOn(monster, doomed)).ToList();
        if (weights.All(weight => weight <= 0))
            return coming;
        if (coming.Without([.. doomed.Select(summon => summon.Figure).Order()]) is not { } without)
            return coming;

        var others = without.Monsters.ToDictionary(monster => monster.Key, StringComparer.Ordinal);
        return coming.WithMonsters(
        [
            .. coming.Monsters.Select((monster, index) => weights[index] <= 0 ? monster : Mixed(monster, others.GetValueOrDefault(monster.Key), weights[index])),
        ]);
    }

    /// <summary>The share of the monster's attacks on the doomed summons that come after they die; 0 when it attacks none of them.</summary>
    private static double PassedOn(MonsterComing monster, IReadOnlyList<DoomedSummon> doomed)
    {
        double onThem = 0, after = 0;
        foreach (var summon in doomed)
        {
            if (!monster.Attacks.TryGetValue(summon.ClassId, out var byRange))
                continue;

            var onIt = byRange.Values.Sum() / summon.OfClass;
            onThem += onIt;
            after += onIt * (1 - summon.Lives);
        }
        return onThem > 0 ? after / onThem : 0;
    }

    /// <summary>
    /// The monster as it is on the board, and for the share <paramref name="weight"/> as it is without the doomed summons; nothing of it
    /// then when it is not found there. It is there with the same chance either way.
    /// </summary>
    private static MonsterComing Mixed(MonsterComing monster, MonsterComing? without, double weight)
    {
        var none = ImmutableDictionary<int, double>.Empty;
        var theirs = without?.Attacks ?? ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty;
        return monster with
        {
            DamageByClass = Blend(monster.DamageByClass, without?.DamageByClass ?? ImmutableDictionary<string, double>.Empty, weight),
            Attacks = monster.Attacks.Keys.Union(theirs.Keys).ToImmutableDictionary(
                classId => classId,
                classId => Blend(monster.Attacks.GetValueOrDefault(classId) ?? none, theirs.GetValueOrDefault(classId) ?? none, weight)),
        };
    }

    private static ImmutableDictionary<TKey, double> Blend<TKey>(ImmutableDictionary<TKey, double> on, ImmutableDictionary<TKey, double> without, double weight)
        where TKey : notnull =>
        on.Keys.Union(without.Keys).ToImmutableDictionary(key => key, key => ((1 - weight) * on.GetValueOrDefault(key)) + (weight * without.GetValueOrDefault(key)));
}
