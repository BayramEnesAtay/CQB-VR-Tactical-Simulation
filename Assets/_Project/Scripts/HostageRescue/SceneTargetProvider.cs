using UnityEngine;
using UnityEngine.SceneManagement;

namespace CQB.Rescue
{
    public sealed class SceneTargetProvider : MonoBehaviour
    {
        [SerializeField] private Transform targetRoot;
        [SerializeField] private Transform aimPoint;

        public void Configure(Transform root, Transform aim)
        {
            targetRoot = root;
            aimPoint = aim;
        }

        public bool TryGetTarget(Scene requestingScene, out Transform root, out Vector3 position)
        {
            root = null;
            position = default;
            if (!isActiveAndEnabled || !requestingScene.IsValid() || !requestingScene.isLoaded ||
                gameObject.scene != requestingScene || !targetRoot || !aimPoint ||
                !targetRoot.gameObject.activeInHierarchy || !aimPoint.gameObject.activeInHierarchy ||
                targetRoot.gameObject.scene != requestingScene || aimPoint.gameObject.scene != requestingScene ||
                !aimPoint.IsChildOf(targetRoot))
                return false;

            if (targetRoot.TryGetComponent<Health>(out var health) && !health.IsAlive) return false;

            root = targetRoot;
            position = aimPoint.position;
            return true;
        }
    }
}
