using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CQB.Rescue
{
    public enum MissionState { Ready, Running, Success, PlayerLost, HostageLost }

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
        readonly System.Collections.Generic.HashSet<ulong> playerShots = new(256);

        float started;
        float elapsed;
        public MissionState State { get; private set; }
        public float Elapsed => State == MissionState.Running ? Time.time - started : elapsed;
        public event Action Started;
        public event Action<MissionState> Finished;

        void Awake() => gameObject.AddComponent<MissionReportPanel>();

        void OnEnable()
        {
            hostage = zone.hostage.GetComponent<Health>();
            startButton.selectEntered.AddListener(OnStartSelected);
            player.Depleted += QueueResult;
            hostage.Depleted += QueueResult;
            zone.HostageRescued += OnEvacuation;
            WeaponProjectileFlight.GameplayShotLaunched += OnShot;
            Health.InjuryRecorded += OnInjury;
            pending = true;
        }

        void OnDisable()
        {
            startButton.selectEntered.RemoveListener(OnStartSelected);
            player.Depleted -= QueueResult;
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
            if (State != MissionState.Ready || !player || !player.IsAlive || !hostage || !hostage.IsAlive ||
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
                    if (State == MissionState.Ready && player && hostage)
                        Report.Start(player, hostage);
                    elapsed = syncedDuration;
                    State = state;
                    if (label)
                    {
                        label.text = state == MissionState.Success ? "TAHLİYE BAŞARILI" :
                            state == MissionState.PlayerLost ? "OYUNCU KAYBEDİLDİ" : "REHİNE KAYBEDİLDİ";
                    }
                    Report.Close(state, elapsed, scoring);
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
            bool own = shot.Source == player.transform;
            if (own && !playerShots.Add(shot.Id)) return;
            Report.RecordShot(shot, Elapsed, own ? MissionParticipant.Player : MissionParticipant.Npc);
        }

        void OnInjury(DamageInfo damage)
        {
            if (State != MissionState.Running || damage.Shot.Scene != gameObject.scene) return;
            var receiver = damage.Target == player.transform ? MissionParticipant.Player :
                damage.Target == hostage.transform ? MissionParticipant.Hostage : MissionParticipant.Npc;
            var source = !damage.Shot.Source ? MissionParticipant.None :
                damage.Shot.Source == player.transform ? MissionParticipant.Player : MissionParticipant.Npc;
            if (source == MissionParticipant.Player && !playerShots.Remove(damage.Shot.Id))
                source = MissionParticipant.None;
            Report.RecordInjury(damage, Elapsed, source, receiver);
        }

        bool pending;
        void QueueResult() => pending = true;

        void LateUpdate()
        {
            if (SuppressLocalCompletion) return;
            if (!pending) return;
            pending = false;
            if (State != MissionState.Running) return;
            MissionState result;
            if (!player.IsAlive) result = MissionState.PlayerLost;
            else if (!hostage.IsAlive) result = MissionState.HostageLost;
            else if (zone.hostage.State == HostageState.Rescued) result = MissionState.Success;
            else return;
            elapsed = Elapsed;
            State = result;
            label.text = result == MissionState.Success ? "TAHLİYE BAŞARILI" :
                result == MissionState.PlayerLost ? "OYUNCU KAYBEDİLDİ" : "REHİNE KAYBEDİLDİ";
            Report.Close(result, elapsed, scoring);
            Finished?.Invoke(result);
        }
    }
}
