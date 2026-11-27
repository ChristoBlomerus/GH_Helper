using System.Collections.Immutable;
using System.Globalization;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>
/// What retaliate may have done to one of your summons by now (docs/phase-3-plan.md §3j, A5): the chance of each total it may have taken and
/// still be there. What is missing from 1 is the chance it is gone, and a total that took all its health is gone for good: no later heal
/// brings it back. The health it has left, this off its health on the board, is all the monsters can still take from it.
/// </summary>
internal sealed class SummonWear
{
    private readonly ImmutableSortedDictionary<int, double> _taken;

    private SummonWear(ImmutableSortedDictionary<int, double> taken) => _taken = taken;

    public static SummonWear Unhurt { get; } = new(ImmutableSortedDictionary<int, double>.Empty.Add(0, 1.0));

    /// <summary>Surely gone: a Wound that took the last of its health, say.</summary>
    public static SummonWear Gone { get; } = new(ImmutableSortedDictionary<int, double>.Empty);

    /// <summary>
    /// Surely there, with all of <paramref name="health"/>, its health on the board, taken already: the damage expected before your turn
    /// takes the whole of a summon the board then keeps on 1 (docs/phase-3-plan.md §3i, item 8), and it can't be taken a second time.
    /// </summary>
    public static SummonWear Spent(int health) => new(ImmutableSortedDictionary<int, double>.Empty.Add(health, 1.0));

    /// <summary>The wear of a summon that is one of these, each with its weight, which add up to 1.</summary>
    public static SummonWear Mixed(IEnumerable<(SummonWear Wear, double Weight)> ways)
    {
        ArgumentNullException.ThrowIfNull(ways);
        var mixed = new Dictionary<int, double>();
        foreach (var (wear, weight) in ways)
        {
            foreach (var (total, share) in wear._taken)
                mixed[total] = mixed.GetValueOrDefault(total) + share * weight;
        }
        return new SummonWear(mixed.ToImmutableSortedDictionary());
    }

    /// <summary>The chance it is still there.</summary>
    public double Alive => _taken.Values.Sum();

    /// <summary>
    /// What it is expected to take of <paramref name="coming"/>, the damage the monsters have for it: never more than the health it has left,
    /// and nothing when it is gone.
    /// </summary>
    /// <param name="health">Its health on the board, heals included; 0 when the line does not say, and then nothing caps what it takes.</param>
    public double Takes(double coming, int health)
    {
        var taken = 0.0;
        foreach (var (total, share) in _taken)
            taken += share * (health > 0 ? Math.Min(coming, Math.Max(0, health - total)) : coming);
        return taken;
    }

    /// <summary>The wear after a retaliate, and the health the summon is expected to lose to it.</summary>
    /// <param name="amount">What the retaliate takes.</param>
    /// <param name="chance">The chance it comes when the summon is there to attack: that the target is there and survives.</param>
    /// <param name="health">The health the summon has on the board; 0 when the line does not say, and then nothing takes it out.</param>
    /// <returns>The same wear when nothing comes.</returns>
    public (SummonWear After, double Lost) Struck(int amount, double chance, int health)
    {
        if (amount <= 0 || chance <= 0)
            return (this, 0);
        if (health <= 0)
            return (this, Alive * chance * amount);

        var after = new Dictionary<int, double>();
        var lost = 0.0;
        foreach (var (total, share) in _taken)
        {
            var struck = share * chance;
            lost += struck * Math.Max(0, Math.Min(amount, health - total));
            Add(total, share - struck);
            if (total + amount < health)
                Add(total + amount, struck);
        }
        return (new SummonWear(after.ToImmutableSortedDictionary()), lost);

        void Add(int total, double share)
        {
            if (share > 0)
                after[total] = after.GetValueOrDefault(total) + share;
        }
    }

    /// <summary>The wear written out, to tell two states that differ in it apart.</summary>
    public string Key() => string.Join(',', _taken.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}:{pair.Value:R}")));
}
