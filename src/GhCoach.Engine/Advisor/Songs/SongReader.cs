using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Songs;

/// <summary>
/// Reads songs from the export (docs/phase-3-plan.md §3g). The export prints a song as the ability it gives, named <c>TPlaySong</c>: a
/// shield or a retaliate with an <c>ActiveBonus</c> that overrides it as a song, or a <c>PlaySong</c> whose <c>Song</c> lists what the song
/// does. The kind comes from that data, never from the card's number, so a card the export gains later is read the same way.
/// </summary>
public static class SongReader
{
    private const string PlaySong = "PlaySong";

    /// <summary>The ability type of a card that gives a song slot.</summary>
    public const string AddSong = "AddSong";

    private const string BonusKey = "ActiveBonus";
    private const string StartOfTurn = "StartTurnAbility";
    private const int MeleeRange = 1;

    /// <summary>Whether the effect is a song half: a <c>PlaySong</c>, or an ability its bonus overrides as a song.</summary>
    public static bool IsSong(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect.Type == PlaySong || OverridesAsSong(effect);
    }

    /// <summary>The song an effect is, or null when it is not one. <see cref="Song.CardId"/> is the effect's <see cref="CardEffect.CardId"/>.</summary>
    public static Song? Of(CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!IsSong(effect))
            return null;

