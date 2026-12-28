using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Recorded;

/// <summary>An ability the game started for a half.</summary>
/// <param name="Actor">Class id of the figure that started it: the character, or a summon it commanded.</param>
/// <param name="Strength">The game's own amount (a move's, an attack's), with any bonus; null when the event has none.</param>
public sealed record RecordedAbility(string Actor, string Type, int? Strength);

/// <summary>A monster a half's attack damaged.</summary>
/// <param name="Guid">Its game id; journals written before the live line carried monster ids can't be matched by it.</param>
/// <param name="HealthBefore">Its health just before the half's first hit on it: the health after plus the damage taken.</param>
/// <param name="Attacker">Class id of the figure whose attack it was.</param>
public sealed record RecordedVictim(string Guid, string ClassId, int HealthBefore, string Attacker);

/// <summary>A figure a half healed, and who healed it.</summary>
public sealed record RecordedHeal(string ClassId, string Healer);

/// <summary>A shield a half gave a figure for the round.</summary>
/// <param name="ClassId">Class id of the figure that got it; several figures of one class (a summon's) are not told apart.</param>
/// <param name="Amount">The game's own amount, with any bonus.</param>
public sealed record RecordedShield(string ClassId, int Amount);

/// <summary>One card half a character played, as the journal recorded it, with the board before and after (docs/phase-3-plan.md, P3-M3).</summary>
/// <param name="CardId">The ability card the half is on.</param>
/// <param name="DefaultAbility">The game's marker when the default move or attack was played instead of the card's text (<c>GUI_DEFAULT_MOVE</c>, <c>GUI_DEFAULT_ATTACK</c>); null otherwise.</param>
/// <param name="Abilities">The abilities the game started for the card, in order, each with the figure that started it.</param>
/// <param name="Before">The <c>ActionSelection</c> live line before the half.</param>
/// <param name="After">The live line that closed it: the next <c>ActionSelection</c>, or the turn's <c>EndTurn</c>.</param>
/// <param name="Map">The last map line before the half; null when the journal has none yet.</param>
/// <param name="MapChanged">The board changed under the half: a door opened, an obstacle went or a token was picked up. The plugin writes a map line just after the live line of the phase change, so it shows as one that comes after the half's first event, or right after the live line that closed it. One that comes before the first event of the next half is that half's own <paramref name="Map"/>.</param>
/// <param name="Victims">The monsters the half's attacks damaged, each once, in order.</param>
/// <param name="ItemsUsed">Items used inside the half (before its first ability too); their effects (more move, more range) are not in the card.</param>
public sealed record RecordedHalf(
    int Round,
    int CardId,
    string? DefaultAbility,
    ImmutableArray<RecordedAbility> Abilities,
    LiveBoard Before,
    LiveBoard After,
    BoardMap? Map,
    bool MapChanged,
    ImmutableArray<RecordedVictim> Victims,
    ImmutableArray<RecordedHeal> Healed,
    int ItemsUsed)
{
    /// <summary>The live line the half started on, for what the board shows that <see cref="Before"/> leaves out (the modifier decks, the cards in hand).</summary>
    public JournalEvent? BeforeLine { get; init; }

    /// <summary>How many lines of the journal came before <see cref="BeforeLine"/>: the history the monsters' decks are rebuilt from.</summary>
    public int EntriesBefore { get; init; }

    /// <summary>
    /// The shields the half's card gave, one for each figure it was applied to, in order. The live line shows no shields, so this is what
    /// says what a half gave before the half after it (docs/phase-3-completion-plan.md §3t, T2).
    /// </summary>
    public ImmutableArray<RecordedShield> Shielded { get; init; } = [];

    /// <summary>The elements the character used up in the half (docs/phase-3-completion-plan.md §3o), as the game reported each.</summary>
    public ImmutableArray<string> ElementsUsed { get; init; } = [];

    /// <summary>
    /// How many attacks on monsters the half made: the attack modifier cards drawn for them (docs/phase-4-play-plan.md §4p). A half whose card
    /// has an attack and made none had nothing to attack, or its player chose not to.
    /// </summary>
    public int AttackDraws { get; init; }

    /// <summary>The character whose card it is: the figure that started the first ability.</summary>
    public string Actor => Abilities[0].Actor;

    /// <summary>Every figure that started one of its abilities, the character first.</summary>
    public ImmutableArray<string> Actors => [.. Abilities.Select(ability => ability.Actor).Distinct()];

    /// <summary>The ability types one figure started, in order.</summary>
    public ImmutableArray<string> TypesOf(string actor) => [.. Abilities.Where(a => a.Actor == actor).Select(a => a.Type)];
}

/// <summary>
/// Finds the card halves the party played in a journal. The game writes a live line at <c>ActionSelection</c> before each half and another
/// at the next one or at <c>EndTurn</c>, so everything between two of them is one half: the ability events it started carry its card, and the
/// damage and heal events its targets. A stretch with no character ability (a monster's turn, a summon acting alone, an item) is not a half.
/// </summary>
public static class RecordedHalfExtractor
{
    private const string ActionSelection = "ActionSelection";
    private const string EndTurn = "EndTurn";
    private const string CharacterAbility = "CharacterAbility";
    private const string AbilityStart = "AbilityStart";

