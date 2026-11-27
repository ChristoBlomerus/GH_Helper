using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace GhCoach.Contracts;

/// <summary>
/// A compact picture of the scenario at a phase boundary, built by reading <b>only the members named here</b> (a whitelist),
/// so nothing hidden or personal can appear because the game gained a field (docs/game-internals.md §4 and §6).
/// Never written: names, GUIDs, scenario text, seeds, random states, deck order. A modifier deck is written as counts per card.
/// Game types are read by member name, so a different game version yields fewer fields instead of an exception.
/// </summary>
public static class StateSnapshot
{
    /// <summary>A list in the snapshot is cut here, so a runaway collection can't make one line huge.</summary>
    private const int MaxItems = 64;

    private static readonly (string Member, string Faction)[] MonsterLists =
    {
        ("Monsters", "enemy"), ("AllyMonsters", "ally"), ("Enemy2Monsters", "enemy2"), ("NeutralMonsters", "neutral"),
    };

    /// <param name="scenarioState">The game's <c>ScenarioState</c> (read-only use). Null gives null.</param>
    /// <param name="phase">The phase that has just been entered.</param>
    /// <param name="showCardsOf">
    /// Decides whose hand, scenario cards, this round's played cards and modifier deck are written, by class ID; null shows everyone's.
    /// A player the callback rejects gets only card counts. Honest co-op play shows your own cards only.
    /// </param>
    public static string? ToJson(object scenarioState, string phase, Func<string, bool>? showCardsOf = null)
    {
        if (scenarioState == null)
            return null;
        var json = new StringBuilder(2048);
        json.Append("{\"v\":1,\"kind\":\"snapshot\",\"phase\":").Append(ObjectSnapshot.Quote(phase ?? ""));
        json.Append(",\"round\":").Append(Number(Member(scenarioState, "RoundNumber"), -1));
        json.Append(",\"level\":").Append(Number(Member(scenarioState, "Level"), -1));

        json.Append(",\"players\":");
        WriteArray(json, Items(Member(scenarioState, "Players")), player => WritePlayer(json, player, showCardsOf));

        json.Append(",\"monsters\":");
        // A monster the player hasn't revealed yet (behind a closed door) is not public information.
        var monsters = MonsterLists.SelectMany(list => Items(Member(scenarioState, list.Member))
            .Where(monster => Member(monster, "IsRevealed") as bool? == true)
            .Select(monster => (list.Faction, monster)));
        WriteArray(json, monsters, pair => WriteMonster(json, pair.Faction, pair.monster));

        json.Append(",\"heroSummons\":");
        WriteArray(json, Items(Member(scenarioState, "HeroSummons")), summon => WriteSummon(json, summon));

        json.Append(",\"elements\":");
        WriteArray(json, Items(Member(scenarioState, "ElementColumn")).Where(element => element.GetType().IsEnum), element => json.Append(ObjectSnapshot.Quote(element.ToString())));
        return json.Append('}').ToString();
    }

    private static void WritePlayer(StringBuilder json, object player, Func<string, bool>? showCardsOf)
    {
        var classId = Text(Member(player, "ClassID"));
        json.Append('{');
        WriteActorFields(json, player);
        json.Append(",\"longResting\":").Append(Flag(Member(player, "IsLongResting")));

        var deck = Member(player, "AbilityDeck");
        var modifiers = Member(player, "AttackModifierDeck");
        var hand = Items(Member(deck, "HandAbilityCardIDsAndInstanceIDs")).ToList();
        var available = Items(Member(modifiers, "AttackModifierCardsAvailable")).ToList();
        var roundCards = Items(Member(deck, "RoundAbilityCardIDsAndInstanceID")).ToList();

        if (showCardsOf == null || showCardsOf(classId))
        {
            json.Append(",\"hand\":");
            IntArray(json, hand.Select(CardId));
            json.Append(",\"selected\":");
            IntArray(json, Items(Member(deck, "SelectedAbilityCardIDsAndInstanceIDs")).Select(CardId));
            json.Append(",\"round\":");
            IntArray(json, roundCards.Select(CardId));
            json.Append(",\"modifierDeck\":{\"available\":");
            Counts(json, available);
            json.Append(",\"discarded\":");
            Counts(json, Items(Member(modifiers, "AttackModifierCardsDiscarded")));
            json.Append('}');
        }
        else
        {
            json.Append(",\"handCount\":").Append(hand.Count.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"roundCount\":").Append(roundCards.Count.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"modifierDeckCount\":").Append(available.Count.ToString(CultureInfo.InvariantCulture));
        }

        // Discarded and lost cards are face up on the table, so every player sees them.
        json.Append(",\"discard\":");
        IntArray(json, Items(Member(deck, "DiscardedAbilityCardIDs")).Select(CardId));
        json.Append(",\"lost\":");
        IntArray(json, Items(Member(deck, "LostAbilityCardIDs")).Concat(Items(Member(deck, "PermaLostAbilityCardIDs"))).Select(CardId));
        json.Append('}');
    }

    private static void WriteMonster(StringBuilder json, string faction, object monster)
    {
        json.Append("{\"faction\":").Append(ObjectSnapshot.Quote(faction)).Append(',');
        WriteActorFields(json, monster);
        json.Append(",\"id\":").Append(Number(Member(monster, "ID"), -1));
        json.Append(",\"summon\":").Append(Flag(Member(monster, "IsSummon")));
        json.Append('}');
    }

