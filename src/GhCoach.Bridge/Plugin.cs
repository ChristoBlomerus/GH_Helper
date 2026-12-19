using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using GhCoach.Contracts;
using HarmonyLib;

namespace GhCoach.Bridge;

/// <summary>
/// Hello-world bridge: writes the game's typed scenario events and phase changes to an NDJSON journal next to BepInEx.
/// Strictly read-only: patches are postfixes that only read, never call into the rules engine or any RNG, and never throw.
/// Game types are found by name, so a game patch disables a hook instead of breaking the plugin.
/// </summary>
[BepInPlugin(Id, "GhCoach Bridge", Version)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Id = "dev.ghcoach.bridge";
    public const string Version = BuildInfo.Version;

    /// <summary>Only the first few failures per hook are logged, so a bug can't turn into a log write per event.</summary>
    private const int MaxLoggedFailures = 5;

    /// <summary>
    /// Members that never reach the journal. Honest mode (docs/game-internals.md §6): anything that could reveal hidden information.
    /// Privacy: anything that could carry a player's or account's name. Matched case-insensitively.
    /// </summary>
    private static readonly string[] HiddenFragments =
    [
        "Unused", "RNG", "Random", "Seed", "Shuffle", "DrawPile",
        "Name", "Player", "User", "Account", "Platform", "Steam", "Epic",
    ];

    private static JournalWriter? _journal;
    private static ManualLogSource? _log;
    private static Type? _scenarioManager;
    private static MethodInfo? _stateGetter;
    private static int _eventFailures;
    private static int _phaseFailures;
    private static int _snapshotFailures;
    private static int _liveFailures;
    private static int _lastHiddenMonsters = -1;
    private static MethodInfo? _scenarioGetter;
    private static MethodInfo? _tilesGetter;
    private static MethodInfo? _pathFinderGetter;
    private static MethodInfo? _houseRulesGetter;
    private static Type? _elementBoard;

    /// <summary>A new map line is only written when the map changed or the round went back (a new scenario).</summary>
    private static readonly MapChangeTracker _mapChanges = new MapChangeTracker();
    private static int _mapFailures;

    /// <summary>
    /// Whose cards the journal lists, from the <c>[Honesty] CardSharing</c> setting (docs/phase-4-plan.md §4c): <c>yours</c> (the default),
    /// <c>all</c> (every character's, online too) or <c>none</c> (counts only, yours too). The overlay can override it while the game runs
    /// with <c>BepInEx\GhCoach\sharing.json</c> (<see cref="SharingFile"/>), which is asked at each phase.
    /// </summary>
    private static CardSharing _cardSharing = CardSharing.Yours;
    private static SharingFile? _sharingFile;

    /// <summary>What was in force at the last phase, for the line an ally's pick asks for between phases.</summary>
    private static CardSharing _sharingNow = CardSharing.Yours;
    private static Func<string, bool>? _isYoursNow;
    private static string _lastPhase = "";

    /// <summary>An ally's pick is written at most this often (docs/phase-4-plan.md §4c, decision 4).</summary>
    private const int AllyPickIntervalMilliseconds = 250;
    private static readonly LineThrottle _allyPicks = new LineThrottle(AllyPickIntervalMilliseconds);

    /// <summary>The phase the game announces when a scenario starts.</summary>
    private const string ScenarioStartPhase = "StartScenarioEffects";

    /// <summary>The scenario state the last <c>scenario</c> line described; another object means another scenario.</summary>
    private static WeakReference? _lastScenarioState;
    private static FieldInfo? _saveDataInstance;
    private static bool _saveDataResolved;
    private static int _scenarioLineFailures;
    private static int _sharingFailures;

    /// <summary>Whose cards the journal may list: everyone's offline, only yours online (unless everyone's are shared).</summary>
    private static readonly CardPrivacy _cardPrivacy = new CardPrivacy();
    private static MethodInfo? _isOnlineGetter;
    private static bool _networkResolved;
    private static int _privacyFailures;

    private static bool IsHidden(string member)
    {
        foreach (var fragment in HiddenFragments)
        {
            if (member.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private void Awake()
    {
        _log = Logger;
        try
        {
            var file = $"journal-{DateTime.Now:yyyyMMdd-HHmmss}-{System.Diagnostics.Process.GetCurrentProcess().Id}.ndjson";
            _journal = JournalWriter.ForFile(System.IO.Path.Combine(Paths.BepInExRootPath, "GhCoach", file));
            Write(JournalLine.Start(Version, NowMilliseconds()));
            Logger.LogInfo("Journal started in BepInEx\\GhCoach");
        }
        catch (Exception ex)
        {
            Logger.LogError($"No journal, so the plugin does nothing: {ex.GetType().Name}: {ex.Message}");
            return;
        }

        var legacyShowAll = Config.Bind(
            "Honesty",
            "ShowAllPlayersCards",
            true,
            "Kept so an older config still counts: false means CardSharing = none. Use CardSharing instead.").Value;
        var named = Config.Bind(
            "Honesty",
            "CardSharing",
            "yours",
            "yours: snapshots list the cards of your own characters (offline, everyone's). all: every character's cards, online too " +
            "(the overlay can switch this while the game runs). none: counts only, for every character.").Value;
        _cardSharing = ConfiguredSharing(legacyShowAll, named);
        _sharingFile = new SharingFile(System.IO.Path.Combine(Paths.BepInExRootPath, "GhCoach", SharingFile.FileName), message => _log?.LogWarning(message));

        ResolveState();
        var harmony = new Harmony(Id);
        Patch(harmony, "ScenarioRuleLibrary.SEventLog", "AddEvent", nameof(OnEvent));
        Patch(harmony, "ScenarioRuleLibrary.PhaseManager", "SetNextPhase", nameof(OnPhase));
        // Hooked whatever the mode, so the overlay can switch to everyone's cards without a restart; it does nothing unless they are shared.
        Patch(harmony, "ScenarioRuleLibrary.CCharacterClass", "ProxySetStartRoundDeckState", nameof(OnAllyPick));
    }

    /// <summary>The setting: the old switch set to false is the most private mode; a word that isn't a mode is the default, with a warning.</summary>
    private static CardSharing ConfiguredSharing(bool legacyShowAll, string named)
    {
        if (!legacyShowAll)
            return CardSharing.None;
        if (CardSharingNames.TryParse(named, out var sharing))
            return sharing;
        _log?.LogWarning($"CardSharing \"{named}\" is not yours, all or none; using yours.");
        return CardSharing.Yours;
    }

    private void OnDestroy() => _journal?.Dispose();

    private static void Patch(Harmony harmony, string typeName, string methodName, string postfix)
    {
        try
        {
            var type = AccessTools.TypeByName(typeName);
            var target = type == null ? null : AccessTools.GetDeclaredMethods(type).FirstOrDefault(m => m.Name == methodName && m.GetParameters().Length == 1);
            if (target == null)
            {
                _log?.LogWarning($"Hook {typeName}.{methodName} not found: this game version differs from the one the plugin was written for.");
                return;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Plugin), postfix));
            _log?.LogInfo($"Hooked {typeName}.{methodName}");
        }
        catch (Exception ex)
        {
            _log?.LogError($"Could not hook {typeName}.{methodName}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Postfix of <c>SEventLog.AddEvent(SEvent)</c>, which runs on the game's event-log thread.</summary>
    private static void OnEvent(object[] __args)
    {
        try
        {
            if (__args.Length > 0 && __args[0] != null)
                Write(JournalLine.Event(ObjectSnapshot.ToJson(__args[0], IsHidden), NowMilliseconds()));
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _eventFailures) <= MaxLoggedFailures)
                _log?.LogError($"Event hook failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Postfix of <c>PhaseManager.SetNextPhase(CPhase.PhaseType)</c>.</summary>
    private static void OnPhase(object[] __args)
    {
        try
        {
            var phase = __args.Length > 0 ? __args[0]?.ToString() : null;
            if (phase == null)
                return;
            Write(JournalLine.Phase(phase, CurrentRound(), NowMilliseconds()));
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _phaseFailures) <= MaxLoggedFailures)
                _log?.LogError($"Phase hook failed: {ex.GetType().Name}: {ex.Message}");
            return;
        }
        var name = __args[0]?.ToString() ?? "";
        var sharing = CurrentSharing();
        var showCardsOf = ShowCardsOf(name, ref sharing, out var isYours);
        _lastPhase = name;
        _sharingNow = sharing;
        _isYoursNow = isYours;
        WriteScenarioLine(name);
        WriteSnapshot(name, showCardsOf);
        WriteLiveSnapshot(name, showCardsOf, sharing, isYours);
        _allyPicks.Written(NowMilliseconds());
        WriteMapSnapshot();
    }

    /// <summary>The mode in force: the overlay's file while it is there, else the setting. Anything unexpected shares nothing.</summary>
    private static CardSharing CurrentSharing()
    {
        try
        {
            return _sharingFile?.Current() ?? _cardSharing;
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _sharingFailures) <= MaxLoggedFailures)
                _log?.LogError($"The sharing choice could not be read, so no cards are listed: {ex.GetType().Name}: {ex.Message}");
            return CardSharing.None;
        }
    }

    /// <summary>
    /// Whose cards this phase's lines may list (<see cref="CardPrivacy"/>), and whose characters are yours. Any failure lists nobody's, and
    /// <paramref name="sharing"/> then says so.
    /// </summary>
    private static Func<string, bool>? ShowCardsOf(string phase, ref CardSharing sharing, out Func<string, bool>? isYours)
    {
        try
        {
            ResolveNetwork();
            var showCardsOf = _cardPrivacy.ShowCardsOf(sharing, IsOnline(), phase, _scenarioGetter?.Invoke(null, null), out var yours);
            isYours = yours;
            return showCardsOf;
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _privacyFailures) <= MaxLoggedFailures)
                _log?.LogError($"Card privacy check failed, so no cards are listed: {ex.GetType().Name}: {ex.Message}");
            sharing = CardSharing.None;
            isYours = null;
            return _ => false;
        }
    }

    private static bool? IsOnline() => _isOnlineGetter?.Invoke(null, null) as bool?;

    /// <summary>
    /// Postfix of <c>CCharacterClass.ProxySetStartRoundDeckState(StartRoundCardState)</c>: an ally's round cards, hand and piles were copied
    /// to this game as it picked them (docs/phase-4-plan.md §4c, decision 4). It only notes the pick, because the game may call it from
    /// another thread; <see cref="Update"/> writes the line on the main thread. Nothing is noted unless everyone's cards are shared.
    /// </summary>
    private static void OnAllyPick()
    {
        if (_sharingNow == CardSharing.All)
            _allyPicks.Request();
    }

    /// <summary>
    /// Every frame, on the main thread: writes the live line an ally's pick asked for, once the interval since the last line has passed,
    /// so a burst of picks ends on the latest. The phase is the one the game is in. Costs a flag check when nothing is shared.
    /// </summary>
    private void Update()
    {
        if (_sharingNow == CardSharing.All && _allyPicks.TryTake(NowMilliseconds()))
            WriteLiveSnapshot(_lastPhase, null, CardSharing.All, _isYoursNow);
    }

    /// <summary>
    /// The <c>scenario</c> line (docs/phase-4-plan.md §4c, decision 5): once per scenario, right after the phase line that first sees its
    /// state (or announces its start). It carries the campaign's random key and the scenario's ID, never a name.
    /// </summary>
    private static void WriteScenarioLine(string phase)
    {
        try
        {
            var state = _stateGetter?.Invoke(null, null);
            if (state == null || (ReferenceEquals(_lastScenarioState?.Target, state) && phase != ScenarioStartPhase))
                return;
            _lastScenarioState = new WeakReference(state);
            ResolveNetwork();
            var json = ScenarioLine.ToJson(state, ScenarioLine.CurrentAdventure(SaveDataInstance()), IsOnline());
            if (json != null)
                Write(json);
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _scenarioLineFailures) <= MaxLoggedFailures)
                _log?.LogError($"Scenario line failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>The game's <c>SaveData.Instance</c>, found by name at the first scenario (its assembly may not be loaded in <c>Awake</c>).</summary>
    private static object? SaveDataInstance()
    {
        if (!_saveDataResolved)
        {
            _saveDataResolved = true;
            var type = AccessTools.TypeByName("SaveData");
            _saveDataInstance = type == null ? null : AccessTools.Field(type, "Instance");
            if (_saveDataInstance == null)
                _log?.LogWarning("SaveData.Instance not found: scenario lines carry no campaign key.");
        }
        return _saveDataInstance?.GetValue(null);
    }

    /// <summary>
    /// The revealed part of the map (docs/phase-2-plan.md): written when it differs from the last one (a door opened, a room was revealed,
    /// an obstacle went) or when the round number went back, which means a new scenario. A read of the game's own tile and node arrays only.
    /// </summary>
    private static void WriteMapSnapshot()
    {
        try
        {
            var tiles = _tilesGetter?.Invoke(null, null);
            var pathFinder = _pathFinderGetter?.Invoke(null, null);
            if (tiles == null || pathFinder == null)
                return;
            var round = CurrentRound();
            var json = MapSnapshot.ToJson(
                tiles, pathFinder, _houseRulesGetter?.Invoke(null, null)?.ToString(), round, (x, y) => IsTileRevealed(tiles as Array, x, y),
                _scenarioGetter?.Invoke(null, null));
            if (json == null)
                return;
            if (_mapChanges.ShouldWrite(json, round))
                Write(json);
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _mapFailures) <= MaxLoggedFailures)
                _log?.LogError($"Map snapshot failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// The running actors (<c>ScenarioManager.Scenario</c>): current mid-round, unlike the saved state copy that only refreshes at round start.
    /// Monsters on unrevealed tiles are withheld; if a tile can't be checked it counts as hidden.
    /// </summary>
    private static void WriteLiveSnapshot(string phase, Func<string, bool>? showCardsOf, CardSharing sharing, Func<string, bool>? isYours)
    {
        try
        {
            var scenario = _scenarioGetter?.Invoke(null, null);
            if (scenario == null)
                return;
            var tiles = _tilesGetter?.Invoke(null, null) as Array;
            var json = LiveSnapshot.ToJson(
                scenario, phase, CurrentRound(), showCardsOf, (x, y) => IsTileRevealed(tiles, x, y), ElementBoard(), LogHiddenMonsters,
                _stateGetter?.Invoke(null, null), sharing, isYours);
            if (json != null)
                Write(json);
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _liveFailures) <= MaxLoggedFailures)
                _log?.LogError($"Live snapshot failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// How many monsters were withheld for being on unrevealed tiles. Goes to the BepInEx log, never the journal (it isn't public information),
    /// and only when it changes, so the log shows whether the fog-of-war filter ever fires.
    /// </summary>
    private static void LogHiddenMonsters(int hidden)
    {
        if (hidden == _lastHiddenMonsters)
            return;
        _lastHiddenMonsters = hidden;
        _log?.LogInfo($"Monsters withheld as unrevealed: {hidden}");
    }

    /// <summary>True when the map tile at (x, y), or the second map of a door tile, is revealed; null when it can't be told.</summary>
    private static bool? IsTileRevealed(Array? tiles, int x, int y)
    {
        try
        {
            if (tiles == null || tiles.Rank != 2 || x < 0 || y < 0 || x >= tiles.GetLength(0) || y >= tiles.GetLength(1))
                return null;
            var tile = tiles.GetValue(x, y);
            if (tile == null)
                return null;
            var first = Revealed(tile.GetType().GetField("m_HexMap")?.GetValue(tile));
            var second = Revealed(tile.GetType().GetField("m_Hex2Map")?.GetValue(tile));
            return first == null && second == null ? (bool?)null : first == true || second == true;
        }
        catch (Exception ex) when (ex is TargetInvocationException || ex is InvalidCastException || ex is ArgumentException)
        {
            return null;
        }
    }

    private static bool? Revealed(object? map) => map?.GetType().GetProperty("Revealed")?.GetValue(map, null) as bool?;

    /// <summary>Element name to column (Inert, Waning, Strong), from the board manager's static arrays; both are indexed in element order.</summary>
    private static List<KeyValuePair<string, string>> ElementBoard()
    {
        var result = new List<KeyValuePair<string, string>>();
        var names = _elementBoard?.GetField("Elements")?.GetValue(null) as Array;
        var columns = _elementBoard?.GetProperty("GetElementColumn")?.GetValue(null, null) as Array;
        if (names == null || columns == null || names.Length != columns.Length)
            return result;
        for (var i = 0; i < names.Length; i++)
            result.Add(new KeyValuePair<string, string>(names.GetValue(i)?.ToString() ?? "", columns.GetValue(i)?.ToString() ?? ""));
        return result;
    }

    /// <summary>
    /// Runs on the thread that called SetNextPhase, which is the rules thread as far as the decompile shows (unverified at run time).
    /// If it ever races a change, the read fails and that one snapshot is lost. Only reads, bounded in size; never costs the phase line or the game.
    /// </summary>
    private static void WriteSnapshot(string phase, Func<string, bool>? showCardsOf)
    {
        try
        {
            var state = _stateGetter?.Invoke(null, null);
            if (state == null)
                return;
            var json = StateSnapshot.ToJson(state, phase, showCardsOf);
            if (json != null)
                Write(json);
        }
        catch (Exception ex)
        {
            if (Interlocked.Increment(ref _snapshotFailures) <= MaxLoggedFailures)
                _log?.LogError($"Snapshot failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Finds the static <c>ScenarioManager.CurrentScenarioState</c> getter once; the lookup is by name and may fail.</summary>
    private static void ResolveState()
    {
        _scenarioManager = AccessTools.TypeByName("ScenarioRuleLibrary.ScenarioManager");
        _stateGetter = _scenarioManager == null ? null : AccessTools.PropertyGetter(_scenarioManager, "CurrentScenarioState");
        if (_stateGetter == null)
            _log?.LogWarning("ScenarioManager.CurrentScenarioState not found: phase lines will carry round -1.");
        _scenarioGetter = _scenarioManager == null ? null : AccessTools.PropertyGetter(_scenarioManager, "Scenario");
        _tilesGetter = _scenarioManager == null ? null : AccessTools.PropertyGetter(_scenarioManager, "Tiles");
        _pathFinderGetter = _scenarioManager == null ? null : AccessTools.PropertyGetter(_scenarioManager, "PathFinder");
        _houseRulesGetter = _scenarioManager == null ? null : AccessTools.PropertyGetter(_scenarioManager, "HouseRulesSettings");
        if (_tilesGetter == null || _pathFinderGetter == null)
            _log?.LogWarning("ScenarioManager.Tiles or PathFinder not found: no map lines.");
        _elementBoard = AccessTools.TypeByName("ScenarioRuleLibrary.ElementInfusionBoardManager");
        if (_scenarioGetter == null)
            _log?.LogWarning("ScenarioManager.Scenario not found: no live snapshots.");
    }

    /// <summary>
    /// Finds the static <c>FFSNetwork.IsOnline</c> getter (in <c>GH.Runtime</c>) once, by name, at the first phase: <c>Awake</c> can run before
    /// that assembly is loaded, while a phase means a scenario is running. Without it the journal can't tell solo from co-op, so it lists only
    /// characters the game marks as yours (<see cref="CardPrivacy"/>), which offline may be none.
    /// </summary>
    private static void ResolveNetwork()
    {
        if (_networkResolved)
            return;
        _networkResolved = true;
        var network = AccessTools.TypeByName("FFSNetwork");
        _isOnlineGetter = network == null ? null : AccessTools.PropertyGetter(network, "IsOnline");
        if (_isOnlineGetter == null)
            _log?.LogWarning("FFSNetwork.IsOnline not found: only characters marked as yours are listed, so a solo game may list no cards.");
    }

    /// <summary>Reads <c>CurrentScenarioState.RoundNumber</c>; -1 when no scenario is loaded or the member isn't found.</summary>
    private static int CurrentRound()
    {
        var state = _stateGetter?.Invoke(null, null);
        if (state == null)
            return -1;
        var type = state.GetType();
        var round = type.GetField("RoundNumber")?.GetValue(state) ?? type.GetProperty("RoundNumber")?.GetValue(state, null);
        return round is int number ? number : -1;
    }

    private static void Write(string line) => _journal?.TryWrite(line);

    /// <summary>The Unix time in milliseconds, stamped on start, phase and event lines so the host can measure its lag.</summary>
    private static long NowMilliseconds() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
