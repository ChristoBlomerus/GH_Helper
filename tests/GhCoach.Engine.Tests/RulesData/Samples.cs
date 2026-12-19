using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// Synthetic YAML and CSV in the exact shapes of the game's export (docs/yml-export-format.md):
/// comments, trailing spaces, flow lists, Layout blocks. Names and numbers are invented, so no game content is copied.
/// </summary>
internal static class Samples
{
    public static YMapping Root(string yaml) => YamlReader.Parse(yaml).Root;

    /// <summary>Normalizes line endings so multi-line Replace calls work whatever the checkout's line endings are.</summary>
    public static string Lf(string text) => text.ReplaceLineEndings("\n");

    /// <summary>The export's one <c>Character: All</c> card (the long rest): no halves, no piles.</summary>
    public const string LongRest = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Rest$
        ID: -1
        Level: 0
        Character: All
        Initiative: 99
        """;

    public const string Character = """
        Parser: Character
        ID: KnightID
        LocKey: $Knight$
        Model: Knight
        DefaultSkin: 1
        # PlayerLevel:    [  1,   2,   3,   4,   5,   6,   7,   8,   9 ]
        HealthTable:      [  8,   9,  11,  12,  14,  15,  17,  18,  20 ]
        NumberAbilityCardsInBattle: 11
        Role: $Knight_ROLE$
        Description: $Knight_DESCRIPTION$
        """;

    public const string AbilityCardCharge = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Charge$
        Character: KnightID
        ID: 901
        Level: 1
        Initiative: 41
        Discard: [Discard,Lost]
        Data:
            Top:
                Abilities:
                    TAttack:
                        Attack:
                            Amount: 2
                            Enhancements: 1
                            Pierce: 1
                            PierceEnhancements: 1
            Bottom:
                Abilities:
                    BMoveAttack:
                        MergedMoveAttack:
                            Abilities:
                                BMove:
                                    Move:
                                        Amount: 3
                                        Jump: True
                                        Enhancements: 1
                                BAttack:
                                    Attack:
                                        Amount: 1
                                        Enhancements: 2
                                    AllTargetsOnMovePath: True
                XP: 2
        Layout:
            Top:
                - Row: "<b><size=130%>$Attack$ <sprite name=Attack> *TAttack* <size=100%><voffset=1>@TAttack@"
            Bottom:
                - Row: "<b><size=130%>$Move$ <sprite name=Move> *BMove* <size=100%><voffset=1>@BMove@"
                - XP: 2
        """;

