using System.Collections.Immutable;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>A push or a pull: at most <paramref name="Distance"/> hexes, away from the one who does it, or toward it.</summary>
public sealed record ForcedMove(int Distance, bool Pulls)
{
    /// <summary>A move of an enemy you are given control of: any way it could walk, not straight away or toward you (§3q).</summary>
    public bool Steered { get; init; }
}

/// <summary>One push or pull written on a card half, and whether the advisor plays it.</summary>
/// <param name="Type"><c>Push</c> or <c>Pull</c>.</param>
/// <param name="NotCounted">Why the advisor does not play it; null when it does.</param>
public sealed record ForcedMoveSource(string Type, string? NotCounted)
{
    public bool IsRead => NotCounted is null;
}

/// <summary>
/// Reads the pushes and pulls on cards (docs/phase-3-plan.md §3j, C1): an ability that is one, and one an attack or a condition does to each
/// of its targets, written under its sub-abilities. One from an element, a pull toward a hex and a push's extra effect are not played; they
/// are listed with why.
/// </summary>
public static class ForcedMoves
{
    private const string Push = "Push";
    private const string Pull = "Pull";
    private const string SubAbilitiesKey = "SubAbilities";
    private const string PullTypeKey = "PullType";
    private const string TowardsHex = "PullTowardsTile";
    private const string ExtraKey = "AdditionalPushEffect";
    private const string ConsumesKey = "Consumes";
    private const string ConditionalKey = "ConditionalOverrides";

    private static readonly string[] BonusKeys = ["ActiveBonus", "AddActiveBonus"];

    /// <summary>A push or pull the advisor plays, with the map it is written in.</summary>
    private readonly record struct Written(ForcedMove Move, YMapping In);

    /// <summary>The push or pull the ability does to each of its targets; null when it does none the advisor plays.</summary>
    public static ForcedMove? Of(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return ReadFrom(effect)?.Move;
    }

    /// <summary>Every push and pull written on the half, with its element consumes: those played, and those not with why.</summary>
    public static ImmutableArray<ForcedMoveSource> Sources(CardHalf half)
    {
        ArgumentNullException.ThrowIfNull(half);
        var read = Tree(CardEffects.Of(half)).Select(ReadFrom).OfType<Written>().Select(written => written.In).ToHashSet(ReferenceEqualityComparer.Instance);
        var sources = ImmutableArray.CreateBuilder<ForcedMoveSource>();
        Find(half.Raw, [], read, sources);
        return sources.ToImmutable();
    }

    /// <summary>The push or pull an ability does: its own, when it is one, and else the one under its sub-abilities.</summary>
    private static Written? ReadFrom(CardEffect effect)
    {
        if (effect.Type is Push or Pull)
            return effect.Amount > 0 && !IsTowardsHex(effect.Raw) ? new Written(new ForcedMove(effect.Amount, effect.Type == Pull), effect.Raw) : null;

        if (effect.Raw[SubAbilitiesKey] is not YMapping subs)
            return null;
        foreach (var sub in subs.Entries.Select(entry => entry.Value).OfType<YMapping>().Where(sub => !IsTowardsHex(sub)))
        {
            foreach (var type in new[] { Push, Pull })
            {
                if (sub[type] is { } node && YNodeExtensions.AmountOf(node) is { } distance and > 0)
                    return new Written(new ForcedMove(distance, type == Pull), sub);
            }
        }
        return null;
    }

    private static bool IsTowardsHex(YMapping ability) => ability.Str(PullTypeKey) == TowardsHex;

    /// <summary>Each effect with every part under it, a command's included.</summary>
    private static IEnumerable<CardEffect> Tree(IEnumerable<CardEffect> effects) =>
        effects.SelectMany(effect => Tree(effect.Parts).Prepend(effect));

    private static void Find(YNode node, ImmutableList<string> path, HashSet<object?> read, ImmutableArray<ForcedMoveSource>.Builder sources)
    {
        if (node is YSequence sequence)
        {
            foreach (var item in sequence.Items)
                Find(item, path, read, sources);
            return;
        }
        if (node is not YMapping map)
            return;

        foreach (var (key, value) in map.Entries)
        {
            if (key is Push or Pull)
                Note(key, map, path, read, sources);
            Find(value, path.Add(key), read, sources);
        }
    }

    private static void Note(string type, YMapping in_, ImmutableList<string> path, HashSet<object?> read, ImmutableArray<ForcedMoveSource>.Builder sources)
    {
        if (!read.Contains(in_))
        {
            sources.Add(new ForcedMoveSource(type, WhyNot(in_, path)));
            return;
        }
        sources.Add(new ForcedMoveSource(type, null));
        if (in_.Str(ExtraKey) is { Length: > 0 } extra)
            sources.Add(new ForcedMoveSource(type, $"an extra effect of a push ({extra})"));
    }

    private static string WhyNot(YMapping in_, ImmutableList<string> path)
    {
        if (path.Contains(ConsumesKey))
            return "from an element";
        if (path.Any(BonusKeys.Contains))
            return "from an ongoing bonus";
        if (path.Contains(ConditionalKey))
            return "only when a condition is met";
        return IsTowardsHex(in_) ? "a pull toward a hex" : "written where the advisor does not read it";
    }
}
