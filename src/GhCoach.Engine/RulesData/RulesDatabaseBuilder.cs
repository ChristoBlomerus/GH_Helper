using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Collects parsed records while one export loads; <see cref="Build"/> freezes them. Used once and never shared.</summary>
internal sealed class RulesDatabaseBuilder
{
    private readonly Dictionary<string, CharacterClass> _classes = new(StringComparer.Ordinal);
    private readonly Dictionary<int, AbilityCard> _cards = [];
    private readonly Dictionary<int, SharedCard> _sharedCards = [];
    private readonly Dictionary<string, AttackModifierCard> _modifiers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AttackModifierDeck> _decks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Perk> _perks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MonsterClass> _monsters = new(StringComparer.Ordinal);
    private readonly Dictionary<int, MonsterAbilityCard> _monsterCards = [];
    private readonly Dictionary<string, HeroSummon> _summons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemCard> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MonsterThreat> _threats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DifficultySetting> _difficulties = new(StringComparer.Ordinal);
    private readonly List<ImportIssue> _issues = [];
    private int _filesRead;
    private GroundDamageTable? _groundDamage;

    public LocalizationTable Text { get; set; } = LocalizationTable.Empty;

    public void CountFile() => _filesRead++;

    public void Report(IssueKind kind, string source, string message) => _issues.Add(new ImportIssue(kind, source, message));

    /// <summary>
    /// Parses <paramref name="root"/> by its <c>Parser:</c> type and stores it. A later file replaces an earlier one with the same ID,
    /// except for monsters: the game appends every <c>Enemy</c> file and looks them up with <c>FirstOrDefault</c>, so the first wins.
    /// </summary>
    /// <remarks>
    /// For other types the game patches the earlier entry with the fields the later file sets. Replacing gives the same result
    /// while overriding files are complete, which holds for the whole export (docs/game-internals.md §8).
    /// </remarks>
    /// <exception cref="RulesDataException">The file lacks a field its type requires.</exception>
    public void Add(string path, YMapping root)
    {
        switch (root.Str("Parser"))
        {
            case "Character": Put(_classes, CharacterParser.Parse(root), c => c.Id, path); break;
            case "AbilityCard" when AbilityCardParser.IsShared(root): Put(_sharedCards, AbilityCardParser.ParseShared(root), c => c.Id, path); break;
            case "AbilityCard": Put(_cards, AbilityCardParser.Parse(root), c => c.Id, path); break;
            case "AttackModifier": Put(_modifiers, AttackModifierParser.ParseCard(root), m => m.Name, path); break;
            case "AttackModifierDeck": Put(_decks, AttackModifierParser.ParseDeck(root), d => d.Name, path); break;
            case "Perk": Put(_perks, AttackModifierParser.ParsePerk(root), p => p.Id, path); break;
            case "Enemy": PutFirst(_monsters, MonsterParser.Parse(root), m => m.Id, path); break;
            case "EnemyCard": Put(_monsterCards, MonsterCardParser.Parse(root), c => c.Id, path); break;
            case "HeroSummon": Put(_summons, CatalogueParser.ParseHeroSummon(root), s => s.Id, path); break;
            case "ItemCard": Put(_items, CatalogueParser.ParseItem(root), i => i.StringId, path); break;
            case "Difficulty":
                foreach (var setting in CatalogueParser.ParseDifficulties(root))
                    Put(_difficulties, setting, s => $"{s.Mode}/{s.Key}", path);
                break;
            case "MonsterData":
                foreach (var threat in CatalogueParser.ParseThreats(root))
                    Put(_threats, threat, t => t.MonsterId, path);
                break;
            case "Headquarters":
                if (CatalogueParser.ParseGroundDamage(root) is { } ground)
                    PutGround(ground, path);
                break;
            case var other:
                Report(IssueKind.UnsupportedType, path, $"Parser type '{other ?? "(none)"}' is not imported.");
                break;
        }
    }

    public RulesDatabase Build() => new(
        Classes: _classes.ToImmutableDictionary(StringComparer.Ordinal),
        AbilityCards: _cards.ToImmutableDictionary(),
        SharedCards: _sharedCards.ToImmutableDictionary(),
        Modifiers: _modifiers.ToImmutableDictionary(StringComparer.Ordinal),
        ModifierDecks: _decks.ToImmutableDictionary(StringComparer.Ordinal),
        Perks: _perks.ToImmutableDictionary(StringComparer.Ordinal),
        Monsters: _monsters.ToImmutableDictionary(StringComparer.Ordinal),
        MonsterCards: _monsterCards.ToImmutableDictionary(),
        Summons: _summons.ToImmutableDictionary(StringComparer.Ordinal),
        Items: _items.ToImmutableDictionary(StringComparer.Ordinal),
        Difficulties: [.. _difficulties.Values],
        Threats: _threats.ToImmutableDictionary(StringComparer.Ordinal),
        Text: Text,
        Diagnostics: new ImportDiagnostics(_filesRead, [.. _issues]))
    {
        GroundDamage = _groundDamage ?? GroundDamageTable.None,
    };

    private void PutGround(GroundDamageTable ground, string path)
    {
        if (_groundDamage is not null)
            Report(IssueKind.Override, path, "The ground damage table replaces an earlier one.");
        _groundDamage = ground;
    }

    private void Put<TKey, TValue>(Dictionary<TKey, TValue> target, TValue value, Func<TValue, TKey> keyOf, string path)
        where TKey : notnull
    {
        var key = keyOf(value);
        if (target.ContainsKey(key))
            Report(IssueKind.Override, path, $"'{key}' replaces an earlier definition.");
        target[key] = value;
    }

    private void PutFirst<TKey, TValue>(Dictionary<TKey, TValue> target, TValue value, Func<TValue, TKey> keyOf, string path)
        where TKey : notnull
    {
        var key = keyOf(value);
        if (!target.TryAdd(key, value))
            Report(IssueKind.Override, path, $"'{key}' is already defined; the game keeps the first definition, so this one is ignored.");
    }
}
