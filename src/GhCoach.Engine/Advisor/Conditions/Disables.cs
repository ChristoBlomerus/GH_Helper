using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>
/// What a Stun, a Disarm, an Immobilize or a Muddle on a monster does to what the monsters are expected to do (docs/phase-3-plan.md §3h,
/// Step 2). A stunned or disarmed monster does no damage and makes no attack. An immobilized or muddled one is forecast again on its own
/// with the condition on it (<see cref="MonsterReply.Alone"/>): each monster is solved against the board as it stands, so the others do the
/// same either way.
/// </summary>
internal static class Disables
{
    private const string Stun = "Stun";
    private const string Disarm = "Disarm";

    public static bool Is(string condition) => condition is Stun or Disarm or "Immobilize" or "Muddle";

    /// <summary>Whether what is on the monster may change whom it attacks: any of them but Muddle, which only weakens the attack.</summary>
    public static bool MayChangeWhomItAttacks(ImmutableDictionary<string, ImmutableArray<string>> applied, string monster) =>
        applied.TryGetValue(monster, out var held) && held.Any(condition => condition != "Muddle" && Is(condition));

    /// <summary>The monsters picked that <paramref name="applied"/> puts any of the four on, each with them in one order, once each.</summary>
    public static IEnumerable<(string Monster, ImmutableArray<string> Conditions)> On(
        ImmutableDictionary<string, ImmutableArray<string>> applied,
        Func<string, bool> picks) =>
        applied.IsEmpty
            ? []
            : applied
                .Where(pair => picks(pair.Key))
                .Select(pair => (pair.Key, Conditions: pair.Value.Where(Is).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray()))
                .Where(pair => !pair.Conditions.IsEmpty)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal);

    /// <summary>What tells one set of them on the monsters picked from another; empty when there are none.</summary>
    public static string KeyOf(ImmutableDictionary<string, ImmutableArray<string>> applied, Func<string, bool> picks) =>
        string.Join(';', On(applied, picks).Select(put => $"{put.Monster}={string.Join('+', put.Conditions)}"));

    /// <summary>The reply with the conditions on the monsters picked taken into account; the reply itself when there are none.</summary>
    public static MonsterReply Applied(MonsterReply reply, ImmutableDictionary<string, ImmutableArray<string>> applied, Func<string, bool> picks) =>
        On(applied, picks).Aggregate(reply, (changed, put) => Change(changed, reply, put.Monster, put.Conditions));

    /// <summary>The conditions without any of the four on <paramref name="monster"/>.</summary>
    public static ImmutableDictionary<string, ImmutableArray<string>> Without(ImmutableDictionary<string, ImmutableArray<string>> applied, string monster) =>
        applied.TryGetValue(monster, out var held) ? applied.SetItem(monster, [.. held.Where(condition => !Is(condition))]) : applied;

    /// <summary>The conditions without any of the four on any monster.</summary>
    public static ImmutableDictionary<string, ImmutableArray<string>> WithoutAll(ImmutableDictionary<string, ImmutableArray<string>> applied) =>
        applied.Keys.Aggregate(applied, Without);

    private static MonsterReply Change(MonsterReply changed, MonsterReply reply, string monster, ImmutableArray<string> conditions)
    {
        // A monster the reply has reaching no one stays that way: none of the four lets it reach further.
        if (reply.ByMonster?.ContainsKey(monster) != true && reply.Attacks?.ContainsKey(monster) != true)
            return changed;
        if (conditions.Contains(Stun) || conditions.Contains(Disarm))
            return changed.Replacing(monster, null);
        return reply.Alone is { } again ? changed.Replacing(monster, again(monster, conditions)) : changed;
    }
}
