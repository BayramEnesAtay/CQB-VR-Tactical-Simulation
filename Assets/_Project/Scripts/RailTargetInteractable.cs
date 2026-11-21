using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Poligon kabinlerindeki raylara asılı duran hedef için gerçekçi sarkaç salınımı (pendulum / wobble),
/// vuruş görseli ve ses geri bildirimi sağlayan C# etkileşim scripti.
/// Hem Raycast tabanlı SilahScript hem de mermi çarpışması ile tam uyumludur.
/// </summary>
public class RailTargetInteractable : MonoBehaviour
{
    [Header("Sallanma (Pendulum / Wobble) Parametreleri")]
    [Tooltip("Hedefin asıldığı üst pivot noktası")]
    public Transform donusPivot;
    public float darbeSiddeti = 30f;
    public float sonumlemeKatsayisi = 2.4f;
    public float yaylanmaFrekansi = 8.5f;

    [Header("Görsel & Ses Geri Bildirimi")]
    public Renderer hedefRenderer;
    public Color vurusFlashRengi = Color.red;
    public float flashSuresi = 0.15f;
    public AudioSource audioSource;
    public AudioClip vurusSesi;

    // İç salınım hesaplama değişkenleri
    private float mevcutAci = 0f;
    private float acisalHiz = 0f;
    private Quaternion baslangicRotasyon;
    private List<Material> materyaller = new List<Material>();
    private List<Color> orijinalRenkler = new List<Color>();
    private Coroutine flashRoutine;

    void Awake()
    {
        if (donusPivot == null)
        {
            Transform foundPivot = transform.Find("Swing_Pivot");
            donusPivot = foundPivot != null ? foundPivot : transform;
        }

        baslangicRotasyon = donusPivot.localRotation;

        if (hedefRenderer == null)
        {
            Transform board = transform.Find("Swing_Pivot/Target_Board");
            if (board != null) hedefRenderer = board.GetComponent<Renderer>();
            else hedefRenderer = GetComponentInChildren<Renderer>();
        }

        if (hedefRenderer != null)
        {
            foreach (Material m in hedefRenderer.materials)
            {
                materyaller.Add(m);
                if (m.HasProperty("_BaseColor"))
                    orijinalRenkler.Add(m.GetColor("_BaseColor"));
                else if (m.HasProperty("_Color"))
                    orijinalRenkler.Add(m.color);
                else
                    orijinalRenkler.Add(Color.white);
            }
        }

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    void Update()
    {
        // Sönümlü harmonik sarkaç salınımı
        if (Mathf.Abs(mevcutAci) > 0.02f || Mathf.Abs(acisalHiz) > 0.02f)
        {
            float ivme = -yaylanmaFrekansi * yaylanmaFrekansi * mevcutAci - sonumlemeKatsayisi * acisalHiz;
            acisalHiz += ivme * Time.deltaTime;
            mevcutAci += acisalHiz * Time.deltaTime;

            donusPivot.localRotation = baslangicRotasyon * Quaternion.Euler(mevcutAci, 0f, 0f);
        }
        else if (donusPivot.localRotation != baslangicRotasyon)
        {
            donusPivot.localRotation = baslangicRotasyon;
            mevcutAci = 0f;
            acisalHiz = 0f;
        }
    }

    /// <summary>
    /// SilahScript ve AutomaticFire'ın HedefScript üzerinden çağırdığı vuruş metodu
    /// </summary>
    public void Vuruldu()
    {
        OnHit(Vector3.forward * darbeSiddeti);
    }

    /// <summary>
    /// İsabet yönü ve şiddetine göre sarkaç salınımını tetikler
    /// </summary>
    public void OnHit(Vector3 darbeVektoru)
    {
        // 1. Ses Geri Bildirimi
        if (audioSource != null && vurusSesi != null)
        {
            audioSource.pitch = Random.Range(0.93f, 1.07f);
            audioSource.PlayOneShot(vurusSesi);
        }

        // 2. Görsel Flash Geri Bildirimi
        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(FlashEfekti());

        // 3. Sarkaç Salınım İtme Kuvveti
        float itme = darbeVektoru.magnitude * (darbeVektoru.z >= 0 ? 1f : -1f);
        acisalHiz += itme;
    }

    private IEnumerator FlashEfekti()
    {
        for (int i = 0; i < materyaller.Count; i++)
        {
            if (materyaller[i].HasProperty("_BaseColor"))
                materyaller[i].SetColor("_BaseColor", vurusFlashRengi);
            else if (materyaller[i].HasProperty("_Color"))
                materyaller[i].color = vurusFlashRengi;
        }

        yield return new WaitForSeconds(flashSuresi);

        for (int i = 0; i < materyaller.Count; i++)
        {
            if (materyaller[i].HasProperty("_BaseColor"))
                materyaller[i].SetColor("_BaseColor", orijinalRenkler[i]);
            else if (materyaller[i].HasProperty("_Color"))
                materyaller[i].color = orijinalRenkler[i];
        }
    }

    // Fiziksel mermi çarpması durumunda tetiklenir
    void OnCollisionEnter(Collision collision)
    {
        Vector3 darbe = collision.relativeVelocity;
        if (darbe.magnitude < 1f) darbe = Vector3.forward * darbeSiddeti;
        OnHit(darbe);
    }
}
