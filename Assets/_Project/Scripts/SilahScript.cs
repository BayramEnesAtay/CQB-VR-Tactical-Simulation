using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class SilahScript : MonoBehaviour
{
    public float menzil = 100f;
    public Transform silahUcu;
    public GameObject mermiPrefab;
    [SerializeField, Min(1f)] private float mermiHizi = 60f;
    private HeldWeaponTrigger trigger;
    private WeaponAudio shotAudio;
    private bool wasPressed;
    private CQB.Training.TrainingShotReporter reporter;
    private void OnEnable()
    {
        trigger = new HeldWeaponTrigger(GetComponent<XRGrabInteractable>());
        reporter = GetComponent<CQB.Training.TrainingShotReporter>();
        shotAudio = GetComponent<WeaponAudio>();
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
        if (!WeaponProjectileFlight.Launch(this, silahUcu, menzil, mermiHizi, reporter)) return;
        if (shotAudio != null) shotAudio.PlayShot();
    }
}
