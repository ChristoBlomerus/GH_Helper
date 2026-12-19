using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Bonuses;

/// <summary>
/// Reads the persistent bonuses of a card from the export (docs/phase-4-plan.md §4g). A bonus a card leaves on the board is written as an
/// ability with an <c>ActiveBonus</c>: an <c>AddActiveBonus</c> holds what it plays each time (Blood Hunger's Heal 2, Epidemic's Poison), and
/// an <c>Attack</c> or a <c>Move</c> with a buff behaviour holds the strength it adds, which is no attack and no move. The kind comes from the
/// <c>Behaviour</c> and the shape of the data, never from the card's number.
/// </summary>
public static class PersistentBonuses
{
    private const string Persistent = "Persistent";
    private const string BonusKey = "ActiveBonus";
    private const string AddedKey = "AddActiveBonus";
    private const string Heal = "Heal";
    private const string SelfFilter = "Self";

    /// <summary>The keys an attack buff may have and still be read as "this much more on each attack": more than that (conditions, advantage, extra effects) is not priced.</summary>
    private static readonly HashSet<string> PlainAbilityKeys = new(["Attack", "Filter", "AnimOverload", BonusKey], StringComparer.Ordinal);

    private static readonly HashSet<string> PlainBonusKeys = new(["Duration", "Behaviour", "XPTracker", "Tracker", "Filter"], StringComparer.Ordinal);

    /// <summary>
    /// The environment variable that turns the reader off, which gives the advice as it was before §4g: a buff is played as the attack it is
    /// printed as and a bonus is not priced. It is how the change was measured on the same journals (<c>GhCoach.Host review</c> with and
    /// without it, docs/phase-4-plan.md §4g); nothing else sets it.
    /// </summary>
    public const string OffVariable = "GHCOACH_NO_BONUSES";

    private static readonly bool Off = Environment.GetEnvironmentVariable(OffVariable) == "1";

    /// <summary>The bonus an effect puts on the board for more than a round; null for an effect that is something else, a song and a bonus of one round included.</summary>
    public static PersistentBonus? Of(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (Off || effect.Duration != Persistent || effect.Raw.Map(BonusKey) is not { } bonus || SongReader.IsSong(effect))
            return null;

        var behaviour = bonus.Str("Behaviour") ?? string.Empty;
        return (effect.Type, behaviour) switch
        {
            (AddedKey, "DuringActionAbilityOnAttackAbilityFinished") => Fired(effect, bonus, BonusKind.AfterAttack),
            (AddedKey, "EndActionAbility") => Fired(effect, bonus, BonusKind.AfterAction),
            (AddedKey, "StartTurnAbility") => Fired(effect, bonus, BonusKind.StartOfTurn),
            (AddedKey, "EndTurnAbility") => Fired(effect, bonus, BonusKind.EndOfTurn),
            ("Attack", "BuffAttack") => AttackBuff(effect, bonus),
            ("Move", "BuffMove") => new PersistentBonus(BonusKind.MoveBuff, behaviour, effect.CardId, UsesOf(bonus), effect.Amount, BonusCover.Self, [], null, null, false, false),
            _ => null,
        };
    }

    /// <summary>Whether the effect is a bonus this reads: it is not the attack, the move or the ability it is printed as.</summary>
    public static bool IsBonus(CardEffect effect) => Of(effect) is not null;

    /// <summary>
    /// What a play that leaves the bonus out of its price calls it: the type it is printed as (<c>AddActiveBonus</c>), as a list of what is not
    /// priced has always named it, except a buff, whose printed type (<c>Attack</c>) would say it was an attack.
    /// </summary>
    public static string UnpricedName(PersistentBonus bonus, string printedType)
    {
        ArgumentNullException.ThrowIfNull(bonus);
        return bonus.Kind is BonusKind.AttackBuff or BonusKind.MoveBuff && bonus.Name.Length > 0 ? bonus.Name : printedType;
    }

