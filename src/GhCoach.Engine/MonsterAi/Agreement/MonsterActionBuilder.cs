using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>The action of one monster turn, or why the harness does not model that card.</summary>
public sealed record ActionResult(MonsterAction? Action, string? Unsupported)
{
    public static ActionResult Of(MonsterAction action) => new(action, null);

    public static ActionResult Not(string reason) => new(null, reason);
}

/// <summary>
/// Reads a monster ability card against the monster's stats and turns it into the move, range, targets and area pattern the solver wants.
/// Ability amounts on monster cards are deltas on the base stats, unless the ability says <c>RangeIsBase</c> or <c>TargetIsBase</c>.
/// Cards that do more than move and attack in that order (summons, pushes, teleports, a second attack) are reported as unsupported
/// instead of being guessed at.
/// </summary>
public static class MonsterActionBuilder
{
    /// <summary>Ability types that change nothing about where a monster goes or whom it attacks.</summary>
    private static readonly HashSet<string> Harmless = new(StringComparer.Ordinal)
    {
        "Heal", "Shield", "Retaliate", "Condition", "Strengthen", "Invisible", "Infuse", "Elements", "Text", "Null", "Pierce", "Damage",
        "Loot", "Push", "Pull",
    };

    /// <param name="moveOverride">The move the game reported for this turn (the event's strength), preferred over the rules' arithmetic.</param>
    /// <param name="bonus">What the card gets from the elements on the board (§3o); nothing by default.</param>
    public static ActionResult Build(RulesDatabase rules, BoardFigure monster, int cardId, int? moveOverride = null, MonsterBonus bonus = default)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(monster);

        if (!rules.MonsterCards.TryGetValue(cardId, out var card))
            return ActionResult.Not($"card {cardId} not in the rules export");
        if (!rules.Monsters.TryGetValue(monster.ClassId, out var monsterClass) || !monsterClass.StatsByLevel.Any())
            return ActionResult.Not($"monster {monster.ClassId} not in the rules export");
        var stats = monsterClass.StatsByLevel.TryGetValue(monster.Level, out var atLevel) ? atLevel : monsterClass.StatsByLevel.Values.Last();

        Ability? move = null;
        Ability? attack = null;
        var order = new List<string>();
        foreach (var ability in card.Abilities)
        {
            var type = ability.Type ?? "";
            if (type is "Move" or "Attack")
            {
                order.Add(type);
                if (type == "Move" && move is null)
                    move = ability;
                else if (type == "Attack" && attack is null)
                    attack = ability;
                else
                    return ActionResult.Not($"card has two {type} abilities");
            }
            else if (type.Length > 0 && !Harmless.Contains(type))
            {
                return ActionResult.Not($"card has a {type} ability");
            }
        }
        if (order is ["Attack", "Move"])
            return ActionResult.Not("card attacks before it moves");

        // A stunned or sleeping monster draws its card but does nothing with it.
        if (monster.Has("Stun") || monster.Has("Sleep"))
            return ActionResult.Of(Plain(0, 0, 0, false, false, false));

        var moveDistance = moveOverride ?? (move is null ? 0 : Math.Max(0, stats.Move + (move.Amount ?? 0) + bonus.Move));
        if (monster.Has("Immobilize"))
            moveDistance = 0;
        var jumping = move is not null && move.Body.Bool("Jump");
        var flying = stats.Flying || (move is not null && move.Body.Bool("Fly"));
        var muddled = monster.Has("Muddle");

        if (attack is null || monster.Has("Disarm"))
            return ActionResult.Of(Plain(moveDistance, 0, 0, flying, jumping, muddled));

        var filter = attack.Body.Str("Filter");
        if (filter is not null && filter != "Enemy")
            return ActionResult.Not($"attack filter {filter}");

