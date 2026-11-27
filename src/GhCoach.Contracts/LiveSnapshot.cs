using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GhCoach.Contracts;

/// <summary>
/// The scenario as the game's <b>running</b> actors hold it (<c>ScenarioManager.Scenario</c>), so health, hands and this round's cards are
/// current mid-round. The saved <c>ScenarioState</c> copy (<see cref="StateSnapshot"/>) only refreshes at the start of each round.
/// Same whitelist rules as <see cref="StateSnapshot"/>: only named members are read, never names, GUIDs, seeds or deck order.
/// Monsters on tiles the player hasn't revealed are withheld, and the count goes only to the caller (never into the output: how many
/// monsters wait behind a door is not public). Anything unknown counts as hidden (fail closed), including a missing reveal check.
/// </summary>
public static class LiveSnapshot
{
    private static readonly (string Member, string Faction)[] MonsterLists =
    {
        ("Enemies", "enemy"), ("AllyMonsters", "ally"), ("Enemy2Monsters", "enemy2"), ("NeutralMonsters", "neutral"),
    };

    /// <param name="scenario">The game's <c>CScenario</c> (<c>ScenarioManager.Scenario</c>). Null gives null.</param>
    /// <param name="round">The current round, read by the caller.</param>
    /// <param name="showCardsOf">Whose hand, this round's cards and modifier deck are written, by class ID; null shows everyone's. Others get counts only.</param>
    /// <param name="isTileRevealed">Whether the map tile at (x, y) is revealed: true, false, or null if unknown. No function (null) hides every monster.</param>
    /// <param name="elements">The element board as (element name, column) pairs.</param>
    /// <param name="onHiddenMonsters">Told how many monsters were withheld, so the caller can log it (not the journal).</param>
    /// <param name="scenarioState">The game's <c>ScenarioState</c>, for the objectives (<see cref="ObjectivesSnapshot"/>); null leaves the <c>objectives</c> field out.</param>
    public static string? ToJson(
        object scenario,
        string phase,
        int round,
        Func<string, bool>? showCardsOf,
        Func<int, int, bool?>? isTileRevealed,
        IEnumerable<KeyValuePair<string, string>>? elements,
        Action<int>? onHiddenMonsters = null,
        object? scenarioState = null)
    {
        if (scenario == null)
            return null;
        var json = new StringBuilder(2048);
        json.Append("{\"v\":1,\"kind\":\"live\",\"phase\":").Append(ObjectSnapshot.Quote(phase ?? ""));
        json.Append(",\"round\":").Append(round.ToString(CultureInfo.InvariantCulture));

        var players = StateSnapshot.Items(StateSnapshot.Member(scenario, "PlayerActors")).ToList();
        var boards = BoardCardsByOwner(players);
        json.Append(",\"players\":");
        StateSnapshot.WriteArray(json, players, player =>
        {
            boards.TryGetValue(player, out var board);
            WritePlayer(json, player, showCardsOf, board ?? new List<object>());
        });

        var hidden = 0;
        var visible = new List<(string Faction, object Monster)>();
        foreach (var list in MonsterLists)
        {
            foreach (var monster in StateSnapshot.Items(StateSnapshot.Member(scenario, list.Member)))
            {
                if (IsVisible(monster, isTileRevealed))
                    visible.Add((list.Faction, monster));
                else
                    hidden++;
            }
        }
        json.Append(",\"monsters\":");
        StateSnapshot.WriteArray(json, visible, pair => WriteMonster(json, pair.Faction, pair.Monster));
        onHiddenMonsters?.Invoke(hidden);

        json.Append(",\"heroSummons\":");
        StateSnapshot.WriteArray(json, StateSnapshot.Items(StateSnapshot.Member(scenario, "HeroSummons")), summon =>
        {
            json.Append('{');
            WriteActorFields(json, summon);
            json.Append('}');
        });

