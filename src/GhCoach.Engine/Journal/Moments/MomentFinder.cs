using System.Collections.Immutable;

namespace GhCoach.Engine.Journal.Moments;

/// <summary>
/// Finds the moments of a scenario that the game's own events show made a difference (docs/phase-4-review-plan.md §4k, decision 1): a heal that kept
/// someone in, a shield or cards lost that kept someone up, a kill before a monster acted, an exhaustion. It reads events only, and sizes nothing:
/// <see cref="Evaluators.MomentImpact"/> says how much each one was worth, and drops the kills that did not matter.
/// <list type="bullet">
/// <item><b>Kept in:</b> after a heal the healed figure's lowest health, to the end of the next round, less what the heal restored, is zero or below.
/// Two heals of one figure whose windows overlap are one moment, the first.</item>
/// <item><b>Shield saved, cards lost:</b> a hit that left a character on one health or more, where the shield (or the damage avoided by losing cards)
/// was at least the health they were left on: without it they would have been downed. A hit is one or the other, the shield first, and several of one
/// kind on one character in one round are one moment with the amounts added.</item>
/// <item><b>Kill before act:</b> the first lethal hit on a monster by the party, while the game said it had not played this round.</item>
/// <item><b>Exhaustion:</b> <c>ActorOnDeath</c> of a character (a summon's is not one).</item>
/// </list>
/// </summary>
public static class MomentFinder
{
    private const string Player = "Player";
    private const string HeroSummon = "HeroSummon";
    private const string Enemy = "Enemy";
    private const string Enemy2 = "Enemy2";
    private const string SelfCause = "Self";
    private const string DeathEvent = "ActorOnDeath";

    /// <summary>How many rounds after the heal's own a character's health is followed.</summary>
    private const int RoundsAfter = 1;

    /// <param name="events">The scenario's events, in order; other kinds of line are ignored.</param>
    public static ImmutableArray<KeyMoment> Find(IEnumerable<JournalEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var replay = new Replay();
        foreach (var entry in events.Where(e => e.Kind == JournalKind.Event))
            replay.Add(entry);
        return replay.Finish();
    }

    /// <summary>A heal whose window is still open: the lowest health the healed figure has been left on since.</summary>
    private sealed class Watch(int index, int round, string healer, string target, string figure, int amount, int lowest)
    {
        public int Index { get; } = index;

        public int Round { get; } = round;

        public string Healer { get; } = healer;

        public string Target { get; } = target;

        public string Figure { get; } = figure;

        public int Amount { get; } = amount;

        public int Lowest { get; set; } = lowest;

        public int Later { get; set; }
    }

    private sealed class Replay
    {
        private readonly List<KeyMoment> _moments = [];
        private readonly List<Watch> _open = [];
        private readonly HashSet<string> _killed = new(StringComparer.Ordinal);
        private int _index;

        public void Add(JournalEvent entry)
        {
            CloseBefore(entry.Round);
            switch (entry.Type)
            {
                case "SEventActorHealed": Healed(entry); break;
                case "SEventActorDamaged": Damaged(entry); break;
                case "SEventActor" when entry.Str("ActorSubType") == DeathEvent: Died(entry); break;
            }
            _index++;
        }

        public ImmutableArray<KeyMoment> Finish()
        {
            CloseBefore(int.MaxValue);
            var ordered = _moments.OrderBy(moment => moment.Round).ThenBy(moment => moment.EventIndex).ToList();
            return [.. MergedSaves(WithoutRepeatedKeepIns(ordered))];
        }

        /// <summary>A watch is over once the round after its own has ended: an event of a later round has come.</summary>
        private void CloseBefore(int round)
        {
            foreach (var watch in _open.Where(watch => round > watch.Round + RoundsAfter).ToList())
            {
                _open.Remove(watch);
                if (watch.Lowest - watch.Amount <= 0)
                    _moments.Add(new KeyMoment(MomentKind.KeptIn, watch.Round, watch.Index, watch.Healer, watch.Target, watch.Amount, Later: watch.Later));
            }
        }

        private void Healed(JournalEvent entry)
        {
            var type = entry.Str("ActorType");
            if (type is not (Player or HeroSummon) || entry.Str("ActorClassID") is not { Length: > 0 } target || !entry.Has("Health"))
                return;
            var amount = Math.Max(0, entry.Int("HealAmount"));
            if (amount == 0)
                return;
            var healer = entry.Str("ActedOnByClassID") is { Length: > 0 } by ? by : target;
            _open.Add(new Watch(_index, entry.Round, healer, target, FigureOf(entry), amount, entry.Int("Health")));
        }

