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
        public HostagePerception perception;

        private HostageState state = HostageState.Waiting;

        public HostageState State => state;

        public event Action<HostageState> Changed;

        private void Awake()
        {
            if (perception == null)
                perception = GetComponent<HostagePerception>();
        }

        private void OnEnable()
        {
            if (perception != null)
                perception.Command += HandleCommand;
        }

        private void OnDisable()
        {
            if (perception != null)
                perception.Command -= HandleCommand;
        }

        public void ToggleFollow()
        {
            if (state == HostageState.Rescued)
                return;

            SetState(state == HostageState.Following ? HostageState.Waiting : HostageState.Following);
        }

        public bool TryRescue()
        {
            if (state != HostageState.Following)
                return false;

            SetState(HostageState.Rescued);
            return true;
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
