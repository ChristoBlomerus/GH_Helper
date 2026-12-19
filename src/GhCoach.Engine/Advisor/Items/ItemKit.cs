using System.Collections.Immutable;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Items;

/// <summary>What using an item does to it (<c>CItem.cs:31-37</c>).</summary>
public enum ItemUsage
{
    /// <summary>It can be used again.</summary>
    Unrestricted,

    /// <summary>It comes back on a long rest.</summary>
    Spent,

    /// <summary>It is gone for the scenario.</summary>
    Consumed,
}

/// <summary>Where an item's use comes in, as far as the advisor plays it (<c>CItem.cs:54-65</c>).</summary>
public enum ItemWhen
{
    /// <summary>One more ability of your own turn.</summary>
    OwnTurn,

    /// <summary>It changes one ability.</summary>
    SingleAbility,

    /// <summary>It changes every ability of one action that fits it.</summary>
    EntireAction,

    /// <summary>When the figure is attacked.</summary>
    Attacked,

    /// <summary>After both halves.</summary>
    EndOfTurn,

    /// <summary>All the time it is equipped.</summary>
    Passive,

    /// <summary>A trigger the advisor does not play.</summary>
    Other,
}

/// <summary>The abilities an override fits (<c>CompareAbility</c>).</summary>
/// <param name="AbilityType">The type it changes, <c>Attack</c> or <c>Move</c>.</param>
/// <param name="Targets">Only an ability with this many targets; null for any.</param>
public sealed record OverrideFit(string AbilityType, int? Targets, bool Ranged, bool Melee);

/// <summary>What an item adds to an ability it fits (<c>Overrides</c>).</summary>
/// <param name="Strength">Added to the ability's number, as the game adds it (<c>CAbility.cs:4040</c>).</param>
/// <param name="Conditions">Conditions its attacks then carry.</param>
/// <param name="Area">The area an attack then has, as the export writes it; null to leave it.</param>
public sealed record ItemOverride(
    OverrideFit Fits,
    int Strength,
    int Range,
    bool Advantage,
    bool Jump,
    ImmutableArray<string> Conditions,
    string? Area);

