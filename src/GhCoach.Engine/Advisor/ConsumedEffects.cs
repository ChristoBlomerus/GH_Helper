using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>A card half with one of its consumes used (docs/phase-3-completion-plan.md §3o).</summary>
/// <param name="Effects">The half's effects as the consume leaves them.</param>
/// <param name="Changed">The names of the abilities it changes or adds: it is used when one of them is performed.</param>
/// <param name="Changes">What it does, in words (<c>+1 attack</c>, <c>Stun</c>); empty when the advisor plays none of it.</param>
/// <param name="NotModelled">What of it the advisor does not play, by the key the card writes.</param>
public sealed record ConsumedHalf(
    ImmutableArray<CardEffect> Effects,
    ImmutableArray<string> Changed,
    ImmutableArray<string> Changes,
    ImmutableArray<string> NotModelled);

/// <summary>Applies an element consume to the effects of a card half.</summary>
public static class ConsumedEffects
{
    private const string AttackType = "Attack";
    private const string SubAbilitiesKey = "SubAbilities";

    /// <summary>Keys that say how a change looks or how its numbers are read, not what it does.</summary>
    private static readonly ImmutableHashSet<string> Passed = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "ParentName", "AnimOverload", "Text", "TextOnly", "IsInlineSubAbility", "HelpBoxTooltipLocKey", "GapBelow", "LayoutPriorTo",
        "PreviewEffectText", "AbilityXP", "XP", "RangeIsBase", "TargetIsBase", "StrengthIsBase");

    public static ConsumedHalf Apply(ImmutableArray<CardEffect> effects, ElementConsume consume)
    {
        ArgumentNullException.ThrowIfNull(consume);
        var notes = new Notes();
        var result = effects;
        foreach (var change in consume.Overrides)
        {
            if (!result.Any(effect => Holds(effect, change.ParentName)))
            {
                notes.Missed($"ParentName {change.ParentName}");
                continue;
            }
            result = [.. result.Select(effect => InTree(effect, change.ParentName, named => Applied(named, change, notes)))];
        }

        var cardId = effects.IsDefaultOrEmpty ? 0 : effects[0].CardId;
        foreach (var ability in consume.Added)
            result = result.Add(Added(CardEffects.From(ability), cardId, notes));

        return new ConsumedHalf(result, [.. notes.Changed.Distinct()], [.. notes.Changes], [.. notes.NotModelled.Distinct()]);
    }

    private static CardEffect Added(CardEffect effect, int cardId, Notes notes)
    {
        notes.Changed.Add(effect.Name);
        notes.Changes.Add(effect.Amount == 0 ? effect.Type : string.Create(CultureInfo.InvariantCulture, $"{effect.Type} {effect.Amount}"));
        return CardEffects.Stamped(effect, cardId);
    }

    private static bool Holds(CardEffect effect, string name) => effect.Name == name || effect.Parts.Any(part => Holds(part, name));

    /// <summary>The effect with every ability of that name under it changed; one that holds none is returned as it is.</summary>
    private static CardEffect InTree(CardEffect effect, string name, Func<CardEffect, CardEffect> change)
    {
        if (!Holds(effect, name))
            return effect;
        var parts = effect.Parts.IsEmpty ? effect : effect with { Parts = [.. effect.Parts.Select(part => InTree(part, name, change))] };
        return effect.Name == name ? change(parts) : parts;
    }

    private static CardEffect Applied(CardEffect effect, AbilityOverride change, Notes notes)
    {
        var before = notes.Changes.Count;
        foreach (var (key, value) in change.Body.Entries)
        {
            if (!Passed.Contains(key))
                effect = Applied(effect, key, value, change.Body, notes);
        }
        if (notes.Changes.Count > before)
            notes.Changed.Add(effect.Name);
        return effect;
    }

    private static CardEffect Applied(CardEffect effect, string key, YNode value, YMapping body, Notes notes)
    {
        var number = YNodeExtensions.AmountOf(value);
        switch (key)
        {
            case "Strength" when number is { } strength:
                return Stronger(effect, strength, notes);
            case "Pierce" when number is { } pierce:
                notes.Changes.Add(string.Create(CultureInfo.InvariantCulture, $"Pierce {pierce}"));
                return effect with { Pierce = effect.Pierce + pierce };
            case "Range" when number is { } range:
                return Longer(effect, range, IsTrue(body.Str("RangeIsBase")), notes);
            case "Target" when number is { } targets:
                return MoreTargets(effect, targets, IsTrue(body.Str("TargetIsBase")), notes);
            case "Jump" when value is YScalar jump && IsTrue(jump.Value):
                notes.Changes.Add("Jump");
                return effect with { Jump = true };
            case "MultiPassAttack" when value is YScalar multi && bool.TryParse(multi.Value.Trim(), out var passes):
                return effect with { MultiPass = passes };
            case "Condition" or "Conditions" when effect.Type == AttackType:
                return Carrying(effect, value, notes);
            case SubAbilitiesKey when value is YMapping subs:
                return subs.Entries.Aggregate(effect, (changed, sub) => WithSub(changed, sub.Key, sub.Value, notes));
            default:
                return OfItsType(effect, key, value, body, notes);
        }
    }

    /// <summary>A change written under the ability's own type (<c>Attack: {Amount: 1, Pierce: 1}</c>): its amount adds to the strength.</summary>
    private static CardEffect OfItsType(CardEffect effect, string key, YNode value, YMapping body, Notes notes)
    {
        if (key != effect.Type)
        {
            notes.Missed(key);
            return effect;
        }
        if (value is not YMapping map)
        {
            if (YNodeExtensions.AmountOf(value) is { } amount)
                return Stronger(effect, amount, notes);
            notes.Missed(key);
            return effect;
        }
        foreach (var (inner, under) in map.Entries)
        {
            var written = inner == "Amount" ? "Strength" : inner;
            if (written is "Strength" or "Pierce" or "Range" or "Target")
                effect = Applied(effect, written, under, body, notes);
            else if (inner is not ("Enhancements" or "PierceEnhancements"))
                notes.Missed($"{key} {inner}");
        }
        return effect;
    }

    private static CardEffect Stronger(CardEffect effect, int strength, Notes notes)
    {
        var what = effect.Type.StartsWith("Recover", StringComparison.Ordinal) ? "recover" : effect.Type.ToLowerInvariant();
        notes.Changes.Add($"{Signed(strength)} {what}");
        return effect with { Amount = effect.Amount + strength };
    }

    /// <summary>An attack with no range written is a melee one, of range 1.</summary>
    private static CardEffect Longer(CardEffect effect, int range, bool isBase, Notes notes)
    {
        notes.Changes.Add($"{Signed(range)} range");
        return effect with { Range = isBase ? range : (effect.Range ?? (effect.Type == AttackType ? 1 : 0)) + range };
    }

    /// <summary>An ability with no count has one target; a negative count is every figure it may reach, which no more can be added to.</summary>
    private static CardEffect MoreTargets(CardEffect effect, int targets, bool isBase, Notes notes)
    {
        notes.Changes.Add($"{Signed(targets)} target{(Math.Abs(targets) == 1 ? "" : "s")}");
        if (effect.Targets < 0)
            return effect;
        return effect with { Targets = isBase ? targets : (effect.Targets ?? 1) + targets };
    }

    private static CardEffect Carrying(CardEffect effect, YNode written, Notes notes)
    {
        var added = CardEffects.Words(written);
        notes.Changes.AddRange(added);
        return effect with { SummonConditions = [.. effect.SummonConditions, .. added] };
    }

    /// <summary>A push or a pull under a change is the ability's own.</summary>
    private static CardEffect WithSub(CardEffect effect, string name, YNode body, Notes notes)
    {
        if (body is not YMapping sub)
        {
            notes.Missed($"{SubAbilitiesKey} {name}");
            return effect;
        }

        foreach (var type in new[] { "Push", "Pull" })
        {
            if (sub[type] is { } node && YNodeExtensions.AmountOf(node) is { } distance and > 0)
            {
                var pulls = type == "Pull";
                if (effect.Forced is { } own && own.Pulls != pulls)
                {
                    notes.Missed($"{SubAbilitiesKey} {type}");
                    return effect;
                }
                notes.Changes.Add(string.Create(CultureInfo.InvariantCulture, $"{type} {distance}"));
                return effect with { Forced = new ForcedMove((effect.Forced?.Distance ?? 0) + distance, pulls) };
            }
        }

        var written = sub.Entries.Select(entry => AbilityTypes.TypeOf(entry.Key, entry.Value)).LastOrDefault(type => type is not null);
        notes.Missed($"{SubAbilitiesKey} {written ?? name}");
        return effect;
    }

    private static string Signed(int number) => number.ToString("+0;-0;+0", CultureInfo.InvariantCulture);

    private static bool IsTrue(string? text) => bool.TryParse(text?.Trim(), out var value) && value;

    /// <summary>What is noted while a consume is applied.</summary>
    private sealed class Notes
    {
        public List<string> Changed { get; } = [];

        public List<string> Changes { get; } = [];

        public List<string> NotModelled { get; } = [];

        public void Missed(string what) => NotModelled.Add(what);
    }
}
