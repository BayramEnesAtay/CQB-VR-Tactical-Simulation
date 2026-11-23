using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class SilahScript : MonoBehaviour
{
    public float menzil = 100f;
    public Transform silahUcu;
    public GameObject mermiPrefab;
    private HeldWeaponTrigger trigger;
    private bool wasPressed;
    private CQB.Training.TrainingShotReporter reporter;
    private void OnEnable()
    {
        trigger = new HeldWeaponTrigger(GetComponent<XRGrabInteractable>());
        reporter = GetComponent<CQB.Training.TrainingShotReporter>();
        wasPressed = false;
    }
    private void OnDisable() { trigger?.Dispose(); trigger = null; wasPressed = false; }
    private void Update()
    {
        bool pressed = trigger != null && trigger.Pressed;
        if (pressed && !wasPressed && silahUcu != null) AtesEt();
        wasPressed = pressed;
    }
    private void AtesEt()
    {
        if (mermiPrefab != null)
        {
            var bullet = Instantiate(mermiPrefab, silahUcu.position, silahUcu.rotation);
            if (bullet.TryGetComponent<Rigidbody>(out var body)) body.linearVelocity = silahUcu.forward * 50f;
            Destroy(bullet, 3f);
        }
        WeaponShotResolver.Fire(this, silahUcu, menzil, reporter);
    }
}
