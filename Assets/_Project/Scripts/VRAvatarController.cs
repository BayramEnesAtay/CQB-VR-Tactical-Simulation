using UnityEngine;

public class VRAvatarController : MonoBehaviour
{
    [Header("VR Referanslari")]
    public Transform headCamera;
    public CharacterController characterController;
    public Animator animator;

    [Header("Kafa ve Govde Ayarlari")]
    public Transform headBone;
    public Vector3 bodyOffset = new Vector3(0f, 0f, -0.15f);
    public float turnSmoothSpeed = 10f;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");

    private void Start()
    {
        if (headBone != null)
        {
            headBone.localScale = Vector3.zero;
        }
    }

    private void LateUpdate()
    {
        if (headCamera == null) return;

        // Govdeyi kameranin yatay (Y) acisina yumusakca dondur
        Vector3 flatForward = Vector3.ProjectOnPlane(headCamera.forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatForward, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSmoothSpeed);
        }

        // Govdeyi kameranin hafif gerisine hizala (yerel Y = 0 zemin hizasini koruyarak)
        if (transform.parent != null)
        {
            Vector3 localCamPos = transform.parent.InverseTransformPoint(headCamera.position);
            Vector3 localFlatForward = Vector3.ProjectOnPlane(transform.parent.InverseTransformDirection(headCamera.forward), Vector3.up).normalized;
            Vector3 offsetDir = localFlatForward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(localFlatForward, Vector3.up) * bodyOffset : bodyOffset;

            transform.localPosition = new Vector3(
                localCamPos.x + offsetDir.x,
                bodyOffset.y,
                localCamPos.z + offsetDir.z
            );
        }

        // Yurume hizini Animator'a aktar
        if (animator != null && characterController != null)
        {
            Vector3 horizontalVel = characterController.velocity;
            horizontalVel.y = 0f;
            animator.SetFloat(SpeedHash, horizontalVel.magnitude);
        }
    }
}