    private static void WriteSummon(StringBuilder json, object summon)
    {
        json.Append('{');
        WriteActorFields(json, summon);
        json.Append(",\"id\":").Append(Number(Member(summon, "ID"), -1));
        json.Append('}');
    }

    /// <summary>The fields every actor shares; GUIDs are left out on purpose.</summary>
    private static void WriteActorFields(StringBuilder json, object actor)
    {
        json.Append("\"class\":").Append(ObjectSnapshot.Quote(Text(Member(actor, "ClassID"))));
        json.Append(",\"health\":").Append(Number(Member(actor, "Health"), -1));
        json.Append(",\"maxHealth\":").Append(Number(Member(actor, "MaxHealth"), -1));
        json.Append(",\"level\":").Append(Number(Member(actor, "Level"), -1));

        var tile = Member(actor, "Location");
        json.Append(",\"tile\":[").Append(Number(Member(tile, "X"), -1)).Append(',').Append(Number(Member(tile, "Y"), -1)).Append(']');
        json.Append(",\"played\":").Append(Flag(Member(actor, "PlayedThisRound")));

        WriteConditions(
            json,
            Items(Member(actor, "PositiveConditions")),
            Items(Member(actor, "NegativeConditions")));
    }

    /// <summary>Conditions as <c>{name, rounds}</c>; only enum-valued conditions are written, never a game object's ToString().</summary>
    internal static void WriteConditions(StringBuilder json, IEnumerable<object> positive, IEnumerable<object> negative)
    {
        json.Append(",\"conditions\":");
        var conditions = positive.Select(pair => (Condition: Member(pair, "PositiveCondition"), Pair: pair))
            .Concat(negative.Select(pair => (Condition: Member(pair, "NegativeCondition"), Pair: pair)))
            .Where(entry => entry.Condition != null && entry.Condition.GetType().IsEnum);
        WriteArray(json, conditions, entry =>
            json.Append("{\"name\":").Append(ObjectSnapshot.Quote(entry.Condition!.ToString()))
                .Append(",\"rounds\":").Append(Number(Member(entry.Pair, "RoundDuration"), -1)).Append('}'));
    }

    internal static void WriteArray<T>(StringBuilder json, IEnumerable<T> items, Action<T> write)
    {
        json.Append('[');
        var first = true;
        foreach (var item in items.Take(MaxItems))
        {
            if (!first)
                json.Append(',');
            first = false;
            write(item);
        }
        json.Append(']');
    }

    internal static void IntArray(StringBuilder json, IEnumerable<int> values) =>
        json.Append('[').Append(string.Join(",", values.Take(MaxItems).Select(value => value.ToString(CultureInfo.InvariantCulture)))).Append(']');

    /// <summary>Card name to count, in name order, so the writer can't reveal the order the deck is in. Only text names are written: a game object's ToString() is not trusted.</summary>
    internal static void Counts(StringBuilder json, IEnumerable<object> cards)
    {
        var counts = cards.OfType<string>().GroupBy(name => name, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal);
        json.Append('{').Append(string.Join(",", counts.Take(MaxItems).Select(group => ObjectSnapshot.Quote(group.Key) + ":" + group.Count().ToString(CultureInfo.InvariantCulture)))).Append('}');
    }

    /// <summary>A card is an ID, or an (ID, instance ID) pair whose first item is the card.</summary>
    internal static int CardId(object card) =>
        ToInt(card is int || card is short || card is long ? card : Member(card, "Item1"), -1);

    internal static string Text(object? value) => value as string ?? "";

    internal static string Flag(object? value) => value is true ? "true" : "false";

    internal static string Number(object? value, int fallback) =>
        ToInt(value, fallback).ToString(CultureInfo.InvariantCulture);

    internal static int ToInt(object? value, int fallback)
    {
        switch (value)
        {
            case int number: return number;
            case short _: case ushort _: case byte _: case sbyte _: case uint _: case long _: case ulong _:
                try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
                catch (OverflowException) { return fallback; }
            default: return fallback;
        }
    }

    /// <summary>The first items of any collection; empty when the member is missing, isn't a collection, or changes while it is read.</summary>
    internal static IEnumerable<object> Items(object? collection)
    {
        if (collection is string || !(collection is IEnumerable items))
            return Enumerable.Empty<object>();
        try
        {
            return items.Cast<object>().Where(item => item != null).Take(MaxItems).ToList();
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException || ex is IndexOutOfRangeException)
        {
            return Enumerable.Empty<object>(); // The game changed the list while it was being read.
        }
    }

    /// <summary>A public property or field by exact name, or null if it isn't there or can't be read.</summary>
    internal static object? Member(object? source, string name)
    {
        if (source == null)
            return null;
        try
        {
            var type = source.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            var property = type.GetProperty(name, flags);
            if (property != null && property.GetIndexParameters().Length == 0)
                return property.GetValue(source, null);
            return type.GetField(name, flags)?.GetValue(source);
        }
        catch (Exception ex) when (ex is TargetInvocationException || ex is InvalidOperationException || ex is AmbiguousMatchException)
        {
            return null;
        }
    }
}
