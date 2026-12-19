using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>The elements a play uses up (docs/phase-3-completion-plan.md §3o).</summary>
/// <param name="Effects">The half's abilities as the consumes leave them, which what comes after the play (a command) goes by.</param>
/// <param name="Elements">The elements taken.</param>
/// <param name="Changes">What is got for them, in words.</param>
public sealed record ConsumeUse(ImmutableArray<CardEffect> Effects, ImmutableArray<string> Elements, ImmutableArray<string> Changes);

/// <summary>
/// The plays of one half in its slot with the elements taken into account: each as printed, and, for each of the half's consumes whose
/// elements are there, with them used (docs/phase-3-completion-plan.md §3o). The board the plays are made from says what is there, so an
/// element a first half used is gone for the second, and one it infused is not there yet.
/// </summary>
internal static class ElementPlays
{
    /// <summary>Every way the half's consumes can be used from the elements on the board, as the abilities and the elements each comes to.</summary>
    public static IEnumerable<ConsumeUse> Uses(ElementBoard board, ImmutableArray<CardEffect> effects, ImmutableArray<ElementConsume> consumes) =>
        Variants(board, consumes, 0, new Variant(effects, [], [], [], []))
            .Select(variant => new ConsumeUse(variant.Effects, variant.Elements, variant.Changes));

    /// <summary>A half with some of its consumes used.</summary>
    private sealed record Variant(
        ImmutableArray<CardEffect> Effects,
        ImmutableArray<string> Elements,
        ImmutableArray<string> Changes,
        ImmutableArray<ImmutableArray<string>> Changed,
        ImmutableArray<string> Infusions);

    /// <summary>
    /// Every legal play of the slot with what it does; those that use nothing come first, so that a tie keeps the elements, and those that use
    /// an item (§3p) after those that don't.
    /// </summary>
    public static IEnumerable<(Play Play, PlayValue Value)> Of(TurnState state, GreedyTurn.Slot slot, ImmutableArray<DeckGroup> deck)
    {
        foreach (var (play, value) in PlayValues.OfEach(state, slot.Effects, deck))
            yield return (play, slot.Infusions.IsEmpty || !DoesSomething(state, play) ? value : value with { Infused = slot.Infusions });

        foreach (var pair in ItemPlays.Overridden(state, slot, deck))
            yield return pair;

        if (slot.Consumes.IsEmpty)
            yield break;

        var printed = new Variant(slot.Effects, [], [], [], []);
        foreach (var variant in Variants(state.Live.Elements, slot.Consumes, 0, printed))
        {
            var performed = LegalPlays.Performed(state, variant.Effects).ToList();
            var use = new ConsumeUse(variant.Effects, variant.Elements, variant.Changes);
            ImmutableArray<string> infused = [.. slot.Infusions, .. variant.Infusions];
            foreach (var (play, value) in PlayValues.OfEach(state, variant.Effects, deck))
            {
                // An element is used only when an ability it changes is performed (CPhaseAction.cs:1292-1326).
                if (variant.Changed.All(names => Performs(state, performed, play, names)))
                    yield return (play, value with { Consumed = use, Infused = infused });
            }
        }
    }

    /// <summary>Every way to use one or more of the consumes from the elements on the board, no element twice.</summary>
    private static IEnumerable<Variant> Variants(ElementBoard board, ImmutableArray<ElementConsume> consumes, int from, Variant sofar)
    {
        for (var at = from; at < consumes.Length; at++)
        {
            var consume = consumes[at];
            var applied = ConsumedEffects.Apply(sofar.Effects, consume);
            if (applied.Changes.IsEmpty)
                continue;
            foreach (var way in board.WaysToTake(consume.Elements))
            {
                var next = new Variant(
                    applied.Effects,
                    [.. sofar.Elements, .. way],
                    [.. sofar.Changes, .. applied.Changes],
                    sofar.Changed.Add(applied.Changed),
                    [.. sofar.Infusions, .. consume.Infusions]);
                yield return next;

                var left = way.Aggregate(board, (now, element) => now.Consume(element));
                foreach (var more in Variants(left, consumes, at + 1, next))
                    yield return more;
            }
        }
    }

    /// <summary>Whether the play performs one of the abilities of these names, or one holding it.</summary>
    internal static bool Performs(TurnState state, List<CardEffect> effects, Play play, ImmutableArray<string> names)
    {
        var at = state.ActorHex;
        for (var index = 0; index < play.Steps.Length && index < effects.Count; index++)
        {
            var step = play.Steps[index];
            if (Happens(step, at) && names.Any(name => Holds(effects[index], name)))
                return true;
            if (step is MoveStep move)
                at = move.To;
        }
        return false;
    }

    internal static bool DoesSomething(TurnState state, Play play)
    {
        var at = state.ActorHex;
        foreach (var step in play.Steps)
        {
            if (Happens(step, at))
                return true;
            if (step is MoveStep move)
                at = move.To;
        }
        return false;
    }

    /// <summary>Whether a step does its ability: not one left out, and not a move that goes nowhere.</summary>
    /// <param name="from">The hex the figure stands on before the step.</param>
    private static bool Happens(PlayStep step, int from) => step switch
    {
        TargetStep target => !target.Targets.IsEmpty || !target.Pushes.IsEmpty,
        MoveStep move => move.To != from,
        SongStep song => song.Sings,
        _ => true,
    };

    private static bool Holds(CardEffect effect, string name) => effect.Name == name || effect.Parts.Any(part => Holds(part, name));
}
