using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// How the advice names a character, a summon or a monster: the name the game gives it, or the id the journal carries when the rules have
/// none (no rules, no such class, or no name). The sentences the advisors write for the player use these, as the tiles do, so a player reads
/// "Knight Errant" and not "KnightID".
/// </summary>
public static class ActorNames
{
    public static string OfCharacter(RulesDatabase? rules, string classId) =>
        Name(rules, rules?.Classes.GetValueOrDefault(classId)?.LocKey, classId);

    public static string OfSummon(RulesDatabase? rules, string classId) =>
        Name(rules, rules?.Summons.GetValueOrDefault(classId)?.LocKey, classId);

    public static string OfMonster(RulesDatabase? rules, string classId) =>
        Name(rules, rules?.Monsters.GetValueOrDefault(classId)?.LocKey, classId);

    /// <summary>A figure on the board, named as the kind of figure it is: a character, a summon or a monster.</summary>
    public static string OfFigure(RulesDatabase? rules, BoardFigure figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return figure.Role switch
        {
            FigureRole.Player => OfCharacter(rules, figure.ClassId),
            FigureRole.HeroSummon => OfSummon(rules, figure.ClassId),
            _ => OfMonster(rules, figure.ClassId),
        };
    }

    private static string Name(RulesDatabase? rules, string? locKey, string classId) =>
        locKey is not null && rules?.DisplayName(locKey) is { Length: > 0 } name ? name : classId;
}
