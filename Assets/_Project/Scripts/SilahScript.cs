using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class SilahScript : MonoBehaviour
{
    public float menzil = 100f;
    public Transform silahUcu;
    public GameObject mermiPrefab;
    private HeldWeaponTrigger trigger;
    private WeaponAudio shotAudio;
    private ShotVisual shotVisual;
    private bool wasPressed;
    private CQB.Training.TrainingShotReporter reporter;
    private void OnEnable()
    {
        trigger = new HeldWeaponTrigger(GetComponent<XRGrabInteractable>());
        reporter = GetComponent<CQB.Training.TrainingShotReporter>();
        shotAudio = GetComponent<WeaponAudio>();
        shotVisual = GetComponent<ShotVisual>();
        if (shotVisual == null) shotVisual = gameObject.AddComponent<ShotVisual>();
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
        if (shotAudio != null) shotAudio.PlayShot();
        var hit = WeaponShotResolver.Fire(this, silahUcu, menzil, reporter, out var impact);
        shotVisual.Emit(silahUcu.position, hit == null ? silahUcu.position + silahUcu.forward * menzil : impact.point);
    }
}