        json.Append(",\"elements\":{");
        json.Append(string.Join(",", (elements ?? Enumerable.Empty<KeyValuePair<string, string>>())
            .Select(pair => ObjectSnapshot.Quote(pair.Key) + ":" + ObjectSnapshot.Quote(pair.Value))));
        json.Append('}');
        if (ObjectivesSnapshot.ToJson(scenarioState, isTileRevealed) is { } objectives)
            json.Append(",\"objectives\":").Append(objectives);
        return json.Append('}').ToString();
    }

    private static bool IsVisible(object monster, Func<int, int, bool?>? isTileRevealed)
    {
        if (isTileRevealed == null)
            return false;
        var tile = StateSnapshot.Member(monster, "ArrayIndex");
        var x = StateSnapshot.ToInt(StateSnapshot.Member(tile, "X"), -1);
        var y = StateSnapshot.ToInt(StateSnapshot.Member(tile, "Y"), -1);
        try
        {
            return isTileRevealed(x, y) == true;
        }
        catch (Exception)
        {
            return false; // The caller's check failed for any reason: hide this monster, keep the snapshot.
        }
    }

    /// <summary>
    /// The cards on the board, credited to the player whose deck each belongs to. A card given to an ally (the Sawbones' Research the Cure)
    /// sits on the ally's board, but it is the owner's card: it is missing from the owner's piles, and goes to the owner's pile when its
    /// bonus ends. A card whose owner can't be read, or isn't one of the players, stays with the player whose board it is on.
    /// </summary>
    private static Dictionary<object, List<object>> BoardCardsByOwner(List<object> players)
    {
        var byClass = new Dictionary<string, object>();
        foreach (var player in players)
            byClass[ClassId(player)] = player;

        var result = new Dictionary<object, List<object>>();
        foreach (var holder in players)
        {
            var cards = StateSnapshot.Items(StateSnapshot.Member(StateSnapshot.Member(holder, "CharacterClass"), "ActivatedAbilityCards"));
            foreach (var card in cards)
            {
                var owner = byClass.TryGetValue(StateSnapshot.Text(StateSnapshot.Member(card, "ClassID")), out var found) ? found : holder;
                if (!result.TryGetValue(owner, out var list))
                    result[owner] = list = new List<object>();
                list.Add(card);
            }
        }
        return result;
    }

    private static void WritePlayer(StringBuilder json, object player, Func<string, bool>? showCardsOf, List<object> active)
    {
        json.Append('{');
        WriteActorFields(json, player);
        var cards = StateSnapshot.Member(player, "CharacterClass");
        json.Append(",\"longResting\":").Append(StateSnapshot.Flag(StateSnapshot.Member(cards, "LongRest")));

        var hand = StateSnapshot.Items(StateSnapshot.Member(cards, "HandAbilityCards")).ToList();
        var round = StateSnapshot.Items(StateSnapshot.Member(cards, "RoundAbilityCards")).ToList();
        var available = StateSnapshot.Items(StateSnapshot.Member(cards, "AttackModifierCards")).ToList();

        if (showCardsOf == null || showCardsOf(ClassId(player)))
        {
            json.Append(",\"hand\":");
            StateSnapshot.IntArray(json, hand.Select(CardId));
            json.Append(",\"round\":");
            StateSnapshot.IntArray(json, round.Select(CardId));
            json.Append(",\"modifierDeck\":{\"available\":");
            StateSnapshot.Counts(json, ModifierNames(available));
            json.Append(",\"discarded\":");
            StateSnapshot.Counts(json, ModifierNames(StateSnapshot.Items(StateSnapshot.Member(cards, "DiscardedAttackModifierCards"))));
            json.Append('}');
        }
        else
        {
            json.Append(",\"handCount\":").Append(hand.Count.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"roundCount\":").Append(round.Count.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"modifierDeckCount\":").Append(available.Count.ToString(CultureInfo.InvariantCulture));
        }

        // Discarded and lost cards are face up on the table, so every player sees them.
        json.Append(",\"discard\":");
        StateSnapshot.IntArray(json, StateSnapshot.Items(StateSnapshot.Member(cards, "DiscardedAbilityCards")).Select(CardId));
        json.Append(",\"lost\":");
        StateSnapshot.IntArray(
            json,
            StateSnapshot.Items(StateSnapshot.Member(cards, "LostAbilityCards"))
                .Concat(StateSnapshot.Items(StateSnapshot.Member(cards, "PermanentlyLostAbilityCards")))
                .Select(CardId));

        // Cards on the board (persistent bonuses) are face up too. They are in none of the piles above until their bonus ends.
        json.Append(",\"active\":");
        StateSnapshot.IntArray(json, active.Select(CardId));
        json.Append(",\"activeLost\":");
        StateSnapshot.IntArray(json, active.Where(EndsInLostPile).Select(CardId));
        json.Append('}');
    }

