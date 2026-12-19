using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// Which enemies a direct damage or a kill may take (docs/phase-3-completion-plan.md §3q), read from the ability's <c>Filter</c>: the word
/// <c>Enemy</c>, or a map with <c>TargetType</c>, <c>TargetHasNegativeCondition</c>, <c>EnemyType: Normal</c> and <c>Health: "&lt;= n"</c>.
/// </summary>
/// <param name="Conditions">The conditions the enemy must have one of; empty when it needs none.</param>
/// <param name="NormalOnly">Elites and bosses are passed over.</param>
/// <param name="MostHealth">The most health the enemy may have left; null without a limit.</param>
internal sealed record FoeFilter(ImmutableArray<string> Conditions, bool NormalOnly, int? MostHealth)
{
    private const string FilterKey = "Filter";
    private const string EnemyWord = "Enemy";
    private const string AtMost = "<=";

    /// <summary>The filter of an ability; null when it is not aimed at enemies alone, or has a part the advisor does not read.</summary>
    public static FoeFilter? Of(CardEffect effect)
    {
        var any = new FoeFilter([], false, null);
        if (effect.Raw[FilterKey] is not { } written)
            return null;
        if (written is not YMapping map)
            return IsEnemy(written) ? any : null;

        FoeFilter read = any;
        var enemies = false;
        foreach (var (key, value) in map.Entries)
        {
            switch (key)
            {
                case "TargetType" when IsEnemy(value):
                    enemies = true;
                    break;
                case "TargetHasNegativeCondition" or "TargetHasNegativeConditions":
                    read = read with { Conditions = [.. read.Conditions, .. CardEffects.Words(value)] };
                    break;
                case "EnemyType" when CardEffects.Words(value) is ["Normal"]:
                    read = read with { NormalOnly = true };
                    break;
                case "Health" when Limit(value) is { } most:
                    read = read with { MostHealth = most };
                    break;
                default:
                    return null;
            }
        }
        return enemies ? read : null;
    }

    /// <summary>Whether the filter lets this enemy, an index into the live line's figures, be taken. An enemy whose health is not known passes no limit on it.</summary>
    public bool Passes(TurnState state, int enemy)
    {
        var figure = state.Live.Figures[enemy];
        return (Conditions.IsEmpty || Conditions.Any(condition => state.HasCondition(enemy, condition)))
            && !(NormalOnly && (state.ConditionRules.IsElite(figure.ClassId) || state.ConditionRules.IsBoss(figure.ClassId)))
            && (MostHealth is null || (figure.Health > 0 && figure.Health <= MostHealth));
    }

    private static bool IsEnemy(YNode words) => CardEffects.Words(words) is [var word] && word.Equals(EnemyWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>The number of a limit written <c>&lt;= n</c>; null for anything else.</summary>
    private static int? Limit(YNode value) =>
        value is YScalar { Value: var text }
        && text.Trim() is var trimmed
        && trimmed.StartsWith(AtMost, StringComparison.Ordinal)
        && int.TryParse(trimmed.AsSpan(AtMost.Length).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var most)
            ? most
            : null;
}
