using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>
/// What a summon does on its own turn (docs/phase-3-plan.md §3j, A1), built as the game builds it (<c>CHeroSummonActor.cs:213-291</c>): a move
/// when it has any, one attack on one target at its stats, with its Pierce and on-attack condition, when it has an attack, then its special
/// abilities. What the advisor does not play out is named.
/// </summary>
/// <param name="Move">How far it may move; 0 when it makes no move.</param>
/// <param name="Attack">Its attack, as an ability; null when it makes none.</param>
/// <param name="Specials">Its special abilities that the plays can price, played after the attack.</param>
/// <param name="NotCounted">What is left out: <c>attack</c>, <c>move</c>, or a special ability's type.</param>
public sealed record SummonTurn(int Move, bool Flying, CardEffect? Attack, ImmutableArray<CardEffect> Specials, ImmutableArray<string> NotCounted)
{
    public const string AttackName = "attack";
    public const string MoveName = "move";

    private const string AttackType = "Attack";
    private const string SpecialsKey = "SpecialAbilities";
    private const string BasedOnKey = "StatIsBasedOnX";

    public static SummonTurn Of(HeroSummon summon)
    {
        ArgumentNullException.ThrowIfNull(summon);
        var raw = summon.Raw;
        var basedOn = raw[BasedOnKey] is YMapping stats ? stats.Entries.Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal) : [];
        // An override changes the ability's shape (the Wind Totem's push all around it), so a plain one in its place would be wrong.
        var moveLeftOut = raw["MoveOverride"] is YMapping || basedOn.Contains("Move");
        var attackLeftOut = raw["AttackOverride"] is YMapping || basedOn.Overlaps(["Attack", "Range", "Target"]);

        var notCounted = new List<string>();
        if (attackLeftOut)
            notCounted.Add(AttackName);
        if (moveLeftOut)
            notCounted.Add(MoveName);

        var specials = ImmutableArray.CreateBuilder<CardEffect>();
        foreach (var (name, body) in raw[SpecialsKey] is YMapping map ? map.Entries : [])
        {
            var ability = Read(name, body);
            if (ability is not null && IsPlayed(ability))
                specials.Add(ability);
            else
                notCounted.Add(ability?.Type ?? name);
        }

        return new SummonTurn(
            moveLeftOut ? 0 : Math.Max(0, summon.Move),
            raw.Bool("Flying"),
            attackLeftOut || summon.Attack <= 0 ? null : AttackOf(summon),
            specials.ToImmutable(),
            [.. notCounted]);
    }

    private static CardEffect AttackOf(HeroSummon summon) =>
        new(AttackType, AttackType, summon.Attack, summon.Range > 1 ? summon.Range : null, 1, summon.Raw.Int("Pierce") ?? 0, false, false, [], null, [], YMapping.Empty)
        {
            SummonConditions = CardConditions.OnAttackOf(summon),
        };

    private static CardEffect? Read(string name, YNode body)
    {
        try
        {
            return CardEffects.From(AbilityParser.Parse(name, body));
        }
        catch (RulesDataException)
        {
            return null;
        }
    }

    /// <summary>Whether the legal plays can price the ability: a heal, a shield, an attack, or a condition they aim.</summary>
    private static bool IsPlayed(CardEffect ability) =>
        ability.Type is "Heal" or "Shield" or AttackType || CardConditions.IsAimed(ability) || CardConditions.IsSelfStrengthen(ability);
}