    /// <summary>True when the half of the card that was played sends it to the lost pile once its bonus ends; unknown counts as not lost.</summary>
    private static bool EndsInLostPile(object card)
    {
        var action = StateSnapshot.Member(card, "SelectedAction") ?? StateSnapshot.Member(card, "LastSelectedAction");
        var pile = StateSnapshot.Member(action, "CardPile")?.ToString();
        return pile == "Lost" || pile == "PermanentlyLost";
    }

    private static void WriteMonster(StringBuilder json, string faction, object monster)
    {
        json.Append("{\"faction\":").Append(ObjectSnapshot.Quote(faction)).Append(',');
        WriteActorFields(json, monster);
        json.Append(",\"summon\":").Append(StateSnapshot.Flag(StateSnapshot.Member(monster, "IsSummon")));

        // A monster's GUID is the only id the turn events use for the acting monster (CurrentPhaseActorGuid), so it is what lets a recorded
        // turn be matched to a monster among identical ones. The events already carry it. Players' and summons' GUIDs stay out.
        json.Append(",\"guid\":").Append(ObjectSnapshot.Quote(StateSnapshot.Text(StateSnapshot.Member(monster, "ActorGuid"))));
        json.Append('}');
    }

    /// <summary>The fields every live actor shares; the GUID is left out on purpose (monsters add theirs in <see cref="WriteMonster"/>).</summary>
    private static void WriteActorFields(StringBuilder json, object actor)
    {
        json.Append("\"class\":").Append(ObjectSnapshot.Quote(ClassId(actor)));
        json.Append(",\"health\":").Append(StateSnapshot.Number(StateSnapshot.Member(actor, "Health"), -1));
        json.Append(",\"maxHealth\":").Append(StateSnapshot.Number(StateSnapshot.Member(actor, "MaxHealth"), -1));
        json.Append(",\"level\":").Append(StateSnapshot.Number(StateSnapshot.Member(actor, "Level"), -1));

        var tile = StateSnapshot.Member(actor, "ArrayIndex");
        json.Append(",\"tile\":[").Append(StateSnapshot.Number(StateSnapshot.Member(tile, "X"), -1)).Append(',')
            .Append(StateSnapshot.Number(StateSnapshot.Member(tile, "Y"), -1)).Append(']');

        var tokens = StateSnapshot.Member(actor, "Tokens");
        StateSnapshot.WriteConditions(
            json,
            StateSnapshot.Items(StateSnapshot.Member(tokens, "CheckPositiveTokens")),
            StateSnapshot.Items(StateSnapshot.Member(tokens, "CheckNegativeTokens")));
    }

    private static string ClassId(object actor) => StateSnapshot.Text(StateSnapshot.Member(StateSnapshot.Member(actor, "Class"), "ID"));

    private static int CardId(object card) => StateSnapshot.ToInt(StateSnapshot.Member(card, "ID"), -1);

    /// <summary>Modifier cards by name; an item without a text name is dropped rather than written through ToString().</summary>
    private static IEnumerable<object> ModifierNames(IEnumerable<object> cards) =>
        cards.Select(card => StateSnapshot.Member(card, "Name")).OfType<string>().Cast<object>().ToList();
}
