using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>One choice made while playing a card half.</summary>
public abstract record PlayStep(string Type);

/// <summary>A move that ends on <paramref name="To"/>: the start hex when the figure stays put.</summary>
public sealed record MoveStep(int To, int Cost) : PlayStep("Move");

/// <summary>An ability aimed at figures (indices into the live line): an attack or a condition at enemies, a heal or shield at friends. None means it was left out.</summary>
public sealed record TargetStep(string Type, int Amount, ImmutableArray<int> Targets) : PlayStep(Type)
{
    /// <summary>The conditions it puts on each of its targets: an attack's own, or what a condition ability is (docs/phase-3-plan.md §3h).</summary>
    public ImmutableArray<string> Inflicts { get; init; } = [];

    /// <summary>The figures on its own side it poisons besides: the attacker's allies beside a target, or in an area attack's area.</summary>
    public ImmutableArray<int> PoisonsFriends { get; init; } = [];
}

/// <summary>An ability played as printed with no choice listed: it has none (a loot, an element), or its choice isn't modelled yet (an area attack).</summary>
public sealed record UnchosenStep(string Type, string Reason) : PlayStep(Type);

/// <summary>
/// What is done with a song half (docs/phase-3-plan.md §3g): the song is sung, in the place of the one on card <paramref name="Replaces"/> when
/// her slots are full (0 when it takes a free one), or it is left out. An <c>AddSong</c> takes <paramref name="SlotsAdded"/> slots, or none
/// when it is left out.
/// </summary>
public sealed record SongStep(string Type, Song? Sung, int Replaces, int SlotsAdded) : PlayStep(Type)
{
    /// <summary>Whether the song was sung, or the slot taken, rather than left out.</summary>
    public bool Sings => Sung is not null || SlotsAdded > 0;
}

/// <summary>One way to play a card half: the choice for each of its abilities in order, and the hex the figure ends on.</summary>
public sealed record Play(ImmutableArray<PlayStep> Steps, int EndHex);

/// <summary>
/// Every way one card half can be played from a <see cref="TurnState"/> (docs/phase-3-plan.md, P3-M3). Abilities are played in the order
/// printed, each may be left out, and a move changes the hex the abilities after it are played from. A stunned figure has one play: none.
/// A disarmed one can't attack. Area attacks and attacks with other targeting rules are listed as played as printed, for now.
/// </summary>
public static class LegalPlays
{
    private const int DefaultAmount = 2;
    private const int EveryTargetInReach = -1;

    private static readonly HashSet<string> FriendTypes = new(StringComparer.Ordinal) { "Heal", "Shield", "Retaliate" };

    /// <summary>
    /// Abilities that cost nothing to play and are worth what a forecast says they are, so that the forecast not seeing a use for one is no
    /// reason to leave it out: they are offered played first and left out last, where a tie goes to the play offered first. A heal on someone
    /// with nothing missing, or an attack that does nothing, is worth nothing for sure, so those are offered left out first.
    /// </summary>
    private static readonly HashSet<string> FreeToPlay = new(StringComparer.Ordinal) { "Shield", "Retaliate" };

    private const string AreaKey = "AreaEffect";

    /// <summary>Keys that give an attack targets other than "pick up to n in reach" (and other than an area, which is placed), and the reason each is not listed yet.</summary>
    private static readonly (string Key, string Reason)[] OtherTargeting =
    [
        ("AllTargetsOnMovePath", "it attacks every enemy on the move's path, which is not listed yet"),
        ("MultiPassAttack", "it attacks along a line, which is not listed yet"),
    ];

    /// <summary>The top half anyone may play instead of a card's: attack 2, melee.</summary>
    public static ImmutableArray<CardEffect> DefaultTop { get; } = [Default("DefaultAttack", "Attack")];

    /// <summary>The bottom half anyone may play instead of a card's: move 2.</summary>
    public static ImmutableArray<CardEffect> DefaultBottom { get; } = [Default("DefaultMove", "Move")];

