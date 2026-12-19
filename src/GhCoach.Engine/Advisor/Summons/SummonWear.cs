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

    private SummonWear(ImmutableSortedDictionary<int, double> taken)
    {
        _taken = taken;
        Alive = taken.Values.Sum();
    }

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

    /// <summary>The chance it is still there. Added up once: a search asks it for every play it prices.</summary>
    public double Alive { get; }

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

    /// <summary>
    /// The share of the attacks the monsters have for it that come while it lives (docs/phase-3-plan.md §3k): none when it is gone, and
    /// otherwise, with <paramref name="damage"/> coming over <paramref name="attacks"/> attacks, as many as its health left lasts for at the
    /// damage of one of them, and half of one more; at least one of them, and never more than there are. With one attack or less to come,
    /// what is over is the killing attack's own, and nothing is passed on.
    /// </summary>
    /// <param name="damage">What the monsters have for it, after shields.</param>
    /// <param name="attacks">The attacks that is made in.</param>
    /// <param name="health">Its health on the board, heals included; 0 when the line does not say, and then it lives through them all.</param>
    public double LivingShare(double damage, double attacks, int health)
    {
        var share = 0.0;
        foreach (var (total, chance) in _taken)
            share += chance * (health > 0 ? WhileItLasts(health - total, damage, attacks) : 1.0);
        return share;
    }

    /// <summary>The share of the attacks made while a summon with <paramref name="left"/> health lives; see <see cref="LivingShare"/>.</summary>
    private static double WhileItLasts(int left, double damage, double attacks)
    {
        // A summon with nothing left takes none of them, even a single one.
        if (left <= 0)
            return 0;
        if (attacks <= 1 || damage <= 0)
            return 1;
        // Half of one more, since the health runs out partway through an attack on average; rounding up would move a whole attack at once.
        return Math.Min(attacks, Math.Max(1, left * attacks / damage + 0.5)) / attacks;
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

    /// <summary>
    /// What a heal of <paramref name="amount"/> is expected to give it: what it is missing on the board, <paramref name="missing"/>, and what
    /// retaliate took besides, and nothing when it is gone.
    /// </summary>
    public double Restores(int amount, int missing) => _taken.Sum(pair => pair.Value * Math.Clamp(missing + pair.Key, 0, amount));

    /// <summary>The wear written out, to tell two states that differ in it apart.</summary>
    public string Key() => string.Join(',', _taken.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}:{pair.Value:R}")));
}