        return effect.Type switch
        {
            PlaySong => Played(effect),
            "Shield" => new Song(effect.CardId, SongKind.Shield, effect.Amount, 0, CoverOf(Bonus(effect)?["Filter"])),
            "Retaliate" => new Song(effect.CardId, SongKind.Retaliate, effect.Amount, RetaliateRange(effect), CoverOf(Bonus(effect)?["Filter"])),
            _ => new Song(effect.CardId, SongKind.Other, 0, 0, CoverOf(Bonus(effect)?["Filter"])),
        };
    }

    /// <summary>The song a card has on one of its halves, or null: every song card has exactly one.</summary>
    public static Song? Of(AbilityCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return Effects(card).Select(Of).FirstOrDefault(song => song is not null);
    }

    /// <summary>The song slots a card adds while it is on the board (Melody and Harmony adds one); 0 for every other card.</summary>
    public static int SlotsGiven(AbilityCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return Effects(card).Where(effect => effect.Type == AddSong).Sum(effect => effect.Amount);
    }

    private static IEnumerable<CardEffect> Effects(AbilityCard card) =>
        CardEffects.Leaves(CardEffects.Of(card.Top).Concat(CardEffects.Of(card.Bottom))).Select(effect => effect with { CardId = card.Id });

    /// <summary>A <c>PlaySong</c>: what its <c>Song</c> says. A song with more than one effect, or one this does not recognise, is not priced.</summary>
    private static Song Played(CardEffect effect)
    {
        var song = effect.Raw["Song"] as YMapping;
        var cover = CoverOf(song?["Filter"]);
        var startsTurns = Bonus(effect)?.Str("Behaviour") == StartOfTurn;
        var effects = song is null ? [] : song.All("SongEffect").OfType<YMapping>().ToList();

        if (effects.Count == 1)
        {
            if (startsTurns && HealOf(effects[0]) is { } heal)
                return new Song(effect.CardId, SongKind.Heal, heal, 0, cover);
            if (cover.HasFlag(SongCover.Enemies) && GivesDisadvantage(effects[0]))
                return new Song(effect.CardId, SongKind.Disadvantage, 0, 0, cover);
            if (startsTurns && Curses(effects[0]))
                return new Song(effect.CardId, SongKind.Cursing, 0, 0, cover);
            // In the game an override's Attack and Strength both add to the attack's strength (CAbility.cs:4040).
            if (IsAttackBuff(effects[0]) && Override(effects[0], "Strength") + Override(effects[0], "Attack") is var bonus and > 0)
                return new Song(effect.CardId, SongKind.AttackBonus, bonus, 0, cover) { OncePerTurn = Bonus(effect)?.Str("Restriction") == "OncePerTurn" };
            if (IsAttackBuff(effects[0]) && Wounds(effects[0]))
                return new Song(effect.CardId, SongKind.Wounding, 0, 0, cover);
        }
        return new Song(effect.CardId, SongKind.Other, 0, 0, cover)
        {
            MoveBonus = effects.Where(IsMoveBuff).Sum(buff => Override(buff, "Strength")),
            RangeBonus = effects.Where(IsRangedBuff).Sum(buff => Override(buff, "Range")),
        };
    }

    /// <summary>A song effect that changes every move of the figures it covers, rather than giving them an ability of its own.</summary>
    private static bool IsMoveBuff(YMapping songEffect) => IsBuff(songEffect) && songEffect.Str("AbilityType") == "Move";

    /// <summary>A song effect that changes every ranged attack of the figures it covers.</summary>
    private static bool IsRangedBuff(YMapping songEffect) =>
        IsBuff(songEffect) && songEffect.Str("AbilityType") == "Attack" && songEffect.Str("AttackType") == "Ranged";

    /// <summary>A song effect that changes every attack of the figures it covers.</summary>
    private static bool IsAttackBuff(YMapping songEffect) =>
        IsBuff(songEffect) && songEffect.Str("AbilityType") == "Attack" && songEffect.Str("AttackType") is null or "Attack";

    private static bool Wounds(YMapping songEffect) =>
        songEffect["AbilityOverrides"] is YMapping overrides
        && overrides.Entries.Select(entry => entry.Value).OfType<YMapping>()
            .Any(change => (change["Conditions"] ?? change["Condition"]) switch
            {
                YScalar scalar => scalar.Value.Trim() == "Wound",
                YSequence list => list.Items.OfType<YScalar>().Any(item => item.Value.Trim() == "Wound"),
                _ => false,
            });

    /// <summary>A song effect whose figure curses an enemy with an ability of its own.</summary>
    private static bool Curses(YMapping songEffect) =>
        songEffect["Abilities"] is YMapping abilities
        && abilities.Entries.Select(entry => entry.Value).OfType<YMapping>()
            .Any(ability => IsTrue(ability.Str("Curse")) && CoverOf(ability["Filter"]).HasFlag(SongCover.Enemies));

    // One that is only applied at a moment (Mobilizing Measure's extra move when an attack starts) is not a change to the ability.
    private static bool IsBuff(YMapping songEffect) => songEffect["ActivationType"] is null && songEffect["Abilities"] is null;

    /// <summary>What the effect's overrides add to the named value; 0 when none of them names it.</summary>
    private static int Override(YMapping songEffect, string key) =>
        songEffect["AbilityOverrides"] is YMapping overrides
            ? overrides.Entries.Select(entry => entry.Value).OfType<YMapping>().Sum(change => change.Int(key) ?? 0)
            : 0;

    /// <summary>The health a song effect heals, when one of the abilities it has the figure perform is a heal.</summary>
    private static int? HealOf(YMapping songEffect) =>
        songEffect["Abilities"] is YMapping abilities
            ? abilities.Entries.Select(entry => entry.Value).OfType<YMapping>().Select(ability => ability["Heal"]).Where(heal => heal is not null).Select(heal => YNodeExtensions.AmountOf(heal!)).FirstOrDefault(amount => amount is not null)
            : null;

    private static bool GivesDisadvantage(YMapping songEffect) =>
        songEffect["AbilityOverrides"] is YMapping overrides
        && overrides.Entries.Select(entry => entry.Value).OfType<YMapping>().Any(change => IsTrue(change.Str("AttackHasDisadvantage")));

    private static bool OverridesAsSong(CardEffect effect) => Bonus(effect) is { } bonus && IsTrue(bonus.Str("OverrideAsSong"));

    private static YMapping? Bonus(CardEffect effect) => effect.Raw[BonusKey] as YMapping;

    internal static int RetaliateRange(CardEffect effect) =>
        effect.Raw["RetaliateRange"] is { } range && YNodeExtensions.AmountOf(range) is { } hexes ? hexes : MeleeRange;

    /// <summary>The filter a song lists (<c>Ally</c>, <c>Enemy</c>, <c>Self</c>, alone or in a list), as the figures it covers.</summary>
    private static SongCover CoverOf(YNode? filter)
    {
        var words = filter switch
        {
            YScalar scalar => [scalar.Value.Trim()],
            YSequence list => list.Items.OfType<YScalar>().Select(item => item.Value.Trim()).ToList(),
            _ => new List<string>(),
        };

        var cover = SongCover.None;
        foreach (var word in words)
        {
            if (word.Equals("Ally", StringComparison.OrdinalIgnoreCase))
                cover |= SongCover.Allies;
            else if (word.Equals("Enemy", StringComparison.OrdinalIgnoreCase))
                cover |= SongCover.Enemies;
            else if (word.Equals("Self", StringComparison.OrdinalIgnoreCase))
                cover |= SongCover.Self;
        }
        return cover;
    }

    private static bool IsTrue(string? text) => bool.TryParse(text, out var value) && value;
}
