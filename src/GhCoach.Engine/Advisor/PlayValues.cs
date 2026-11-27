using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Advisor;

/// <summary>What one attack does to one target.</summary>
/// <param name="Figure">Index into the live line's figures.</param>
/// <param name="Damage">Expected health the target loses: the damage the modifier deck leaves, never more than it has.</param>
/// <param name="KillChance">The chance the attack takes all it has; 0 when its health is not in the live line.</param>
public sealed record AttackHit(int Figure, double Damage, double KillChance)
{
    /// <summary>The health the target's Retaliate is expected to take off the attacker: it retaliates when the attack does not kill it and the attacker is in its range.</summary>
    public double RetaliateTaken { get; init; }
}

/// <summary>An amount of healing or shield for one figure.</summary>
public sealed record Gain(int Figure, int Amount)
{
    /// <summary>The part of it that counts: below 1 from a summon that retaliate may have killed (docs/phase-3-plan.md §3j, A5).</summary>
    public double Share { get; init; } = 1;
}

/// <summary>A condition a play puts on a figure (docs/phase-3-plan.md §3h): a monster that is not immune and does not have it, or one of the party.</summary>
/// <param name="Figure">Index into the live line's figures.</param>
/// <param name="OnParty">On the player's own side, which goes on the board; on a monster it is kept apart from it.</param>
public sealed record ConditionPut(int Figure, string Condition, bool OnParty);

/// <summary>
/// What a play of one card half does before anyone answers (docs/phase-3-plan.md, P3-M4): damage and kills by target, the healing that was
/// really missing, the shield each figure gets, and where the acting figure ends.
/// </summary>
/// <param name="Unpriced">Types of ability the play includes that this does not price (conditions, summons, retaliate…), each once.</param>
public sealed record PlayValue(
    ImmutableArray<AttackHit> Hits,
    ImmutableArray<Gain> Heals,
    ImmutableArray<Gain> Shields,
    int EndHex,
    ImmutableArray<string> Unpriced)
{
    public double Damage => Hits.Sum(hit => hit.Damage);

    /// <summary>Expected enemies killed.</summary>
    public double Kills => Hits.Sum(hit => hit.KillChance);

    public double Healing => Heals.Sum(heal => heal.Amount * heal.Share);

    /// <summary>The figure that makes the play, as an index into the live line's figures.</summary>
    public int Attacker { get; init; }

    /// <summary>The health the targets' Retaliates are expected to take off the attacker, never more than it has; no shield takes it off.</summary>
    public double RetaliateTaken { get; init; }

    /// <summary>For a summon's play, what retaliate may have done to it once the play is made (§3j, A5); null for anyone else's.</summary>
    internal SummonWear? Wear { get; init; }

    /// <summary>The figures, by index in the live line, a heal of the play takes Poison, Wound or both off, each once.</summary>
    public ImmutableArray<int> Cleansed { get; init; } = [];

    /// <summary>The conditions the play puts on figures, in order; a curse once for each time, and nothing on a figure that is immune or has it already.</summary>
    public ImmutableArray<ConditionPut> Inflicted { get; init; } = [];

    /// <summary>Whether the play poisons anyone on the player's own side.</summary>
    public bool PoisonsParty => Inflicted.Any(put => put.OnParty && put.Condition == CardConditions.Poison);

    /// <summary>Whether the play stuns, disarms, immobilizes or muddles a monster.</summary>
    public bool HindersMonsters => Inflicted.Any(put => !put.OnParty && Disables.Is(put.Condition));

    /// <summary>Whether what the play is worth depends on what the monsters are expected to do: it shields, sings, cures, poisons one of the party, curses, or stops or hinders a monster.</summary>
    public bool NeedsForecast => !Shields.IsEmpty || ChangesSongs || !Cleansed.IsEmpty || PoisonsParty || Inflicted.Any(put => put.Condition == CardConditions.Curse) || HindersMonsters;

    /// <summary>The song the play sang, when it did (docs/phase-3-plan.md §3g). What it is worth is not here: that depends on the songs up and on the monsters.</summary>
    public Song? Sung { get; init; }

    /// <summary>The card of the song the singing took the place of; 0 when it took a free slot or sang nothing.</summary>
    public int Replaced { get; init; }

    /// <summary>How many song slots the play took (an <c>AddSong</c>).</summary>
    public int SlotsAdded { get; init; }

    /// <summary>Whether the play changes which songs are up or how many a character may have.</summary>
    public bool ChangesSongs => Sung is not null || SlotsAdded > 0;
}

