using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class AutomaticFire : MonoBehaviour
{
    [Header("Weapon Settings")]
    public AudioSource weaponAudio;
    public float fireRate = 0.1f;
    public float range = 100f;
    [Header("Visual Effects")]
    public GameObject bulletPrefab;
    public Transform barrelTip;
    public float bulletSpeed = 60f;
    private HeldWeaponTrigger trigger;
    private WeaponAudio shotAudio;
    private ShotVisual shotVisual;
    private float nextFireTime;
    private CQB.Training.TrainingShotReporter reporter;
    private void OnEnable()
    {
        trigger = new HeldWeaponTrigger(GetComponent<XRGrabInteractable>());
        reporter = GetComponent<CQB.Training.TrainingShotReporter>();
        shotAudio = GetComponent<WeaponAudio>();
        shotVisual = GetComponent<ShotVisual>();
        if (shotVisual == null) shotVisual = gameObject.AddComponent<ShotVisual>();
        nextFireTime = 0;
    }
    private void OnDisable() { trigger?.Dispose(); trigger = null; }
    private void Update()
    {
        if (barrelTip == null || trigger == null || !trigger.Pressed || Time.time < nextFireTime) return;
        nextFireTime = Time.time + Mathf.Max(0.02f, fireRate);
        Shoot();
    }
    private void Shoot()
    {
        if (shotAudio != null) shotAudio.PlayShot();
        else if (weaponAudio != null && weaponAudio.clip != null) weaponAudio.PlayOneShot(weaponAudio.clip, 0.18f);
        var hit = WeaponShotResolver.Fire(this, barrelTip, range, reporter, out var impact);
        shotVisual.Emit(barrelTip.position, hit == null ? barrelTip.position + barrelTip.forward * range : impact.point);
    }
}
