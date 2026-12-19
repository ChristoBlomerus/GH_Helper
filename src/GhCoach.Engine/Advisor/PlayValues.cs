using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Bonuses;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Items;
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

    /// <summary>What the target's Retaliate takes off the attacker when it comes (docs/phase-3-plan.md §3i, D1); 0 when the target has none in reach.</summary>
    public int RetaliateAmount { get; init; }

    /// <summary>The chance the Retaliate comes: the target is there and lives through the attack.</summary>
    public double RetaliateChance { get; init; }

    /// <summary>The damage is the traps' and hazardous terrain's on the way of a push that comes with no attack (docs/phase-3-plan.md §3j, C6).</summary>
    public bool ByPushAlone { get; init; }

    /// <summary>Direct damage or a kill, which is no attack: it draws no modifier card (docs/phase-3-completion-plan.md §3q).</summary>
    public bool Direct { get; init; }

    /// <summary>The part of <see cref="Damage"/> that the traps and hazardous terrain on its push's way do; null without any.</summary>
    public GroundShare? Ground { get; init; }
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

    /// <summary>Where the play's pushes and pulls leave their figures, in the order they are made (docs/phase-3-plan.md §3j, C6).</summary>
    public ImmutableArray<PushDone> Pushed { get; init; } = [];

    /// <summary>The figure that makes the play, as an index into the live line's figures.</summary>
    public int Attacker { get; init; }

    /// <summary>The health the targets' Retaliates are expected to take off the attacker, never more than it has; no shield takes it off.</summary>
    public double RetaliateTaken { get; init; }

    /// <summary>
    /// The health the traps and hazardous terrain on the play's own moves are expected to take off the acting figure (docs/phase-3-completion-plan.md
    /// §3y, O3): 0 for a character that would lose all its health to them, which pays <see cref="GroundCards"/> instead.
    /// </summary>
    public double GroundTaken { get; init; }

    /// <summary>The cards a character loses to keep from losing all its health to the ground of its own moves.</summary>
    public int GroundCards { get; init; }

    /// <summary>The hexes of the traps the play's own moves set off, which are used up.</summary>
    public ImmutableArray<int> WalkSprung { get; init; } = [];

    /// <summary>What the traps on the play's own moves put on the acting figure, priced or not: the board the play leaves shows it.</summary>
    public ImmutableArray<string> WalkConditions { get; init; } = [];

    /// <summary>For a summon's play, what retaliate may have done to it once the play is made (§3j, A5); null for anyone else's.</summary>
    internal SummonWear? Wear { get; init; }

    /// <summary>The figures, by index in the live line, a heal of the play takes Poison, Wound or both off, each once.</summary>
    public ImmutableArray<int> Cleansed { get; init; } = [];

    /// <summary>The conditions the play puts on figures, in order; a curse once for each time, and nothing on a figure that is immune or has it already.</summary>
    public ImmutableArray<ConditionPut> Inflicted { get; init; } = [];

    /// <summary>Whether the play poisons anyone on the player's own side.</summary>
    public bool PoisonsParty => Inflicted.Any(put => put.OnParty && put.Condition == CardConditions.Poison);

    /// <summary>Whether the play wounds anyone on the player's own side.</summary>
    public bool WoundsParty => Inflicted.Any(put => put.OnParty && put.Condition == CardConditions.Wound);

    /// <summary>Whether the play stuns, disarms, immobilizes or muddles a monster.</summary>
    public bool HindersMonsters => Inflicted.Any(put => !put.OnParty && Disables.Is(put.Condition));

    /// <summary>Whether what the play is worth depends on what the monsters are expected to do: it shields, sings, cures, poisons one of the party, curses, or stops or hinders a monster.</summary>
    public bool NeedsForecast => !Shields.IsEmpty || !Guards.IsEmpty || ChangesSongs|| !Cleansed.IsEmpty || PoisonsParty || WoundsParty || Inflicted.Any(put => put.Condition == CardConditions.Curse) || HindersMonsters;

    /// <summary>The summons the play places (§3q).</summary>
    public ImmutableArray<BoardFigure> Summoned { get; init; } = [];

    /// <summary>The lost cards the play brings back, at most (§3q).</summary>
    public int Recovered { get; init; }

    /// <summary>The discarded cards the play brings back to the hand, at most (§3p: a stamina potion).</summary>
    public int Discards { get; init; }

    /// <summary>The items the play uses (docs/phase-3-completion-plan.md §3p); none for most.</summary>
    public ImmutableArray<ItemUse> Used { get; init; } = [];

    /// <summary>What keeping the items the play uses would have been worth, which using them costs (§3p, decision 2).</summary>
    public double Kept => Used.Sum(use => use.Keep);

    /// <summary>What the play puts on the party against attacks until the round ends (§3q).</summary>
    public ImmutableArray<RoundGuard> Guards { get; init; } = [];

    /// <summary>The bonuses the play leaves on the board for more than a round (docs/phase-4-plan.md §4g); what they are worth is <see cref="BonusWorth"/>'s, from the board the turn ends on.</summary>
    public ImmutableArray<PersistentBonus> Bonuses { get; init; } = [];

    /// <summary>The elements the play uses up and what it gets for them (docs/phase-3-completion-plan.md §3o); null when it uses none.</summary>
    public ConsumeUse? Consumed { get; init; }

    /// <summary>The elements the play infuses, which are there once the turn ends.</summary>
    public ImmutableArray<string> Infused { get; init; } = [];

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
/// that is not killed retaliates on an attacker within its range (<see cref="MonsterDefences"/>, docs/phase-3-plan.md §3i). What the traps
/// and hazardous terrain on a push's way do is added to the attack's damage, and retaliate is checked from where the target ends up (§3j,
/// C6). Healing counts what a figure was missing, and nothing on a poisoned one, which the heal cures instead (§3h).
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

    /// <summary>What a trap does to the figures around it, which is not counted.</summary>
    private const string TrapBlast = "Trap blast";

    /// <param name="deck">The cards the actor's next draw comes from (<c>DeckSummarizer.DrawGroups</c>); empty when unknown, which prices an attack at its printed damage.</param>
    public static PlayValue Of(TurnState state, ImmutableArray<CardEffect> half, Play play, ImmutableArray<DeckGroup> deck)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(play);

        return Priced(state, [.. LegalPlays.Performed(state, half)], play, deck);
    }

    /// <summary>Every legal play of a half with what it does, as <see cref="Of"/> gives it; the half's abilities are read once for them all.</summary>
    internal static IEnumerable<(Play Play, PlayValue Value)> OfEach(TurnState state, ImmutableArray<CardEffect> half, ImmutableArray<DeckGroup> deck)
    {
        List<CardEffect> effects = [.. LegalPlays.Performed(state, half)];
        return LegalPlays.Of(state, half).Select(play => (play, Priced(state, effects, play, deck)));
    }

    /// <param name="effects">The abilities as the figure performs them (<see cref="LegalPlays.Performed"/>).</param>
    private static PlayValue Priced(TurnState state, List<CardEffect> effects, Play play, ImmutableArray<DeckGroup> deck)
    {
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
        var board = state; // as the pushes made so far leave it
        var pushed = ImmutableArray.CreateBuilder<PushDone>();
        var dealt = new PlayDamage();
        var groundTaken = 0.0;
        var groundCards = 0;
        var walkSprung = new List<int>();
        var walkConditions = new List<string>();
        var summoned = new List<BoardFigure>();
        var guards = new List<RoundGuard>();
        var bonuses = new List<PersistentBonus>();
        var recovered = 0;

        // A card's guard goes on the classes of the figures it picked; picking none puts up nothing.
        void Guard(ImmutableArray<int> targets, Func<ImmutableArray<string>, RoundGuard> on)
        {
            if (!targets.IsEmpty)
                guards.Add(on([.. targets.Select(target => board.Live.Figures[target].ClassId).Distinct(StringComparer.Ordinal)]));
        }

        // A move of the acting figure's own sets off the ground on its way (§3y). A character that would lose all its health pays a card and
        // keeps it; a summon can't pay, so what the ground does is health lost, and it may be gone. A trap's blast on the figures around it
        // is named as not counted, and its conditions go on a figure that lives through it.
        void Walk(GroundOnWay way)
        {
            if (wear is not null)
            {
                var (after, lost) = wear.Struck(way.Damage, 1.0, state.Actor.Health);
                (wear, groundTaken) = (after, groundTaken + lost);
            }
            else if (state.Actor.Health > 0 && way.Damage >= state.Actor.Health - (int)groundTaken)
                groundCards++;
            else
                groundTaken += way.Damage;

            foreach (var (hex, ground) in way.Entered)
            {
                if (ground.IsTrap)
                    walkSprung.Add(hex);
                if (ground.AdjacentRange > 0)
                    NoteUnpriced(unpriced, TrapBlast);
                walkConditions.AddRange(ground.Conditions);
                if (Share() > LikelierThanNot)
                    Inflict(state, [state.ActorIndex], ground.Conditions, inflicted, unpriced);
            }
            board = board.WithSprung(way.Entered.Where(one => one.Hit.IsTrap).Select(one => one.Hex));
        }

        // A push moves its figure and sets off the traps on its way. A trap puts its conditions on a figure likelier to live through the
        // push; what it does to the figures around it is named as not counted.
        void Move(PushDone push, GroundOnWay ground, double survives)
        {
            foreach (var (hex, trap) in ground.Entered)
            {
                if (!push.Sprung.Contains(hex))
                    continue;
                if (trap.AdjacentRange > 0)
                    NoteUnpriced(unpriced, TrapBlast);
                if (survives > LikelierThanNot)
                    Inflict(state, [push.Figure], trap.Conditions, inflicted, unpriced);
            }
            pushed.Add(push);
            board = board.Pushed(push.Figure, push.To, push.Sprung);
        }

        // Pushes with no attack of their own: the traps and hazardous terrain on each way do their damage.
        void Shove(ImmutableArray<FigurePush> pushes)
        {
            foreach (var push in pushes)
            {
                var ground = GroundOnWay.Of(board, push);
                var (health, left) = dealt.Facing(push.Figure, board.Live.Figures[push.Figure].Health, ground.Damage > 0);
                var there = (1 - state.TakenBefore(push.Figure)) * left;
                var dies = health > 0 && ground.Damage >= health;
                var share = Share();
                if (ground.Damage > 0)
                {
                    var damage = health > 0 ? Math.Min(ground.Damage, health) : ground.Damage;
                    hits.Add(new AttackHit(push.Figure, there * share * damage, dies ? there * share : 0) { ByPushAlone = true, Ground = ground.ShareOf(there * share * damage) });
                    dealt.Add(push.Figure, dies ? share : 0, damage * share, carries: true);
                }
                // A summon likelier gone than not pushes no one.
                if (share > LikelierThanNot)
                    Move(Done(push, ground, ground.TrapsSetOffBy(health)), ground, dies ? 0 : there * share);
            }
        }

        // Direct damage and Kill (§3q): no modifier, no shield and no retaliate. A null amount takes all the target has.
        void Harm(ImmutableArray<int> targets, int? amount)
        {
            foreach (var target in targets)
            {
                var (health, left) = dealt.Facing(target, board.Live.Figures[target].Health, carries: true);
                var there = (1 - state.TakenBefore(target)) * left;
                var dies = amount is null || (health > 0 && amount >= health);
                var taken = amount is { } most ? (health > 0 ? Math.Min(most, health) : most) : health;
                var share = Share();
                hits.Add(new AttackHit(target, there * share * taken, dies ? there * share : 0) { Direct = true });
                dealt.Add(target, dies ? share : 0, taken * share, carries: true);
            }
        }

        for (var index = 0; index < play.Steps.Length && index < effects.Count; index++)
        {
            switch (play.Steps[index])
            {
                case TargetStep { Type: Attack } attack:
                    var advantage = AdvantageNow(state, inflicted, effects[index].Advantage);
                    var pierce = effects[index].Pierce;
                    var before = board;
                    var blows = Blows(before, at, attack, pierce, deck, target => IsPoisoned(state, target, inflicted), advantage, dealt);
                    var there = Share();
                    var landed = attack.Targets;
                    if (wear is null)
                    {
                        hits.AddRange(blows.Select(blow => blow.Hit));
                        foreach (var blow in blows)
                            dealt.Add(blow.Hit.Figure, blow.Dies, blow.LostIfLives, blow.OnGround);
                    }
                    else
                    {
                        var (resolved, worn) = Resolve(InAttackOrder(before, at, effects[index], blows), wear, effects[index].MultiPass, state.Actor.Health);
                        wear = worn;
                        hits.AddRange(resolved.Select(pair => pair.Hit));
                        foreach (var (hit, share) in resolved)
                        {
                            var blow = blows.First(one => one.Hit.Figure == hit.Figure);
                            dealt.Add(hit.Figure, blow.Dies * share, blow.LostIfLives * share, blow.OnGround);
                        }
                        // A target's conditions land with the blow on it, which comes only if the summon is there to deal it.
                        landed = [.. resolved.Where(pair => pair.Share > LikelierThanNot).Select(pair => pair.Hit.Figure)];
                    }
                    // The conditions land once the attack's targets are resolved, so they strengthen only what comes after it.
                    Inflict(state, landed, attack.Inflicts, inflicted, unpriced);
                    if (there > LikelierThanNot)
                        Inflict(state, attack.PoisonsFriends, [CardConditions.Poison], inflicted, unpriced);
                    // A push comes with the blow on its target.
                    foreach (var push in attack.Pushes.Where(push => landed.Contains(push.Figure)))
                    {
                        var blow = blows.First(one => one.Hit.Figure == push.Figure);
                        Move(blow.Push!, blow.Way!, blow.Survives);
                    }
                    break;
                case TargetStep condition when CardConditions.IsCondition(condition.Type):
                    if (Share() > LikelierThanNot)
                        Inflict(state, condition.Targets, condition.Inflicts, inflicted, unpriced);
                    Shove(condition.Pushes);
                    break;
                case TargetStep { Type: "Push" or "Pull" or Command.Type } shove:
                    Shove(shove.Pushes);
                    break;
                case TargetStep { Type: "Damage" } harm:
                    Harm(harm.Targets, harm.Amount);
                    break;
                case TargetStep { Type: "Kill" } kill:
                    Harm(kill.Targets, null);
                    break;
                case TargetStep { Type: Heal } heal:
                    foreach (var target in heal.Targets)
                    {
                        if (Mend(state, target, heal.Amount, cleansed, cures: Share() > LikelierThanNot, target == state.ActorIndex ? (int)Math.Round(groundTaken) : 0) is var restored and > 0)
                            heals.Add(new Gain(target, restored) { Share = Share() });
                    }
                    break;
                case TargetStep { Type: Shield } shield:
                    shields.AddRange(shield.Targets.Select(target => new Gain(target, shield.Amount) { Share = Share() }));
                    break;
                case TargetStep { Type: "Retaliate" } answer:
                    var range = SongReader.RetaliateRange(effects[index]);
                    Guard(answer.Targets, classes => new RoundGuard(classes, Retaliate: answer.Amount, Range: range));
                    break;
                case TargetStep { Type: "AttackersGainDisadvantage" } shy:
                    Guard(shy.Targets, classes => new RoundGuard(classes, AttackersDisadvantage: true));
                    break;
                case TargetStep { Type: "PreventDamage" } prevent:
                    Guard(prevent.Targets, classes => new RoundGuard(classes, Prevents: prevent.Amount));
                    break;
                case TargetStep { Type: "RemoveConditions" } cure:
                    cleansed.AddRange(cure.Targets.Where(target => state.Live.Figures[target].IsPoisonedOrWounded && !cleansed.Contains(target)));
                    break;
                case TargetStep { Type: "RecoverLostCards" } recovery:
                    recovered += recovery.Targets.IsEmpty ? 0 : recovery.Amount;
                    break;
                case SwapStep { First: >= 0 } swap:
                    // Each figure but the acting one is moved where the other was; the acting one ends where its partner was.
                    foreach (var (figure, to) in new[] { (swap.First, board.HexOf(swap.Second)), (swap.Second, board.HexOf(swap.First)) })
                    {
                        if (figure == state.ActorIndex)
                            at = to;
                        else
                            pushed.Add(new PushDone(figure, to, [], 0));
                    }
                    board = board.ActorIndex == swap.First ? board.Pushed(swap.Second, board.HexOf(swap.First), []).MovedTo(board.HexOf(swap.Second))
                        : board.ActorIndex == swap.Second ? board.Pushed(swap.First, board.HexOf(swap.Second), []).MovedTo(board.HexOf(swap.First))
                        : board.Pushed(swap.First, board.HexOf(swap.Second), []).Pushed(swap.Second, board.HexOf(swap.First), []);
                    break;
                case SwapStep:
                    break;
                case SummonStep summon:
                    summoned.AddRange(summon.Figures);
                    break;
                case MoveStep move:
                    at = move.To;
                    if (move.Way is { } way)
                        Walk(way);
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
                case BonusStep bonus:
                    // A bonus the advisor prices is worth what it does on the rounds after this one, which only the turn's end can say; one it
                    // does not is named as it was before, by the type it is printed as, except a buff, which is named by the bonus it is.
                    if (bonus.Bonus.IsPriced)
                        bonuses.Add(bonus.Bonus);
                    else
                        NoteUnpriced(unpriced, PersistentBonuses.UnpricedName(bonus.Bonus, bonus.Type));
                    break;
                default:
                    NoteUnpriced(unpriced, play.Steps[index].Type);
                    break;
            }
        }
        return new PlayValue(hits.ToImmutable(), heals.ToImmutable(), shields.ToImmutable(), play.EndHex, [.. unpriced])
        {
            Attacker = state.ActorIndex,
            RetaliateTaken = AtMost(hits.Sum(hit => hit.RetaliateTaken), state.Actor.Health > 0 ? Math.Max(1, state.Actor.Health - (int)Math.Round(groundTaken)) : 0),
            GroundTaken = groundTaken,
            GroundCards = groundCards,
            WalkSprung = [.. walkSprung],
            WalkConditions = [.. walkConditions.Distinct(StringComparer.OrdinalIgnoreCase)],
            Wear = wear is null || ReferenceEquals(wear, state.WearOf(state.ActorIndex)) ? null : wear,
            Sung = sung,
            Replaced = replaced,
            SlotsAdded = slots,
            Cleansed = [.. cleansed],
            Inflicted = [.. inflicted],
            Pushed = pushed.ToImmutable(),
            Summoned = [.. summoned],
            Guards = [.. guards],
            Bonuses = [.. bonuses],
            Recovered = recovered,
        };
    }

    /// <summary>Whether an attack on the figure now gets Poison's 1: it is poisoned on the board, by this turn, or by a step before it in this play.</summary>
    private static bool IsPoisoned(TurnState state, int target, List<ConditionPut> inflicted) =>
        state.IsPoisoned(target) || inflicted.Any(put => put.Figure == target && put.Condition == CardConditions.Poison);

    /// <summary>
    /// The attacker's advantage on its next attack, with the Strengthen a step of this play has put on it, or the advantage the attack
    /// itself has (an item's, §3p), which counts as one does.
    /// </summary>
    private static AttackAdvantage AdvantageNow(TurnState state, List<ConditionPut> inflicted, bool given) =>
        given || inflicted.Any(put => put.Figure == state.ActorIndex && put.Condition == CardConditions.Strengthen)
            ? (state.Actor with { Conditions = state.Actor.Conditions.Add(CardConditions.Strengthen) }).Advantage
            : state.Actor.Advantage;

    /// <summary>
    /// Puts the conditions on each of the figures: a monster that is immune takes none, and no figure takes a condition it already has but a
    /// curse or a bless, which is a card in a modifier deck, so each one counts. A condition the advisor does not count is noted as not
    /// counted: on the party, that is a stun, disarm, immobilize or muddle and an invisibility, since nothing reads those there; on a
    /// monster, a bless or a strengthen.
    /// </summary>
    private static void Inflict(TurnState state, ImmutableArray<int> targets, ImmutableArray<string> conditions, List<ConditionPut> inflicted, List<string> unpriced)
    {
        foreach (var target in targets)
        {
            var figure = state.Live.Figures[target];
            var onParty = SituationBuilder.IsTarget(figure);
            foreach (var condition in conditions)
            {
                var countedHere = onParty
                    ? condition is CardConditions.Poison or CardConditions.Curse or CardConditions.Wound or CardConditions.Bless or CardConditions.Strengthen
                    : CardConditions.IsPriced(condition);
                if (!countedHere)
                {
                    NoteUnpriced(unpriced, condition);
                    continue;
                }
                if (!onParty && (state.ConditionRules.IsImmune(figure, condition) || state.TakenBefore(target) > LikelierThanNot))
                    continue;
                if (condition is not (CardConditions.Curse or CardConditions.Bless)
                    && (state.HasCondition(target, condition) || inflicted.Any(put => put.Figure == target && put.Condition == condition)))
                {
                    continue;
                }
                inflicted.Add(new ConditionPut(target, condition, onParty));
            }
        }
    }

    /// <summary>
    /// What a heal of <paramref name="amount"/> on each of <paramref name="targets"/> does, outside a card half: an item's (§3p). Read as a
    /// card's heal is, so it cures Poison and Wound and gives no more than is missing; a summon is also missing what retaliate took off it
    /// this turn, which is kept apart from its health.
    /// </summary>
    internal static PlayValue Healed(TurnState state, IEnumerable<int> targets, int amount)
    {
        var cleansed = new List<int>();
        var heals = ImmutableArray.CreateBuilder<Gain>();
        foreach (var target in targets)
        {
            var figure = state.Live.Figures[target];
            var restored = Mend(state, target, amount, cleansed, cures: true, lostToGround: 0);
            if (figure.Role == FigureRole.HeroSummon && !figure.IsPoisoned && figure.MaxHealth > 0 && amount > 0)
            {
                var expected = state.WearOf(target).Restores(amount, figure.MaxHealth - figure.Health);
                if (expected > 0)
                    heals.Add(new Gain(target, amount) { Share = expected / amount });
            }
            else if (restored > 0)
            {
                heals.Add(new Gain(target, restored));
            }
        }
        return new PlayValue([], heals.ToImmutable(), [], state.ActorHex, []) { Attacker = state.ActorIndex, Cleansed = [.. cleansed] };
    }

    /// <summary>A loss that can't be more than the attacker's health; with a health the line does not give, the whole of it.</summary>
    internal static double AtMost(double loss, int health) => health > 0 ? Math.Min(loss, health) : loss;

    /// <summary>
    /// The chance the retaliates of these hits take <paramref name="health"/> or more off the attacker (docs/phase-3-plan.md §3i, D1), each
    /// coming or not on its own chance. 0 when the health is not in the line, since nothing then says what would exhaust it.
    /// </summary>
    internal static double ExhaustedBy(IEnumerable<AttackHit> hits, int health)
    {
        var retaliating = hits.Where(hit => hit.RetaliateAmount > 0 && hit.RetaliateChance > 0).ToList();
        if (health <= 0 || retaliating.Count == 0)
            return 0;

        // The chance of each total taken so far, with every total of the health or more in the last place.
        var taken = new double[health + 1];
        taken[0] = 1;
        foreach (var hit in retaliating)
        {
            var next = new double[health + 1];
            for (var total = 0; total <= health; total++)
            {
                if (taken[total] == 0)
                    continue;
                var after = Math.Min(health, total + hit.RetaliateAmount);
                next[after] += taken[total] * hit.RetaliateChance;
                next[total] += taken[total] * (1 - hit.RetaliateChance);
            }
            taken = next;
        }
        return taken[health];
    }

    /// <summary>What one attack does to one target if the attacker is there to make it, and the retaliate it may draw.</summary>
    /// <param name="Retaliate">What the target's retaliates take off an attacker where this one stands.</param>
    /// <param name="Survives">The chance the target is there and lives through the attack and its push, which is when it retaliates.</param>
    private sealed record Blow(AttackHit Hit, int Retaliate, double Survives)
    {
        /// <summary>The chance the attack and its push kill a target that is there.</summary>
        public double Dies { get; init; }

        /// <summary>The health the attack and its push are expected to take off a target that lives through them.</summary>
        public double LostIfLives { get; init; }

        /// <summary>The push that comes with the blow, and what is on its way; null when you push no one with it.</summary>
        public PushDone? Push { get; init; }

        public GroundOnWay? Way { get; init; }

        /// <summary>Traps or hazardous terrain add to the blow.</summary>
        public bool OnGround => Push is { GroundDamage: > 0 };
    }

    /// <summary>A push that comes with a blow, and what is on its way.</summary>
    private readonly record struct Landing(FigurePush Push, GroundOnWay Ground);

    /// <summary>
    /// What a play has done to each figure so far, so that damage after ground damage or direct damage, and either of those after an attack,
    /// counts on what is left of the figure and for the chance it lived (docs/phase-3-plan.md §3j, C6; completion plan §3q). An attack after
    /// attacks alone is counted as it always was.
    /// </summary>
    private sealed class PlayDamage
    {
        private readonly Dictionary<int, (double Dead, double Lost, bool Carries)> _on = [];

        /// <summary>The health a figure faces the next damage with, and the chance it lived through what came before.</summary>
        /// <param name="carries">The damage to come is the ground's or direct damage.</param>
        public (int Health, double Left) Facing(int figure, int health, bool carries)
        {
            if (!_on.TryGetValue(figure, out var before) || !(carries || before.Carries))
                return (health, 1);
            var lost = (int)Math.Round(before.Lost, MidpointRounding.AwayFromZero);
            return (health > 0 ? Math.Max(1, health - lost) : health, 1 - before.Dead);
        }

        public void Add(int figure, double dies, double lost, bool carries)
        {
            var before = _on.GetValueOrDefault(figure);
            _on[figure] = (1 - (1 - before.Dead) * (1 - dies), before.Lost + lost, before.Carries || carries);
        }
    }

    /// <summary>The blow on each of an attack's targets, in its targets' order. Its pushes are made one at a time, each on the board the ones before it leave.</summary>
    private static List<Blow> Blows(
        TurnState board,
        int from,
        TargetStep attack,
        int pierce,
        ImmutableArray<DeckGroup> deck,
        Func<int, bool> poisoned,
        AttackAdvantage advantage,
        PlayDamage dealt)
    {
        var withPush = new Dictionary<int, Blow>();
        var after = board;
        foreach (var push in attack.Pushes)
        {
            var landing = new Landing(push, GroundOnWay.Of(after, push));
            var blow = Hit(after, from, push.Figure, attack.Amount, pierce, deck, poisoned(push.Figure), advantage, dealt, landing);
            withPush[push.Figure] = blow;
            after = after.Pushed(push.Figure, push.To, blow.Push!.Sprung);
        }
        return
        [
            .. attack.Targets.Select(target => withPush.TryGetValue(target, out var blow)
                ? blow
                : Hit(after, from, target, attack.Amount, pierce, deck, poisoned(target), advantage, dealt, null)),
        ];
    }

    private static PushDone Done(FigurePush push, GroundOnWay ground, ImmutableArray<int> sprung) => new(push.Figure, push.To, sprung, ground.Damage);

    /// <summary>
    /// The push that comes with a blow, with the traps its likelier outcome sets off: none when the attack alone is likelier to kill, which
    /// stops the push; else those a target goes over with the health the attack likelier leaves it.
    /// </summary>
    private static PushDone Done(Landing landing, int health, IReadOnlyList<(int Dealt, double Chance)> damage)
    {
        var byAttack = health > 0 ? damage.Where(outcome => outcome.Dealt >= health).Sum(outcome => outcome.Chance) : 0;
        if (byAttack > LikelierThanNot)
            return Done(landing.Push, landing.Ground, []);
        var left = health > 0
            ? health - (int)Math.Round(damage.Where(outcome => outcome.Dealt < health).Sum(outcome => outcome.Dealt * outcome.Chance) / (1 - byAttack), MidpointRounding.AwayFromZero)
            : health;
        return Done(landing.Push, landing.Ground, landing.Ground.TrapsSetOffBy(left));
    }

    /// <summary>
    /// The order an attack's targets are attacked in (§3j, A5). Where the card takes every target or places an area, it is the game's: nearest
    /// first, then lower initiative, then by row and column (<c>GameState.cs:2868-2885</c>). Where you pick them one by one, those that can't
    /// retaliate come first, then the likeliest kill, and the game's order settles a tie.
    /// </summary>
    private static IEnumerable<Blow> InAttackOrder(TurnState state, int from, CardEffect attack, List<Blow> blows)
    {
        // One blow has no order, and a search asks about a great many of them.
        if (blows.Count <= 1)
            return blows;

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
            resolved.Add((blow.Hit with { Damage = blow.Hit.Damage * share, KillChance = blow.Hit.KillChance * share, RetaliateTaken = lost, Ground = blow.Hit.Ground?.Times(share) }, share));
        }
        return (resolved, wear);
    }

    /// <param name="from">The hex the attack is made from, which says whether a Retaliate reaches the attacker.</param>
    /// <param name="landing">The push that comes with the attack; null when you push this target nowhere.</param>
    private static Blow Hit(
        TurnState board,
        int from,
        int target,
        int amount,
        int pierce,
        ImmutableArray<DeckGroup> deck,
        bool poisoned,
        AttackAdvantage advantage,
        PlayDamage dealt,
        Landing? landing)
    {
        var figure = board.Live.Figures[target];
        var onWay = landing?.Ground.Damage ?? 0;
        var (health, left) = dealt.Facing(target, figure.Health, onWay > 0);
        var defence = board.Defences.Of(figure);
        var shield = Math.Max(0, defence.Shield - pierce);
        var strength = Math.Max(0, amount) + (poisoned ? BoardFigure.PoisonAdds : 0);
        var drawn = deck.IsDefaultOrEmpty
            ? ImmutableSortedDictionary<int, double>.Empty.Add(strength, 1.0)
            : board.Odds.Of(deck, strength, advantage);
        var damage = drawn.Select(pair => (Dealt: Math.Max(0, pair.Key - shield), Chance: pair.Value)).ToList();
        // Against an attack that pushes or pulls, retaliate is checked from where the target ends up (CAbilityAttack.cs:1623-1630).
        var retaliate = defence.RetaliateAt(board.Grid.ProximityDistances(from)[landing?.Push.To ?? board.HexOf(target)]);
        // A monster a summon's turn before yours may have killed counts only for the chance it is there.
        var there = (1 - board.TakenBefore(target)) * left;
        var push = landing is { } pushing ? Done(pushing, health, damage) : null;

        // A target whose health the line does not give can't be killed here, and takes everything the attack and its push do.
        if (health <= 0)
        {
            var lost = damage.Sum(outcome => outcome.Dealt * outcome.Chance) + onWay;
            var unkillable = new AttackHit(target, there * lost, 0.0)
            {
                RetaliateTaken = there * retaliate,
                RetaliateAmount = retaliate,
                RetaliateChance = there,
                Ground = landing?.Ground.ShareOf(there * onWay),
            };
            return new Blow(unkillable, retaliate, there) { LostIfLives = lost, Push = push, Way = landing?.Ground };
        }
        var kill = damage.Where(outcome => outcome.Dealt + onWay >= health).Sum(outcome => outcome.Chance);
        var total = damage.Sum(outcome => Math.Min(outcome.Dealt + onWay, health) * outcome.Chance);
        var hit = new AttackHit(target, there * total, there * kill)
        {
            RetaliateTaken = there * retaliate * (1 - kill),
            RetaliateAmount = retaliate,
            RetaliateChance = there * (1 - kill),
            Ground = landing?.Ground.ShareOf(there * (total - damage.Sum(outcome => Math.Min(outcome.Dealt, health) * outcome.Chance))),
        };
        var living = damage.Where(outcome => outcome.Dealt + onWay < health).Sum(outcome => (outcome.Dealt + onWay) * outcome.Chance);
        return new Blow(hit, retaliate, there * (1 - kill))
        {
            Dies = kill,
            LostIfLives = kill < 1 - 1e-9 ? living / (1 - kill) : 0,
            Push = push,
            Way = landing?.Ground,
        };
    }

    /// <summary>
    /// What one heal does to a figure: the health it restores, which is what was missing (the printed amount when the most health the figure
    /// can have isn't known), and none while the figure is poisoned. A heal cures Poison and Wound, and the figure is noted in
    /// <paramref name="cleansed"/>, so a heal after it in the same play finds it cured.
    /// </summary>
    /// <param name="cures">Whether the heal counts as curing: not one from a summon that is likelier gone than not.</param>
    /// <param name="lostToGround">The health the figure lost to the ground of the play's own moves before the heal, which the heal makes up.</param>
    private static int Mend(TurnState state, int target, int amount, List<int> cleansed, bool cures, int lostToGround)
    {
        var figure = state.Live.Figures[target];
        if (figure.IsPoisonedOrWounded && !cleansed.Contains(target))
        {
            if (cures)
                cleansed.Add(target);
            if (figure.IsPoisoned)
                return 0;
        }
        return figure.MaxHealth > 0 ? Math.Clamp(figure.MaxHealth - figure.Health + lostToGround, 0, amount) : amount;
    }

    private static void NoteUnpriced(List<string> unpriced, string type)
    {
        // A move is priced by where it ends; the attack, heal and shield cases above are priced by their targets.
        if (type != Move && !unpriced.Contains(type))
            unpriced.Add(type);
    }
}
