using System.Collections;
using UnityEngine;

namespace CQB.Rescue
{
    public sealed class HostagePoseController : MonoBehaviour
    {
        private const int PostureKneel = 0;
        private const int PostureStand = 1;
        private const int PostureFear = 2;
        private const int PostureDead = 3;

        private static readonly int PostureHash = Animator.StringToHash("Posture");
        private static readonly int DeathTypeHash = Animator.StringToHash("DeathType");
        private static readonly int KneelDownHash = Animator.StringToHash("KneelDown");
        private static readonly int FearReactionHash = Animator.StringToHash("FearReaction");
        private static readonly int KneelingHash = Animator.StringToHash("Kneeling");
        private static readonly int StandingUpHash = Animator.StringToHash("StandingUp");
        private static readonly int StandingHash = Animator.StringToHash("Standing");
        private static readonly int WalkingHash = Animator.StringToHash("Walking");
        private static readonly int DuckingHash = Animator.StringToHash("Ducking");
        private static readonly int CrouchedHash = Animator.StringToHash("Crouched");
        private static readonly int RecoveringHash = Animator.StringToHash("Recovering");
        private static readonly int DeathHash = Animator.StringToHash("Death");

        public Animator animator;
        public HostageDecision decision;
        public HostagePerception perception;

        [SerializeField, Min(0.1f)] private float fearHoldDuration = 3.4f;
        [SerializeField] private int postureLayerIndex = 0;

        private bool _hasBeenReleased;
        private float _panicUntil;
        private Coroutine _panicRoutine;
        private int _desiredPosture = PostureKneel;
        private int _appliedPosture = -1;
        private Mesh _transitionMesh;
        private SkinnedMeshRenderer _transitionSkin;
        private readonly System.Collections.Generic.List<Vector3> _transitionVertices = new();
        private Vector3 _modelRestPosition;
        private bool _correctingDeath;

        public int CurrentPosture => _desiredPosture;

        public void ApplyNetworkPosture(int posture)
        {
            if (posture == PostureStand || posture == PostureFear) _hasBeenReleased = true;
            ApplyPosture(posture);
        }

        public bool CanMove
        {
            get
            {
                if (animator == null || _desiredPosture != PostureStand)
                    return false;

                int currentHash = animator.GetCurrentAnimatorStateInfo(postureLayerIndex).shortNameHash;
                if (IsLowPosture(currentHash) || !IsUpright(currentHash))
                    return false;

                if (animator.IsInTransition(postureLayerIndex))
                {
                    int nextHash = animator.GetNextAnimatorStateInfo(postureLayerIndex).shortNameHash;
                    if (IsLowPosture(nextHash) || !IsUpright(nextHash))
                        return false;
                }

                return true;
            }
        }

        private void Awake()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            DeathGrounding.Attach(animator);
            if (animator != null)
            {
                _modelRestPosition = animator.transform.localPosition;
                _transitionSkin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            }

            if (decision == null)
                decision = GetComponent<HostageDecision>();
            if (perception == null)
                perception = GetComponent<HostagePerception>();
        }

        private void OnEnable()
        {
            if (perception != null) perception.Threat += ReactToThreat;
            if (decision != null) decision.Changed += OnDecision;
            if (decision != null) OnDecision(decision.State);
        }

        private void OnDisable()
        {
            if (animator && animator.transform != transform) animator.transform.localPosition = _modelRestPosition;
            ResetDeathOffset();
            if (perception != null) perception.Threat -= ReactToThreat;
            if (decision != null) decision.Changed -= OnDecision;
            if (_panicRoutine != null) StopCoroutine(_panicRoutine);
            _panicRoutine = null;
            _panicUntil = 0f;
        }

        private void OnDestroy()
        {
            if (_transitionMesh) Destroy(_transitionMesh);
        }

        private Transform leftFoot, rightFoot;
        [SerializeField, Min(0f)] private float soleClearance = 0.045f;
        [SerializeField, Min(0f)] private float maximumGroundCorrection = 0.6f;

        private void AlignFeet()
        {
            if (!animator || !animator.isHuman || !animator.isInitialized || animator.transform == transform) return;
            if (!leftFoot || !rightFoot)
            {
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                if (!leftFoot || !rightFoot) return;
            }
            // Correct the visual only. NavMesh, hit capsule and replicated position share the root.
            var model = animator.transform;
            model.localPosition = _modelRestPosition;
            float lowest = Mathf.Min(leftFoot.position.y, rightFoot.position.y);
            float lift = Mathf.Clamp(transform.position.y + soleClearance - lowest, 0f, maximumGroundCorrection);
            if (lift > 0f) model.position += Vector3.up * lift;
        }