        var range = attack.Body.Bool("RangeIsBase") ? attack.Body.Int("Range") ?? 0 : Math.Max(0, stats.Range + (attack.Body.Int("Range") ?? 0));
        range = Math.Max(0, range + bonus.Range);
        var targets = attack.Body.Bool("TargetIsBase") ? attack.Body.Int("Target") ?? 1 : stats.Target + (attack.Body.Int("Target") ?? 0);
        targets = Math.Max(1, bonus.TargetsInstead ?? targets + bonus.Targets);

        var action = Plain(moveDistance, range, targets, flying, jumping, muddled);
        if ((bonus.Area ?? attack.Body.Str("AreaEffect")) is { Length: > 0 } area)
        {
            if (!AreaPattern.TryParse(area, out var offsets, out var selfIndex))
                return ActionResult.Not($"area pattern '{area}' not understood");
            if (range == 0 && selfIndex < 0)
                return ActionResult.Not("melee area pattern without the attacker's hex");
            // An area attack hits whoever stands in its area, so the stats' target count adds nothing (the Ancient Artillery's says 2).
            action = action with { Targets = 1, AoeOffsets = offsets, AoeSelfIndex = selfIndex };
        }
        return ActionResult.Of(action);
    }

    /// <summary>
    /// The attack value of the card's attack for this monster: its attack stat plus the card's delta, or the card's own value when it
    /// says <c>StrengthIsBase</c>. Null when the card has no attack or the rules lack the card or the monster. Before attack modifiers.
    /// </summary>
    public static int? AttackStrength(RulesDatabase rules, BoardFigure monster, int cardId, MonsterBonus bonus = default)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(monster);

        if (!rules.MonsterCards.TryGetValue(cardId, out var card)
            || !rules.Monsters.TryGetValue(monster.ClassId, out var monsterClass)
            || !monsterClass.StatsByLevel.Any()
            || card.Abilities.FirstOrDefault(ability => ability.Type == "Attack") is not { } attack)
            return null;

        var stats = monsterClass.StatsByLevel.TryGetValue(monster.Level, out var atLevel) ? atLevel : monsterClass.StatsByLevel.Values.Last();
        var delta = attack.Amount ?? 0;
        return Math.Max(0, (attack.Body.Bool("StrengthIsBase") ? delta : stats.Attack + delta) + bonus.Attack);
    }

    private static MonsterAction Plain(int move, int range, int targets, bool flying, bool jumping, bool muddled) =>
        new(move, range, targets, flying, jumping, muddled, Teleport: false, new bool[MonsterAction.AoeSize]);
}

/// <summary>
/// The game's <c>AreaEffect</c> text, e.g. <c>0,0,G|2,0,R|1,1,R|-1,1,E</c>: hexes in doubled-width coordinates, G the attacker, R a hit
/// hex, E a hex an enhancement could add. The game makes an E hex part of the area only once a card is enhanced with it
/// (<c>CardProcessingShared.CreateArea</c>, <c>CAbility.ApplyEnhancement</c>); the journals don't record enhancements, so it is left out.
/// </summary>
internal static class AreaPattern
{
    private const int GridSide = 21;
    private const int Origin = 10;
    private const string EnhancementSlot = "E";

    public static bool TryParse(string text, out IReadOnlyList<HexOffset> offsets, out int selfIndex)
    {
        offsets = [];
        selfIndex = -1;

        var hexes = new List<int>();
        foreach (var token in text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = token.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length < 3
                || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)
                || (x + y) % 2 != 0)
                return false;
            if (parts[2] == EnhancementSlot)
                continue;

            // Doubled-width (x, y) to the solver's lattice: column = y, row = (x - column parity) / 2. The origin sits on an even column.
            var column = y + Origin;
            var row = (x - Math.Abs(column % 2)) / 2 + Origin;
            if (column < 0 || column >= GridSide || row < 0 || row >= GridSide)
                return false;
            if (parts[2] == "G")
                selfIndex = hexes.Count;
            hexes.Add(column * GridSide + row);
        }
        if (hexes.Count == 0)
            return false;

        offsets = [.. hexes.Select(hex => HexOffsets.Between(hexes[0], hex, GridSide))];
        return true;
    }
}
