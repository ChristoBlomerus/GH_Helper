using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// Whom a heal, shield or retaliate may pick on your side (docs/phase-3-plan.md §3i, Step 1), read from the ability the way the game reads it
/// (<c>CAbilityFilter</c>): one filter, or a <c>FilterContainer</c> of them joined by OR unless it says <c>AndLogic: True</c>. A filter written
/// as a word or a list names the relations (<c>Self</c>, <c>Ally</c>); a map may also name the kinds of figure, the summon classes, and the
/// conditions the target must have one of. An ability with no filter is for the one who plays it. What the advisor can't check is named in
/// <see cref="Unread"/> rather than guessed.
/// </summary>
public sealed record FriendFilter
{
    private const string FilterKey = "Filter";
    private const string ContainerKey = "FilterContainer";
    private const string AndLogicKey = "AndLogic";
    private const string AuraFilterKey = "AuraFilter";
    private const string TargetTypeKey = "TargetType";
    private const string ActorTypeKey = "ActorType";
    private const string SummonClassesKey = "HeroSummonClasses";
    private const string ConditionKey = "TargetHasNegativeCondition";
    private const string ConditionsKey = "TargetHasNegativeConditions";
    private const string SelfWord = "Self";
    private const string AllyWord = "Ally";
    private const string CompanionWord = "Companion";
    private const string PlayerKind = "Player";
    private const string SummonKind = "Summon";
    private const string AllyKind = "Ally";

    /// <summary>Words of a filter's <c>TargetType</c> the advisor knows; <c>Companion</c> only beside <c>Ally</c>.</summary>
    private static readonly ImmutableHashSet<string> Relations =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, SelfWord, AllyWord, "Enemy", CompanionWord);

    /// <summary>Words of a filter's <c>ActorType</c> the game knows: only the first three can be on your side.</summary>
    private static readonly ImmutableHashSet<string> ActorKinds =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, PlayerKind, SummonKind, AllyKind, "Enemy", "Enemy2", "Neutral");

    private static readonly FriendFilter ForYourself = new([new Clause([SelfWord], [], [], [])], false, []);

    private static readonly FriendFilter ForAnyone = new([new Clause([], [], [], [])], false, []);

    private readonly ImmutableArray<Clause> _clauses;
    private readonly bool _needsAll;

    private FriendFilter(ImmutableArray<Clause> clauses, bool needsAll, ImmutableArray<string> unread)
    {
        _clauses = clauses;
        _needsAll = needsAll;
        Unread = unread;
    }

    /// <summary>The keys and words of the filter that the advisor can't check; when there is any, nobody should be picked on the strength of it.</summary>
    public ImmutableArray<string> Unread { get; }

    /// <summary>The filter of an ability: its <c>FilterContainer</c>, or its <c>Filter</c>, or yourself when it has neither.</summary>
    public static FriendFilter Of(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (effect.Raw[ContainerKey] is YMapping container)
        {
            var filters = container.Entries.Where(entry => entry.Key != AndLogicKey).Select(entry => entry.Value);
            return From(filters, IsTrue(container.Str(AndLogicKey)));
        }
        return effect.Raw[FilterKey] is { } filter ? From([filter], false) : ForYourself;
    }

    /// <summary>Whom an aura reaches: its <c>ActiveBonus.AuraFilter</c>, or anyone when it has none; null when the effect is not an aura.</summary>
    public static FriendFilter? OfAura(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (effect.Raw["ActiveBonus"] is not YMapping bonus || !IsTrue(bonus.Str("IsAura")))
            return null;
        return bonus[AuraFilterKey] is { } filter ? From([filter], false) : ForAnyone;
    }

    /// <summary>Whether the filter lets a figure on your side be picked. <paramref name="isSelf"/> says it is the one playing the ability.</summary>
    public bool Passes(BoardFigure figure, bool isSelf)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return _needsAll ? _clauses.All(clause => clause.Passes(figure, isSelf)) : _clauses.Any(clause => clause.Passes(figure, isSelf));
    }

    private static FriendFilter From(IEnumerable<YNode> filters, bool needsAll)
    {
        var unread = new List<string>();
        var clauses = filters.Select(filter => ReadClause(filter, unread)).ToImmutableArray();
        return new FriendFilter(clauses, needsAll, [.. unread.Distinct(StringComparer.Ordinal)]);
    }

    private static Clause ReadClause(YNode filter, List<string> unread)
    {
        if (filter is not YMapping map)
            return new Clause(ReadRelations(filter, unread), [], [], []);

        var clause = new Clause([], [], [], []);
        foreach (var (key, value) in map.Entries)
        {
            clause = key switch
            {
                TargetTypeKey => clause with { Relations = ReadRelations(value, unread) },
                ActorTypeKey => clause with { Kinds = ReadWords(value, key, ActorKinds.Contains, unread) },
                SummonClassesKey => clause with { SummonClasses = ReadWords(value, key, _ => true, unread) },
                ConditionKey or ConditionsKey => clause with { Conditions = [.. clause.Conditions, .. ReadWords(value, key, _ => true, unread)] },
                _ => Skipped(clause, key, unread),
            };
        }
        return clause;
    }

    private static Clause Skipped(Clause clause, string key, List<string> unread)
    {
        unread.Add(key);
        return clause;
    }

    /// <summary>The words of a <c>TargetType</c>. The companion is an ally, so naming it beside <c>Ally</c> changes nothing; alone it can't be told apart.</summary>
    private static ImmutableArray<string> ReadRelations(YNode value, List<string> unread)
    {
        var words = ReadWords(value, TargetTypeKey, Relations.Contains, unread);
        if (words.Contains(CompanionWord, StringComparer.OrdinalIgnoreCase) && !words.Contains(AllyWord, StringComparer.OrdinalIgnoreCase))
            unread.Add($"{TargetTypeKey}: {CompanionWord}");
        return words;
    }

    /// <summary>The words of one key of a filter; a value that is not a word or a list of words, or a word the advisor doesn't know, is noted.</summary>
    private static ImmutableArray<string> ReadWords(YNode value, string key, Func<string, bool> isKnown, List<string> unread)
    {
        var words = CardEffects.Words(value);
        if (words.IsEmpty)
            unread.Add(key);
        unread.AddRange(words.Where(word => !isKnown(word)).Select(word => $"{key}: {word}"));
        return words;
    }

    private static bool IsTrue(string? text) => bool.TryParse(text, out var value) && value;

    /// <summary>One filter: every part of it that is set must pass; a part that is empty lets anyone through.</summary>
    private sealed record Clause(
        ImmutableArray<string> Relations,
        ImmutableArray<string> Kinds,
        ImmutableArray<string> SummonClasses,
        ImmutableArray<string> Conditions)
    {
        public bool Passes(BoardFigure figure, bool isSelf) =>
            (Relations.IsEmpty || Relations.Contains(isSelf ? SelfWord : AllyWord, StringComparer.OrdinalIgnoreCase))
            && (Kinds.IsEmpty || Kinds.Contains(KindOf(figure), StringComparer.OrdinalIgnoreCase))
            && (SummonClasses.IsEmpty || (figure.Role == FigureRole.HeroSummon && SummonClasses.Contains(figure.ClassId, StringComparer.Ordinal)))
            && (Conditions.IsEmpty || Conditions.Any(figure.Has));

        private static string KindOf(BoardFigure figure) => figure.Role switch
        {
            FigureRole.Player => PlayerKind,
            FigureRole.HeroSummon => SummonKind,
            _ => AllyKind,
        };
    }
}
