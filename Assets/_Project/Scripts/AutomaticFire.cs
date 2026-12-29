using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class AutomaticFire : MonoBehaviour
{
    [Header("Weapon Settings")]
    public AudioSource weaponAudio;
    public float fireRate = 0.1f;
    public float range = 100f;
    [Header("Projectile")]
    public GameObject bulletPrefab;
    public Transform barrelTip;
    public float bulletSpeed = 60f;
    [SerializeField, Min(1)] private int magazineCapacity = 30;
    [SerializeField, Min(0f)] private float reloadSeconds = 2.5f;
    [SerializeField] private ReloadPose reloadPose = new();
    private readonly WeaponMagazine magazine = new();
    private HeldWeaponTrigger trigger;
    private WeaponAudio shotAudio;
    private float nextFireTime;
    private CQB.Training.TrainingShotReporter reporter;
    private void OnEnable()
    {
        magazine.Enable(this, reloadPose);
        trigger = new HeldWeaponTrigger(GetComponent<XRGrabInteractable>());
        reporter = GetComponent<CQB.Training.TrainingShotReporter>();
        shotAudio = GetComponent<WeaponAudio>();
        nextFireTime = 0;
    }
    private void OnDisable() { magazine.Disable(); trigger?.Dispose(); trigger = null; }
    private void LateUpdate() => magazine.LateTick();
    private void Update()
    {
        if (TrainingMenu.Paused || CQB.Rescue.Coop.RescueCoopPlayer.LocalDowned) return;
        magazine.Tick(reloadSeconds);
        if (barrelTip == null || trigger == null || !trigger.Pressed || Time.time < nextFireTime) return;
        nextFireTime = Time.time + Mathf.Max(0.02f, fireRate);
        Shoot();
    }
    private void Shoot()
    {
        if (!magazine.CanFire) return;
        if (!WeaponProjectileFlight.Launch(this, barrelTip, range, bulletSpeed, reporter)) return;
        if (shotAudio != null) shotAudio.PlayShot();
        else if (weaponAudio != null && weaponAudio.clip != null) weaponAudio.PlayOneShot(weaponAudio.clip, 0.18f);
        magazine.RecordShot(magazineCapacity, shotAudio ? shotAudio.source : weaponAudio);
    }
}
