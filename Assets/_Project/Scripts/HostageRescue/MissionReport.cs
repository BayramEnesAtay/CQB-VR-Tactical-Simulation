using System.Collections.Generic;
using UnityEngine;

namespace CQB.Rescue
{
    public enum MissionEventKind { Started, Shot, Injury, Evacuated, Finished }
    public enum MissionParticipant { None, Player, Hostage, Npc }

    public readonly struct MissionEntry
    {
        public readonly MissionEventKind Kind;
        public readonly float Seconds;
        public readonly ulong ShotId;
        public readonly MissionParticipant Source, Target;
        public readonly InjuryZone Zone;
        public readonly MissionState Outcome;
        public readonly int TargetId;

        public MissionEntry(MissionEventKind kind, float seconds, ulong shotId = 0,
            MissionParticipant source = MissionParticipant.None, MissionParticipant target = MissionParticipant.None,
            InjuryZone zone = InjuryZone.Automatic, MissionState outcome = MissionState.Running, int targetId = 0)
        {
            Kind = kind;
            Seconds = seconds;
            ShotId = shotId;
            Source = source;
            Target = target;
            Zone = zone;
            Outcome = outcome;
            TargetId = targetId;
        }
    }

    [System.Serializable]
    public sealed class MissionScoreRules
    {
        [Min(0)] public int evacuation = 600;
        [Min(0)] public int unharmedHostage = 300;
        [Min(0)] public int unharmedPlayer = 100;
        [Min(0)] public int downedTeammatePenalty = 150;
        [Min(0)] public int friendlyFirePenalty = 100;
    }

    public sealed class MissionReport
    {
        readonly List<MissionEntry> entries = new(256);
        public IReadOnlyList<MissionEntry> Entries { get; }
        public ScenarioLayout.Selection Layout { get; internal set; }
        public int Shots { get; private set; }
        public int Hits { get; private set; }
        public int PlayerInjuries { get; private set; }
        public int HostageInjuries { get; private set; }
        public int FriendlyFireHits { get; private set; }
        public int DownedPlayers { get; private set; }
        public int ActivePlayerCount { get; private set; } = 1;
        public bool HasNetworkSummary { get; private set; }
        public int Score { get; private set; }
        public MissionState Result { get; private set; }
        public float Duration { get; private set; }
        public float Accuracy => Shots == 0 ? 0f : (float)Hits / Shots;

        public MissionReport() => Entries = entries.AsReadOnly();

        internal void Start(Health player, Health hostage)
        {
            PlayerInjuries = player.InjuryCount;
            HostageInjuries = hostage.InjuryCount;
            FriendlyFireHits = 0;
            DownedPlayers = 0;
            ActivePlayerCount = 1;
            HasNetworkSummary = false;
            Result = MissionState.Running;
            entries.Add(new MissionEntry(MissionEventKind.Started, 0f));
        }

        internal void RecordShot(in ShotEvent shot, float time, MissionParticipant source)
        {
            if (source == MissionParticipant.Player) Shots++;
            entries.Add(new MissionEntry(MissionEventKind.Shot, time, shot.Id, source));
        }

        internal void RecordInjury(in DamageInfo damage, float time, MissionParticipant source, MissionParticipant target)
        {
            if (target == MissionParticipant.Player) PlayerInjuries++;
            if (target == MissionParticipant.Hostage) HostageInjuries++;
            if (source == MissionParticipant.Player && target == MissionParticipant.Player && damage.Shot.Source != damage.Target)
                FriendlyFireHits++;
            if (source == MissionParticipant.Player && target == MissionParticipant.Npc) Hits++;
            entries.Add(new MissionEntry(MissionEventKind.Injury, time, damage.Shot.Id, source, target,
                damage.Zone, targetId: damage.Target.GetInstanceID()));
        }

        internal void Evacuated(float time) => entries.Add(new MissionEntry(MissionEventKind.Evacuated, time));

        internal void Close(MissionState result, float time, MissionScoreRules rules)
        {
            Close(result, time, rules, downedPlayers: 0, activePlayerCount: 1);
        }

        internal void Close(MissionState result, float time, MissionScoreRules rules, int downedPlayers, int activePlayerCount)
        {
            Result = result;
            Duration = time;
            DownedPlayers = Mathf.Max(0, downedPlayers);
            ActivePlayerCount = Mathf.Max(1, activePlayerCount);
            Score = Points(rules).Total;
            entries.Add(new MissionEntry(MissionEventKind.Finished, time, outcome: result));
        }

        public readonly struct Breakdown
        {
            public readonly int Evacuation, Hostage, Team, Downed, Friendly;
            public int Total => Evacuation + Hostage + Team + Downed + Friendly;

            internal Breakdown(MissionReport report, MissionScoreRules rules)
            {
                Evacuation = rules.evacuation;
                Hostage = report.HostageInjuries == 0 ? rules.unharmedHostage : 0;
                Team = report.PlayerInjuries == 0 && report.DownedPlayers == 0 ? rules.unharmedPlayer : 0;
                int available = Evacuation + Hostage + Team;
                Downed = report.ActivePlayerCount > 1
                    ? -Mathf.Min(available, report.DownedPlayers * rules.downedTeammatePenalty) : 0;
                Friendly = -Mathf.Min(available + Downed, report.FriendlyFireHits * rules.friendlyFirePenalty);
            }
        }

        public Breakdown Points(MissionScoreRules rules) =>
            Result == MissionState.Success ? new Breakdown(this, rules) : default;

        public void ApplyNetworkSummary(
            MissionState result,
            float duration,
            int score,
            int shots,
            int hits,
            int playerInjuries,
            int hostageInjuries,
            int downedPlayers,
            int activePlayerCount,
            int friendlyFireHits = 0)
        {
            Result = result;
            Duration = duration;
            Score = score;
            Shots = shots;
            Hits = hits;
            PlayerInjuries = playerInjuries;
            HostageInjuries = hostageInjuries;
            DownedPlayers = Mathf.Max(0, downedPlayers);
            ActivePlayerCount = Mathf.Max(1, activePlayerCount);
            FriendlyFireHits = Mathf.Max(0, friendlyFireHits);
            HasNetworkSummary = true;
            entries.Add(new MissionEntry(MissionEventKind.Finished, duration, outcome: result));
        }
    }
}
