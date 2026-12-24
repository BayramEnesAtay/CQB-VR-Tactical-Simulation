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
        Health hostage;
        float started;
        float elapsed;
        public MissionState State { get; private set; }
        public float Elapsed => State == MissionState.Running ? Time.time - started : elapsed;
        public event Action<MissionState> Finished;

        void OnEnable()
        {
            hostage = zone.hostage.GetComponent<Health>();
            startButton.selectEntered.AddListener(OnStartSelected);
            player.Depleted += QueueResult;
            hostage.Depleted += QueueResult;
            zone.HostageRescued += QueueResult;
            pending = true;
        }

        void OnDisable()
        {
            startButton.selectEntered.RemoveListener(OnStartSelected);
            player.Depleted -= QueueResult;
            hostage.Depleted -= QueueResult;
            zone.HostageRescued -= QueueResult;
        }

        void OnStartSelected(UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs args) => Begin();

        public bool Begin()
        {
            if (State != MissionState.Ready || !player.IsAlive || !hostage.IsAlive ||
                zone.hostage.State == HostageState.Rescued) return false;
            started = Time.time;
            State = MissionState.Running;
            label.text = "GÖREV AKTİF";
            return true;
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
            Finished?.Invoke(result);
        }
    }
}