        private void ResetDeathOffset()
        {
            if (_correctingDeath && animator) animator.transform.localPosition = _modelRestPosition;
            _correctingDeath = false;
        }

        private void LateUpdate()
        {
            if (!animator || !_transitionSkin || !animator.isInitialized ||
                !animator.IsInTransition(postureLayerIndex) ||
                animator.GetNextAnimatorStateInfo(postureLayerIndex).shortNameHash != DeathHash)
            {
                ResetDeathOffset();
                if (decision && decision.State != HostageState.Incapacitated) AlignFeet();
                return;
            }

            // Only the brief blend from a low posture can put the mesh below the floor.
            // The death clips themselves are grounded, so no sampling is needed afterwards.
            if (!_transitionMesh) _transitionMesh = new Mesh();
            animator.transform.localPosition = _modelRestPosition;
            _transitionSkin.BakeMesh(_transitionMesh);
            _transitionMesh.GetVertices(_transitionVertices);
            var toWorld = _transitionSkin.localToWorldMatrix;
            float lowest = float.PositiveInfinity;
            foreach (var vertex in _transitionVertices)
                lowest = Mathf.Min(lowest, toWorld.MultiplyPoint3x4(vertex).y);
            float lift = Mathf.Max(0f, transform.position.y - lowest);
            animator.transform.position += Vector3.up * lift;
            _correctingDeath = true;
        }

        private void OnDecision(HostageState state)
        {
            if (state == HostageState.Incapacitated)
            {
                if (animator && animator.transform != transform) animator.transform.localPosition = _modelRestPosition;
                if (_panicRoutine != null) StopCoroutine(_panicRoutine);
                _panicRoutine = null;
                _panicUntil = 0f;
                ApplyDeathVariantFromHealth();
                ApplyPosture(PostureDead);
                return;
            }
            if (state == HostageState.Following || state == HostageState.Rescued)
                _hasBeenReleased = true;
            if (state == HostageState.Rescued)
            {
                if (_panicRoutine != null) StopCoroutine(_panicRoutine);
                _panicRoutine = null;
                _panicUntil = 0f;
            }
            ApplyPosture(_panicUntil > Time.time ? PostureFear : _hasBeenReleased ? PostureStand : PostureKneel);
        }

        private IEnumerator HoldFear()
        {
            while (_panicUntil > Time.time)
                yield return new WaitForSeconds(_panicUntil - Time.time);
            _panicRoutine = null;
            _panicUntil = 0f;
            ApplyPosture(_hasBeenReleased ? PostureStand : PostureKneel);
        }

        public void ReactToThreat()
        {
            if (IsTerminal() || !_hasBeenReleased || !isActiveAndEnabled)
                return;

            _panicUntil = Time.time + fearHoldDuration;
            ApplyPosture(PostureFear);
            if (_panicRoutine == null) _panicRoutine = StartCoroutine(HoldFear());
        }

        private bool IsTerminal() => decision != null &&
            (decision.State == HostageState.Rescued || decision.State == HostageState.Incapacitated);

        private void ApplyPosture(int posture)
        {
            _desiredPosture = posture;
            if (animator == null || _appliedPosture == posture)
                return;

            _appliedPosture = posture;
            animator.SetInteger(PostureHash, posture);
        }

        private static bool IsUpright(int hash) =>
            hash == StandingHash || hash == WalkingHash;

        private void ApplyDeathVariantFromHealth()
        {
            if (animator == null || !animator.isInitialized) return;
            Health health = GetComponent<Health>();
            byte variant = health != null
                ? health.DeathVariant
                : (byte)0;
            var parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == DeathTypeHash)
                {
                    animator.SetFloat(DeathTypeHash, variant);
                    return;
                }
            }
        }

        private static bool IsLowPosture(int hash) =>
            hash == KneelDownHash || hash == FearReactionHash || hash == KneelingHash ||
            hash == StandingUpHash ||
            hash == DuckingHash ||
            hash == CrouchedHash ||
            hash == RecoveringHash ||
            hash == DeathHash;
    }
}
