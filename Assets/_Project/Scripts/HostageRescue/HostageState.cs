using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CQB.Rescue
{
    public enum HostageState
    {
        Waiting,
        Following,
        Rescued,
        Incapacitated
    }
}