    public static IReadOnlyList<RecordedHalf> Extract(IReadOnlyList<JournalEvent> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var halves = new List<RecordedHalf>();
        JournalEvent? lastMap = null;
        BoardMap? map = null;
        Open? open = null;
        int? closedByPreviousLine = null;

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var justClosed = closedByPreviousLine;
            closedByPreviousLine = null;
            switch (entry.Kind)
            {
                case JournalKind.Map:
                    var previous = lastMap;
                    lastMap = entry;
                    map = null;
                    // A token picked up is not a change of board; a first map line, or one that differs in hexes or props, is.
                    var boardChanged = previous is null || !BoardMap.From(previous).SameBoardAs(BoardMap.From(entry));
                    // The same ordering seen from the half the live line just closed: a door it opened is only written at the next phase
                    // change, so that half is the one whose board changed.
                    if (boardChanged && justClosed is { } closed)
                        halves[closed] = halves[closed] with { MapChanged = true };
                    if (open is null)
                        break;
                    // The plugin writes the map line just after the live line of the same phase change, so one that comes before any of the
                    // half's events shows what changed in the half before (a door, a token picked up): it is the board this half starts on.
                    if (open.HasEvents)
                        open.MapChanged |= boardChanged;
                    else
                        open.Map = map = BoardMap.From(entry);
                    break;

                case JournalKind.Live when entry.Phase is ActionSelection or EndTurn:
                    if (open?.Close(entry) is { } half)
                    {
                        halves.Add(half);
                        closedByPreviousLine = halves.Count - 1;
                    }
                    if (lastMap is not null)
                        map ??= BoardMap.From(lastMap);
                    open = entry.Phase == ActionSelection ? new Open(entry, index, map) : null;
                    break;

                case JournalKind.Event when open is not null:
                    open.Note(entry);
                    break;
            }
        }
        return halves;
    }

    private sealed class Open(JournalEvent before, int entriesBefore, BoardMap? map)
    {
        private readonly List<RecordedAbility> _abilities = [];
        private readonly List<RecordedVictim> _victims = [];
        private readonly List<RecordedHeal> _healed = [];
        private readonly List<RecordedShield> _shielded = [];
        private readonly List<string> _used = [];
        private int? _card;
        private string? _default;
        private int _items;
        private int _draws;

        public BoardMap? Map { get; set; } = map;

        public bool MapChanged { get; set; }

        /// <summary>An event of the game's log came since the half opened.</summary>
        public bool HasEvents { get; private set; }

        public void Note(JournalEvent entry)
        {
            HasEvents = true;
            switch (entry.Type)
            {
                case "SEventAction" when entry.Str("DefaultAbility") is { Length: > 0 } marker:
                    _default ??= marker;
                    break;

                case "SEventActorDamaged" when _card is { } card && entry.Int("CardID") == card && entry.Str("AbilityType") == "Attack":
                    NoteVictim(entry);
                    break;

                case "SEventActorHealed" when _card is { } card && entry.Int("CardID") == card:
                    var heal = new RecordedHeal(entry.Str("ActorClassID") ?? "", entry.Str("ActedOnByClassID") ?? "");
                    if (heal.ClassId.Length > 0 && !_healed.Contains(heal))
                        _healed.Add(heal);
                    break;

                case "SEventAbilityTargeting" when _card is { } card && entry.Int("CardID") == card
                    && entry.Str("CardType") == CharacterAbility && entry.Str("AbilityType") == "Shield" && entry.Str("AbilitySubType") == "ApplyToActor"
                    && entry.Str("ActedOnByClassID") is { Length: > 0 } target:
                    _shielded.Add(new RecordedShield(target, entry.Int("Strength")));
                    break;

                case "SEventActorUsedItem":
                    _items++;
                    break;

                case "SEventAttackModifier" when entry.Str("ActedOnType") == "Enemy":
                    _draws++;
                    break;

                case "SEventElement" when entry.Str("ElementSubType") == "Consumed" && entry.Str("ActorType") == "Player"
                    && entry.Str("Element") is { Length: > 0 } element:
                    _used.Add(element);
                    break;

                default:
                    if (entry.Str("AbilitySubType") == AbilityStart && entry.Str("CardType") == CharacterAbility)
                        NoteAbility(entry);
                    break;
            }
        }

        /// <summary>The first hit on a monster says who it was: a later hit in the same half finds it already lower.</summary>
        private void NoteVictim(JournalEvent entry)
        {
            var guid = entry.Str("ActorGuid") ?? "";
            var classId = entry.Str("ActorClassID") ?? "";
            var before = entry.Int("Health") + entry.Int("DamageTaken");
            if (guid.Length > 0 ? _victims.Any(v => v.Guid == guid) : _victims.Any(v => v.ClassId == classId && v.HealthBefore == before))
                return;
            _victims.Add(new RecordedVictim(guid, classId, before, entry.Str("ActedOnByClassID") ?? ""));
        }

        private void NoteAbility(JournalEvent entry)
        {
            var card = entry.Int("CardID");
            _card ??= card;
            if (card != _card || entry.Str("ActorClassID") is not { Length: > 0 } actor || entry.Str("AbilityType") is not { Length: > 0 } type)
                return;
            _abilities.Add(new RecordedAbility(actor, type, entry.Has("Strength") ? entry.Int("Strength") : null));
        }

        public RecordedHalf? Close(JournalEvent after)
        {
            if (_card is not { } card || _abilities.Count == 0)
                return null;
            return new RecordedHalf(
                before.Round,
                card,
                _default,
                [.. _abilities],
                LiveBoard.From(before),
                LiveBoard.From(after),
                Map,
                MapChanged,
                [.. _victims],
                [.. _healed],
                _items)
            {
                BeforeLine = before,
                EntriesBefore = entriesBefore,
                Shielded = [.. _shielded],
                ElementsUsed = [.. _used],
                AttackDraws = _draws,
            };
        }
    }
}
