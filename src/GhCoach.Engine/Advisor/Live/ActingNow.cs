using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Live;

public enum ActorKind
{
    Unknown,
    Monster,
    Character,
    Summon,
}

/// <summary>The figure whose turn it is, as far as the journal says.</summary>
/// <param name="ClassId">The monster's, character's or summon's class id; null when the actor is not known.</param>
public sealed record ActingActor(ActorKind Kind, string? ClassId = null)
{
    public static readonly ActingActor Unknown = new(ActorKind.Unknown);
}

/// <summary>
/// Who is acting at this moment (docs/phase-3-plan.md, P3-M6). The live line does not say. The events name the acting figure by guid
/// (<c>CurrentPhaseActorGuid</c>); a monster's guid is on the live line, and a character's is learned from the abilities it has started under
/// that guid, so a character is known from the moment it has acted once in the scenario, and not before.
/// </summary>
public static class ActingNow
{
    private const string AbilityStart = "AbilityStart";
    private const string PlayerActor = "Player";
    private const string SummonActor = "HeroSummon";

    public static ActingActor Of(IReadOnlyList<JournalEvent> events, LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(board);

        if (LatestActorGuid(events) is not { } guid)
            return ActingActor.Unknown;
        if (board.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Monster && figure.Guid == guid) is { } monster)
            return new ActingActor(ActorKind.Monster, monster.ClassId);
        var classes = ClassesActingUnder(events, guid);
        if (classes.Count == 0)
            return ActingActor.Unknown;

        // The game logs a summon's actions with the actor type Player, under its owner's guid when they run inside the owner's turn. So a
        // character on the board wins over a summon's class under the same guid, and a class that is only a summon is a summon's turn.
        if (classes.FirstOrDefault(classId => board.Figures.Any(figure => figure.Role == FigureRole.Player && figure.ClassId == classId)) is { } character)
            return new ActingActor(ActorKind.Character, character);
        if (classes.FirstOrDefault(classId => board.Figures.Any(figure => figure.Role == FigureRole.HeroSummon && figure.ClassId == classId)) is { } summon)
            return new ActingActor(ActorKind.Summon, summon);
        return new ActingActor(ActorKind.Character, classes[0]);
    }

    /// <summary>
    /// The guid on the latest event that carries one. The game moves it to the next actor when a turn ends, and every event after that has
    /// it, so it is the acting figure's from the turn's start (which the 2026-11-20 plugin never logged) to the end of that turn.
    /// </summary>
    private static string? LatestActorGuid(IReadOnlyList<JournalEvent> events)
    {
        for (var index = events.Count - 1; index >= 0; index--)
        {
            var entry = events[index];
            if (entry.Kind == JournalKind.Event && entry.Str("CurrentPhaseActorGuid") is { Length: > 0 } guid)
                return guid;
        }
        return null;
    }

    /// <summary>The classes that started abilities under the guid, the latest first, each once.</summary>
    private static List<string> ClassesActingUnder(IReadOnlyList<JournalEvent> events, string guid)
    {
        var classes = new List<string>();
        for (var index = events.Count - 1; index >= 0; index--)
        {
            var entry = events[index];
            if (entry.Kind == JournalKind.Event
                && entry.Str("AbilitySubType") == AbilityStart
                && entry.Str("ActorType") is PlayerActor or SummonActor
                && entry.Str("CurrentPhaseActorGuid") == guid
                && entry.Str("ActorClassID") is { Length: > 0 } classId
                && !classes.Contains(classId))
                classes.Add(classId);
        }
        return classes;
    }
}
