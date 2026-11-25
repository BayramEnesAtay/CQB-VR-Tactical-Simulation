using UnityEngine;

/// <summary>
/// VR oyuncusunun kafasının (kamera) duvar veya engellerin içine girmesini tespit eder
/// ve CharacterController aracılığıyla gövdeyi yatay düzlemde yumuşakça dışarı iter.
/// Hem ilkel collider'ları (Box, Sphere, Capsule, Convex Mesh) hem de Non-Convex MeshCollider'ları
/// sıfır GC allocation (NonAlloc) ile destekler.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class VRCameraCollision : MonoBehaviour
{
    private const int MaxOverlapColliders = 16;

    [Header("Kamera ve Çarpışma Ayarları")]
    public Transform cameraTransform;
    public float collisionRadius = 0.12f;
    public LayerMask collisionMask = ~0;

    [Header("Fiziksel Kafa Çarpışması Yönetimi")]
    [Tooltip("Oyuncu odasında adım atıp kafasını duvara soktuğunda gövdeyi yumuşakça geriye iter.")]
    public bool kafaCarpismasindaGeriIt = true;
    public float geriItmeHizi = 3f;

    private CharacterController _controller;
    private readonly Collider[] _hitBuffer = new Collider[MaxOverlapColliders];
    private Vector3 _lastValidHeadPos;
    private bool _hasValidHeadPos;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        OptimizeCharacterController();
    }

    private void Start()
    {
        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        if (cameraTransform != null)
        {
            _lastValidHeadPos = cameraTransform.position;
            _hasValidHeadPos = true;
        }
    }

    private void OptimizeCharacterController()
    {
        if (_controller == null) return;

        // VR için katı ve pürüzsüz duvar hissi veren, erken jitter'ı önleyen ayarlar
        _controller.radius = 0.2f;
        _controller.skinWidth = 0.02f;
        _controller.minMoveDistance = 0f;
        _controller.stepOffset = 0.1f;
        _controller.slopeLimit = 45f;
    }

    private void Update()
    {
        if (_controller == null || cameraTransform == null) return;

        // Capsule dimensions belong to the locomotion manipulator. A zero-height
        // startup pose is not a head collision and must not push the rig sideways.
        if (transform.InverseTransformPoint(cameraTransform.position).y < 0.2f)
            return;

        Vector3 headPos = cameraTransform.position;

        // Zero-GC fizik sorgusu: kafa düzeyinde çakışan collider'ları kontrol et
        int hitCount = Physics.OverlapSphereNonAlloc(
            headPos,
            collisionRadius,
            _hitBuffer,
            collisionMask,
            QueryTriggerInteraction.Ignore
        );

        Vector3 totalPushDirection = Vector3.zero;
        bool hasObstacleCollision = false;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = _hitBuffer[i];
            if (col == null || col == _controller || col.transform.IsChildOf(transform))
                continue;

            hasObstacleCollision = true;

            if (!kafaCarpismasindaGeriIt)
                continue;

            Vector3 pushDir = CalculatePushDirection(col, headPos);
            totalPushDirection += pushDir;
        }

        if (!hasObstacleCollision)
        {
            _lastValidHeadPos = headPos;
            _hasValidHeadPos = true;
            return;
        }

        if (kafaCarpismasindaGeriIt && totalPushDirection.sqrMagnitude > 0.0001f)
        {
            totalPushDirection.y = 0f;
            if (totalPushDirection.sqrMagnitude > 0.0001f)
            {
                totalPushDirection.Normalize();
                _controller.Move(totalPushDirection * (geriItmeHizi * Time.deltaTime));
            }
        }
    }

    /// <summary>
    /// Verilen collider tipine göre (Convex/Primitive veya Non-Convex MeshCollider)
    /// kafayı engelden uzaklaştıracak yatay itme yönünü hesaplar.
    /// </summary>
    private Vector3 CalculatePushDirection(Collider col, Vector3 headPos)
    {
        // Box, Sphere, Capsule veya Convex MeshCollider için doğrudan ClosestPoint kullan
        if (SupportsClosestPoint(col))
        {
            Vector3 closestPoint = col.ClosestPoint(headPos);
            Vector3 pushDir = headPos - closestPoint;
            pushDir.y = 0f;

            if (pushDir.sqrMagnitude > 0.0001f)
            {
                return pushDir.normalized;
            }
        }

        // Non-Convex MeshCollider (ör. Tirroom) veya kafa tamamen collider içindeyse:
        // Son geçerli temiz kafa konumundan şu anki konuma SphereCast atıp gerçek yüzey normalini bul
        if (_hasValidHeadPos)
        {
            Vector3 travel = headPos - _lastValidHeadPos;
            float distance = travel.magnitude;

            if (distance > 0.0001f)
            {
                Vector3 castDir = travel / distance;
                if (Physics.SphereCast(
                    _lastValidHeadPos,
                    collisionRadius * 0.5f,
                    castDir,
                    out RaycastHit hit,
                    distance + collisionRadius,
                    collisionMask,
                    QueryTriggerInteraction.Ignore))
                {
                    Vector3 normalPush = hit.normal;
                    normalPush.y = 0f;
                    if (normalPush.sqrMagnitude > 0.0001f)
                    {
                        return normalPush.normalized;
                    }
                }

                // SphereCast çarpmadıysa doğrudan son geçerli konuma geri it
                Vector3 fallbackPush = _lastValidHeadPos - headPos;
                fallbackPush.y = 0f;
                if (fallbackPush.sqrMagnitude > 0.0001f)
                {
                    return fallbackPush.normalized;
                }
            }
        }

        return Vector3.zero;
    }

    /// <summary>
    /// Unity'nin Collider.ClosestPoint metodunu hatasız destekleyen collider tiplerini doğrular.
    /// </summary>
    private static bool SupportsClosestPoint(Collider col)
    {
        if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider)
            return true;

        if (col is MeshCollider meshCol && meshCol.convex)
            return true;

        return false;
    }

    private void OnDrawGizmosSelected()
    {
        if (cameraTransform != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(cameraTransform.position, collisionRadius);
        }
    }
}
