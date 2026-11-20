using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Poligon kabinlerindeki raylara asılı duran hedef için fiziksel sallanma,
/// devrilme ve vuruş geri bildirimi sağlayan etkileşim scripti.
/// SilahScript ve AutomaticFire (HedefScript.Vuruldu() ve Raycast) ile tam uyumludur.
/// </summary>
public class RailTarget : MonoBehaviour
{
    [Header("Geri Bildirim Modu")]
    [Tooltip("Hedef vurulduğunda sarkaç gibi sallansın mı?")]
    public bool sallanmaAktif = true;

    [Tooltip("Hedef vurulduğunda geriye devrilsin mi?")]
    public bool devrilmeAktif = false;

    [Header("Sallanma Ayarları")]
    public Transform donusPivot; // Askı noktası (üst pivot)
    public float darbeSiddeti = 35f;
    public float sonumlemeHizi = 2.5f;
    public float yaylanmaFrekansi = 8f;

    [Header("Devrilme Ayarları")]
    public float devrilmeAcisi = -85f;
    public float yenidenKalkmaSuresi = 3f;

    [Header("Görsel & Ses Geri Bildirimi")]
    public Renderer hedefRenderer;
    public Color vurusRengi = Color.red;
    public float flashSuresi = 0.15f;
    public AudioSource sesKaynagi;
    public AudioClip vurusSesi;

    // İç durum değişkenleri
    private float mevcutSalinimAcisi = 0f;
    private float acisalHiz = 0f;
    private bool isDevrik = false;
    private Quaternion baslangicRotasyon;
    private List<Material> hedefMateryalleri = new List<Material>();
    private List<Color> orijinalRenkler = new List<Color>();
    private Coroutine flashCoroutine;

    void Awake()
    {
        if (donusPivot == null)
            donusPivot = transform;

        baslangicRotasyon = donusPivot.localRotation;

        // Materyal ve renk önbellekleme
        if (hedefRenderer != null)
        {
            foreach (Material m in hedefRenderer.materials)
            {
                hedefMateryalleri.Add(m);
                if (m.HasProperty("_BaseColor"))
                    orijinalRenkler.Add(m.GetColor("_BaseColor"));
                else if (m.HasProperty("_Color"))
                    orijinalRenkler.Add(m.color);
                else
                    orijinalRenkler.Add(Color.white);
            }
        }

        if (sesKaynagi == null)
            sesKaynagi = GetComponent<AudioSource>();
    }

    void Update()
    {
        if (isDevrik) return;

        if (sallanmaAktif && (Mathf.Abs(mevcutSalinimAcisi) > 0.05f || Mathf.Abs(acisalHiz) > 0.05f))
        {
            // Sönümlü harmonik salınım (Damped Harmonic Oscillator)
            float ivme = -yaylanmaFrekansi * yaylanmaFrekansi * mevcutSalinimAcisi - sonumlemeHizi * acisalHiz;
            acisalHiz += ivme * Time.deltaTime;
            mevcutSalinimAcisi += acisalHiz * Time.deltaTime;

            donusPivot.localRotation = baslangicRotasyon * Quaternion.Euler(mevcutSalinimAcisi, 0f, 0f);
        }
    }

    /// <summary>
    /// SilahScript ve AutomaticFire tarafından çağrılan ana vuruş fonksiyonu
    /// </summary>
    public void Vuruldu()
    {
        OnHit(Vector3.forward * darbeSiddeti);
    }

    /// <summary>
    /// İsteğe bağlı olarak darbe yönü ve kuvvetiyle çağrılabilir
    /// </summary>
    public void OnHit(Vector3 darbeVektoru)
    {
        // Ses efekti
        if (sesKaynagi != null && vurusSesi != null)
        {
            sesKaynagi.pitch = Random.Range(0.92f, 1.08f);
            sesKaynagi.PlayOneShot(vurusSesi);
        }

        // Görsel flash
        if (flashCoroutine != null) StopCoroutine(flashCoroutine);
        flashCoroutine = StartCoroutine(HitFlashRoutine());

        // Devrilme mekanizması
        if (devrilmeAktif)
        {
            if (!isDevrik)
                StartCoroutine(DevrilVeKalkRoutine());
            return;
        }

        // Sallanma mekanizması
        if (sallanmaAktif)
        {
            acisalHiz += darbeVektoru.magnitude * (darbeVektoru.z >= 0 ? 1f : -1f);
        }
    }

    private IEnumerator HitFlashRoutine()
    {
        for (int i = 0; i < hedefMateryalleri.Count; i++)
        {
            if (hedefMateryalleri[i].HasProperty("_BaseColor"))
                hedefMateryalleri[i].SetColor("_BaseColor", vurusRengi);
            else if (hedefMateryalleri[i].HasProperty("_Color"))
                hedefMateryalleri[i].color = vurusRengi;
        }

        yield return new WaitForSeconds(flashSuresi);

        for (int i = 0; i < hedefMateryalleri.Count; i++)
        {
            if (hedefMateryalleri[i].HasProperty("_BaseColor"))
                hedefMateryalleri[i].SetColor("_BaseColor", orijinalRenkler[i]);
            else if (hedefMateryalleri[i].HasProperty("_Color"))
                hedefMateryalleri[i].color = orijinalRenkler[i];
        }
    }

    private IEnumerator DevrilVeKalkRoutine()
    {
        isDevrik = true;
        Quaternion hedefRotasyon = baslangicRotasyon * Quaternion.Euler(devrilmeAcisi, 0f, 0f);

        float t = 0f;
        while (t < 0.2f)
        {
            t += Time.deltaTime;
            donusPivot.localRotation = Quaternion.Slerp(donusPivot.localRotation, hedefRotasyon, t / 0.2f);
            yield return null;
        }
        donusPivot.localRotation = hedefRotasyon;

        yield return new WaitForSeconds(yenidenKalkmaSuresi);

        t = 0f;
        while (t < 0.4f)
        {
            t += Time.deltaTime;
            donusPivot.localRotation = Quaternion.Slerp(hedefRotasyon, baslangicRotasyon, t / 0.4f);
            yield return null;
        }
        donusPivot.localRotation = baslangicRotasyon;
        mevcutSalinimAcisi = 0f;
        acisalHiz = 0f;
        isDevrik = false;
    }
}
