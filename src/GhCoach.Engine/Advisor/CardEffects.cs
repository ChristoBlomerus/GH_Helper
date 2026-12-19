using System.Collections.Immutable;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>One thing a card half does, read from its ability (docs/phase-3-plan.md, P3-M1).</summary>
/// <param name="Name">The author-chosen key of the ability, e.g. <c>TAttack</c>.</param>
/// <param name="Type">The ability type as the game names it (<c>Attack</c>, <c>Move</c>, <c>Heal</c>, <c>MergedMoveAttack</c>…), or <c>Other</c> when the body sets none.</param>
/// <param name="Amount">The type's number; 0 when it has none.</param>
/// <param name="Range">The range in hexes, when the ability gives one.</param>
/// <param name="Targets">How many targets, when the ability gives a count.</param>
/// <param name="Pierce">Shield ignored by an attack; 0 when none or when the value isn't a number.</param>
/// <param name="Filter">Who the ability may target (<c>Ally</c>, <c>Self</c>, <c>Enemy</c>…).</param>
/// <param name="Duration">How long an <c>ActiveBonus</c> lasts (<c>Round</c>, <c>Persistent</c>…); null for an instant ability.</param>
/// <param name="Parts">The abilities a merged ability (<c>MergedMoveAttack</c> and the like) is made of, in order.</param>
/// <param name="Raw">The whole ability map, kept so nothing the typed fields leave out is lost.</param>
public sealed record CardEffect(
    string Name,
    string Type,
    int Amount,
    int? Range,
    int? Targets,
    int Pierce,
    bool Jump,
    bool Fly,
    ImmutableArray<string> Filter,
    string? Duration,
    ImmutableArray<CardEffect> Parts,
    YMapping Raw)
{
    /// <summary>The card the effect was read from, when whoever read it said (<see cref="GreedyTurn"/>'s slots do); 0 when it is not known. A song is told apart from another by it.</summary>
    public int CardId { get; init; }

    /// <summary>
    /// Conditions an attack carries besides those written in its body: those of the summon that makes it (<see cref="Command.For"/>), or of an
    /// element used up for it (<see cref="ConsumedEffects"/>); none otherwise.
    /// </summary>
    public ImmutableArray<string> SummonConditions { get; init; } = [];

    /// <summary>
    /// Whether the targets of an attack are resolved one after another, each with its retaliate before the next is attacked: the game's default
    /// for any ability but a sub-ability or a part of a merged one (<c>AbilityData.cs:806</c>), which a card's <c>MultiPassAttack</c> overrides.
    /// </summary>
    public bool MultiPass { get; init; } = true;

    /// <summary>The push or pull the ability does to each of its targets (<see cref="ForcedMoves.Of"/>); null when it does none the advisor plays.</summary>
    public ForcedMove? Forced { get; init; }

    /// <summary>The attack is made with advantage whatever the attacker has, as an item gives it (§3p); no card half says so.</summary>
    public bool Advantage { get; init; }
}

/// <summary>
/// A typed view of what a card half does. It reads leniently: a value that isn't what the field should hold is left out, never thrown,
/// because the advisor skips what it can't price and says so, and the export has far more shapes than it will use.
/// </summary>
public static class CardEffects
{
    private const string OtherType = "Other";
    private const string AbilitiesKey = "Abilities";
    private const string MultiPassKey = "MultiPassAttack";
    private const string MergedPrefix = "Merged";

    public static ImmutableArray<CardEffect> Of(CardHalf half)
    {
        ArgumentNullException.ThrowIfNull(half);
        return [.. half.Abilities.Select(From)];
    }

    /// <summary>The effects of a half of the card with that id, each marked with it (<see cref="CardEffect.CardId"/>), the parts of a merged one too.</summary>
    public static ImmutableArray<CardEffect> Of(CardHalf half, int cardId)
    {
        ArgumentNullException.ThrowIfNull(half);
        return [.. half.Abilities.Select(ability => Stamped(From(ability), cardId))];
    }

    internal static CardEffect Stamped(CardEffect effect, int cardId) =>
        effect with { CardId = cardId, Parts = [.. effect.Parts.Select(part => Stamped(part, cardId))] };