    public const string AbilityCardBulwark = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Bulwark$
        Character: KnightID
        ID: 902
        Level: X
        Initiative: 12
        Discard: [Permanently Lost,Discard]
        Data:
            Top:
                Abilities:
                    TRetaliate:
                        Retaliate:
                            Amount: 1
                            Enhancements: 1
                        ActiveBonus:
                            Duration: Round
                            ProcXP: 1
                        AnimOverload: PowerUp
            Bottom:
                Abilities:
                    BHeal:
                        Heal:
                            Amount: 3
                            Enhancements: 2
                        Range: 1
                        Filter: [Ally, Self]
                Infuse: Earth
        """;

    /// <summary>The part of a mode's <c>Headquarters.yml</c> the engine reads: what the ground does by scenario level.</summary>
    public const string Headquarters = """
        Parser: Headquarters
        ScenarioLevelTable:
          # ScenarioLevel:          [ 0,  1,  2,  3,  4,  5,  6,  7]
            GoldConversion:         [ 2,  2,  3,  3,  4,  4,  5,  6]
            TrapDamage:             [ 2,  3,  4,  5,  6,  7,  8,  9]
            BonusXP:                [ 4,  6,  8, 10, 12, 14, 16, 18]
            HazardousTerrainDamage: [ 1,  1,  2,  2,  3,  3,  4,  4]
        """;

    public const string MonsterNormal = """
        Parser: Enemy
        ID: SentryID
        LocKey: $Sentry$
        MonsterType: Monster
        StandeeLimit: 6
        Model: Sentry
        PredominantlyMelee: True
        AbilityCards: [801,802]
        # Base Stats
        Level0:
            Health: 4
            Move: 2
            Attack: 1
            Range: 1
            Target: 1
            Retaliate: 0
            RetaliateRange: 0
        Level1:
            Health: 6
            Move: 2
            Attack: 2
            Range: 1
            Target: 1
            Shield: 1
            Flying: True
            Conditions: [Poison]
        """;

    public const string MonsterElite = """
        Parser: Enemy
        ID: SentryEliteID
        LocKey: $SentryElite$
        MonsterType: Monster
        StandeeLimit: 6
        Model: Sentry Elite
        NonEliteVariant: SentryID
        PredominantlyMelee: True
        AbilityCards: [801,802]
        Level0:
            Health: 7
            Move: 1
            Attack: 2
            Range: 1
            Target: 1
        """;

    public const string MonsterBoss = """
        Parser: Enemy
        ID: WardenID
        LocKey: $Warden$
        MonsterType: Boss
        Model: Warden
        StandeeLimit: 1
        AbilityCards: [803]
        Level0:
            Health: 0
            Move: 2
            Attack: 3
            Range: 1
            Target: 1
            Immunities: [Wound, Muddle, Stun]
            StatIsBasedOnX:
                Health:
                    BasedOn: InitialPlayerCharacterCount
                    Multiplier: 7
        """;

    public const string MonsterCardGuard = """
        Parser: EnemyCard
        ID: 801
        Initiative: 15
        Shuffle: True
        Data:
            Abilities:
                Shield1:
                    Shield: 1
                    Filter: Self
                    AnimOverload: PowerUp
                    ActiveBonusDuration: Round
                Retaliate1:
                    Retaliate: 2
                    Filter: Self
                    ActiveBonusDuration: Round
                    SkipAnim: True
        """;

    public const string MonsterCardStrike = """
        Parser: EnemyCard
        ID: 802
        Initiative: 35
        Shuffle: False
        Data:
            Abilities:
                Move1:
                    Move: 1
                Attack1:
                    Attack: -1
                    Range: 2
                    RangeIsBase: True
                    Filter: Enemy
        """;

    public const string MonsterCardSummon = """
        Parser: EnemyCard
        ID: 803
        Initiative: 99
        Shuffle: True
        Data:
            Abilities:
                Summon1:
                    Summon: SentryID
                    Target: 1
                    TargetIsBase: True
        #        Damage1:
         #           Damage: 2
        """;

    public static string Modifier(string name, string math) => $"""
        Parser: AttackModifier
        Name: {name}
        MathModifier: "{math}"
        """;

    public const string ModifierCrit = """
        Parser: AttackModifier
        Name: AMC_Basic_T2
        MathModifier: "*2"
        Shuffle: True
        """;

    public const string ModifierStunRolling = """
        Parser: AttackModifier
        Name: AMC_Stun_R
        MathModifier: "+0"
        Rolling: True
        AbilityOverrides:
            NegCon:
                ParentName: AMC_Stun_R
                Conditions: [Stun]
        """;

    public const string StandardDeck = """
        Parser: AttackModifierDeck
        Name: Standard
        IsMonsterDeck: False
        AttackModifierCards:
            - [AMC_Basic_P0, 6]
            - [AMC_Basic_P1, 5]
            - [AMC_Basic_P2, 1]
            - [AMC_Basic_M1, 5]
            - [AMC_Basic_M2, 1]
            - [AMC_Basic_T0, 1]
            - [AMC_Basic_T2, 1]
        """;

    /// <summary>Every card the Standard deck names, with its MathModifier.</summary>
    public static readonly (string Name, string Math)[] StandardCards =
    [
        ("AMC_Basic_P0", "+0"), ("AMC_Basic_P1", "+1"), ("AMC_Basic_P2", "+2"),
        ("AMC_Basic_M1", "-1"), ("AMC_Basic_M2", "-2"), ("AMC_Basic_T0", "*0"), ("AMC_Basic_T2", "*2"),
    ];

    public const string Perk = """
        Parser: Perk
        ID: Knight02
        Name: PERK_Knight_02
        Description: PERK_Knight_02_Desc
        CharacterID: KnightID
        Available: 2
        CardsToAdd: [AMC_Basic_P1]
        CardsToRemove: [AMC_Basic_M1]
        """;

    public const string SummonHound = """
        Parser: HeroSummon
        ID: KnightHoundID
        LocKey: $KnightHound$
        Model: KnightHound
        HealthTable: [  6,   7,   8,   9,  10,  11,  12,  13,  14 ]
        Move: 3
        Attack: 2
        Range: 1
        """;

    public const string SummonBanner = """
        Parser: HeroSummon
        ID: KnightBannerID
        LocKey: $KnightBanner$
        Model: KnightBanner
        Health:
            Amount: 4
            Enhancements: 1
        Move: 0
        Attack:
            Amount: 1
            Enhancements: 1
        Range: 2
        """;

    public const string Item = """
        Parser: ItemCard
        ID: 7
        StringID: OakShieldID
        Name: $ITEM_NAME_OakShield$
        Art: Oak Shield
        TotalInGame: 2
        Cost: 25
        Slot: OneHand
        Rarity: Common
        Usage: Spent
        Trigger: OnAttacked
        ProsperityRequirement: 1
        Data:
            Abilities:
                AShield:
                    Shield: 1
                    Filter: Self
        Layout:
            - Row: $Item_OakShield$
        """;

    public const string Difficulty = """
        Parser: Difficulty

        Campaign:
            Healthy:
                Text: $DIFFICULTY_HEALTHY$
                HeroHealth: 1.5
                ActiveOn: [Friendly]
                PositiveEffect: True
            CampaignHard:
                Text: $DIFFICULTY_HARD_ENEMIES$
                ScenarioLevelModifier: 1
                ActiveOn: [Hard]
                PositiveEffect: False

        Guildmaster:
            Peaceful:
                Text: $DIFFICULTY_PEACEFUL$
                Threat: 0.75
                ActiveOn: [Friendly]
                PositiveEffect: True
        """;

    public const string MonsterData = """
        Parser: MonsterData
        # Elite IDs do not need to be used in this file.
        Threats:
        #   Monster Name           [Normal threat value, Elite threat value]
            SentryID:              [25,50]
            WardenID:              [75,50]
        MonsterFamilies:
            Sentries:
                Descriptions:
                    Generic: ["A quiet hall", "Stone eyes watch"]
        """;

    public const string LanguageCsv = """
        Key,English [en-GB],French,German,Spanish
        Knight,Knight,Chevalier,Ritter,Caballero
        Knight_ROLE,Melee Damage/Tank,DPS,Nahkampf,Tanque
        Sentry,Sentry,Sentinelle,Wache,Centinela
        PERK_Knight_02_Desc,"Replace one <color=""purple"">-1</color> card with one +1 card","Remplacez",
        DIFFICULTY_Hard_Enemies,"Hard: Monsters, Traps and Gold will be 1 level higher","Difficile"
        Multi_Line,"First line
        second line",x,y,z
        Consoles/,,,,
        """;

    /// <summary>A DLC update: the key column is named "Keys", Polish is added, and an empty English cell must not wipe the base text.</summary>
    public const string LanguageUpdateCsv = """
        Keys,English [en-GB],French [fr],German [de],Spanish [es],Polish [pl]
        Knight,Knight Errant,,,,
        Sentry,,,,,Wartownik
        """;
}
