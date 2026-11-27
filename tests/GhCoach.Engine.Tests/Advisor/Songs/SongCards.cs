using System.Collections.Immutable;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>Song cards for the advisor's tests, built the way the export prints them (docs/phase-3-plan.md §3g): the ability a song gives, named <c>TPlaySong</c>.</summary>
internal static class SongCards
{
    public const string Singer = "SoothsingerID";
    public const int DittyId = 349;
    public const int AriaId = 362;
    public const int LullabyId = 360;
    public const int DirgeId = 364;

    public static YMapping Body(string yaml) => YamlReader.Parse(yaml).Root;

    public static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    /// <summary>A shield or retaliate song: the ability it gives, which overrides itself as a song for her allies.</summary>
    public static CardHalf Sung(string type, int amount, string extra = "") =>
        new([new Ability("TPlaySong", type, amount, Body($"Filter: Self\n{extra}ActiveBonus:\n    Duration: Persistent\n    OverrideAsSong: True\n    Filter: Ally\n"))], 0, [], YMapping.Empty);

    /// <summary>A song that heals each ally at the start of its turn.</summary>
    public static CardHalf HealSong(int amount) =>
        new(
            [new Ability(
                "TPlaySong",
                "PlaySong",
                1,
                Body($"PlaySong: 1\nFilter: Self\nSong:\n    Filter: Ally\n    SongEffect:\n        Abilities:\n            THeal:\n                Heal: {amount}\n                Filter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: StartTurnAbility\n"))],
            0,
            [],
            YMapping.Empty);

    /// <summary>A song that makes the enemies attack with disadvantage.</summary>
    public static CardHalf DisadvantageSong() =>
        new(
            [new Ability(
                "TPlaySong",
                "PlaySong",
                1,
                Body("PlaySong: 1\nFilter: Self\nSong:\n    Filter: Enemy\n    SongEffect:\n        AbilityType: Attack\n        AttackType: Attack\n        AbilityOverrides:\n            TSongAttackBuff:\n                ParentName: TSong\n                AttackHasDisadvantage: True\nActiveBonus:\n    Duration: Persistent\n"))],
            0,
            [],
            YMapping.Empty);

    public static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, Singer, "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Rules with only these ability cards, which is all the advisor reads when no one is named.</summary>
    public static RulesDatabase Rules(params AbilityCard[] cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: cards.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    /// <summary>Defensive Ditty: Shield 1 for her allies, and a move as its bottom.</summary>
    public static readonly AbilityCard Ditty = Card(DittyId, Sung("Shield", 1), Half("Move", 1));

    /// <summary>A song like it that shields for 4, which takes the whole of one attack.</summary>
    public static readonly AbilityCard Wall = Card(DittyId, Sung("Shield", 4), Half("Move", 1));

    /// <summary>Echoing Aria: Retaliate 2, range 2, for her allies.</summary>
    public static readonly AbilityCard Aria = Card(AriaId, Sung("Retaliate", 2, "RetaliateRange: 2\n"), Half("Move", 1));
}
