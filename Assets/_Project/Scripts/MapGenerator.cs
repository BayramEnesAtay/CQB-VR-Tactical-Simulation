using UnityEngine;
using System.Collections.Generic;

public class MapGenerator : MonoBehaviour
{
    [Header("Çok Katlı Bina Ayarları")]
    public Texture2D[] katKrokileri;
    public float katYuksekligi = 3.25f;
    public float offset = 1f;

    [Header("Prefab Listesi")]
    public GameObject wallPrefab;
    public GameObject merdivenPrefab;
    public GameObject dusmanPrefab;

    [Header("Rastgele Eşya/Mobilya Listesi")]
    [Tooltip("Mavi piksellere rastgele konulacak eşyaları buraya sürükleyin")]
    public GameObject[] esyaPrefablar;

    [Header("Zemin (Beton) Ayarları")]
    public GameObject zeminPrefab;

    [Header("Görüntü İşleme")]
    [Range(0f, 1f)]
    public float koyulukSiniri = 0.5f;

    [Header("Merdiven Şaftı Kaydırma")]
    public int boslukOffsetX = 0;
    public int boslukOffsetZ = 2;

    [Header("Düşman Ayarları")]
    public float dusmanYukseklik = 0.5f;
    public int dusmanBlokBoyutu = 3; // Kaç piksel başına 1 düşman

    private HashSet<string> spawnlananlar = new HashSet<string>();

    void Start()
    {
        GenerateMultiStoryBuilding();
    }

    void DusmanLayerAta(GameObject dusman)
    {
        int dusmanLayer = LayerMask.NameToLayer("Dusman");
        if (dusmanLayer == -1)
        {
            Debug.LogError("'Dusman' layer bulunamadı!");
            return;
        }
        foreach (Transform t in dusman.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = dusmanLayer;
        }
    }

    void GenerateMultiStoryBuilding()
    {
        if (katKrokileri == null || katKrokileri.Length == 0) return;

        spawnlananlar.Clear();

        for (int kat = 0; kat < katKrokileri.Length; kat++)
        {
            Texture2D aktifKroki = katKrokileri[kat];
            float yukseklikY = kat * katYuksekligi;

            for (int x = 0; x < aktifKroki.width; x++)
            {
                for (int z = 0; z < aktifKroki.height; z++)
                {
                    Color pixelColor = aktifKroki.GetPixel(x, z);
                    float r = pixelColor.r;
                    float g = pixelColor.g;
                    float b = pixelColor.b;
                    float parlaklik = (r + g + b) / 3f;

                    Vector3 spawnPos = new Vector3(x * offset, yukseklikY, z * offset);

                    bool isBeyaz = (r > 0.75f && g > 0.75f && b > 0.75f);
                    bool isMerdiven = (g > r + 0.05f && g > b + 0.05f) && !isBeyaz;
                    bool altKattaMerdivenVarMi = false;

                    if (kat > 0)
                    {
                        Texture2D altKroki = katKrokileri[kat - 1];
                        int altX = x - boslukOffsetX;
                        int altZ = z - boslukOffsetZ;

                        if (altX >= 0 && altX < altKroki.width && altZ >= 0 && altZ < altKroki.height)
                        {
                            Color altPixel = altKroki.GetPixel(altX, altZ);
                            bool altBeyaz = (altPixel.r > 0.75f && altPixel.g > 0.75f && altPixel.b > 0.75f);
                            if ((altPixel.g > altPixel.r + 0.05f && altPixel.g > altPixel.b + 0.05f) && !altBeyaz)
                                altKattaMerdivenVarMi = true;
                        }
                    }

                    // --- 1. ZEMİN ---
                    bool binaIciMi = pixelColor.a > 0.1f;
                    if (binaIciMi && !isMerdiven && !altKattaMerdivenVarMi && zeminPrefab != null)
                    {
                        Instantiate(zeminPrefab, spawnPos, Quaternion.identity, this.transform);
                    }

                    // --- 2. YEŞİL: MERDİVEN ---
                    if (isMerdiven)
                    {
                        if (merdivenPrefab != null)
                        {
                            GameObject merdiven = Instantiate(merdivenPrefab, spawnPos, Quaternion.identity, this.transform);
                            merdiven.transform.localScale = new Vector3(offset, merdiven.transform.localScale.y, offset);
                        }
                    }
                    // --- 3. KIRMIZI: DÜŞMAN ---
                    else if (r > g && r > b && r > 0.4f && !isBeyaz && !isMerdiven)
                    {
                        if (dusmanPrefab != null)
                        {
                            // Blok başına 1 düşman
                            string key = $"{x / dusmanBlokBoyutu}_{z / dusmanBlokBoyutu}_{kat}";
                            if (!spawnlananlar.Contains(key))
                            {
                                spawnlananlar.Add(key);
                                Vector3 dusmanPos = spawnPos + new Vector3(0, dusmanYukseklik, 0);
                                GameObject yeniDusman = Instantiate(dusmanPrefab, dusmanPos, Quaternion.Euler(0, 180, 0), this.transform);
                                DusmanLayerAta(yeniDusman);
                            }
                        }
                    }
                    // --- 4. MAVİ: EŞYA/MOBİLYA ---
                    else if (b > r && b > g && b > 0.4f && !isBeyaz && !isMerdiven && !altKattaMerdivenVarMi)
                    {
                        if (esyaPrefablar != null && esyaPrefablar.Length > 0)
                        {
                            int rastgeleIndex = Random.Range(0, esyaPrefablar.Length);
                            GameObject secilenEsya = esyaPrefablar[rastgeleIndex];
                            if (secilenEsya != null)
                            {
                                float rastgeleAci = Random.Range(0, 4) * 90f;
                                Quaternion rastgeleRotasyon = Quaternion.Euler(0, rastgeleAci, 0);
                                Instantiate(secilenEsya, spawnPos, rastgeleRotasyon, this.transform);
                            }
                        }
                    }
                    // --- 5. SİYAH: DUVAR ---
                    else if (parlaklik < koyulukSiniri && !isBeyaz && !isMerdiven && !altKattaMerdivenVarMi)
                    {
                        if (wallPrefab != null)
                        {
                            float duvarBoyu = katYuksekligi - 0.25f;
                            Vector3 duvarPos = spawnPos + new Vector3(0, duvarBoyu / 2f, 0);
                            GameObject yeniDuvar = Instantiate(wallPrefab, duvarPos, Quaternion.identity, this.transform);
                            yeniDuvar.transform.localScale = new Vector3(offset, duvarBoyu, offset);
                            Renderer duvarRenderer = yeniDuvar.GetComponent<Renderer>();
                            if (duvarRenderer != null)
                                duvarRenderer.material.mainTextureScale = new Vector2(offset, duvarBoyu);
                        }
                    }
                }
            }
        }
        Debug.Log("İnşaat Tamamlandı!");
    }
}