using System.Collections.Immutable;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>How a card or a summon puts a condition on a figure.</summary>
public enum ConditionVia
{
    /// <summary>On an attack, for each target it hits.</summary>
    Attack,

    /// <summary>An ability that is a condition, its own or one written with it.</summary>
    Ability,

    /// <summary>An ability under another one.</summary>
    SubAbility,

    /// <summary>A summon's <c>OnAttackCondition</c>: every attack it makes carries it.</summary>
    Summon,

    /// <summary>Added by an element consume.</summary>
    Consume,

    /// <summary>An active bonus, or the cost of using one.</summary>
    ActiveBonus,

    /// <summary>A song's effect.</summary>
    Song,
}

/// <summary>Whom of the attacker's own side an attack poisons besides its targets.</summary>
public enum OwnSidePoison
{
    None,

    /// <summary>The attacker's allies next to a target.</summary>
    BesideTarget,

    /// <summary>Everyone in the attack's area: the attacker's allies there, and the enemies, whom the attack hits.</summary>
    InArea,
}

/// <summary>One place a card half or a summon puts a condition on a figure, and whether the advisor counts it.</summary>
public sealed record ConditionSource(string Condition, ConditionVia Via, bool IsPriced);

/// <summary>
/// What the advisor reads of the conditions cards and summons put on figures (docs/phase-3-plan.md §3h, Steps 1 to 3). It counts Poison,
/// Curse, Wound, Stun, Disarm, Immobilize and Muddle where it can tell whom they land on: on an attack, from an ability aimed at enemies
/// only, from a summon's attacks, and the Poison an attack puts on the attacker's own side. It also counts Strengthen on the one who plays
/// it. Everything else is listed and not counted.
/// </summary>
public static class CardConditions
{
    public const string Poison = "Poison";
    public const string Curse = "Curse";
    public const string Wound = "Wound";
    public const string Strengthen = "Strengthen";
    public const string Bless = "Bless";

    private const string AttackType = "Attack";
    private const string OnAttackKey = "OnAttackCondition";
    private const string ConsumesKey = "Consumes";

    private static readonly ImmutableHashSet<string> Names =
        ImmutableHashSet.Create(StringComparer.Ordinal, Poison, Wound, "Stun", "Immobilize", "Disarm", "Muddle", Curse, "Bless", Strengthen, "Invisible");

    /// <summary>
    /// Whether the advisor puts the condition on figures others than the one who plays it and counts what that is worth; on one of the
    /// party, only Poison and a curse are (<see cref="PlayValues"/>). Strengthen is counted only on oneself (<see cref="IsSelfStrengthen"/>).
    /// </summary>
    public static bool IsPriced(string condition) => condition is Poison or Curse or Wound || Disables.Is(condition);

    /// <summary>
    /// Whether an ability strengthens the one who plays it and does nothing else. The advisor gives the turn's later attacks advantage for
    /// it (docs/phase-3-plan.md §3h, Step 3); what it does in the figure's next turn is not counted.
    /// </summary>
    public static bool IsSelfStrengthen(CardEffect ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return ability.Type == Strengthen && FilterOf(ability.Raw) is ["Self"] && PutBy(ability) is [Strengthen];
    }

    /// <summary>Whether an ability type is a condition: an ability that does nothing but put it on figures.</summary>
    public static bool IsCondition(string type) => Names.Contains(type);

    /// <summary>Every place the half puts a condition on a figure, its element consumes included.</summary>
    public static ImmutableArray<ConditionSource> Of(CardHalf half)
    {
        ArgumentNullException.ThrowIfNull(half);
        var found = new List<ConditionSource>();
        foreach (var effect in CardEffects.Of(half))
            Read(effect, found);
        if (half.Raw[ConsumesKey] is { } consumes)
            Everything(consumes, ConditionVia.Consume, _ => false, found);
        return [.. found];
    }

    /// <summary>The condition a summon's attacks carry, when it has one.</summary>
    public static ImmutableArray<ConditionSource> Of(HeroSummon summon) =>
        [.. OnAttackOf(summon).Select(condition => new ConditionSource(condition, ConditionVia.Summon, IsPriced(condition)))];

    /// <summary>The conditions every attack of a summon puts on its targets.</summary>
    public static ImmutableArray<string> OnAttackOf(HeroSummon summon)
    {
        ArgumentNullException.ThrowIfNull(summon);
        return [.. Words(summon.Raw[OnAttackKey]).Where(Names.Contains)];
    }

