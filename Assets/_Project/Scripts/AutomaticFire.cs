using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using System.Collections.Generic;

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

    // XR event yolu (yedek)
    private bool isTriggerPressed = false;
    private float nextFireTime = 0f;
    private XRGrabInteractable grabInteractable;

    // Direkt input yolu (SilahScript'teki gibi - asıl çalışan yol)
    private List<InputDevice> devices = new List<InputDevice>();
    private bool isGrabbed = false;

    void Awake() => grabInteractable = GetComponent<XRGrabInteractable>();

    void OnEnable()
    {
        if (grabInteractable != null)
        {
            grabInteractable.activated.AddListener(x => isTriggerPressed = true);
            grabInteractable.deactivated.AddListener(x => isTriggerPressed = false);
            grabInteractable.selectEntered.AddListener(x => isGrabbed = true);
            grabInteractable.selectExited.AddListener(x => { isGrabbed = false; isTriggerPressed = false; });
        }
    }

    void Update()
    {
        // Direkt input okuma (SilahScript mantığı) - elde tutuluyorsa çalışır
        if (isGrabbed)
        {
            if (devices.Count == 0)
                InputDevices.GetDevicesAtXRNode(XRNode.RightHand, devices);

            if (devices.Count > 0)
            {
                devices[0].TryGetFeatureValue(CommonUsages.triggerButton, out bool tetik);
                isTriggerPressed = tetik; // Event gelmese bile direkt yakala
            }
        }

        if (isTriggerPressed && Time.time >= nextFireTime)
        {
            Shoot();
            nextFireTime = Time.time + fireRate;
        }
    }

    void Shoot()
    {
        if (weaponAudio != null && weaponAudio.clip != null)
            weaponAudio.PlayOneShot(weaponAudio.clip);

        if (bulletPrefab != null && barrelTip != null)
        {
            GameObject bullet = Instantiate(bulletPrefab, barrelTip.position, barrelTip.rotation);
            Rigidbody rb = bullet.GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = barrelTip.forward * bulletSpeed;
            Destroy(bullet, 2f);
        }

        RaycastHit hit;
        int dusmanLayer = LayerMask.GetMask("Dusman");
        Debug.DrawRay(barrelTip.position, barrelTip.forward * range, Color.green, 2f);

        if (Physics.Raycast(barrelTip.position, barrelTip.forward, out hit, range, dusmanLayer))
        {
            Debug.Log("<color=cyan>AK74 VURDU:</color> " + hit.collider.gameObject.name);
            HedefScript hedef = hit.collider.GetComponentInParent<HedefScript>();
            if (hedef != null) hedef.Vuruldu();
        }
        else
        {
            Debug.Log("LAZER BOŞA GİTTİ! Menzil: " + range + " | Katman: " + dusmanLayer);
        }
    }
}