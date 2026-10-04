using UnityEngine;

public class YeniMermi : MonoBehaviour
{
    void Start()
    {
        // Mermi hiçbir þeye çarpmazsa 3 saniye sonra havada yok olsun (oyunu kastýrmasýn)
        Destroy(gameObject, 3f);
    }

    void OnTriggerEnter(Collider other)
    {
        // Silahýn kendisine veya oyuncuya (XR) çarpmadýysa, mermi görselini yok et
        if (!other.gameObject.name.Contains("M1911") &&
            !other.gameObject.name.Contains("Namlu") &&
            !other.gameObject.name.Contains("XR"))
        {
            Destroy(gameObject);
        }
    }
}