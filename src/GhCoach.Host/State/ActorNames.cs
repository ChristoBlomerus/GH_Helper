using GhCoach.Engine.RulesData;

namespace GhCoach.Host.State;

/// <summary>How the tiles and the advice name a character or a summon: the game's own name, or the class id when the rules don't have one. The advisors name them the same way (the Engine's <see cref="GhCoach.Engine.Advisor.ActorNames"/>), so a sentence and a heading agree.</summary>
internal static class ActorNames
{
    public static string Of(RulesDatabase? rules, string classId, bool summon) =>
        summon
            ? GhCoach.Engine.Advisor.ActorNames.OfSummon(rules, classId)
            : GhCoach.Engine.Advisor.ActorNames.OfCharacter(rules, classId);
}