        private void Damaged(JournalEvent entry)
        {
            var victimType = entry.Str("ActorType");
            if (entry.Str("ActorClassID") is not { Length: > 0 } victim)
                return;
            var health = entry.Has("Health") ? entry.Int("Health") : (int?)null;

            if (victimType is Player or HeroSummon)
            {
                if (health is { } left)
                {
                    foreach (var watch in _open.Where(watch => watch.Figure == FigureOf(entry)))
                        watch.Lowest = Math.Min(watch.Lowest, left);
                    if (entry.Str("CauseOfDamage") != SelfCause)
                        Saved(entry, victim, victimType, left);
                }
                return;
            }
            if (victimType is Enemy or Enemy2 && entry.Str("ActedOnByClassID") is { Length: > 0 } attacker && entry.Str("ActedOnType") is Player or HeroSummon)
                HitOnMonster(entry, attacker, victim, health);
        }

        /// <summary>A hit a character survived only because of a shield, or the cards they lost.</summary>
        private void Saved(JournalEvent entry, string victim, string? victimType, int left)
        {
            if (victimType != Player || left < 1)
                return;
            var shielded = Math.Max(0, entry.Int("Shielded"));
            var avoided = Math.Max(0, entry.Int("Avoided"));
            if (shielded > 0 && left <= shielded)
                _moments.Add(new KeyMoment(MomentKind.ShieldSaved, entry.Round, _index, null, victim, shielded));
            else if (avoided > 0 && left <= avoided)
                _moments.Add(new KeyMoment(MomentKind.CardsLost, entry.Round, _index, null, victim, avoided));
        }

        private void HitOnMonster(JournalEvent entry, string attacker, string monster, int? health)
        {
            var taken = Math.Max(0, entry.Int("DamageTaken"));
            var overkill = health is { } after ? Math.Min(taken, Math.Max(0, -after)) : 0;

            // The attacker's damage after a heal, to the end of the next round, is what the healed character went on to do.
            foreach (var watch in _open.Where(watch => watch.Target == attacker))
                watch.Later += taken - overkill;

            var lethal = health is <= 0;
            var guid = entry.Str("ActorGuid");
            if (!lethal || string.IsNullOrEmpty(guid) || !_killed.Add(guid))
                return;
            if (entry.Has("PlayedThisRound") && !entry.Bool("PlayedThisRound"))
                _moments.Add(new KeyMoment(MomentKind.KillBeforeAct, entry.Round, _index, attacker, monster, 0, Health: taken - overkill));
        }

        private void Died(JournalEvent entry)
        {
            if (entry.Str("ActorType") == Player && entry.Str("ActorClassID") is { Length: > 0 } character)
                _moments.Add(new KeyMoment(MomentKind.Exhaustion, entry.Round, _index, null, character, 0, Detail: entry.Str("CauseOfDeath")));
        }
    }

    /// <summary>A figure by its GUID, or its class when the event has none.</summary>
    private static string FigureOf(JournalEvent entry) =>
        entry.Str("ActorGuid") is { Length: > 0 } guid ? guid : entry.Str("ActorClassID") ?? "";

    /// <summary>
    /// A character kept up by a shield, or by cards lost, several times in one round (three hits in a row, each of which would have downed them) is one
    /// moment, with the amounts added: the round was the near miss, not each hit.
    /// </summary>
    private static List<KeyMoment> MergedSaves(IEnumerable<KeyMoment> moments)
    {
        var result = new List<KeyMoment>();
        foreach (var moment in moments)
        {
            if (moment.Kind is MomentKind.ShieldSaved or MomentKind.CardsLost)
            {
                var at = result.FindIndex(other => other.Kind == moment.Kind && other.Round == moment.Round && other.Subject == moment.Subject);
                if (at >= 0)
                {
                    result[at] = result[at] with { Amount = result[at].Amount + moment.Amount };
                    continue;
                }
            }
            result.Add(moment);
        }
        return result;
    }

    /// <summary>The heal that opened a window is the moment; a second heal of the same character inside it is the same near miss.</summary>
    private static IEnumerable<KeyMoment> WithoutRepeatedKeepIns(List<KeyMoment> ordered)
    {
        var lastKeptIn = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var moment in ordered)
        {
            if (moment is { Kind: MomentKind.KeptIn, Subject: { } subject })
            {
                if (lastKeptIn.TryGetValue(subject, out var round) && moment.Round <= round + RoundsAfter)
                    continue;
                lastKeptIn[subject] = moment.Round;
            }
            yield return moment;
        }
    }
}
