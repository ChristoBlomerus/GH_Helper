using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>
/// What elements add to a monster card's move and attack (docs/phase-3-completion-plan.md §3o). A monster uses every consume its card
/// allows (<c>GameState.cs:2141-2144</c>). Conditions and added abilities change no damage the forecast counts, so they are left out.
/// </summary>
public readonly record struct MonsterBonus(int Attack, int Move, int Range, int Targets, string? Area)
{
    private const string AttackType = "Attack";
    private const string MoveType = "Move";

    /// <summary>The number of targets the consume gives in place of the card's and the monster's; null when it only adds to them.</summary>
    public int? TargetsInstead { get; init; }

    /// <summary>
    /// What the card gets from the elements there, and the board once it has used them. <c>Any</c> takes the first element there, where the
    /// game takes one at random.
    /// </summary>
    public static (MonsterBonus Bonus, ElementBoard Left) Take(MonsterAbilityCard card, ElementBoard elements)
    {
        ArgumentNullException.ThrowIfNull(card);
        var bonus = default(MonsterBonus);
        foreach (var consume in card.Consumes)
        {
            var way = elements.WaysToTake(consume.Elements).FirstOrDefault();
            if (way.IsDefault)
                continue;
            elements = way.Aggregate(elements, (board, element) => board.Consume(element));
            bonus = bonus.With(card, consume);
        }
        return (bonus, elements);
    }

    /// <summary>
    /// What of the board's elements can change what the monsters on it do, written out to follow what a cache tells boards apart by: those
    /// there that a card of a monster kind on the board takes. Empty when there is none, as with no element on the board at all.
    /// </summary>
    public static string KeyOf(RulesDatabase rules, LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(board);
        var elements = board.Elements.EndTurn();
        if (elements == ElementBoard.None)
            return "";

        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var classId in board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(figure => figure.ClassId).Distinct(StringComparer.Ordinal))
        {
            if (!rules.Monsters.TryGetValue(classId, out var monster))
                continue;
            foreach (var cardId in monster.AbilityCardIds)
            {
                if (rules.MonsterCards.TryGetValue(cardId, out var card))
                    taken.UnionWith(card.Consumes.SelectMany(consume => consume.Elements));
            }
        }

        // A card that takes any element takes the first there, so then every one that is there counts.
        var relevant = elements.Available().Where(element => taken.Contains(element) || taken.Contains(ElementBoard.Any)).ToList();
        return relevant.Count == 0 ? "" : "~e" + string.Join(',', relevant);
    }

    private MonsterBonus With(MonsterAbilityCard card, ElementConsume consume)
    {
        var bonus = this;
        foreach (var change in consume.Overrides)
        {
            var type = card.Abilities.FirstOrDefault(ability => ability.Name == change.ParentName)?.Type;
            if (type is not (AttackType or MoveType))
                continue;
            foreach (var (key, value) in change.Body.Entries)
                bonus = bonus.With(type, key, value, change.Body);
        }
        return bonus;
    }

    /// <summary>A number is written as the strength, or under the ability's own type (<c>Attack: 1</c>).</summary>
    private MonsterBonus With(string type, string key, YNode value, YMapping change)
    {
        if (key == "AreaEffect" && type == AttackType && value is YScalar area)
            return this with { Area = area.Value };
        if (YNodeExtensions.AmountOf(value) is not { } number)
            return this;

        if (key == "Strength" || key == type)
            return type == AttackType ? this with { Attack = Attack + number } : this with { Move = Move + number };
        if (type != AttackType)
            return this;
        if (key == "Range")
            return this with { Range = Range + number };
        if (key != "Target")
            return this;
        return change.Str("TargetIsBase") is { } isBase && bool.TryParse(isBase.Trim(), out var replaces) && replaces
            ? this with { TargetsInstead = number }
            : this with { Targets = Targets + number };
    }
}