/// <summary>
/// Prices one <see cref="Play"/> of a card half on a board. Damage comes from the attacker's modifier deck as it stands, with the
/// attacker's advantage or disadvantage, and 1 more on a poisoned target, less the target's Shield the attack does not pierce; a target
/// that is not killed retaliates on an attacker within its range (<see cref="MonsterDefences"/>, docs/phase-3-plan.md §3i). Healing counts
/// what a figure was missing, and nothing on a poisoned one, which the heal cures instead (§3h).
/// The attacker's own bonuses (perks, items, active bonuses) are not added: they are the turn search's (docs/phase-3-plan.md §3b).
/// </summary>
public static class PlayValues
{
    private const string Attack = "Attack";
    private const string Heal = "Heal";
    private const string Shield = "Shield";
    private const string Move = "Move";

    /// <summary>A condition goes on a monster summons may have killed only when it is at least as likely there as not.</summary>
    private const double LikelierThanNot = 0.5;

    /// <summary>What a song the advisor does not price, and a song slot, are called in the list of what is not counted.</summary>
    private const string UnpricedSong = "Song";

    private const string UnpricedSlot = "Song slot";

    /// <param name="deck">The cards the actor's next draw comes from (<c>DeckSummarizer.DrawGroups</c>); empty when unknown, which prices an attack at its printed damage.</param>
    public static PlayValue Of(TurnState state, ImmutableArray<CardEffect> half, Play play, ImmutableArray<DeckGroup> deck)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(play);

        var effects = LegalPlays.Performed(state, half).ToList();
        // A summon can't pay to stay alive, so what it does counts for the chance retaliate has left it there (§3j, A5).
        var wear = state.Actor.Role == FigureRole.HeroSummon ? state.WearOf(state.ActorIndex) : null;
        double Share() => wear?.Alive ?? 1;
        var hits = ImmutableArray.CreateBuilder<AttackHit>();
        var heals = ImmutableArray.CreateBuilder<Gain>();
        var shields = ImmutableArray.CreateBuilder<Gain>();
        var unpriced = new List<string>();
        var cleansed = new List<int>();
        var inflicted = new List<ConditionPut>();
        Song? sung = null;
        int replaced = 0, slots = 0;
        var at = state.ActorHex;

