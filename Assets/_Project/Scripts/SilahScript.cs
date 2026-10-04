using UnityEngine;
using UnityEngine.XR;
using System.Collections.Generic;

public class SilahScript : MonoBehaviour
{
    public float menzil = 100f;
    public Transform silahUcu;
    public GameObject mermiPrefab;
    private List<InputDevice> devices = new List<InputDevice>();
    private bool tetikBasiliydi = false;

    void Update()
    {
        if (devices.Count == 0)
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, devices);
        if (devices.Count == 0) return;

        devices[0].TryGetFeatureValue(CommonUsages.triggerButton, out bool tetik);

        if (tetik && !tetikBasiliydi) AtesEt();
        tetikBasiliydi = tetik;
    }

    void AtesEt()
    {
        // Uçan mermi efekti
        if (mermiPrefab != null && silahUcu != null)
        {
            GameObject mermi = Instantiate(mermiPrefab, silahUcu.position, silahUcu.rotation);
            Rigidbody rb = mermi.GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = silahUcu.forward * 50f;
        }

        Vector3 origin = silahUcu.position;
        Vector3 direction = silahUcu.forward;
        int dusmanLayer = LayerMask.GetMask("Dusman");

        // TESPÝT LAZERÝ: Bu yeþil çizgi namludan çýkýp tam olarak ýþýnýn nereye gittiðini gösterecek.
        Debug.DrawRay(origin, direction * menzil, Color.green, 4f);

        RaycastHit hit;

        // Sadece Nokta Atýþý Raycast! (Hassasiyet)
        if (Physics.Raycast(origin, direction, out hit, menzil, dusmanLayer))
        {
            Debug.Log("Hassas Vuruþ! Vurulan Obje: " + hit.collider.gameObject.name);
            HedefScript hedef = hit.collider.GetComponentInParent<HedefScript>();

            if (hedef != null)
            {
                hedef.Vuruldu();
            }
        }
        else
        {
            Debug.Log("Iskaladýn! Lazer hedefin yanýndan/içinden geçip boþluða gitti.");
        }
    }
}