    public static ImmutableArray<Play> Of(TurnState state, ImmutableArray<CardEffect> half)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Actor.Has("Stun"))
            return [new Play([], state.ActorHex)];

        var plays = ImmutableArray.CreateBuilder<Play>();
        Expand(state, [.. Performed(state, half)], 0, [], plays);
        return plays.ToImmutable();
    }

    /// <summary>The abilities the figure itself plays, in order: merged abilities are their parts, but a command stays whole, since its parts are the summon's.</summary>
    public static IEnumerable<CardEffect> PlayedBy(IEnumerable<CardEffect> half) =>
        CardEffects.Leaves(half, effect => effect.Type == Command.Type);

    /// <summary>
    /// <see cref="PlayedBy"/> as the songs up leave them for the acting figure, a summon it commands included: the Song of Speed gives each
    /// move one more hex and each ranged attack one more range (docs/phase-3-plan.md §3j).
    /// </summary>
    internal static IEnumerable<CardEffect> Performed(TurnState state, IEnumerable<CardEffect> half)
    {
        var bonus = state.Songs.BonusFor(state.Actor.ClassId);
        return PlayedBy(half).Select(effect => Boosted(effect, bonus));
    }

    /// <summary>An ability with a song's bonus: a move with anything to move goes further, and an attack that is ranged reaches further.</summary>
    internal static CardEffect Boosted(CardEffect effect, SongBonus bonus) => effect.Type switch
    {
        "Move" when effect.Amount > 0 && bonus.Move != 0 => effect with { Amount = effect.Amount + bonus.Move },
        "Attack" when effect.Range > 1 && bonus.Range != 0 => effect with { Range = effect.Range + bonus.Range },
        _ => effect,
    };

    private static void Expand(TurnState state, IReadOnlyList<CardEffect> effects, int index, ImmutableArray<PlayStep> chosen, ImmutableArray<Play>.Builder plays)
    {
        if (index == effects.Count)
        {
            plays.Add(new Play(chosen, state.ActorHex));
            return;
        }
        foreach (var (step, next) in Choices(state, effects[index]))
            Expand(next, effects, index + 1, chosen.Add(step), plays);
    }

    private static IEnumerable<(PlayStep Step, TurnState Next)> Choices(TurnState state, CardEffect effect)
    {
        if (effect.Type == "Move")
            return Reach.Of(state, effect.Amount, effect.Jump, effect.Fly).Select(end => ((PlayStep)new MoveStep(end.Hex, end.Cost), state.MovedTo(end.Hex)));

        if (effect.Type == "Attack")
        {
            if (AreaOf(effect) is { } area)
                return Placed(state, effect, area);
            if (OtherTargetingOf(effect) is { } reason)
                return [(new UnchosenStep(effect.Type, reason), state)];
            var foes = state.Actor.Has("Disarm") ? [] : Targeting.Foes(state, state.ActorHex, effect.Range);
            var ownSide = CardConditions.OwnSideOf(effect);
            return SetsOf(state, effect, foes, effect.Targets)
                .Select(set => ((PlayStep)Attacking(effect, set, ownSide == OwnSidePoison.BesideTarget ? Beside(state, set) : []), state));
        }

        if (CardConditions.IsAimed(effect))
            return Conditioned(state, effect);
        // Strengthening yourself costs nothing and can only help the attacks after it, so it is always played.
        if (CardConditions.IsSelfStrengthen(effect))
            return [(new TargetStep(effect.Type, effect.Amount, [state.ActorIndex]) { Inflicts = [CardConditions.Strengthen] }, state)];

        // A song is checked before the type it is printed as: a shield that overrides itself as a song is not a shield on the one who sings it.
        if (SongReader.IsSong(effect))
            return Sung(state, effect);
        if (effect.Type == SongReader.AddSong)
            return Slot(effect, state);

        if (FriendTypes.Contains(effect.Type))
            return Helped(state, effect);

        if (effect.Type == Command.Type)
            return [(new UnchosenStep(effect.Type, "a summon plays it, from its own hex (Command.For)"), state)];

        return [(new UnchosenStep(effect.Type, "played as printed"), state)];
    }

    /// <summary>
    /// A heal, shield or retaliate on your side. An aura goes to everyone its own filter and reach name at once, however its ability is filtered
    /// (Echoing Aria's bottom is <c>Filter: Self</c>), and judged from the one who plays it. A filter the advisor can't read is not guessed.
    /// </summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Helped(TurnState state, CardEffect effect)
    {
        var aura = FriendFilter.OfAura(effect);
        var filter = aura ?? FriendFilter.Of(effect);
        if (!filter.Unread.IsEmpty)
            return [(new UnchosenStep(effect.Type, $"a filter the advisor does not read: {string.Join(", ", filter.Unread)}"), state)];

        var reach = aura is null ? Targeting.ReachOf(effect) : Targeting.AuraReachOf(effect);
        var friends = Targeting.Friends(state, state.ActorHex, filter, reach);
        return SetsOf(state, effect, friends, aura is null ? effect.Targets : EveryTargetInReach)
            .Select(set => ((PlayStep)new TargetStep(effect.Type, effect.Amount, set), state));
    }

    /// <summary>
    /// A song: sung, in the place of each song she has up when her slots are full (the player picks, and the search finds the one that costs
    /// least to lose), or left out. With a free slot it costs nothing, so like a shield it is offered sung first and left out last; where it
    /// would take the place of a song, leaving it out comes first, so that a tie never replaces one (docs/phase-3-plan.md §3i).
    /// A song whose card is already up is not sung again.
    /// </summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Sung(TurnState state, CardEffect effect)
    {
        var song = SongReader.Of(effect)!;
        var leftOut = ((PlayStep)new SongStep(effect.Type, null, 0, 0), state);
        if (state.Songs.IsUp(song.CardId))
            return [leftOut];

        var replaceable = state.Songs.Replaceable(state.Actor.ClassId);
        if (replaceable.IsEmpty)
            return [((PlayStep)new SongStep(effect.Type, song, 0, 0), state), leftOut];
        return replaceable.Select(up => ((PlayStep)new SongStep(effect.Type, song, up.Song.CardId, 0), state)).Prepend(leftOut);
    }

    /// <summary>A card that gives a song slot: taken, or left out. Taking it costs nothing, so it is offered first.</summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Slot(CardEffect effect, TurnState state) =>
    [
        (new SongStep(effect.Type, null, 0, effect.Amount), state),
        (new SongStep(effect.Type, null, 0, 0), state),
    ];

    /// <summary>
    /// An area attack: leaving it out, or each set of enemies one placement of its pattern hits. One that poisons everyone in its area also
    /// tells placements apart by the allies they catch. A pattern the text of which is not a list of hexes stays unplaced.
    /// </summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Placed(TurnState state, CardEffect effect, string area)
    {
        var ownSide = CardConditions.OwnSideOf(effect);
        IReadOnlyList<AreaAttacks.Caught>? placements = state.Actor.Has("Disarm")
            ? []
            : AreaAttacks.Placements(state, effect, area, ownSide == OwnSidePoison.InArea);
        if (placements is null)
            return [Unplaced(state, effect, area)];
        return placements
            .Select(caught => Attacking(effect, caught.Foes, ownSide == OwnSidePoison.BesideTarget ? Beside(state, caught.Foes) : caught.Friends))
            .Prepend(Attacking(effect, [], []))
            .Select(step => ((PlayStep)step, state));
    }

    private static (PlayStep Step, TurnState Next) Unplaced(TurnState state, CardEffect effect, string area) =>
        (new UnchosenStep(effect.Type, $"an area pattern that is not a list of hexes ('{area}'): its placement is not listed"), state);

    private static TargetStep Attacking(CardEffect attack, ImmutableArray<int> targets, ImmutableArray<int> poisoned) =>
        new(attack.Type, attack.Amount, targets) { Inflicts = CardConditions.RidersOf(attack), PoisonsFriends = poisoned };

    /// <summary>The attacker's allies next to any of the targets.</summary>
    private static ImmutableArray<int> Beside(TurnState state, ImmutableArray<int> targets) =>
    [
        .. Enumerable.Range(0, state.Live.Figures.Length)
            .Where(figure => state.SideOf(figure) == Side.Friend && targets.Any(target => state.Grid.IsAdjacent(state.HexOf(target), state.HexOf(figure)))),
    ];

    /// <summary>
    /// A condition ability aimed at enemies: each set it may pick, or each placement of its area, then leaving it out. It costs nothing and
    /// what it is worth rests on what the monsters do, so like a shield it is offered played first.
    /// </summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Conditioned(TurnState state, CardEffect effect)
    {
        IEnumerable<ImmutableArray<int>> sets;
        if (AreaOf(effect) is { } area)
        {
            if (AreaAttacks.Placements(state, effect, area, false) is not { } placements)
                return [Unplaced(state, effect, area)];
            sets = placements.Select(caught => caught.Foes).Append([]);
        }
        else
        {
            var everywhere = effect.Raw.Str("Targeting") == "All";
            var foes = everywhere && effect.Range is null ? EveryFoe(state) : Targeting.Foes(state, state.ActorHex, effect.Range);
            sets = SetsOf(state, effect, foes, everywhere ? EveryTargetInReach : effect.Targets);
        }

        var inflicts = CardConditions.PutBy(effect);
        return sets.Select(set => ((PlayStep)new TargetStep(effect.Type, effect.Amount, set) { Inflicts = inflicts }, state));
    }

    /// <summary>Every enemy that can be picked, wherever it is: what "all enemies" with no range means.</summary>
    private static ImmutableArray<int> EveryFoe(TurnState state) =>
        [.. Enumerable.Range(0, state.Live.Figures.Length).Where(figure => state.SideOf(figure) == Side.Foe && !state.Live.Figures[figure].Has("Invisible"))];

    private static IEnumerable<ImmutableArray<int>> SetsOf(TurnState state, CardEffect effect, ImmutableArray<int> candidates, int? count) =>
        Offered(state, effect.Type, [.. Aims(candidates, count)]);

    /// <summary>
    /// The order the target sets are offered in, which settles a tie (<see cref="FreeToPlay"/>). A heal that cures someone of Poison or
    /// Wound is like a shield, so those are offered before leaving it out; a heal that cures no one comes after.
    /// </summary>
    private static IEnumerable<ImmutableArray<int>> Offered(TurnState state, string type, ImmutableArray<ImmutableArray<int>> aimed)
    {
        if (FreeToPlay.Contains(type) || CardConditions.IsCondition(type))
            return aimed.Append([]);

        bool Cures(ImmutableArray<int> set) => type == "Heal" && set.Any(figure => state.Live.Figures[figure].IsPoisonedOrWounded);
        return aimed.Where(Cures).Append([]).Concat(aimed.Where(set => !Cures(set)));
    }

    /// <summary>Every set of one to <paramref name="count"/> targets; all of them at once when it hits everyone in reach. None when nothing is in reach.</summary>
    private static IEnumerable<ImmutableArray<int>> Aims(ImmutableArray<int> candidates, int? count)
    {
        if (candidates.IsEmpty)
            yield break;
        if (count == EveryTargetInReach)
        {
            yield return candidates;
            yield break;
        }

        var most = Math.Min(Math.Max(count ?? 1, 1), candidates.Length);
        for (var size = 1; size <= most; size++)
        {
            foreach (var picked in SolverCollections.Combinations([.. candidates], size))
                yield return [.. picked];
        }
    }

    /// <summary>Whether the advisor picks an attack's targets: it places an area, or picks up to n in reach.</summary>
    internal static bool IsAimedAttack(CardEffect attack) => AreaOf(attack) is not null || OtherTargetingOf(attack) is null;

    /// <summary>
    /// Whether you set the order an attack's targets are attacked in: it picks them one by one, rather than taking every one in reach or the
    /// ones an area covers, whose order is the game's.
    /// </summary>
    internal static bool PicksOrder(CardEffect attack) => attack.Targets != EveryTargetInReach && AreaOf(attack) is null;

    /// <summary>The text of the ability's area pattern, when it has one.</summary>
    private static string? AreaOf(CardEffect effect) => MapWith(effect, AreaKey)?.Str(AreaKey) is { Length: > 0 } area ? area : null;

    /// <summary>
    /// How an attack picks its targets, when it is not "up to n in reach": the reason of the first such key that is set to <c>True</c> (cards
    /// write <c>MultiPassAttack: False</c> on ordinary attacks). A key may sit next to the type key or inside it.
    /// </summary>
    private static string? OtherTargetingOf(CardEffect effect) =>
        OtherTargeting.Where(other => bool.TryParse(MapWith(effect, other.Key)?.Str(other.Key), out var set) && set).Select(other => other.Reason).FirstOrDefault();

    /// <summary>The mapping of the effect's raw data that has the key: the effect's own, or one nested in it.</summary>
    private static YMapping? MapWith(CardEffect effect, string key) =>
        effect.Raw.Entries.Select(entry => entry.Value).OfType<YMapping>().Prepend(effect.Raw).FirstOrDefault(map => map[key] is not null);

    private static CardEffect Default(string name, string type) =>
        new(name, type, DefaultAmount, null, null, 0, false, false, [], null, [], YMapping.Empty);
}
