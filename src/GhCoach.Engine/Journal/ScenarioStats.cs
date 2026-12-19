using System.Collections.Immutable;

namespace GhCoach.Engine.Journal;

/// <param name="ClassId">The game's class ID, e.g. <c>BruteID</c>. Never a player name.</param>
/// <param name="Type">The actor type the game reports: <c>Player</c>, <c>Enemy</c>, <c>HeroSummon</c>, …</param>
public readonly record struct ActorKey(string ClassId, string Type);

/// <summary>What one actor did and suffered in a replayed scenario.</summary>
/// <param name="DamageDealt">Damage the game applied to enemies, after shields. On a kill it includes the overkill.</param>
/// <param name="DamageTaken">Health lost to anything but its own cards.</param>
/// <param name="SelfDamage">Health paid for its own card effects.</param>
/// <param name="DamageShielded">Damage it didn't take because of shields and item shields.</param>
/// <param name="DamageNegated">Damage it didn't take because it lost a card to negate it (a stamina cost).</param>
/// <param name="Attacks">Attacks that drew attack modifiers.</param>
/// <param name="ModifierTotal">Sum of (attack after the modifier cards, before the target's shield − base attack) over those attacks.</param>
/// <param name="Overkill">The part of <paramref name="DamageDealt"/> that went beyond the target's remaining health.</param>
/// <param name="Kills">Monsters whose first lethal hit was this actor's.</param>
/// <param name="KillsBeforeAct">Those kills where the monster was known not to have acted yet this round.</param>
/// <param name="DamageSettled">Effective damage whose outcome is known: the monster died within a round of the hit, or that time has passed.</param>
/// <param name="DamageConverted">The part of <paramref name="DamageSettled"/> on monsters that died in the same round or the next.</param>
/// <param name="WastedHeals">Heals that landed on a target already at full health and removed nothing.</param>
/// <param name="Cleanses">Heals that removed poison or a wound.</param>
/// <param name="EnemyHitsTaken">Hits from monsters, shielded or not; the basis of tank share.</param>
/// <param name="EnemyDamageTaken">Damage those hits did.</param>
/// <param name="Xp">Experience earned from ability cards.</param>
/// <param name="DamageAssist">Effective damage others dealt with this character's cards. The attacker keeps the damage too.</param>
/// <param name="ShieldAssist">Damage shields this character gave others absorbed (shared by strength when several shields were up). The shielded character keeps it too.</param>
/// <param name="HealAssist">Healing others did to themselves or others with this character's cards (a Medical Pack, a song). The healer keeps it too.</param>
/// <param name="CleanseAssist">Poison or wound cures others did with this character's cards, credited as <paramref name="HealAssist"/> is. The healer keeps the cleanse too.</param>
public sealed record ActorStats(
    ActorKey Key,
    int DamageDealt,
    int DamageTaken,
    int SelfDamage,
    int DamageShielded,
    int DamageNegated,
    int HealingGiven,
    int HealingSelf,
    int HealingReceived,
    int Attacks,
    int ModifierTotal,
    int Overkill,
    int Kills,
    int KillsBeforeAct,
    int DamageSettled,
    int DamageConverted,
    int WastedHeals,
    int Cleanses,
    int EnemyHitsTaken,
    int EnemyDamageTaken,
    int Xp,
    int DamageAssist = 0,
    int ShieldAssist = 0,
    int HealAssist = 0,
    int CleanseAssist = 0)
{
    /// <summary>An actor that has done and suffered nothing yet, for rows that exist before the journal mentions their numbers.</summary>
    public static ActorStats None(ActorKey key) => new(key, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Damage it didn't take: shields, item shields, and damage negated by losing a card.</summary>
    public int DamagePrevented => DamageShielded + DamageNegated;

    /// <summary>Damage that actually removed health: what was dealt minus the overkill.</summary>
    public int EffectiveDamage => DamageDealt - Overkill;

    /// <summary>Average effect of the modifier cards on this actor's attacks; a fair deck averages near 0 for small attacks.</summary>
    public double ModifierAverage => Attacks == 0 ? 0 : (double)ModifierTotal / Attacks;

    /// <summary>The share of settled damage that turned into a kill soon enough; null until some damage has settled.</summary>
    public double? Conversion => DamageSettled == 0 ? null : (double)DamageConverted / DamageSettled;
}

/// <param name="DamageDealtByRound">Damage the game applied to enemies in each round, overkill included.</param>
/// <param name="EffectiveDamageByRound">The same without the overkill, so its sum is <see cref="TotalEffectiveDamage"/> for hits whose round is known.</param>
public sealed record ScenarioReport(
    ImmutableDictionary<ActorKey, ActorStats> Actors,
    ImmutableSortedDictionary<int, int> DamageDealtByRound,
    ImmutableSortedDictionary<int, int> EffectiveDamageByRound)
{
    public int TotalDamageDealt => Actors.Values.Sum(actor => actor.DamageDealt);

    public int TotalOverkill => Actors.Values.Sum(actor => actor.Overkill);

    public int TotalEffectiveDamage => TotalDamageDealt - TotalOverkill;

    public int TotalKills => Actors.Values.Sum(actor => actor.Kills);

    /// <summary>Monster hits on the party's members (players and hero summons), the denominator of tank share.</summary>
    public int PartyEnemyHitsTaken => Actors.Values.Sum(actor => actor.EnemyHitsTaken);

    public int PartyEnemyDamageTaken => Actors.Values.Sum(actor => actor.EnemyDamageTaken);
}

/// <summary>Replays journal events into per-actor stats. Uses only the game's own numbers, so it never guesses.</summary>
public static class ScenarioStats
{
    private const string Enemy = "Enemy";
    private const string Enemy2 = "Enemy2";
    private const string HeroSummon = "HeroSummon";
    private const string Player = "Player";
    private const string SelfCause = "Self";
    private const string AbilityEventPrefix = "SEventAbility";

    /// <param name="events">The journal's entries; only events are read.</param>
    /// <param name="currentRound">How far the scenario has got, for settling conversion. Defaults to the latest round in the events.</param>
    /// <param name="finished">The scenario is over, so every hit's outcome is known.</param>
    /// <param name="cards">Who owns each ability card, to credit assists; null credits none.</param>
    /// <param name="activeCards">
    /// Which cards were on the board when (from the live lines), so a persistent card's heals can be credited to its owner. Without it only a
    /// song that was played is known, from the events.
    /// </param>
    /// <param name="partyClasses">
    /// The classes that are the party: characters, and hero summons. Only their hits count as the party's damage (docs/phase-4-plan.md §4a). Null counts every
    /// <c>Player</c> or <c>HeroSummon</c> attacker, which is the same thing unless a command made a monster act as a player.
    /// </param>
    public static ScenarioReport From(IEnumerable<JournalEvent> events, int? currentRound = null, bool finished = false, CardOwnership? cards = null, IReadOnlyList<ActiveCardsStamp>? activeCards = null, IImmutableSet<string>? partyClasses = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        var assists = new Assists(cards, boardKnown: activeCards is not null);
        var board = activeCards ?? [];
        var nextStamp = 0;
        var eventIndex = 0;
        var actors = new Dictionary<ActorKey, Totals>();
        var byRound = new SortedDictionary<int, int>();
        var effectiveByRound = new SortedDictionary<int, int>();
        var hits = new List<Hit>();
        var deaths = new Dictionary<string, int>();
        var latestRound = 0;
        foreach (var entry in events.Where(e => e.Kind == JournalKind.Event))
        {
            while (nextStamp < board.Count && board[nextStamp].EventCount <= eventIndex)
                assists.OnBoard(board[nextStamp++].Cards);
            eventIndex++;
            latestRound = Math.Max(latestRound, entry.Round);
            if (entry.Type?.StartsWith(AbilityEventPrefix, StringComparison.Ordinal) == true)
                assists.Ability(entry);
            switch (entry.Type)
            {
                case "SEventRound": assists.NewRound(entry.Round); break;
                case "SEventActorDamaged": Damage(entry, actors, byRound, effectiveByRound, hits, deaths, assists, partyClasses); break;
                case "SEventActorHealed": Heal(entry, actors, assists); break;
                case "SEventAttackModifier": Modifier(entry, actors); break;
                case "SEventActorEarnedAbilityXP": Experience(entry, actors); break;
            }
        }
        Settle(hits, deaths, actors, currentRound ?? latestRound, finished);
        return new ScenarioReport(
            actors.ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Freeze(pair.Key)),
            byRound.ToImmutableSortedDictionary(),
            effectiveByRound.ToImmutableSortedDictionary());
    }

    /// <summary>One hit on a monster by the party, kept until the replay knows whether the monster died soon enough.</summary>
    private readonly record struct Hit(ActorKey Attacker, string Victim, int Round, int Effective);

    /// <summary>In a damage event the actor is the victim and "acted on by" is the attacker.</summary>
    private static void Damage(JournalEvent entry, Dictionary<ActorKey, Totals> actors, SortedDictionary<int, int> byRound, SortedDictionary<int, int> effectiveByRound, List<Hit> hits, Dictionary<string, int> deaths, Assists assists, IImmutableSet<string>? partyClasses)
    {
        if (Key(entry.Str("ActorClassID"), entry.Str("ActorType")) is not { } victimKey)
            return;
        var victim = Get(actors, victimKey);
        var taken = Count(entry, "DamageTaken");

        // The game's Shielded already includes the items' part (GameState.cs adds ItemShielded into it), so adding both counted an item's shield twice.
        victim.DamageShielded += Count(entry, "Shielded");
        if (victimKey.Type != Enemy)
        {
            foreach (var (owner, share) in assists.ShieldShares(victimKey.ClassId, Count(entry, "Shielded")))
                Get(actors, new ActorKey(owner, Player)).ShieldAssist += share;
        }
        victim.DamageNegated += Count(entry, "Avoided");

        if (entry.Str("CauseOfDamage") == SelfCause)
        {
            victim.SelfDamage += taken;
            return;
        }
        victim.DamageTaken += taken;
        var attackerKey = Key(entry.Str("ActedOnByClassID"), entry.Str("ActedOnType"));
        if (victimKey.Type != Enemy && attackerKey?.Type == Enemy)
        {
            victim.EnemyHitsTaken++;
            victim.EnemyDamageTaken += taken;
        }
        if (IsHostile(victimKey.Type) && attackerKey is { } attackerId && IsParty(attackerId, partyClasses))
        {
            var effective = HitOnMonster(entry, Get(actors, attackerId), attackerId, taken, byRound, effectiveByRound, hits, deaths);
            if (assists.DamageOwner(entry, attackerId.ClassId) is { } owner)
                Get(actors, new ActorKey(owner, Player)).DamageAssist += effective;
        }
    }

    /// <summary>A monster the party is against: <c>Enemy</c>, or <c>Enemy2</c> (a second hostile faction).</summary>
    private static bool IsHostile(string type) => type is Enemy or Enemy2;

    /// <summary>
    /// A hit by a character or a hero summon is the party's. An escort's (<c>Ally</c>) or an <c>Enemy2</c> monster's is not, and neither is the hit of
    /// a monster a command made act as a player, once the caller says which classes the party is.
    /// </summary>
    private static bool IsParty(ActorKey attacker, IImmutableSet<string>? partyClasses) =>
        attacker.Type is Player or HeroSummon && (partyClasses is null || partyClasses.Contains(attacker.ClassId));

    /// <returns>The effective part of the hit: what it dealt minus the overkill.</returns>
    private static int HitOnMonster(JournalEvent entry, Totals attacker, ActorKey attackerKey, int taken, SortedDictionary<int, int> byRound, SortedDictionary<int, int> effectiveByRound, List<Hit> hits, Dictionary<string, int> deaths)
    {
        var overkill = Overkill(entry, taken);
        attacker.DamageDealt += taken;
        attacker.Overkill += overkill;
        if (entry.Round >= 0)
        {
            byRound[entry.Round] = byRound.GetValueOrDefault(entry.Round) + taken;
            effectiveByRound[entry.Round] = effectiveByRound.GetValueOrDefault(entry.Round) + taken - overkill;
        }

        // Without a monster ID each hit is its own monster, so only its own lethality can convert it.
        var victimId = entry.Str("ActorGuid") is { Length: > 0 } guid ? guid : $"#{hits.Count}";
        var lethal = entry.Has("Health") && entry.Int("Health") <= 0;
        if (lethal && deaths.TryAdd(victimId, entry.Round))
        {
            attacker.Kills++;
            if (entry.Has("PlayedThisRound") && !entry.Bool("PlayedThisRound"))
                attacker.KillsBeforeAct++;
        }
        if (entry.Round >= 0)
            hits.Add(new Hit(attackerKey, victimId, entry.Round, taken - overkill));
        return taken - overkill;
    }

    /// <summary>
    /// A hit is converted if its monster died in the same round or the next. It is settled once that is known: converted, or the
    /// round after its own is over, or the scenario has finished. Damage still inside that window counts for neither.
    /// </summary>
    private static void Settle(List<Hit> hits, Dictionary<string, int> deaths, Dictionary<ActorKey, Totals> actors, int round, bool finished)
    {
        foreach (var hit in hits)
        {
            var converted = deaths.TryGetValue(hit.Victim, out var diedIn) && diedIn <= hit.Round + 1;
            if (!converted && !finished && round < hit.Round + 2)
                continue;
            var attacker = Get(actors, hit.Attacker);
            attacker.DamageSettled += hit.Effective;
            if (converted)
                attacker.DamageConverted += hit.Effective;
        }
    }

    /// <summary>
    /// The event's <c>Health</c> is the victim's health after the hit and drops below zero on a kill, so what is below zero was wasted.
    /// Without the field (0) nothing is claimed as overkill. Never more than the hit itself.
    /// </summary>
    private static int Overkill(JournalEvent entry, int taken) => Math.Min(taken, Math.Max(0, -entry.Int("Health")));

    /// <summary>A count the game reports; a negative value is bad data and never reduces a total.</summary>
    private static int Count(JournalEvent entry, string name) => Math.Max(0, entry.Int(name));

    private static void Heal(JournalEvent entry, Dictionary<ActorKey, Totals> actors, Assists assists)
    {
        if (Key(entry.Str("ActorClassID"), entry.Str("ActorType")) is not { } targetKey)
            return;
        var amount = Count(entry, "HealAmount");
        var healerKey = Key(entry.Str("ActedOnByClassID"), entry.Str("ActedOnType")) ?? targetKey;

        var cured = entry.Bool("PoisonRemoved") || entry.Bool("WoundRemoved");
        if (cured)
            Get(actors, healerKey).Cleanses++;
        else if (amount == 0 && AtFullHealth(entry))
            Get(actors, healerKey).WastedHeals++;

        // Curing Poison restores no health, so a cure earns its assist whatever the amount.
        if ((amount > 0 || cured) && assists.HealOwner(healerKey.ClassId) is { } owner)
        {
            var helper = Get(actors, new ActorKey(owner, Player));
            helper.HealAssist += amount;
            helper.CleanseAssist += cured ? 1 : 0;
        }

        if (amount == 0)
            return;
        if (healerKey == targetKey)
        {
            Get(actors, targetKey).HealingSelf += amount;
            return;
        }
        Get(actors, healerKey).HealingGiven += amount;
        Get(actors, targetKey).HealingReceived += amount;
    }

    private static bool AtFullHealth(JournalEvent entry) =>
        entry.Has("Health") && entry.Has("MaxHealth") && entry.Int("MaxHealth") > 0 && entry.Int("Health") >= entry.Int("MaxHealth");

    private static void Modifier(JournalEvent entry, Dictionary<ActorKey, Totals> actors)
    {
        if (Key(entry.Str("ActorClass"), entry.Str("ActorType")) is not { } key)
            return;
        var totals = Get(actors, key);
        totals.Attacks++;
        totals.ModifierTotal += AttackDraw.Modified(entry) - entry.Int("PreModifierAttackStrength");
    }

    private static void Experience(JournalEvent entry, Dictionary<ActorKey, Totals> actors)
    {
        if (Key(entry.Str("ActorClassID"), entry.Str("ActorType")) is { } key)
            Get(actors, key).Xp += Count(entry, "XPEarned");
    }

    /// <summary>An actor needs a class ID and a type. Every event in the 12 recorded journals has both, so one without a type is bad data and adds to no one.</summary>
    private static ActorKey? Key(string? classId, string? type) =>
        string.IsNullOrEmpty(classId) || string.IsNullOrEmpty(type) ? null : new ActorKey(classId, type);

    private static Totals Get(Dictionary<ActorKey, Totals> actors, ActorKey key)
    {
        if (!actors.TryGetValue(key, out var totals))
            actors[key] = totals = new Totals();
        return totals;
    }

    /// <summary>Mutable while one replay runs; frozen into an <see cref="ActorStats"/> at the end.</summary>
    private sealed class Totals
    {
        public int DamageDealt;
        public int DamageTaken;
        public int SelfDamage;
        public int DamageShielded;
        public int DamageNegated;
        public int HealingGiven;
        public int HealingSelf;
        public int HealingReceived;
        public int Attacks;
        public int ModifierTotal;
        public int Overkill;
        public int Kills;
        public int KillsBeforeAct;
        public int DamageSettled;
        public int DamageConverted;
        public int WastedHeals;
        public int Cleanses;
        public int EnemyHitsTaken;
        public int EnemyDamageTaken;
        public int Xp;
        public int DamageAssist;
        public int HealAssist;
        public int CleanseAssist;

        /// <summary>Shield assists are shares of absorbed damage, so they are summed as fractions and rounded once at the end.</summary>
        public double ShieldAssist;

        public ActorStats Freeze(ActorKey key) =>
            new(key, DamageDealt, DamageTaken, SelfDamage, DamageShielded, DamageNegated, HealingGiven, HealingSelf, HealingReceived, Attacks, ModifierTotal, Overkill,
                Kills, KillsBeforeAct, DamageSettled, DamageConverted, WastedHeals, Cleanses, EnemyHitsTaken, EnemyDamageTaken, Xp,
                DamageAssist, (int)Math.Round(ShieldAssist, MidpointRounding.AwayFromZero), HealAssist, CleanseAssist);
    }

    /// <summary>
    /// Follows the ability events to find whose card an effect came from. The game logs an ability (<c>SEventAbility…</c>, with the card's
    /// ID and type) just before its outcome (a heal event, which has no card of its own); a damage event carries its card itself.
    /// Only real ability cards count: items and modifier cards share ID numbers with them.
    /// </summary>
    private sealed class Assists
    {
        private readonly CardOwnership? _cards;
        private readonly Dictionary<string, List<(string Owner, int Strength)>> _shields = [];
        private (string Performer, string Owner, string Kind)? _last;

        private readonly bool _boardKnown;

        /// <summary>The character whose persistent song was played last, until another song replaces it or a new scenario starts. Used only when the board is not known.</summary>
        private string? _singer;

        /// <summary>The owners of the persistent healing cards on the board now (when the live lines say what is on the board).</summary>
        private ImmutableHashSet<string> _standingHealers = [];

        /// <summary>The kind given to a heal that a persistent bonus caused: unlike a card's heal, the ally (or their summon) is its own performer.</summary>
        private const string StandingHealKind = "StandingHeal";

        /// <summary>The kind given to a heal that an attack modifier card caused: the performer drew it from its owner's deck.</summary>
        private const string ModifierHealKind = "ModifierHeal";

        public Assists(CardOwnership? cards, bool boardKnown)
        {
            _cards = cards;
            _boardKnown = boardKnown;
        }

        /// <summary>The cards on the board changed: the owners of those that heal are the ones a card-less heal may be credited to.</summary>
        public void OnBoard(IReadOnlyCollection<int> onBoard)
        {
            _standingHealers = _cards is null
                ? []
                : [.. onBoard.Where(_cards.HealingBonusCards.Contains).Select(card => _cards.Owners.GetValueOrDefault(card)).OfType<string>()];
        }

        /// <summary>Notes an ability event: it becomes the card in front of the next outcome, or clears it when it isn't a character's card.</summary>
        public void Ability(JournalEvent entry)
        {
            _last = null;
            var kind = entry.Str("AbilityType") ?? "";
            if (OwnerOf(entry) is not { } owner)
            {
                NoteHealWithoutCard(entry, kind);
                return;
            }
            if (kind == "PlaySong")
                _singer = owner;
            if (entry.Str("ActorClassID") is not { Length: > 0 } performer)
                return;
            _last = (performer, owner, kind);
            if (kind == "Shield" && entry.Str("AbilitySubType") == "ApplyToActor" && entry.Str("ActedOnByClassID") is { Length: > 0 } holder)
            {
                if (!_shields.TryGetValue(holder, out var grants))
                    _shields[holder] = grants = [];
                grants.Add((owner, Count(entry, "Strength")));
            }
        }

        /// <summary>
        /// Heals the game logs without an ability card. A persistent song is played once, and from then on it heals each ally at the start of
        /// their turn with a heal ability that has no card (the game logs the bonus firing, not the song), so such a heal while a song is playing
        /// is the singer's. A heal from an attack modifier card is logged with the modifier as its card; it belongs to the deck's owner.
        /// </summary>
        private void NoteHealWithoutCard(JournalEvent entry, string kind)
        {
            if (kind != "Heal" || entry.Str("ActorClassID") is not { Length: > 0 } performer)
                return;
            switch (entry.Str("CardType"))
            {
                case "None" when StandingHealerFor(performer) is { } healer:
                    _last = (performer, healer, StandingHealKind);
                    break;
                case "AttackModifier" when DeckOwnerOf(performer) is { } deckOwner:
                    _last = (performer, deckOwner, ModifierHealKind);
                    break;
            }
        }

        /// <summary>
        /// Whose persistent bonus a heal with no card belongs to: the owner of the one healing card on the board that isn't the performer's own.
        /// Nothing in the log says which bonus fired, so it is left uncredited when that is open: the performer (or their owner) has a healing
        /// card out too, which could be the one that fired, or several other characters do.
        /// </summary>
        private string? StandingHealerFor(string performer)
        {
            IReadOnlyCollection<string> healers = _boardKnown ? _standingHealers : _singer is { } singer ? [singer] : [];
            var own = DeckOwnerOf(performer) ?? performer;
            return healers.Count == 1 && !healers.Contains(own) ? healers.Single() : null;
        }

        /// <summary>Whose attack modifier deck a performer draws from: a character's own, or a companion summon's owner's; null when unknown.</summary>
        private string? DeckOwnerOf(string performer)
        {
            if (_cards is null)
                return null;
            return _cards.Characters.Contains(performer) ? performer : _cards.Companions.GetValueOrDefault(performer);
        }

        /// <summary>Shields last the round, so a new round starts without any. Round 1 starting again is a new scenario, which has no song yet.</summary>
        public void NewRound(int round)
        {
            _last = null;
            _shields.Clear();
            if (round <= 1)
                _singer = null;
        }

        /// <summary>The owner of the card a heal came from when someone else played it, or of the song that caused it; null otherwise. A card explains one heal.</summary>
        public string? HealOwner(string healerClass)
        {
            if (_cards is null || _last is not { } last || last.Performer != healerClass || last.Owner == healerClass)
                return null;
            var isAssist = last.Kind switch
            {
                "Heal" => _cards.Characters.Contains(healerClass),
                StandingHealKind or ModifierHealKind => true,
                _ => false,
            };
            if (!isAssist)
                return null;
            _last = null;
            return last.Owner;
        }

        /// <summary>The owner of the card an attack was made with when someone else played it; null otherwise.</summary>
        public string? DamageOwner(JournalEvent hit, string attackerClass) =>
            _cards is not null && OwnerOf(hit) is { } owner && owner != attackerClass && _cards.Characters.Contains(attackerClass) ? owner : null;

        /// <summary>
        /// How much of the damage a victim's shields absorbed came from other characters' shields. The shields up that round are shared by
        /// strength; when the absorbed amount is more than the shields known, the rest isn't blamed on anyone.
        /// </summary>
        public IEnumerable<(string Owner, double Share)> ShieldShares(string victimClass, int absorbed)
        {
            if (absorbed <= 0 || !_shields.TryGetValue(victimClass, out var grants))
                yield break;
            var denominator = Math.Max(grants.Sum(grant => grant.Strength), absorbed);
            foreach (var group in grants.Where(grant => grant.Owner != victimClass).GroupBy(grant => grant.Owner))
                yield return (group.Key, (double)absorbed * group.Sum(grant => grant.Strength) / denominator);
        }

        private string? OwnerOf(JournalEvent entry) =>
            _cards is not null && entry.Str("CardType") == "CharacterAbility" && _cards.Owners.TryGetValue(entry.Int("CardID"), out var owner) && _cards.Characters.Contains(owner)
                ? owner
                : null;
    }
}
