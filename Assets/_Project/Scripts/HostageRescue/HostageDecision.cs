using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CQB.Rescue
{
    public sealed class HostageDecision : MonoBehaviour
    {
        public static Func<HostageDecision, bool> CommandInterceptor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            CommandInterceptor = null;
        }

        public HostagePerception perception;

        private HostageState state = HostageState.Waiting;
        private Health health;

        public HostageState State => state;

        public event Action<HostageState> Changed;

        private void Awake()
        {
            if (perception == null)
                perception = GetComponent<HostagePerception>();
            health = GetComponent<Health>();
        }

        private void OnEnable()
        {
            if (perception != null)
                perception.Command += HandleCommand;
            if (health)
            {
                health.Depleted += OnHealthDepleted;
                if (!health.IsAlive) OnHealthDepleted();
            }
        }

        private void OnDisable()
        {
            if (perception != null)
                perception.Command -= HandleCommand;
            if (health) health.Depleted -= OnHealthDepleted;
        }

        public void ToggleFollow()
        {
            if (CommandInterceptor != null && CommandInterceptor(this))
                return;

            ToggleFollowAuthoritative();
        }

        public void ToggleFollowAuthoritative()
        {
            if (state == HostageState.Rescued || state == HostageState.Incapacitated)
                return;

            SetState(state == HostageState.Following ? HostageState.Waiting : HostageState.Following);
        }

        public void ApplyNetworkState(HostageState nextState)
        {
            SetState(nextState);
        }

        public bool TryRescue()
        {
            if (state != HostageState.Following || (health && !health.IsAlive))
                return false;

            if (health) health.Protect();
            SetState(HostageState.Rescued);
            return true;
        }

        private void OnHealthDepleted()
        {
            if (state != HostageState.Rescued) SetState(HostageState.Incapacitated);
        }

        private void HandleCommand()
        {
            ToggleFollow();
        }

        private void SetState(HostageState nextState)
        {
            if (state == nextState)
                return;

            state = nextState;
            Changed?.Invoke(state);
        }
    }
}