        for (var index = 0; index < play.Steps.Length && index < effects.Count; index++)
        {
            switch (play.Steps[index])
            {
                case TargetStep { Type: Attack } attack:
                    var advantage = AdvantageNow(state, inflicted);
                    var pierce = effects[index].Pierce;
                    var blows = attack.Targets.Select(target => Hit(state, at, target, attack.Amount, pierce, deck, IsPoisoned(state, target, inflicted), advantage)).ToList();
                    var there = Share();
                    var landed = attack.Targets;
                    if (wear is null)
                    {
                        hits.AddRange(blows.Select(blow => blow.Hit));
                    }
                    else
                    {
                        var (resolved, worn) = Resolve(InAttackOrder(state, at, effects[index], blows), wear, effects[index].MultiPass, state.Actor.Health);
                        wear = worn;
                        hits.AddRange(resolved.Select(pair => pair.Hit));
                        // A target's conditions land with the blow on it, which comes only if the summon is there to deal it.
                        landed = [.. resolved.Where(pair => pair.Share > LikelierThanNot).Select(pair => pair.Hit.Figure)];
                    }
                    // The conditions land once the attack's targets are resolved, so they strengthen only what comes after it.
                    Inflict(state, landed, attack.Inflicts, inflicted, unpriced);
                    if (there > LikelierThanNot)
                        Inflict(state, attack.PoisonsFriends, [CardConditions.Poison], inflicted, unpriced);
                    break;
                case TargetStep condition when CardConditions.IsCondition(condition.Type):
                    if (Share() > LikelierThanNot)
                        Inflict(state, condition.Targets, condition.Inflicts, inflicted, unpriced);
                    break;
                case TargetStep { Type: Heal } heal:
                    foreach (var target in heal.Targets)
                    {
                        if (Mend(state, target, heal.Amount, cleansed, cures: Share() > LikelierThanNot) is var restored and > 0)
                            heals.Add(new Gain(target, restored) { Share = Share() });
                    }
                    break;
                case TargetStep { Type: Shield } shield:
                    shields.AddRange(shield.Targets.Select(target => new Gain(target, shield.Amount) { Share = Share() }));
                    break;
                case MoveStep move:
                    at = move.To;
                    break;
                case SongStep song:
                    // What a song is worth depends on the songs up and on the monsters, so it is priced by the search; here it is only marked.
                    if (song.Sung is { } singing)
                    {
                        (sung, replaced) = (singing, song.Replaces);
                        if (!singing.IsPriced)
                            NoteUnpriced(unpriced, UnpricedSong);
                    }
                    if (song.SlotsAdded > 0)
                    {
                        slots += song.SlotsAdded;
                        NoteUnpriced(unpriced, UnpricedSlot);
                    }
                    break;
                default:
                    NoteUnpriced(unpriced, play.Steps[index].Type);
                    break;
            }
        }
        return new PlayValue(hits.ToImmutable(), heals.ToImmutable(), shields.ToImmutable(), play.EndHex, [.. unpriced])
        {
            Attacker = state.ActorIndex,
            RetaliateTaken = AtMost(hits.Sum(hit => hit.RetaliateTaken), state.Actor.Health),
            Wear = wear is null || ReferenceEquals(wear, state.WearOf(state.ActorIndex)) ? null : wear,
            Sung = sung,
            Replaced = replaced,
            SlotsAdded = slots,
            Cleansed = [.. cleansed],
            Inflicted = [.. inflicted],
        };
    }

    /// <summary>Whether an attack on the figure now gets Poison's 1: it is poisoned on the board, by this turn, or by a step before it in this play.</summary>
    private static bool IsPoisoned(TurnState state, int target, List<ConditionPut> inflicted) =>
        state.IsPoisoned(target) || inflicted.Any(put => put.Figure == target && put.Condition == CardConditions.Poison);

    /// <summary>The attacker's advantage on its next attack, with the Strengthen a step of this play has put on it.</summary>
    private static AttackAdvantage AdvantageNow(TurnState state, List<ConditionPut> inflicted) =>
        inflicted.Any(put => put.Figure == state.ActorIndex && put.Condition == CardConditions.Strengthen)
            ? (state.Actor with { Conditions = state.Actor.Conditions.Add(CardConditions.Strengthen) }).Advantage
            : state.Actor.Advantage;

    /// <summary>
    /// Puts the conditions on each of the figures: a monster that is immune takes none, and no figure takes a condition it already has but a
    /// curse, which is a card in the monster deck, so each one counts. A condition the advisor does not count is noted as not counted: on
    /// the party, that is any but Poison, a curse and a Strengthen on the one who plays it, since nothing else reads the others there.
    /// </summary>
    private static void Inflict(TurnState state, ImmutableArray<int> targets, ImmutableArray<string> conditions, List<ConditionPut> inflicted, List<string> unpriced)
    {
        foreach (var target in targets)
        {
            var figure = state.Live.Figures[target];
            var onParty = SituationBuilder.IsTarget(figure);
            foreach (var condition in conditions)
            {
                var strengthensSelf = condition == CardConditions.Strengthen && target == state.ActorIndex;
                var countedHere = CardConditions.IsPriced(condition) && !(onParty && (Disables.Is(condition) || condition == CardConditions.Wound));
                if (!countedHere && !strengthensSelf)
                {
                    NoteUnpriced(unpriced, condition);
                    continue;
                }
                if (!onParty && (state.ConditionRules.IsImmune(figure, condition) || state.TakenBefore(target) > LikelierThanNot))
                    continue;
                if (condition != CardConditions.Curse && (state.HasCondition(target, condition) || inflicted.Any(put => put.Figure == target && put.Condition == condition)))
                    continue;
                inflicted.Add(new ConditionPut(target, condition, onParty));
            }
        }
    }

    /// <summary>A loss that can't be more than the attacker's health; with a health the line does not give, the whole of it.</summary>
    internal static double AtMost(double loss, int health) => health > 0 ? Math.Min(loss, health) : loss;

    /// <summary>What one attack does to one target if the attacker is there to make it, and the retaliate it may draw.</summary>
    /// <param name="Retaliate">What the target's retaliates take off an attacker where this one stands.</param>
    /// <param name="Survives">The chance the target is there and lives through the attack, which is when it retaliates.</param>
    private readonly record struct Blow(AttackHit Hit, int Retaliate, double Survives);

    /// <summary>
    /// The order an attack's targets are attacked in (§3j, A5). Where the card takes every target or places an area, it is the game's: nearest
    /// first, then lower initiative, then by row and column (<c>GameState.cs:2868-2885</c>). Where you pick them one by one, those that can't
    /// retaliate come first, then the likeliest kill, and the game's order settles a tie.
    /// </summary>
    private static IEnumerable<Blow> InAttackOrder(TurnState state, int from, CardEffect attack, List<Blow> blows)
    {
        var distances = state.Grid.ProximityDistances(from);
        var games = blows
            .OrderBy(blow => distances[state.HexOf(blow.Hit.Figure)])
            .ThenBy(blow => state.InitiativeOf(blow.Hit.Figure))
            .ThenBy(blow => state.Live.Figures[blow.Hit.Figure].Y)
            .ThenBy(blow => state.Live.Figures[blow.Hit.Figure].X);
        return LegalPlays.PicksOrder(attack)
            ? games.OrderBy(blow => blow.Retaliate > 0).ThenByDescending(blow => blow.Hit.KillChance)
            : games;
    }

    /// <summary>
    /// What a summon's attack does, each target counted for the chance it is there to attack it, and what retaliate leaves of it. By default
    /// each target counts for what the ones before it leave; an attack that hits all at once counts each for what it was when it began, and the
    /// retaliates come after. Each hit's <see cref="AttackHit.RetaliateTaken"/> is the health the summon is expected to lose to it.
    /// </summary>
    private static (List<(AttackHit Hit, double Share)> Hits, SummonWear Wear) Resolve(IEnumerable<Blow> inOrder, SummonWear wear, bool multiPass, int health)
    {
        var atStart = wear.Alive;
        var resolved = new List<(AttackHit, double)>();
        foreach (var blow in inOrder)
        {
            var share = multiPass ? wear.Alive : atStart;
            var (after, lost) = wear.Struck(blow.Retaliate, blow.Survives, health);
            wear = after;
            resolved.Add((blow.Hit with { Damage = blow.Hit.Damage * share, KillChance = blow.Hit.KillChance * share, RetaliateTaken = lost }, share));
        }
        return (resolved, wear);
    }

    /// <param name="from">The hex the attack is made from, which says whether a Retaliate reaches the attacker.</param>
    private static Blow Hit(
        TurnState state,
        int from,
        int target,
        int amount,
        int pierce,
        ImmutableArray<DeckGroup> deck,
        bool poisoned,
        AttackAdvantage advantage)
    {
        var figure = state.Live.Figures[target];
        var health = figure.Health;
        var defence = state.Defences.Of(figure);
        var shield = Math.Max(0, defence.Shield - pierce);
        var strength = Math.Max(0, amount) + (poisoned ? BoardFigure.PoisonAdds : 0);
        var drawn = deck.IsDefaultOrEmpty
            ? ImmutableSortedDictionary<int, double>.Empty.Add(strength, 1.0)
            : state.Odds.Of(deck, strength, advantage);
        var damage = drawn.Select(pair => (Dealt: Math.Max(0, pair.Key - shield), Chance: pair.Value)).ToList();
        var retaliate = defence.RetaliateAt(state.Grid.ProximityDistances(from)[state.HexOf(target)]);
        // A monster a summon's turn before yours may have killed counts only for the chance it is there.
        var there = 1 - state.TakenBefore(target);

        // A target whose health the line does not give can't be killed here, and takes everything the attack does.
        if (health <= 0)
        {
            var unkillable = new AttackHit(target, there * damage.Sum(outcome => outcome.Dealt * outcome.Chance), 0.0) { RetaliateTaken = there * retaliate };
            return new Blow(unkillable, retaliate, there);
        }
        var kill = damage.Where(outcome => outcome.Dealt >= health).Sum(outcome => outcome.Chance);
        var hit = new AttackHit(target, there * damage.Sum(outcome => Math.Min(outcome.Dealt, health) * outcome.Chance), there * kill)
        {
            RetaliateTaken = there * retaliate * (1 - kill),
        };
        return new Blow(hit, retaliate, there * (1 - kill));
    }

    /// <summary>
    /// What one heal does to a figure: the health it restores, which is what was missing (the printed amount when the most health the figure
    /// can have isn't known), and none while the figure is poisoned. A heal cures Poison and Wound, and the figure is noted in
    /// <paramref name="cleansed"/>, so a heal after it in the same play finds it cured.
    /// </summary>
    /// <param name="cures">Whether the heal counts as curing: not one from a summon that is likelier gone than not.</param>
    private static int Mend(TurnState state, int target, int amount, List<int> cleansed, bool cures)
    {
        var figure = state.Live.Figures[target];
        if (figure.IsPoisonedOrWounded && !cleansed.Contains(target))
        {
            if (cures)
                cleansed.Add(target);
            if (figure.IsPoisoned)
                return 0;
        }
        return figure.MaxHealth > 0 ? Math.Clamp(figure.MaxHealth - figure.Health, 0, amount) : amount;
    }

    private static void NoteUnpriced(List<string> unpriced, string type)
    {
        // A move is priced by where it ends; the attack, heal and shield cases above are priced by their targets.
        if (type != Move && !unpriced.Contains(type))
            unpriced.Add(type);
    }
}
