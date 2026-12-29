using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class SilahScript : MonoBehaviour
{
    public float menzil = 100f;
    public Transform silahUcu;
    public GameObject mermiPrefab;
    [SerializeField, Min(1f)] private float mermiHizi = 60f;
    [SerializeField, Min(1)] private int magazineCapacity = 7;
    [SerializeField, Min(0f)] private float reloadSeconds = 1.5f;
    [SerializeField] private ReloadPose reloadPose = new();
    private readonly WeaponMagazine magazine = new();
    private HeldWeaponTrigger trigger;
    private WeaponAudio shotAudio;
    private bool wasPressed;
    private CQB.Training.TrainingShotReporter reporter;
    private void OnEnable()
    {
        magazine.Enable(this, reloadPose);
        trigger = new HeldWeaponTrigger(GetComponent<XRGrabInteractable>());
        reporter = GetComponent<CQB.Training.TrainingShotReporter>();
        shotAudio = GetComponent<WeaponAudio>();
        wasPressed = false;
    }
    private void OnDisable() { magazine.Disable(); trigger?.Dispose(); trigger = null; wasPressed = false; }
    private void LateUpdate() => magazine.LateTick();
    private void Update()
    {
        if (TrainingMenu.Paused || CQB.Rescue.Coop.RescueCoopPlayer.LocalDowned) return;
        magazine.Tick(reloadSeconds);
        bool pressed = trigger != null && trigger.Pressed;
        if (pressed && !wasPressed && silahUcu != null) AtesEt();
        wasPressed = pressed;
    }
    private void AtesEt()
    {
        if (!magazine.CanFire) return;
        if (!WeaponProjectileFlight.Launch(this, silahUcu, menzil, mermiHizi, reporter)) return;
        if (shotAudio != null) shotAudio.PlayShot();
        magazine.RecordShot(magazineCapacity, shotAudio ? shotAudio.source : GetComponent<AudioSource>());
    }
}