/// <summary>
/// An item as the advisor plays it (docs/phase-3-completion-plan.md §3p, I1): its abilities, read as a card half's are, or what it changes of
/// your own, what it takes off an attack on you, and whether hazardous terrain does nothing to you with it.
/// </summary>
/// <param name="NotRead">What of the item's data the advisor does not play; empty when it plays all of it.</param>
public sealed record ItemKit(
    int Id,
    string Name,
    ItemUsage Usage,
    ItemWhen When,
    ImmutableArray<CardEffect> Abilities,
    ItemOverride? Override,
    int Shield,
    ImmutableArray<string> NotRead)
{
    private const string AbilitiesKey = "Abilities";
    private const string OverridesKey = "Overrides";
    private const string CompareKey = "CompareAbility";
    private const string ShieldKey = "ShieldValue";
    private const string ArtKey = "Art";
    private const string IgnoreHazards = "IgnoreHazardousTerrain";
    private const string IdSuffix = "ID";

    /// <summary>The ability types of an item's own that the advisor plays.</summary>
    private static readonly HashSet<string> Played = new(StringComparer.Ordinal) { "Heal", "RecoverDiscardedCards", "Infuse", "ExtraTurn" };

    /// <summary>The kinds of change to an ability that the advisor reads, by the key the export writes it under.</summary>
    private static readonly HashSet<string> ReadKeys = new(StringComparer.Ordinal) { "Strength", "Range", "AttackHasAdvantage", "Jump", "Conditions", "AreaEffect", "MultiPassAttack" };

    /// <summary>Whether any of the item is played: it has an ability or a change the advisor reads, or a shield against attacks.</summary>
    public bool IsPlayed => !Abilities.IsEmpty || Override is not null || Shield > 0 || IgnoresHazards;

    /// <summary>Hazardous terrain does nothing to the figure that has it (§3y, decision 8).</summary>
    public bool IgnoresHazards { get; init; }

    public static ItemKit Read(ItemCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var data = card.Raw.Map("Data");
        var notRead = ImmutableArray.CreateBuilder<string>();
        var abilities = AbilitiesOf(data, notRead);
        var change = OverrideOf(data, notRead);
        var when = WhenOf(card.Trigger);
        // Armour that is turned on when attacked is written as a passive item with the shield's value.
        var shield = when is ItemWhen.Attacked or ItemWhen.Passive ? data?.Int(ShieldKey) ?? 0 : 0;
        var ignores = when == ItemWhen.Passive && Writes(data, IgnoreHazards);
        if (data is not null)
        {
            foreach (var (key, _) in data.Entries)
            {
                if (key is not (AbilitiesKey or OverridesKey or CompareKey or ShieldKey))
                    notRead.Add(key);
            }
        }
        if (when is ItemWhen.Other or ItemWhen.Passive)
            (abilities, change) = ([], null);
        if (abilities.IsEmpty && change is null && shield == 0 && !ignores && notRead.Count == 0)
            notRead.Add(card.Trigger);

        return new ItemKit(card.Id, NameOf(card), UsageOf(card.Usage), when, abilities, change, shield, notRead.ToImmutable()) { IgnoresHazards = ignores };
    }

    /// <summary>Whether a flag of that name is set anywhere under the node.</summary>
    private static bool Writes(YNode? node, string key) =>
        node is YMapping map && (map.Str(key) is { } written && bool.TryParse(written, out var set) && set || map.Entries.Any(entry => Writes(entry.Value, key)));

    private static ImmutableArray<CardEffect> AbilitiesOf(YMapping? data, ImmutableArray<string>.Builder notRead)
    {
        if (data?.Map(AbilitiesKey) is not { } written)
            return [];

        var read = ImmutableArray.CreateBuilder<CardEffect>();
        foreach (var (name, body) in written.Entries)
        {
            var effect = CardEffects.From(AbilityParser.Parse(name, body));
            if (Played.Contains(effect.Type) && (effect.Type != "ExtraTurn" || effect.Raw.Str("ExtraTurn") == "BottomAction"))
                read.Add(effect);
            else
                notRead.Add(effect.Type);
        }
        return read.ToImmutable();
    }

    private static ItemOverride? OverrideOf(YMapping? data, ImmutableArray<string>.Builder notRead)
    {
        if (data?.Map(OverridesKey) is not { } changes || data.Map(CompareKey) is not { } compare)
            return null;

        var fits = new OverrideFit(compare.Str("AbilityType") ?? string.Empty, compare.Int("Target"), compare.Bool("IsRanged"), compare.Bool("IsMelee"));
        int strength = 0, range = 0;
        bool advantage = false, jump = false, known = false;
        var conditions = ImmutableArray.CreateBuilder<string>();
        string? area = null;
        foreach (var (_, value) in changes.Entries)
        {
            if (value is not YMapping change)
                continue;
            strength += change.Int("Strength") ?? 0;
            range += change.Int("Range") ?? 0;
            advantage |= change.Bool("AttackHasAdvantage");
            jump |= change.Bool("Jump");
            conditions.AddRange(CardEffects.Words(change["Conditions"]));
            area ??= change.Str("AreaEffect");
            foreach (var (key, _) in change.Entries)
            {
                if (ReadKeys.Contains(key))
                    known = true;
                else
                    notRead.Add(key);
            }
        }
        return known && fits.AbilityType is "Attack" or "Move"
            ? new ItemOverride(fits, strength, range, advantage, jump, conditions.ToImmutable(), area)
            : null;
    }

    private static ItemUsage UsageOf(string usage) => usage switch
    {
        "Consumed" => ItemUsage.Consumed,
        "Spent" => ItemUsage.Spent,
        _ => ItemUsage.Unrestricted,
    };

    private static ItemWhen WhenOf(string trigger) => trigger switch
    {
        "DuringOwnTurn" => ItemWhen.OwnTurn,
        "SingleAbility" or "SingleTarget" => ItemWhen.SingleAbility,
        "EntireAction" => ItemWhen.EntireAction,
        "OnAttacked" => ItemWhen.Attacked,
        "AtEndOfTurn" => ItemWhen.EndOfTurn,
        "PassiveEffect" => ItemWhen.Passive,
        _ => ItemWhen.Other,
    };

    /// <summary>The name on the item's card art, which is written in words; else the id's words.</summary>
    private static string NameOf(ItemCard card) =>
        card.Raw.Str(ArtKey) is { Length: > 0 } art
            ? art.Trim()
            : card.StringId.EndsWith(IdSuffix, StringComparison.Ordinal) ? card.StringId[..^IdSuffix.Length] : card.StringId;
}
