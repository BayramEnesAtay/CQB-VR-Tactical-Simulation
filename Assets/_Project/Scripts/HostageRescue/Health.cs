using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

namespace CQB.Rescue
{
    public enum InjuryZone { Automatic, LeftArm, RightArm, LeftLeg, RightLeg, Chest, Abdomen, Head }
    public enum VitalState { Stable, Critical, Deceased }

    [DisallowMultipleComponent]
    public sealed class Health : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(0.1f)] float criticalSeconds = 30f;
        [SerializeField, Range(0.1f, 1f)] float legMobility = 0.55f;
        [SerializeField, Range(0.1f, 1f)] float armMobility = 0.45f;
        [SerializeField, Range(0.1f, 0.5f)] float armBoundary = 0.28f;
        bool protectedFromDamage;
        int affected;
        float deadline;
        ContinuousMoveProvider move;
        NavMeshAgent agent;
        float baseSpeed;

        public VitalState State { get; private set; }
        public bool IsAlive => State != VitalState.Deceased;
        public int InjuryCount { get; private set; }
        public InjuryZone LastZone { get; private set; }
        public float LegSpeedMultiplier { get; private set; } = 1f;
        public bool BothLegsInjured => Injured(InjuryZone.LeftLeg) && Injured(InjuryZone.RightLeg);
        internal static event Action<DamageInfo> InjuryRecorded;
        public event Action<DamageInfo> Damaged;
        public event Action Depleted;

        void Awake()
        {
            move = GetComponentInChildren<ContinuousMoveProvider>(true);
            agent = GetComponent<NavMeshAgent>();
            baseSpeed = move ? move.moveSpeed : agent ? agent.speed : 0f;
        }

        public float ArmControl(bool left) => Injured(left ? InjuryZone.LeftArm : InjuryZone.RightArm) ? armMobility : 1f;
        public bool Injured(InjuryZone zone) => (affected & (1 << (int)zone)) != 0;

        public void Protect()
        {
            protectedFromDamage = true;
            CancelInvoke(nameof(Expire));
            if (IsAlive) State = VitalState.Stable;
        }

        void OnEnable()
        {
            if (State == VitalState.Critical) ScheduleExpiry();
        }

        void OnDisable() => CancelInvoke(nameof(Expire));

        void ScheduleExpiry()
        {
            CancelInvoke(nameof(Expire));
            Invoke(nameof(Expire), Mathf.Max(0f, deadline - Time.time));
        }

        void Expire()
        {
            if (State != VitalState.Critical || protectedFromDamage) return;
            State = VitalState.Deceased;
            Depleted?.Invoke();
        }

        public bool ApplyDamage(in DamageInfo damage)
        {
            if (!isActiveAndEnabled || !IsAlive || protectedFromDamage || damage.Target != transform ||
                damage.Shot.Scene != gameObject.scene || !float.IsFinite(damage.Position.sqrMagnitude)) return false;

            var zone = damage.Zone == InjuryZone.Automatic ? Classify(damage.Position) : damage.Zone;
            if (zone < InjuryZone.LeftArm || zone > InjuryZone.Head) return false;
            LastZone = zone;
            InjuryCount++;
            affected |= 1 << (int)zone;
            if (zone == InjuryZone.LeftLeg || zone == InjuryZone.RightLeg)
            {
                float factor = Injured(InjuryZone.LeftLeg) && Injured(InjuryZone.RightLeg) ? legMobility * legMobility : legMobility;
                LegSpeedMultiplier = factor;
                if (move) move.moveSpeed = baseSpeed * factor;
                if (agent) agent.speed = baseSpeed * factor;
            }

            bool terminal = zone == InjuryZone.Head;
            if (zone == InjuryZone.Chest || zone == InjuryZone.Abdomen)
            {
                terminal = State == VitalState.Critical;
                if (!terminal)
                {
                    State = VitalState.Critical;
                    deadline = Time.time + criticalSeconds;
                    ScheduleExpiry();
                }
            }
            if (terminal)
            {
                CancelInvoke(nameof(Expire));
                State = VitalState.Deceased;
            }
            var accepted = new DamageInfo(damage.Shot, transform, damage.Position, zone);
            InjuryRecorded?.Invoke(accepted);
            Damaged?.Invoke(accepted);
            if (terminal) Depleted?.Invoke();
            return true;
        }

        public bool ApplyReplicatedDamage(Vector3 point, InjuryZone zone, VitalState authoritativeState, int authoritativeInjuryCount)
        {
            if (zone < InjuryZone.LeftArm || zone > InjuryZone.Head) return false;
            if (authoritativeInjuryCount < 0) return false;
            if (authoritativeInjuryCount <= InjuryCount && State == authoritativeState) return false;

            if (!float.IsFinite(point.sqrMagnitude)) point = transform.position;
            LastZone = zone;
            InjuryCount = authoritativeInjuryCount;
            affected |= 1 << (int)zone;
            if (zone == InjuryZone.LeftLeg || zone == InjuryZone.RightLeg)
            {
                float factor = Injured(InjuryZone.LeftLeg) && Injured(InjuryZone.RightLeg) ? legMobility * legMobility : legMobility;
                LegSpeedMultiplier = factor;
                if (move) move.moveSpeed = baseSpeed * factor;
                if (agent) agent.speed = baseSpeed * factor;
            }

            CancelInvoke(nameof(Expire));
            bool becameDeceased = State != VitalState.Deceased && authoritativeState == VitalState.Deceased;
            State = authoritativeState;
            Damaged?.Invoke(new DamageInfo(default, transform, point, zone));
            if (becameDeceased) Depleted?.Invoke();
            return true;
        }

        // Approximate regions on the existing upright collider, including the tracked XR capsule.
        InjuryZone Classify(Vector3 point)
        {
            var body = GetComponent<Collider>();
            if (!body) return InjuryZone.Chest;
            var bounds = body.bounds;
            float height = Mathf.InverseLerp(bounds.min.y, bounds.max.y, point.y);
            float side = Vector3.Dot(point - bounds.center, transform.right);
            if (height < 0.46f) return side < 0 ? InjuryZone.LeftLeg : InjuryZone.RightLeg;
            if (height > 0.87f) return InjuryZone.Head;
            float radius = body is CapsuleCollider capsule ? capsule.radius :
                body is CharacterController player ? player.radius : Mathf.Min(bounds.extents.x, bounds.extents.z);
            if (Mathf.Abs(side) > radius * (1f - armBoundary)) return side < 0 ? InjuryZone.LeftArm : InjuryZone.RightArm;
            return height < 0.63f ? InjuryZone.Abdomen : InjuryZone.Chest;
        }
    }
}
