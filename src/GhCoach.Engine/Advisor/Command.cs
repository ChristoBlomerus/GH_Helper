using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// A card ability that has a summon act (<c>ControlActor</c>: the Beast Tyrant's commands, the Summoner's). The summon plays the abilities
/// nested in it from its own hex, at its own stats: a nested amount is added to the summon's move, attack or range, unless the card marks
/// it as the whole amount (<c>StrengthIsBase</c>, <c>RangeIsBase</c>, <c>TargetIsBase</c>), as monster cards do.
/// </summary>
public static class Command
{
    public const string Type = "ControlActor";

    private const int SummonTargets = 1;

    /// <summary>
    /// How far an enemy the ability puts under your control moves (card 237); 0 when it controls no enemy, or has it do anything but a move
    /// of a stated length.
    /// </summary>
    public static int FoeMove(CardEffect command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Type != Type || !CardConditions.FilterOf(command.Raw).Contains("Enemy"))
            return 0;

        var parts = CardEffects.Leaves(command.Parts).ToList();
        return parts is [{ Type: "Move" } move] && IsBase(move, "StrengthIsBase") ? move.Amount : 0;
    }

    /// <summary>The abilities the commanded summon plays, in order, with its stats put in.</summary>
    /// <exception cref="ArgumentException"><paramref name="command"/> is not a command.</exception>
    public static ImmutableArray<CardEffect> For(CardEffect command, HeroSummon summon)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(summon);
        if (command.Type != Type)
            throw new ArgumentException($"Not a {Type} ability.", nameof(command));
        var onAttack = CardConditions.OnAttackOf(summon);
        return [.. CardEffects.Leaves(command.Parts).Select(part => Resolve(part, summon)).Select(part => part.Type == "Attack" ? part with { SummonConditions = onAttack } : part)];
    }

    /// <summary>
    /// Whether every move and attack of the command states its whole amount (<c>StrengthIsBase</c>), so that a character, who has no move or
    /// attack of its own to add to, can play it as it stands (docs/phase-3-completion-plan.md §3q).
    /// </summary>
    public static bool IsWhole(CardEffect command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CardEffects.Leaves(command.Parts).Where(part => part.Type is "Move" or "Attack").All(part => IsBase(part, "StrengthIsBase"));
    }

    /// <summary>The abilities a character given the action plays: the card's own numbers. For a command <see cref="IsWhole"/> says is whole.</summary>
    public static ImmutableArray<CardEffect> ForCharacter(CardEffect command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return
        [
            .. CardEffects.Leaves(command.Parts).Select(part => part.Type == "Attack"
                ? part with { Range = Ranged(part.Range ?? 0), Targets = part.Targets ?? SummonTargets }
                : part),
        ];
    }

    private static CardEffect Resolve(CardEffect part, HeroSummon summon) => part.Type switch
    {
        "Move" => part with { Amount = IsBase(part, "StrengthIsBase") ? part.Amount : summon.Move + part.Amount },
        "Attack" => part with
        {
            Amount = IsBase(part, "StrengthIsBase") ? part.Amount : summon.Attack + part.Amount,
            Range = Ranged(IsBase(part, "RangeIsBase") ? part.Range ?? 0 : summon.Range + (part.Range ?? 0)),
            Targets = IsBase(part, "TargetIsBase") ? part.Targets : SummonTargets + (part.Targets ?? 0),
        },
        _ => part,
    };

    private static bool IsBase(CardEffect part, string flag) => part.Raw.Bool(flag);

    /// <summary>A range of 1 or less is melee, which the advisor writes as no range.</summary>
    private static int? Ranged(int range) => range > 1 ? range : null;
}
