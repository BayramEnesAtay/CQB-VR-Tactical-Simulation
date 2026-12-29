using System.Collections.Generic;
using UnityEngine;

namespace CQB.Rescue
{
    [DefaultExecutionOrder(1000)]
    public sealed class DeathGrounding : MonoBehaviour
    {
        static readonly int Death = Animator.StringToHash("Death");
        static readonly int Defeated = Animator.StringToHash("Defeated");
        [SerializeField] float maxCorrection = 0.35f;
        [SerializeField] float settleSeconds = 0.22f;
        Animator model;
        Transform hips;
        float correction;
        float elapsed;
        bool measured;
        Vector3 lastPose;

        public static void Attach(Animator animator)
        {
            if (!animator || animator.TryGetComponent<DeathGrounding>(out _)) return;
            animator.gameObject.AddComponent<DeathGrounding>().model = animator;
        }

        void LateUpdate()
        {
            if (!model || !model.isInitialized || !model.isHuman) return;
            var state = model.GetCurrentAnimatorStateInfo(0);
            if ((state.shortNameHash != Death && state.shortNameHash != Defeated) || state.normalizedTime < 0.97f)
            {
                measured = false;
                lastPose = Vector3.positiveInfinity;
                return;
            }
            if (!measured)
            {
                elapsed = 0;
                lastPose = Vector3.positiveInfinity;
                hips = model.GetBoneTransform(HumanBodyBones.Hips);
                correction = Mathf.Clamp(MeasureOffset(model), -maxCorrection, maxCorrection);
                measured = true;
            }
            // Animator rewrites the hips each frame unless the final pose is culled or frozen.
            if (!hips || hips.localPosition.Equals(lastPose)) return;
            elapsed += Time.deltaTime;
            hips.position += Vector3.up * correction * Mathf.SmoothStep(0, 1, elapsed / settleSeconds);
            lastPose = hips.localPosition;
        }

        public static float MeasureOffset(Animator animator)
        {
            var pelvis = animator.GetBoneTransform(HumanBodyBones.Hips);
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!pelvis || !chest) return 0;
            var vertices = new List<Vector3>();
            var mesh = new Mesh();
            float bottom = float.PositiveInfinity;
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || !skin.sharedMesh) continue;
                skin.BakeMesh(mesh);
                mesh.GetVertices(vertices);
                var matrix = skin.transform.localToWorldMatrix;
                foreach (var vertex in vertices)
                {
                    var point = matrix.MultiplyPoint3x4(vertex);
                    if (point.y >= bottom) continue;
                    var delta = point - pelvis.position;
                    var axis = chest.position - pelvis.position;
                    var radial = delta - Vector3.Project(delta, Vector3.up);
                    axis.y = 0;
                    var distance = radial - axis * Mathf.Clamp01(Vector3.Dot(radial, axis) / Mathf.Max(axis.sqrMagnitude, 0.0001f));
                    if (distance.sqrMagnitude < 0.0225f) bottom = point.y;
                }
            }
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
            if (float.IsInfinity(bottom)) return 0;
            float floor = animator.transform.position.y;
            var origin = (pelvis.position + chest.position) * 0.5f;
            origin.y = floor + 0.45f;
            float closest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < 0.7f || hit.distance >= closest || hit.transform.IsChildOf(animator.transform) || animator.transform.IsChildOf(hit.transform)) continue;
                floor = hit.point.y;
                closest = hit.distance;
            }
            return floor - bottom;
        }
    }
}
