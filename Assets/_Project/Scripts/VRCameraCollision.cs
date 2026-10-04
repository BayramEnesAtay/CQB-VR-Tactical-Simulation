using UnityEngine;

public class VRCameraCollision : MonoBehaviour
{
    public Transform cameraTransform;
    public float collisionRadius = 0.2f;
    public LayerMask collisionMask;

    private CharacterController controller;

    void Start()
    {
        // XR Body Transformer ile çakýþmamasý için
        // direkt CharacterController'ý kullanalým
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        if (controller == null) return;

        bool isInWall = Physics.CheckSphere(
            cameraTransform.position,
            collisionRadius,
            collisionMask
        );

        // Duvardaysa sadece o yönde hareketi engelle
        if (isInWall)
        {
            controller.SimpleMove(Vector3.zero);
        }
    }
}