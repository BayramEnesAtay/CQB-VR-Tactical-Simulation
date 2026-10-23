using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class VRCameraCollision : MonoBehaviour
{
    [Header("Kamera ve Çarpışma Ayarları")]
    public Transform cameraTransform;
    public float collisionRadius = 0.15f;
    public LayerMask collisionMask = ~0;

    [Header("Fiziksel Kafa Çarpışması Yönetimi")]
    [Tooltip("Oyuncu odasında adım atıp kafasını duvara soktuğunda gövdeyi yumuşakça geriye iter.")]
    public bool kafaCarpismasindaGeriIt = true;
    public float geriItmeHizi = 3f;

    private CharacterController controller;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        OptimizeCharacterController();
    }

    void Start()
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();

        OptimizeCharacterController();

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }
    }

    void OptimizeCharacterController()
    {
        if (controller == null) return;

        // VR için katı ve pürüzsüz duvar hissi veren, erken jitter'ı önleyen ayarlar
        controller.radius = 0.2f;
        controller.skinWidth = 0.02f;
        controller.minMoveDistance = 0f;
        controller.stepOffset = 0.35f;
        controller.slopeLimit = 45f;
    }

    void Update()
    {
        if (controller == null)
        {
            controller = GetComponent<CharacterController>();
            if (controller == null) return;
            OptimizeCharacterController();
        }

        if (cameraTransform == null)
        {
            if (Camera.main != null) cameraTransform = Camera.main.transform;
            else return;
        }

        // Kameranın kafa düzeyinde bir collider içine girip girmediğini kontrol et
        Collider[] hitColliders = Physics.OverlapSphere(
            cameraTransform.position,
            collisionRadius,
            collisionMask,
            QueryTriggerInteraction.Ignore
        );

        foreach (var col in hitColliders)
        {
            // Karakterin kendi collider'ı ise kontrol etme
            if (col == controller) continue;

            if (kafaCarpismasindaGeriIt)
            {
                // En yakın temas noktasını hesapla ve kamerayı duvardan dışarı doğru akıcı bir şekilde kaydır
                Vector3 closestPoint = col.ClosestPoint(cameraTransform.position);
                Vector3 pushDirection = cameraTransform.position - closestPoint;
                pushDirection.y = 0f; // Sadece yatay düzlemde kaydır

                if (pushDirection.sqrMagnitude > 0.0001f)
                {
                    pushDirection.Normalize();
                    // controller.Move ile fiziksel kayma uygula (kesinlikle SimpleMove(zero) veya ani teleport değil!)
                    controller.Move(pushDirection * geriItmeHizi * Time.deltaTime);
                }
            }
        }
    }

    void OnDrawGizmosSelected()
    {
        if (cameraTransform != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(cameraTransform.position, collisionRadius);
        }
    }
}
