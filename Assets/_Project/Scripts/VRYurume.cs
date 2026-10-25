using UnityEngine;
using UnityEngine.XR;
using System.Collections.Generic;

[RequireComponent(typeof(CharacterController))]
public class VRYurume : MonoBehaviour
{
    [Header("Hareket Ayarları")]
    public float hiz = 3f;
    public float yercekimi = -9.81f;

    [Header("Kamera ve Gövde Senkronizasyonu")]
    public Camera vrKamera;
    public bool govdeyiKamerayaSenkronizeEt = true;

    private CharacterController controller;
    private List<InputDevice> solEl = new List<InputDevice>();
    private float dikeyHiz = 0f;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        CharacterControllerAyarla();
    }

    void Start()
    {
        if (vrKamera == null)
            vrKamera = Camera.main;
    }

    void CharacterControllerAyarla()
    {
        if (controller == null) return;

        // VR için optimize edilmiş, kapılardan rahat geçen ve duvarda jitter yapmayan ayarlar
        controller.radius = 0.2f;
        controller.skinWidth = 0.02f;
        controller.minMoveDistance = 0f;
        controller.stepOffset = 0.35f;
        controller.slopeLimit = 45f;
    }

    void Update()
    {
        if (controller == null) return;

        // 1. Kamera ve Gövde (CharacterController) Konum Senkronizasyonu
        GovdeSenkronizasyonu();

        // 2. VR Sol El Joystick Girdi Kontrolü
        if (solEl.Count == 0 || !solEl[0].isValid)
        {
            solEl.Clear();
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, solEl);
        }

        Vector2 axis = Vector2.zero;
        if (solEl.Count > 0 && solEl[0].isValid)
        {
            solEl[0].TryGetFeatureValue(CommonUsages.primary2DAxis, out axis);
        }

        // Editörde klavye ile de test edebilmek için WASD / Ok tuşları fallback'i
#if UNITY_EDITOR
        if (axis.sqrMagnitude < 0.01f)
        {
            axis.x = Input.GetAxis("Horizontal");
            axis.y = Input.GetAxis("Vertical");
        }
#endif

        // 3. Yön Vektörleri Hesabı (Kamera bakış yönüne göre yatay hareket)
        Vector3 hareket = Vector3.zero;
        Camera cam = vrKamera != null ? vrKamera : Camera.main;

        if (cam != null && axis.magnitude >= 0.1f)
        {
            Vector3 ileri = cam.transform.forward; ileri.y = 0f; ileri.Normalize();
            Vector3 sag = cam.transform.right; sag.y = 0f; sag.Normalize();
            hareket = (ileri * axis.y + sag * axis.x) * hiz;
        }

        // 4. Yerçekimi ve Dikey Fizik Hesabı
        if (controller.isGrounded)
        {
            if (dikeyHiz < 0f)
                dikeyHiz = -1.5f; // Zeminle teması korumak için küçük negatif değer
        }
        else
        {
            dikeyHiz += yercekimi * Time.deltaTime;
        }
        hareket.y = dikeyHiz;

        // 5. Fizik Tabanlı ve Akıcı Hareket (Duvara çarptığında kayar, asla duvara girip geri ışınlanmaz!)
        controller.Move(hareket * Time.deltaTime);
    }

    void GovdeSenkronizasyonu()
    {
        if (!govdeyiKamerayaSenkronizeEt || vrKamera == null) return;

        // Kameranın rig içindeki lokal konumunu hesapla
        Vector3 localCamPos = transform.InverseTransformPoint(vrKamera.transform.position);

        // Kapsül yüksekliğini oyuncunun gerçek boyuna göre sınırla
        float yeniYukseklik = Mathf.Clamp(localCamPos.y, 0.6f, 2.3f);
        controller.height = yeniYukseklik;

        // Kapsülün merkezini oyuncunun kafa izdüşümüne taşı
        controller.center = new Vector3(localCamPos.x, yeniYukseklik / 2f + controller.skinWidth, localCamPos.z);
    }
}
