using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses <c>Parser: Enemy</c> files: one monster variant, with stats for scenario levels 0–7.</summary>
public static class MonsterParser
{
    public const int MaxLevel = 7;

    /// <exception cref="RulesDataException">A required field is missing, the type is unknown, or no level has stats.</exception>
    public static MonsterClass Parse(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var levels = ImmutableSortedDictionary.CreateBuilder<int, MonsterStats>();
        for (var level = 0; level <= MaxLevel; level++)
        {
            if (root.Map($"Level{level}") is { } stats)
                levels[level] = ParseStats(stats, level);
        }
        if (levels.Count == 0)
            throw new RulesDataException($"No stats for any of Level0–Level{MaxLevel}.");

        return new MonsterClass(
            Id: root.RequireStr("ID"),
            LocKey: root.RequireStr("LocKey"),
            Kind: ParseKind(root.Str("MonsterType")),
            StandeeLimit: root.Int("StandeeLimit") ?? 0,
            NonEliteVariantId: root.Str("NonEliteVariant") is { Length: > 0 } normal ? normal : null,
            AbilityCardIds: root.IntList("AbilityCards"),
            StatsByLevel: levels.ToImmutable());
    }

    private static MonsterStats ParseStats(YMapping stats, int level)
    {
        try
        {
            return new MonsterStats(
                Level: level,
                Health: stats.Int("Health") ?? 0,
                Move: stats.Int("Move") ?? 0,
                Attack: stats.Int("Attack") ?? 0,
                Range: stats.Int("Range") ?? 0,
                Target: stats.Int("Target") ?? 1,
                Shield: stats.Int("Shield") ?? 0,
                Retaliate: stats.Int("Retaliate") ?? 0,
                RetaliateRange: stats.Int("RetaliateRange") ?? 0,
                Pierce: stats.Int("Pierce") ?? 0,
                Flying: stats.Bool("Flying"),
                Conditions: stats.StrList("Conditions"),
                Immunities: stats.StrList("Immunities"),
                Formulas: ParseFormulas(stats.Map("StatIsBasedOnX")),
                Raw: stats);
        }
        catch (RulesDataException ex)
        {
            throw new RulesDataException($"Level{level}: {ex.Message}", ex);
        }
    }

    private static ImmutableDictionary<string, StatFormula> ParseFormulas(YMapping? formulas) =>
        formulas is null
            ? ImmutableDictionary<string, StatFormula>.Empty
            : formulas.Entries.ToImmutableDictionary(
                entry => entry.Key,
                entry => entry.Value is YMapping formula
                    ? ParseFormula(formula)
                    : throw new RulesDataException($"StatIsBasedOnX.{entry.Key} is not a formula."),
                StringComparer.Ordinal);

    /// <remarks>Defaults are the game's (<c>StatIsBasedOnXData</c>): X and Y are 1, rounding is half away from zero, no clamp.</remarks>
    private static StatFormula ParseFormula(YMapping formula) => new(
        BasedOn: formula.RequireStr("BasedOn"),
        Multiplier: formula.Double("Multiplier") ?? 1,
        SecondVariable: formula.Double("SecondVariable") ?? 1,
        Rounding: ParseRounding(formula.Str("RoundingType")),
        AddTo: formula.Bool("AddTo"),
        MinValue: formula.Int("MinValue") ?? int.MinValue,
        MaxValue: formula.Int("MaxValue") ?? int.MaxValue,
        Raw: formula);

    /// <remarks>Matched exactly, as the game does.</remarks>
    private static FormulaRounding ParseRounding(string? text) => text switch
    {
        null or "" or "RoundOff" => FormulaRounding.RoundOff,
        "ToFloor" => FormulaRounding.ToFloor,
        "ToCeil" => FormulaRounding.ToCeil,
        _ => throw new RulesDataException($"Unknown RoundingType '{text}'."),
    };

    private static MonsterKind ParseKind(string? text) => text?.ToUpperInvariant() switch
    {
        "MONSTER" => MonsterKind.Monster,
        "BOSS" => MonsterKind.Boss,
        "OBJECT" => MonsterKind.Object,
        _ => throw new RulesDataException($"Unknown MonsterType '{text}'."),
    };
}
