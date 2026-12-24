using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CQB.Rescue
{
    public enum MissionState { Ready, Running, Success, PlayerLost, HostageLost }

    public sealed class MissionController : MonoBehaviour
    {
        public Health player;
        public RescueZone zone;
        public XRSimpleInteractable startButton;
        public TextMesh label;
        public MissionScoreRules scoring = new();
        public MissionReport Report { get; } = new();
        Health hostage;
        readonly System.Collections.Generic.HashSet<ulong> playerShots = new(256);

        float started;
        float elapsed;
        public MissionState State { get; private set; }
        public float Elapsed => State == MissionState.Running ? Time.time - started : elapsed;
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
            if (State != MissionState.Ready || !player.IsAlive || !hostage.IsAlive ||
                zone.hostage.State == HostageState.Rescued) return false;
            Report.Start(player, hostage);
            started = Time.time;
            State = MissionState.Running;
            label.text = "GÖREV AKTİF";
            return true;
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