    /// <summary>
    /// Whom an aura reaches: the <c>AuraFilter</c> of an effect whose <c>ActiveBonus</c> is an aura (<c>IsAura</c>), as the words it lists; null for
    /// any other effect. An aura goes to the figures within its range that the filter names, judged from the one who plays it.
    /// </summary>
    public static ImmutableArray<string>? AuraFilterOf(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect.Raw["ActiveBonus"] is YMapping bonus && IsTrue(bonus.Str("IsAura")) ? Words(bonus["AuraFilter"]) : null;
    }

    /// <summary>The effects that do something themselves, in the order they are played: a merged ability is its parts, and any other effect is itself.</summary>
    public static IEnumerable<CardEffect> Leaves(IEnumerable<CardEffect> effects) => Leaves(effects, _ => false);

    /// <summary>The same, except that an effect <paramref name="keepWhole"/> picks is kept as it is, parts and all (a command, whose parts a summon plays).</summary>
    public static IEnumerable<CardEffect> Leaves(IEnumerable<CardEffect> effects, Func<CardEffect, bool> keepWhole)
    {
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(keepWhole);
        return effects.SelectMany(effect => effect.Parts.IsEmpty || keepWhole(effect) ? [effect] : Leaves(effect.Parts, keepWhole));
    }

    public static CardEffect From(Ability ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return From(ability, multiPassByDefault: true);
    }

    private static CardEffect From(Ability ability, bool multiPassByDefault)
    {
        var body = ability.Body;
        var own = ability.Type is { } type ? TypeMap(body, type) : null;
        var merged = ability.Type?.StartsWith(MergedPrefix, StringComparison.Ordinal) == true;

        var effect = new CardEffect(
            ability.Name,
            ability.Type ?? OtherType,
            ability.Amount ?? 0,
            NumberAt(body, own, "Range"),
            NumberAt(body, own, "Target"),
            NumberAt(body, own, "Pierce") ?? 0,
            FlagAt(body, own, "Jump"),
            FlagAt(body, own, "Fly"),
            Words(body["Filter"]),
            body["ActiveBonus"] is YMapping bonus ? bonus.Str("Duration") : null,
            PartsOf(own, merged),
            body)
        {
            MultiPass = bool.TryParse(body.Str(MultiPassKey) ?? own?.Str(MultiPassKey), out var written) ? written : multiPassByDefault,
        };
        return effect with { Forced = ForcedMoves.Of(effect) };
    }

    /// <summary>
    /// The map under the key that set the type. Most keys are the type's name; the few the game renames (<c>LootData</c> → <c>Loot</c>,
    /// <c>MergedDisarmTrapDestroyObstacle</c> → <c>…Obstacles</c>) are found the way the parser finds the type: the last key that sets it.
    /// </summary>
    private static YMapping? TypeMap(YMapping body, string type) =>
        body.Entries.LastOrDefault(entry => AbilityTypes.TypeOf(entry.Key, entry.Value) == type).Value as YMapping;

    private static ImmutableArray<CardEffect> PartsOf(YMapping? own, bool merged) =>
        own?[AbilitiesKey] is YMapping parts ? [.. parts.Entries.Select(entry => From(ParseTolerant(entry.Key, entry.Value), multiPassByDefault: !merged))] : [];

    /// <summary>A nested ability the parser rejects (it has no fields) is kept as an untyped one, so the part is still listed.</summary>
    private static Ability ParseTolerant(string name, YNode body)
    {
        try
        {
            return AbilityParser.Parse(name, body);
        }
        catch (RulesDataException)
        {
            return new Ability(name, null, null, YMapping.Empty);
        }
    }

    /// <summary>A number written next to the type key (<c>Range: 1</c>) or inside it (<c>Attack: {Pierce: 1}</c>).</summary>
    private static int? NumberAt(YMapping body, YMapping? own, string key) =>
        Number(body[key]) ?? (own is null ? null : Number(own[key]));

    private static int? Number(YNode? node) => node is null ? null : YNodeExtensions.AmountOf(node);

    private static bool FlagAt(YMapping body, YMapping? own, string key) =>
        IsTrue(body.Str(key)) || (own is not null && IsTrue(own.Str(key)));

    private static bool IsTrue(string? text) => bool.TryParse(text, out var value) && value;

    /// <summary>The words of a scalar or a list of scalars; nothing for a map.</summary>
    internal static ImmutableArray<string> Words(YNode? node) => node switch
    {
        YScalar scalar when scalar.Value.Trim() is { Length: > 0 } single => [single],
        YSequence sequence => [.. sequence.Items.OfType<YScalar>().Select(item => item.Value.Trim()).Where(word => word.Length > 0)],
        _ => [],
    };
}
