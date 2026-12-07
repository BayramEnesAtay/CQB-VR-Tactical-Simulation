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
    private readonly RaycastHit[] _stepHits = new RaycastHit[MaxOverlapColliders];
    private Vector3 _lastValidHeadPos;
    private bool _hasValidHeadPos;
    private Vector3 _lastTrackedHeadLocal;
    private bool _hasTrackedHeadLocal;

    private void OnEnable()
    {
        _hasTrackedHeadLocal = false;
    }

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
        if (_controller == null || !_controller.enabled || cameraTransform == null) return;

        // Capsule dimensions belong to the locomotion manipulator. A zero-height
        // startup pose is not a head collision and must not push the rig sideways.
        Vector3 trackedHeadLocal = transform.InverseTransformPoint(cameraTransform.position);
        if (!float.IsFinite(trackedHeadLocal.x) || !float.IsFinite(trackedHeadLocal.y)
            || !float.IsFinite(trackedHeadLocal.z) || trackedHeadLocal.y < 0.2f)
        {
            _hasTrackedHeadLocal = false;
            return;
        }

        ConstrainTrackedStep(trackedHeadLocal);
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

    private void ConstrainTrackedStep(Vector3 trackedHeadLocal)
    {
        Vector3 previous = _lastTrackedHeadLocal;
        _lastTrackedHeadLocal = trackedHeadLocal;
        if (!_hasTrackedHeadLocal)
        {
            _hasTrackedHeadLocal = true;
            return;
        }

        // Root locomotion already goes through CharacterController.Move. Only
        // sweep the change in the head's position relative to the XR origin.
        Vector3 localStep = trackedHeadLocal - previous;
        localStep.y = 0f;
        Vector3 step = transform.TransformVector(localStep);
        float distance = step.magnitude;
        if (distance < 0.001f || !kafaCarpismasindaGeriIt)
            return;

        Vector3 center = _controller.center;
        center.x = previous.x;
        center.z = previous.z;
        Vector3 start = transform.TransformPoint(center);
        // The controller can rest with its outer skin intersecting mesh floors.
        // Sweep inside that skin so a floor contact does not cancel horizontal travel.
        float radius = Mathf.Max(0.001f, _controller.radius - _controller.skinWidth);
        float segment = Mathf.Max(0f, _controller.height * 0.5f - _controller.radius);
        Vector3 axis = transform.up * segment;
        Vector3 direction = step / distance;
        float allowed = distance;
        int count = Physics.CapsuleCastNonAlloc(start - axis, start + axis, radius,
            direction, _stepHits, distance, collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _stepHits[i];
            if (hit.collider == null || hit.collider == _controller || hit.transform.IsChildOf(transform))
                continue;
            allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - _controller.skinWidth));
        }

        // Offset only the obstructed part of the physical step. The XR
        // tracking pose stays intact and the capsule remains under the head.
        if (allowed < distance)
            transform.position -= direction * (distance - allowed);
        center.x = trackedHeadLocal.x;
        center.z = trackedHeadLocal.z;
        _controller.center = center;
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
