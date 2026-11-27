using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What the turn search needs to price a card that commands summons (<see cref="Command"/>): each summon's stats, and whose it is. The live
/// line does not say who owns a summon, but the export does (<see cref="SummonOwners"/>); one that two classes can make has no single owner
/// and is not commanded, so the search leaves it out rather than guessing.
/// </summary>
/// <param name="Summons">Hero summon class ID to its stats.</param>
/// <param name="Owners">Summon class ID to the class ID of the character who owns it.</param>
public sealed record CommandRules(IReadOnlyDictionary<string, HeroSummon> Summons, IReadOnlyDictionary<string, string> Owners)
{
    private const double Gone = 1e-9;

    /// <summary>Class ID to the class ID of the summon it always brings, which a command on a companion picks.</summary>
    public IReadOnlyDictionary<string, string> Companions { get; init; } = ImmutableDictionary<string, string>.Empty;

    public static CommandRules From(RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var companions = rules.Classes.Values
            .Where(character => !string.IsNullOrEmpty(character.CompanionSummonId))
            .ToImmutableDictionary(character => character.Id, character => character.CompanionSummonId!, StringComparer.Ordinal);
        return new CommandRules(rules.Summons, SummonOwners.Of(rules)) { Companions = companions };
    }

    /// <summary>
    /// What a command can pick from the acting character's hex, by the command's own targeting: its filter, its range and how many it takes
    /// (the game's filter lets <c>Companion</c> pick the character's companion and no other summon). Only the character's own summons are
    /// priced. A command with no range reaches wherever they are.
    /// </summary>
    /// <param name="state">The board when the command is played, for the character who commands.</param>
    internal CommandPick PickedBy(CardEffect command, TurnState state)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(state);

        var filter = CardConditions.FilterOf(command.Raw);
        var allies = filter.Contains("Ally");
        var companionOnly = !allies && filter.Contains("Companion");
        var summonsOnly = companionOnly || SaysSummons(command);
        var friends = allies || companionOnly ? InReach(state, command.Range, Side.Friend) : [];

        var owner = state.Actor.ClassId;
        var companion = Companions.GetValueOrDefault(owner);
        var summons = friends.Where(index =>
            state.Live.Figures[index] is { Role: FigureRole.HeroSummon } summon
            && state.ShareAlive(index) > Gone // one retaliate surely killed is not there to command (§3j, A5)
            && Summons.ContainsKey(summon.ClassId)
            && Owners.TryGetValue(summon.ClassId, out var ownedBy)
            && ownedBy == owner
            && (!companionOnly || summon.ClassId == companion));

        var others = (!summonsOnly && friends.Any(index => state.Live.Figures[index].Role == FigureRole.Player))
            || (filter.Contains("Enemy") && !InReach(state, command.Range, Side.Foe).IsEmpty);
        return new CommandPick([.. summons], MostPickedBy(command), others);
    }

    private static bool SaysSummons(CardEffect command) =>
        command.Raw["Filter"] is YMapping detailed && detailed.Str("ActorType") == "Summon";

    /// <summary>The figures on one side the command reaches; all of them when it has no range.</summary>
    private static ImmutableArray<int> InReach(TurnState state, int? range, Side side)
    {
        if (range is null)
            return [.. Enumerable.Range(0, state.Live.Figures.Length).Where(index => state.SideOf(index) == side)];
        return side == Side.Foe
            ? Targeting.Foes(state, state.ActorHex, range)
            : Targeting.Allies(state, state.ActorHex, range.Value);
    }

    /// <summary>How many figures a command takes: every one it reaches when it says so, else as many as it prints, one when it prints none.</summary>
    private static int MostPickedBy(CardEffect command) => command.Targets switch
    {
        null => command.Raw.Str("Targeting") == "All" ? int.MaxValue : 1,
        < 0 => int.MaxValue,
        var printed => Math.Max(printed.Value, 1),
    };
}

/// <summary>What a command can pick (<see cref="CommandRules.PickedBy"/>).</summary>
/// <param name="Summons">The character's own summons it reaches, as indices into the live line's figures.</param>
/// <param name="Most">How many of them it takes.</param>
/// <param name="CanPickOthers">It can also pick a figure whose play is not priced: a monster, or another character.</param>
internal readonly record struct CommandPick(ImmutableArray<int> Summons, int Most, bool CanPickOthers);