    /// <summary>The bonus in a few words, as a play lists its steps: "keep up: heal 2 after each attack, 5 times".</summary>
    public static string Words(PersistentBonus bonus)
    {
        ArgumentNullException.ThrowIfNull(bonus);
        var times = bonus.Uses > 0 ? $", {bonus.Uses} times" : string.Empty;
        var ability = bonus.Fires is { } fires ? (fires.Amount > 0 ? $"{fires.Type.ToLowerInvariant()} {fires.Amount}" : fires.Type.ToLowerInvariant()) : string.Empty;
        return bonus.Kind switch
        {
            BonusKind.AfterAttack => $"keep up: {ability} after each attack{times}",
            BonusKind.AfterAction => $"keep up: {ability} after each {bonus.ActionType?.ToLowerInvariant() ?? "action"}{times}",
            BonusKind.StartOfTurn => $"keep up: {ability} at the start of each turn{times}",
            BonusKind.EndOfTurn => $"keep up: {ability} at the end of each turn{times}",
            BonusKind.AttackBuff => $"keep up: +{bonus.Amount} on your attacks{times}",
            _ => $"keep up: {bonus.Name}{times}",
        };
    }

    /// <summary>How many uses a bonus's tracker lists; 0 when it has none.</summary>
    public static int UsesOf(YMapping bonus)
    {
        ArgumentNullException.ThrowIfNull(bonus);
        return (bonus["XPTracker"] ?? bonus["Tracker"]) is YSequence tracker ? tracker.Items.Length : 0;
    }

    private static PersistentBonus Fired(CardEffect effect, YMapping bonus, BonusKind kind)
    {
        var fires = FiresOf(effect);
        var classes = SummonClassesOf(bonus);
        var covers = classes.IsEmpty ? BonusCover.Self : BonusCover.Summons;
        var action = bonus.Str("ValidAbilityType");
        return new PersistentBonus(kind, bonus.Str("Behaviour") ?? string.Empty, effect.CardId, UsesOf(bonus), 0, covers, classes, fires, action, false, FiredIsPriced(kind, fires, action));
    }

    /// <summary>What it plays each time: the ability the card's <c>AddActiveBonus</c> holds; null when it holds none that reads.</summary>
    private static CardEffect? FiresOf(CardEffect effect)
    {
        if (effect.Raw.Map(AddedKey) is not { Entries.IsEmpty: false } added)
            return null;
        try
        {
            return CardEffects.Stamped(CardEffects.From(AbilityParser.Parse("Fires", added)), effect.CardId);
        }
        catch (RulesDataException)
        {
            return null;
        }
    }

    /// <summary>The summon classes the bonus covers, from its <c>AuraFilter</c> or its <c>Filter</c>.</summary>
    private static ImmutableArray<string> SummonClassesOf(YMapping bonus) =>
        CardEffects.Words(bonus.Map("AuraFilter")?["HeroSummonClasses"] ?? bonus.Map("Filter")?["HeroSummonClasses"]);

    /// <summary>The shapes <see cref="BonusWorth"/> prices: a heal on the figure itself, an attack, or a Poison after Moves.</summary>
    private static bool FiredIsPriced(BonusKind kind, CardEffect? fires, string? action) => kind switch
    {
        BonusKind.AfterAttack => fires is { Type: Heal, Amount: > 0 } && OnlySelf(fires),
        BonusKind.AfterAction => fires?.Type == "Poison" && action == "Move",
        BonusKind.StartOfTurn or BonusKind.EndOfTurn => (fires is { Type: Heal, Amount: > 0 } && OnlySelf(fires)) || fires is { Type: "Attack", Amount: > 0 },
        _ => false,
    };

    private static bool OnlySelf(CardEffect fires) => fires.Filter.Length == 1 && fires.Filter[0] == SelfFilter;

    private static PersistentBonus AttackBuff(CardEffect effect, YMapping bonus)
    {
        var isAura = bonus.Bool("IsAura");
        var covers = !isAura && effect.Filter.Length == 1 && effect.Filter[0] == SelfFilter ? BonusCover.Self : BonusCover.Allies;
        var plain = effect.Raw.Entries.All(entry => PlainAbilityKeys.Contains(entry.Key)) && bonus.Entries.All(entry => PlainBonusKeys.Contains(entry.Key));
        // A target filter beyond "enemy" (nothing next to it, a condition on it) lets only some of the attacks have it.
        var conditional = bonus["Filter"] is YMapping filter && filter.Entries.Any(entry => entry.Key != "TargetType");
        return new PersistentBonus(BonusKind.AttackBuff, "BuffAttack", effect.CardId, UsesOf(bonus), effect.Amount, covers, [], null, null, conditional, plain && effect.Amount > 0 && covers == BonusCover.Self);
    }
}
