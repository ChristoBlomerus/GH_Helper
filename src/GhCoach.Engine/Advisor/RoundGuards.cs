using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>What a card gives some of your figures against attacks until the round ends (docs/phase-3-completion-plan.md §3q).</summary>
/// <param name="Classes">The classes of the figures it is on, each once: the forecast tells figures apart by class.</param>
/// <param name="Retaliate">The damage each attack on one of them from within <paramref name="Range"/> takes off the attacker.</param>
/// <param name="AttackersDisadvantage">Attacks on them are made with disadvantage.</param>
/// <param name="Prevents">The attacks on them, taken together, whose damage is prevented.</param>
public sealed record RoundGuard(ImmutableArray<string> Classes, int Retaliate = 0, int Range = 1, bool AttackersDisadvantage = false, int Prevents = 0)
{
    internal string Key => string.Create(
        CultureInfo.InvariantCulture,
        $"{string.Join('+', Classes.Order(StringComparer.Ordinal))}:{Retaliate}:{Range}:{(AttackersDisadvantage ? 1 : 0)}:{Prevents}");

    // By what it does: two plays that put up the same guard are answered the same by the monsters, which is worked out once.
    public bool Equals(RoundGuard? other) =>
        other is not null
        && Retaliate == other.Retaliate && Range == other.Range && AttackersDisadvantage == other.AttackersDisadvantage && Prevents == other.Prevents
        && Classes.AsSpan().SequenceEqual(other.Classes.AsSpan());

    public override int GetHashCode() => HashCode.Combine(Retaliate, Range, AttackersDisadvantage, Prevents, Classes.Length);
}

/// <param name="Prevented">The damage still to take that the guards keep off.</param>
/// <param name="Dealt">The damage their retaliate deals back.</param>
internal readonly record struct GuardWorth(double Prevented, double Dealt)
{
    public double Total => Prevented + Dealt;
}

/// <summary>What the round guards up are worth against the attacks still to come.</summary>
internal static class RoundGuards
{
    public static string KeyOf(ImmutableArray<RoundGuard> guards) =>
        guards.IsEmpty ? "" : string.Join(',', guards.Select(guard => guard.Key).Order(StringComparer.Ordinal));

    /// <summary>
    /// How many times a prevention on a card stops damage: the length of its tracker. 0 when it has none, or works some other way, which the
    /// advisor does not price.
    /// </summary>
    public static int PreventionsOf(CardEffect effect)
    {
        if (effect.Raw.Map("ActiveBonus") is not { } bonus || bonus.Str("Behaviour") is not null || bonus["Consuming"] is not null)
            return 0;
        return (bonus["XPTracker"] ?? bonus["Tracker"]) is YSequence tracker ? tracker.Items.Length : 0;
    }

    /// <param name="coming">What the monsters are still expected to do.</param>
    /// <param name="shields">The shields the turn's cards hold, which come off first.</param>
    public static GuardWorth Worth(Coming coming, TurnState state, ImmutableArray<RoundGuard> guards, ImmutableDictionary<string, double> shields)
    {
        if (guards.IsEmpty)
            return default;

        return new GuardWorth(Prevented(coming, state, guards, shields), Dealt(coming, guards));
    }

    /// <summary>
    /// Disadvantage takes the share it takes of a muddled attack, and nothing more when a song already gives it. A prevented attack takes
    /// an average one of those on the figures covered: the forecast says how much comes at a class and in how many attacks, not what each is.
    /// </summary>
    private static double Prevented(Coming coming, TurnState state, ImmutableArray<RoundGuard> guards, ImmutableDictionary<string, double> shields)
    {
        if (!guards.Any(guard => guard.AttackersDisadvantage || guard.Prevents > 0))
            return 0;

        var left = SongPricing.TakenByClass(coming, state.Songs, state, shields).ToDictionary(damage => damage.ClassId, damage => damage.Taken, StringComparer.Ordinal);
        var saved = 0.0;
        if (!state.Songs.Up.Any(song => song.Song.Kind == SongKind.Disadvantage))
        {
            foreach (var classId in guards.Where(guard => guard.AttackersDisadvantage).SelectMany(guard => guard.Classes).Distinct(StringComparer.Ordinal))
            {
                if (left.TryGetValue(classId, out var taken) && state.Songs.Ratios.TryGetValue(classId, out var ratio))
                {
                    saved += taken * (1 - ratio);
                    left[classId] = taken * ratio;
                }
            }
        }

        foreach (var guard in guards.Where(guard => guard.Prevents > 0))
        {
            var taken = guard.Classes.Sum(classId => left.GetValueOrDefault(classId));
            var attacks = guard.Classes.Sum(coming.AttacksOn);
            if (taken <= 0 || attacks <= 0)
                continue;

            var share = Math.Min(1.0, guard.Prevents / attacks);
            saved += taken * share;
            foreach (var classId in guard.Classes.Where(left.ContainsKey))
                left[classId] *= 1 - share;
        }
        return saved;
    }

    /// <summary>Each attack from within a guard's range takes its retaliate off the attacker, never more than it has, as a retaliate song does.</summary>
    private static double Dealt(Coming coming, ImmutableArray<RoundGuard> guards)
    {
        if (!guards.Any(guard => guard.Retaliate > 0))
            return 0;

        return coming.Monsters.Sum(monster =>
        {
            var dealt = guards.Where(guard => guard.Retaliate > 0).Sum(guard => guard.Retaliate * monster.Attacks
                .Where(byClass => guard.Classes.Contains(byClass.Key))
                .Sum(byClass => byClass.Value.Where(attacks => attacks.Key <= guard.Range).Sum(attacks => attacks.Value)));
            return monster.Alive * (monster.Health > 0 ? Math.Min(dealt, monster.Health) : dealt);
        });
    }
}
