using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue
{
    public readonly struct TargetCandidate
    {
        public readonly Transform Root;
        public readonly Vector3 Position;

        public TargetCandidate(Transform root, Vector3 position)
        {
            Root = root;
            Position = position;
        }
    }

    public sealed class SceneTargetProvider : MonoBehaviour
    {
        struct ExtraTarget
        {
            public Transform Root;
            public Transform AimPoint;
        }

        [SerializeField] private Transform targetRoot;
        [SerializeField] private Transform aimPoint;
        private readonly List<ExtraTarget> extraTargets = new(4);

        public void Configure(Transform root, Transform aim)
        {
            targetRoot = root;
            aimPoint = aim;
        }

        public void RegisterExtraTarget(Transform root, Transform aim)
        {
            if (!root || !aim) return;
            for (int i = 0; i < extraTargets.Count; i++)
            {
                if (extraTargets[i].Root == root)
                {
                    extraTargets[i] = new ExtraTarget { Root = root, AimPoint = aim };
                    return;
                }
            }
            extraTargets.Add(new ExtraTarget { Root = root, AimPoint = aim });
        }

        public void UnregisterExtraTarget(Transform root)
        {
            if (!root) return;
            for (int i = extraTargets.Count - 1; i >= 0; i--)
            {
                if (extraTargets[i].Root == root || extraTargets[i].Root == null)
                {
                    extraTargets.RemoveAt(i);
                }
            }
        }

        public void ClearExtraTargets()
        {
            extraTargets.Clear();
        }

        public bool TryGetTarget(Scene requestingScene, out Transform root, out Vector3 position)
        {
            root = null;
            position = default;
            if (!isActiveAndEnabled || !IsValidCandidate(requestingScene, targetRoot, aimPoint))
                return false;

            root = targetRoot;
            position = aimPoint.position;
            return true;
        }

        public int GetActiveTargets(Scene requestingScene, List<TargetCandidate> buffer)
        {
            if (buffer == null) return 0;
            buffer.Clear();
            if (!isActiveAndEnabled || !requestingScene.IsValid() || !requestingScene.isLoaded ||
                gameObject.scene != requestingScene)
                return 0;

            if (IsValidCandidate(requestingScene, targetRoot, aimPoint))
            {
                buffer.Add(new TargetCandidate(targetRoot, aimPoint.position));
            }

            for (int i = extraTargets.Count - 1; i >= 0; i--)
            {
                ExtraTarget entry = extraTargets[i];
                if (!entry.Root || !entry.AimPoint)
                {
                    extraTargets.RemoveAt(i);
                    continue;
                }

                if (entry.Root == targetRoot) continue;
                if (IsValidCandidate(requestingScene, entry.Root, entry.AimPoint))
                {
                    buffer.Add(new TargetCandidate(entry.Root, entry.AimPoint.position));
                }
            }

            return buffer.Count;
        }

        bool IsValidCandidate(Scene requestingScene, Transform root, Transform aim)
        {
            if (!requestingScene.IsValid() || !requestingScene.isLoaded ||
                gameObject.scene != requestingScene || !root || !aim ||
                !root.gameObject.activeInHierarchy || !aim.gameObject.activeInHierarchy ||
                root.gameObject.scene != requestingScene || aim.gameObject.scene != requestingScene ||
                !aim.IsChildOf(root))
                return false;

            if (root.TryGetComponent<Health>(out var health) && !health.IsAlive) return false;
            return true;
        }
    }
}