    /// <summary>The conditions an attack puts on each of its targets: the card's, a summon's own, and the Poison on everyone in its area.</summary>
    public static ImmutableArray<string> RidersOf(CardEffect attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        IEnumerable<string> inArea = OwnSideOf(attack) == OwnSidePoison.InArea ? [Poison] : [];
        return [.. Written(attack).Concat(attack.SummonConditions).Concat(inArea).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The conditions an ability that is a condition puts on its targets: its own and any written with it.</summary>
    public static ImmutableArray<string> PutBy(CardEffect ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return [.. Written(ability).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Whether an ability puts a Bless or a Strengthen on its own side, and on no enemy (§3q).</summary>
    public static bool IsForFriends(CardEffect ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        var filter = FilterOf(ability.Raw);
        return IsCondition(ability.Type)
            && filter.Contains("Ally")
            && !filter.Contains("Enemy")
            && PutBy(ability) is var put
            && !put.IsEmpty
            && put.All(condition => condition is Bless or Strengthen);
    }

    /// <summary>Whether an ability puts conditions on every enemy and every ally alike (§3q, Mass Extinction).</summary>
    public static bool IsForAll(CardEffect ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        var filter = FilterOf(ability.Raw);
        return IsCondition(ability.Type) && ability.Targets < 0 && filter.Contains("Enemy") && filter.Contains("Ally") && PutBy(ability).Any(IsPriced);
    }

    /// <summary>
    /// Whether the advisor picks targets for a condition ability: it puts one the advisor counts, on enemies only. One that also lands on its
    /// own side is taken whole (<see cref="IsForAll"/>), since counting only what it does to the enemies would overrate it.
    /// </summary>
    public static bool IsAimed(CardEffect ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return IsCondition(ability.Type)
            && !FilterOf(ability.Raw).Any(word => word is "Ally" or "Self")
            && PutBy(ability).Any(IsPriced);
    }

    /// <summary>Whom of the attacker's own side the attack poisons besides its targets.</summary>
    public static OwnSidePoison OwnSideOf(CardEffect attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        return SubAbilitiesOf(attack).Select(sub => OwnSideOf(attack, sub)).FirstOrDefault(whom => whom != OwnSidePoison.None);
    }

    private static OwnSidePoison OwnSideOf(CardEffect parent, YMapping sub)
    {
        var filter = FilterOf(sub);
        if (parent.Type != AttackType || !IsSet(sub[Poison]) || !filter.Contains("Ally"))
            return OwnSidePoison.None;
        if (!filter.Contains("Enemy"))
            return IsSet(sub["AllTargetsAdjacentToParentTarget"]) ? OwnSidePoison.BesideTarget : OwnSidePoison.None;
        return parent.Raw["AreaEffect"] is not null && sub["Range"] is null ? OwnSidePoison.InArea : OwnSidePoison.None;
    }

    /// <summary>One ability's sources. A merged ability and a command are read part by part; what else the ability says is read here.</summary>
    private static void Read(CardEffect effect, List<ConditionSource> found)
    {
        if (effect.Raw["RemoveConditions"] is not null)
            return;

        foreach (var part in effect.Parts)
            Read(part, found);

        var isAttack = effect.Type == AttackType;
        var onSelf = IsSelfStrengthen(effect);
        var counted = isAttack ? LegalPlays.IsAimedAttack(effect) : IsAimed(effect);
        var via = isAttack ? ConditionVia.Attack : ConditionVia.Ability;
        found.AddRange(Written(effect).Select(condition => new ConditionSource(condition, via, onSelf || (counted && IsPriced(condition)))));

        foreach (var sub in SubAbilitiesOf(effect))
        {
            var ownSide = OwnSideOf(effect, sub) != OwnSidePoison.None;
            Everything(sub, ConditionVia.SubAbility, condition => ownSide && condition == Poison, found);
        }
        foreach (var bonus in new[] { effect.Raw["ActiveBonus"], effect.Raw["AddActiveBonus"] }.OfType<YNode>())
            Everything(bonus, ConditionVia.ActiveBonus, _ => false, found);
        if (effect.Raw["Song"] is { } song)
            Everything(song, ConditionVia.Song, _ => false, found);
    }

    /// <summary>The conditions written on the ability itself: its own keys, and those in the map under the key that sets its type.</summary>
    private static IEnumerable<string> Written(CardEffect effect)
    {
        var ofType = effect.Raw[effect.Type] is YMapping own ? own.Entries.Where(entry => IsConditionList(entry.Key)) : [];
        return effect.Raw.Entries.Concat(ofType).SelectMany(entry => At(entry.Key, entry.Value));
    }

    private static IEnumerable<string> At(string key, YNode value)
    {
        if (IsConditionList(key))
            return Words(value).Where(Names.Contains);
        return Names.Contains(key) && IsSet(value) ? [key] : [];
    }

    /// <summary>Every condition anywhere under a node, none of them a choice the advisor makes unless <paramref name="isCounted"/> says so.</summary>
    private static void Everything(YNode node, ConditionVia via, Func<string, bool> isCounted, List<ConditionSource> found)
    {
        if (node is YSequence sequence)
        {
            foreach (var item in sequence.Items)
                Everything(item, via, isCounted, found);
            return;
        }
        if (node is not YMapping map || map["RemoveConditions"] is not null)
            return;

        foreach (var (key, value) in map.Entries)
        {
            if (key is "Filter" or "AuraFilter")
                continue;
            var here = At(key, value).ToList();
            if (here.Count > 0)
                found.AddRange(here.Select(condition => new ConditionSource(condition, via, isCounted(condition) && IsPriced(condition))));
            else
                Everything(value, via, isCounted, found);
        }
    }

    private static bool IsConditionList(string key) => key is "Condition" or "Conditions";

    /// <summary>A condition's own key switches it on with <c>True</c>, or with a map that says more about it (<c>Curse: {Enhancements: 1}</c>).</summary>
    private static bool IsSet(YNode? node) => node is YMapping || (node is YScalar scalar && bool.TryParse(scalar.Value.Trim(), out var set) && set);

    private static IEnumerable<YMapping> SubAbilitiesOf(CardEffect effect) =>
        effect.Raw["SubAbilities"] is YMapping subs ? subs.Entries.Select(entry => entry.Value).OfType<YMapping>() : [];

    /// <summary>Whom a filter names: the words it lists, or those under its <c>TargetType</c> when it is a map.</summary>
    internal static ImmutableArray<string> FilterOf(YMapping ability) =>
        [.. Words(ability["Filter"] is YMapping detailed ? detailed["TargetType"] : ability["Filter"])];

    private static IEnumerable<string> Words(YNode? node) => node switch
    {
        YScalar scalar when scalar.Value.Trim() is { Length: > 0 } single => [single],
        YSequence sequence => sequence.Items.OfType<YScalar>().Select(item => item.Value.Trim()).Where(word => word.Length > 0),
        _ => [],
    };
}
