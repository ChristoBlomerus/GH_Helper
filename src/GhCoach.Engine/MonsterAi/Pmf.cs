using System.Collections.Immutable;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// A probability mass function over whole numbers of damage, with the few operations the threat forecast needs. Immutable. The monsters'
/// draws from the one attack modifier deck are treated as independent, which a deck of twenty cards makes a close approximation.
/// </summary>
internal sealed class Pmf
{
    private const double Negligible = 1e-12;

    private readonly ImmutableSortedDictionary<int, double> _mass;

    private Pmf(ImmutableSortedDictionary<int, double> mass) => _mass = mass;

    /// <summary>Certain to be 0.</summary>
    public static Pmf Zero { get; } = new(ImmutableSortedDictionary<int, double>.Empty.Add(0, 1.0));

    public double Expected => _mass.Sum(pair => pair.Key * pair.Value);

    public double ProbabilityOf(int value) => _mass.GetValueOrDefault(value);

    public double ProbabilityAtLeast(int value) => _mass.Where(pair => pair.Key >= value).Sum(pair => pair.Value);

    /// <summary>An attack that lands with <paramref name="chanceToHit"/> and then does <paramref name="damage"/>; otherwise 0.</summary>
    public static Pmf Attack(double chanceToHit, IReadOnlyDictionary<int, double> damage)
    {
        var mass = new Dictionary<int, double> { [0] = 1.0 - chanceToHit };
        foreach (var (value, probability) in damage)
            mass[value] = mass.GetValueOrDefault(value) + (chanceToHit * probability);
        return From(mass);
    }

    /// <summary>The sum of two independent amounts.</summary>
    public Pmf Convolve(Pmf other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var mass = new Dictionary<int, double>();
        foreach (var (left, leftProbability) in _mass)
        {
            foreach (var (right, rightProbability) in other._mass)
                mass[left + right] = mass.GetValueOrDefault(left + right) + (leftProbability * rightProbability);
        }
        return From(mass);
    }

    /// <summary>One of <paramref name="options"/>, each equally likely.</summary>
    public static Pmf Uniform(IReadOnlyCollection<Pmf> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Count == 0)
            return Zero;

        var mass = new Dictionary<int, double>();
        foreach (var option in options)
        {
            foreach (var (value, probability) in option._mass)
                mass[value] = mass.GetValueOrDefault(value) + (probability / options.Count);
        }
        return From(mass);
    }

    private static Pmf From(Dictionary<int, double> mass) =>
        new(mass.Where(pair => pair.Value > Negligible).ToImmutableSortedDictionary());
}
