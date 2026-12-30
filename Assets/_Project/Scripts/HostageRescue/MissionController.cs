using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CQB.Rescue
{
    public enum MissionState { Ready, Running, Success, PlayerLost, HostageLost, Abandoned }

    public sealed class MissionController : MonoBehaviour
    {
        public static Func<MissionController, bool> BeginInterceptor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            BeginInterceptor = null;
        }

        public Health player;
        public RescueZone zone;
        public XRSimpleInteractable startButton;
        public TextMesh label;
        public MissionScoreRules scoring = new();
        public MissionReport Report { get; } = new();
        public bool SuppressLocalCompletion { get; set; }
        Health hostage;
        readonly HashSet<ulong> playerShots = new(256);
        readonly List<Health> teamPlayers = new(4);
        public IReadOnlyList<Health> TeamPlayers => teamPlayers;

        float started;
        float elapsed;
        public MissionState State { get; private set; }
        public float Elapsed => State == MissionState.Running ? Time.time - started : elapsed;
        public event Action Started;
        public event Action<MissionState> Finished;

        public void RegisterTeamPlayer(Health health)
        {
            if (!health || health == player || teamPlayers.Contains(health)) return;
            teamPlayers.Add(health);
            if (isActiveAndEnabled) health.Depleted += QueueResult;
        }

        public void UnregisterTeamPlayer(Health health)
        {
            if (!health) return;
            if (teamPlayers.Remove(health))
            {
                health.Depleted -= QueueResult;
                if (State == MissionState.Running) QueueResult();
            }
        }

        public bool IsTeamPlayer(Transform target)
        {
            if (!target) return false;
            if (player && target == player.transform) return true;
            for (int i = 0; i < teamPlayers.Count; i++)
            {
                if (teamPlayers[i] && target == teamPlayers[i].transform) return true;
            }
            return false;
        }

        void CountTeamPlayers(out int activeCount, out int aliveCount, out int downedCount)
        {
            activeCount = 0;
            aliveCount = 0;
            downedCount = 0;

            if (player)
            {
                activeCount++;
                if (player.IsAlive) aliveCount++;
                else downedCount++;
            }

            for (int i = teamPlayers.Count - 1; i >= 0; i--)
            {
                Health h = teamPlayers[i];
                if (!h)
                {
                    teamPlayers.RemoveAt(i);
                    continue;
                }
                if (h == player) continue;
                activeCount++;
                if (h.IsAlive) aliveCount++;
                else downedCount++;
            }
        }

        void Awake()
        {
            gameObject.AddComponent<MissionReportPanel>();
            if (zone) zone.mission = this;
            gameObject.AddComponent<CourtyardBarrier>();
        }

        void OnEnable()
        {
            hostage = zone.hostage.GetComponent<Health>();
            startButton.selectEntered.AddListener(OnStartSelected);
            player.Depleted += QueueResult;
            for (int i = 0; i < teamPlayers.Count; i++)
            {
                if (teamPlayers[i])
                {
                    teamPlayers[i].Depleted -= QueueResult;
                    teamPlayers[i].Depleted += QueueResult;
                }
            }
            hostage.Depleted += QueueResult;
            zone.HostageRescued += OnEvacuation;
            WeaponProjectileFlight.GameplayShotLaunched += OnShot;
            Health.InjuryRecorded += OnInjury;
            pending = true;
        }

        void OnDisable()
        {
            if (evacuationHint) Destroy(evacuationHint.gameObject);
            startButton.selectEntered.RemoveListener(OnStartSelected);
            player.Depleted -= QueueResult;
            for (int i = 0; i < teamPlayers.Count; i++)
            {
                if (teamPlayers[i]) teamPlayers[i].Depleted -= QueueResult;
            }
            hostage.Depleted -= QueueResult;
            zone.HostageRescued -= OnEvacuation;
            WeaponProjectileFlight.GameplayShotLaunched -= OnShot;
            Health.InjuryRecorded -= OnInjury;
        }

        void OnStartSelected(UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs args) => Begin();

        public bool Begin()
        {
            if (BeginInterceptor != null && BeginInterceptor(this)) return true;
            return BeginAuthoritative();
        }

        public bool BeginAuthoritative()
        {
            if (hostage == null && zone != null && zone.hostage != null)
                hostage = zone.hostage.GetComponent<Health>();
            CountTeamPlayers(out _, out int alivePlayers, out _);
            if (State != MissionState.Ready || !player || alivePlayers == 0 || !hostage || !hostage.IsAlive ||
                zone.hostage.State == HostageState.Rescued) return false;
            Report.Start(player, hostage);
            started = Time.time;
            State = MissionState.Running;
            if (label) label.text = "GÖREV AKTİF";
            Started?.Invoke();
            return true;
        }

        public void ApplyNetworkMissionState(MissionState state, float syncedDuration)
        {
            if (hostage == null && zone != null && zone.hostage != null)
                hostage = zone.hostage.GetComponent<Health>();

            if (state == MissionState.Running)
            {
                if (State != MissionState.Running)
                {
                    if (player && hostage) Report.Start(player, hostage);
                    started = Time.time - syncedDuration;
                    State = MissionState.Running;
                    if (label) label.text = "GÖREV AKTİF";
                    Started?.Invoke();
                }
            }
            else if (state > MissionState.Running)
            {
                if (State != state)
                {
                    if (State == MissionState.Ready && !Report.HasNetworkSummary && player && hostage)
                        Report.Start(player, hostage);
                    elapsed = syncedDuration;
                    State = state;
                    if (!Report.HasNetworkSummary)
                    {
                        CountTeamPlayers(out int activeCount, out _, out int downedCount);
                        Report.Close(state, elapsed, scoring, downedCount, activeCount);
                    }
                    if (label)
                    {
                        label.text = state == MissionState.Abandoned ? "GÖREV YARIDA BIRAKILDI" :
                            state == MissionState.Success ? "TAHLİYE BAŞARILI" :
                            state == MissionState.PlayerLost
                                ? (Report.ActivePlayerCount > 1 ? "TÜM TAKIM KAYBEDİLDİ" : "OYUNCU KAYBEDİLDİ")
                                : "REHİNE KAYBEDİLDİ";
                    }
                    Finished?.Invoke(state);
                }
            }
            else if (State != MissionState.Ready)
            {
                elapsed = 0f;
                State = MissionState.Ready;
                if (label) label.text = "GÖREVE BAŞLA";
            }
        }

        void OnEvacuation()
        {
            if (State != MissionState.Running) return;
            Report.Evacuated(Elapsed);
            QueueResult();
        }

        void OnShot(ShotEvent shot)
        {
            if (State != MissionState.Running || shot.Scene != gameObject.scene) return;
            bool own = IsTeamPlayer(shot.Source);
            if (own && !playerShots.Add(shot.Id)) return;
            Report.RecordShot(shot, Elapsed, own ? MissionParticipant.Player : MissionParticipant.Npc);
        }

        void OnInjury(DamageInfo damage)
        {
            if (State != MissionState.Running || damage.Shot.Scene != gameObject.scene) return;
            var receiver = IsTeamPlayer(damage.Target) ? MissionParticipant.Player :
                damage.Target == hostage.transform ? MissionParticipant.Hostage : MissionParticipant.Npc;
            var source = !damage.Shot.Source ? MissionParticipant.None :
                IsTeamPlayer(damage.Shot.Source) ? MissionParticipant.Player : MissionParticipant.Npc;
            if (source == MissionParticipant.Player && !playerShots.Remove(damage.Shot.Id))
                source = MissionParticipant.None;
            Report.RecordInjury(damage, Elapsed, source, receiver);
        }

        bool pending;
        void QueueResult() => pending = true;

        public void Abandon()
        {
            if (State != MissionState.Running || SuppressLocalCompletion) return;
            ApplyNetworkMissionState(MissionState.Abandoned, Elapsed);
        }

        TextMesh evacuationHint;

        void UpdateEvacuationHint()
        {
            bool waiting = State == MissionState.Running && player && player.IsAlive &&
                zone && zone.hostage && zone.hostage.State != HostageState.Rescued &&
                zone.ContainsPlayer(player.transform.position) && !TrainingMenu.Paused;
            if (!waiting)
            {
                if (evacuationHint) evacuationHint.gameObject.SetActive(false);
                return;
            }

            if (!evacuationHint)
            {
                var eye = player.GetComponentInChildren<Camera>();
                if (!eye) return;
                evacuationHint = new GameObject("Evacuation hint").AddComponent<TextMesh>();
                evacuationHint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                evacuationHint.GetComponent<MeshRenderer>().sharedMaterial = evacuationHint.font.material;
                evacuationHint.transform.SetParent(eye.transform, false);
                evacuationHint.transform.localPosition = new Vector3(0, -0.28f, 1f);
                evacuationHint.anchor = TextAnchor.MiddleCenter;
                evacuationHint.fontSize = 52;
                evacuationHint.characterSize = 0.004f;
                evacuationHint.text = "Rehine tahliye alan\u0131na ula\u015fmad\u0131.";
            }
            evacuationHint.gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            UpdateEvacuationHint();
            if (Time.timeScale == 0f) return;
            if (SuppressLocalCompletion) return;
            if (!pending) return;
            pending = false;
            if (State != MissionState.Running) return;
            CountTeamPlayers(out int activeCount, out int aliveCount, out int downedCount);
            MissionState result;
            if (aliveCount == 0) result = MissionState.PlayerLost;
            else if (!hostage.IsAlive) result = MissionState.HostageLost;
            else if (zone.hostage.State == HostageState.Rescued) result = MissionState.Success;
            else return;
            elapsed = Elapsed;
            State = result;
            if (label)
            {
                label.text = result == MissionState.Success ? "TAHLİYE BAŞARILI" :
                    result == MissionState.PlayerLost
                        ? (activeCount > 1 ? "TÜM TAKIM KAYBEDİLDİ" : "OYUNCU KAYBEDİLDİ")
                        : "REHİNE KAYBEDİLDİ";
            }
            Report.Close(result, elapsed, scoring, downedCount, activeCount);
            Finished?.Invoke(result);
        }
    }
}
