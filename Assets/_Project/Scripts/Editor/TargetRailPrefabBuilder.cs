#if UNITY_EDITOR
using System.IO;
using UnityEngine;
using UnityEditor;

public static class TargetRailPrefabBuilder
{
    public const string TextureDir = "Assets/_Project/Textures/Hedef";
    public const string TexturePath = "Assets/_Project/Textures/Hedef/Poligon_Hedef_Karti.png";
    public const string MaterialPath = "Assets/_Project/Materials/Poligon_Hedef_mat.mat";
    public const string PrefabDir = "Assets/_Project/Prefabs";
    public const string PrefabPath = "Assets/_Project/Prefabs/Poligon_Ray_Hedef.prefab";

    [MenuItem("Tools/CQB VR/Create Rail Target Prefab", priority = 120)]
    public static GameObject CreateOrUpdatePrefab()
    {
        // 1. Dizinleri kontrol et
        if (!Directory.Exists(TextureDir)) Directory.CreateDirectory(TextureDir);
        if (!Directory.Exists(PrefabDir)) Directory.CreateDirectory(PrefabDir);

        // 2. Prosedürel Yüksek Kaliteli Poligon Hedef Dokusu Oluştur (512x512)
        if (!File.Exists(TexturePath))
        {
            Texture2D tex = GenerateTargetTexture(512, 768);
            byte[] bytes = tex.EncodeToPNG();
            File.WriteAllBytes(TexturePath, bytes);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(TexturePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
        }

        // 3. Hedef Materyali Oluştur (URP Lit)
        Material targetMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (targetMat == null)
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            targetMat = new Material(litShader);
            targetMat.name = "Poligon_Hedef_mat";
            targetMat.SetFloat("_Smoothness", 0.1f);
            Texture2D texAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (texAsset != null)
            {
                if (targetMat.HasProperty("_BaseMap")) targetMat.SetTexture("_BaseMap", texAsset);
                else targetMat.mainTexture = texAsset;
            }
            AssetDatabase.CreateAsset(targetMat, MaterialPath);
        }

        // Metal Materyali bul (Tirgames Metall03 veya varsayılan)
        Material metalMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Metall/Metall03.mat")
                         ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Tirgames/ShootingRangeInteriors/Materials/Metall/MetallGray1.mat");

        // 4. Prefab Hiyerarşisini Oluştur
        GameObject root = new GameObject("Poligon_Ray_Hedef");
        int dusmanLayer = LayerMask.NameToLayer("Dusman");
        if (dusmanLayer != -1) root.layer = dusmanLayer;

        // --- A. Ray Üzeri Makara / Trolley Kızağı ---
        GameObject trolley = GameObject.CreatePrimitive(PrimitiveType.Cube);
        trolley.name = "Rail_Trolley";
        trolley.transform.SetParent(root.transform);
        trolley.transform.localPosition = new Vector3(0f, 0f, 0f); // Ray kılavuz merkezi
        trolley.transform.localScale = new Vector3(0.18f, 0.08f, 0.22f);
        if (metalMat != null) trolley.GetComponent<Renderer>().sharedMaterial = metalMat;
        Object.DestroyImmediate(trolley.GetComponent<Collider>()); // Ray temasında gereksiz collider olmasın

        // Makaralar (küçük silindirler)
        GameObject rollerL = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rollerL.name = "Roller_L";
        rollerL.transform.SetParent(trolley.transform);
        rollerL.transform.localPosition = new Vector3(-0.6f, 0.2f, 0f);
        rollerL.transform.localScale = new Vector3(0.4f, 0.1f, 0.4f);
        rollerL.transform.localRotation = Quaternion.Euler(0, 0, 90);
        if (metalMat != null) rollerL.GetComponent<Renderer>().sharedMaterial = metalMat;
        Object.DestroyImmediate(rollerL.GetComponent<Collider>());

        GameObject rollerR = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rollerR.name = "Roller_R";
        rollerR.transform.SetParent(trolley.transform);
        rollerR.transform.localPosition = new Vector3(0.6f, 0.2f, 0f);
        rollerR.transform.localScale = new Vector3(0.4f, 0.1f, 0.4f);
        rollerR.transform.localRotation = Quaternion.Euler(0, 0, 90);
        if (metalMat != null) rollerR.GetComponent<Renderer>().sharedMaterial = metalMat;
        Object.DestroyImmediate(rollerR.GetComponent<Collider>());

        // --- B. Askı ve Sallanma Pivotu ---
        GameObject swingPivot = new GameObject("Swing_Pivot");
        swingPivot.transform.SetParent(root.transform);
        swingPivot.transform.localPosition = new Vector3(0f, -0.04f, 0f); // Trolley altı dönme noktası

        // İki adet dikey askı teli / demir çubuk
        GameObject rodL = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rodL.name = "Hanger_Rod_L";
        rodL.transform.SetParent(swingPivot.transform);
        rodL.transform.localPosition = new Vector3(-0.16f, -0.22f, 0f);
        rodL.transform.localScale = new Vector3(0.012f, 0.22f, 0.012f);
        if (metalMat != null) rodL.GetComponent<Renderer>().sharedMaterial = metalMat;
        Object.DestroyImmediate(rodL.GetComponent<Collider>());

        GameObject rodR = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rodR.name = "Hanger_Rod_R";
        rodR.transform.SetParent(swingPivot.transform);
        rodR.transform.localPosition = new Vector3(0.16f, -0.22f, 0f);
        rodR.transform.localScale = new Vector3(0.012f, 0.22f, 0.012f);
        if (metalMat != null) rodR.GetComponent<Renderer>().sharedMaterial = metalMat;
        Object.DestroyImmediate(rodR.GetComponent<Collider>());

        // Üst klips / kıskaç çıtası
        GameObject clamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        clamp.name = "Target_Clamp";
        clamp.transform.SetParent(swingPivot.transform);
        clamp.transform.localPosition = new Vector3(0f, -0.44f, 0f);
        clamp.transform.localScale = new Vector3(0.44f, 0.035f, 0.04f);
        if (metalMat != null) clamp.GetComponent<Renderer>().sharedMaterial = metalMat;
        Object.DestroyImmediate(clamp.GetComponent<Collider>());

        // --- C. Hedef Levhası (Target Board) ---
        // Boyutlar: 0.50m genişlik, 0.75m yükseklik, 0.015m kalınlık
        GameObject targetBoard = GameObject.CreatePrimitive(PrimitiveType.Cube);
        targetBoard.name = "Target_Board";
        targetBoard.transform.SetParent(swingPivot.transform);
        targetBoard.transform.localPosition = new Vector3(0f, -0.82f, 0f);
        targetBoard.transform.localScale = new Vector3(0.50f, 0.75f, 0.015f);
        if (dusmanLayer != -1) targetBoard.layer = dusmanLayer;

        Renderer boardRend = targetBoard.GetComponent<Renderer>();
        if (targetMat != null && boardRend != null)
        {
            boardRend.sharedMaterial = targetMat;
        }

        // Collider: BoxCollider hedef levhası üzerinde kalır, böylece silah mermileri hassas vuruş alır
        BoxCollider boxCol = targetBoard.GetComponent<BoxCollider>();
        boxCol.size = Vector3.one;

        // --- D. Bileşenler (RailTargetInteractable, HedefScript, RailTargetMover) ---
        RailTargetInteractable railInteractable = root.AddComponent<RailTargetInteractable>();
        railInteractable.donusPivot = swingPivot.transform;
        railInteractable.hedefRenderer = boardRend;
        railInteractable.darbeSiddeti = 30f;
        railInteractable.sonumlemeKatsayisi = 2.4f;
        railInteractable.yaylanmaFrekansi = 8.5f;

        HedefScript hedefComp = root.AddComponent<HedefScript>();
        hedefComp.flashSuresi = 0.15f;

        RailTargetMover moverComp = root.AddComponent<RailTargetMover>();
        moverComp.moveSpeed = 3.0f;
        moverComp.minDistance = 2.0f;
        moverComp.maxDistance = 28.0f;

        // Ses bileşeni
        AudioSource aSrc = root.AddComponent<AudioSource>();
        aSrc.playOnAwake = false;
        aSrc.spatialBlend = 1f; // 3D Spatial VR audio
        aSrc.minDistance = 1f;
        aSrc.maxDistance = 30f;

        // 5. Prefab olarak diske kaydet
        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[TargetRailPrefabBuilder] Prefab başarıyla oluşturuldu: " + PrefabPath);
        return savedPrefab;
    }

    /// <summary>
    /// Gerçekçi halkalı ve silüetli bir poligon atış hedefi dokusu üretir.
    /// </summary>
    private static Texture2D GenerateTargetTexture(int width, int height)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color bgColor = new Color(0.92f, 0.90f, 0.84f, 1f); // Klasik poligon karton kağıdı rengi
        Color inkBlack = new Color(0.12f, 0.12f, 0.12f, 1f);
        Color redCenter = new Color(0.85f, 0.15f, 0.15f, 1f);
        Color ringLine = new Color(0.25f, 0.25f, 0.25f, 1f);

        Vector2 center = new Vector2(width * 0.5f, height * 0.48f);
        Vector2 headCenter = new Vector2(width * 0.5f, height * 0.78f);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2 p = new Vector2(x, y);
                Color pixel = bgColor;

                // 1. Taktiksel Silüet Taslağı (Gövde + Kafa)
                float distHead = Vector2.Distance(p, headCenter);
                float dx = Mathf.Abs(p.x - center.x) / (width * 0.38f);
                float dy = (p.y - height * 0.12f) / (height * 0.65f);
                bool inSilhouette = (dy >= 0f && dy <= 1f && dx <= (1f - dy * 0.25f)) || (distHead < width * 0.16f);

                if (inSilhouette)
                {
                    pixel = new Color(0.84f, 0.82f, 0.76f, 1f); // Silüet iç tonu
                }

                // 2. Konsantrik Puanlama Halkaları (Gövde Merkezi)
                float distBody = Vector2.Distance(p, center);
                float maxRadius = width * 0.35f;

                for (int ring = 1; ring <= 6; ring++)
                {
                    float r = maxRadius * (ring / 6f);
                    if (Mathf.Abs(distBody - r) < 2f)
                    {
                        pixel = ringLine;
                    }
                }

                // 9 ve 10 Puanlama halkaları (İç siyah bölge)
                if (distBody < maxRadius * (2f / 6f))
                {
                    pixel = Color.Lerp(pixel, inkBlack, 0.85f);
                }

                // Boğa Gözü (Bullseye - Kırmızı Merkez)
                if (distBody < maxRadius * (0.6f / 6f))
                {
                    pixel = redCenter;
                }

                // Kafa Bölgesi Hedef Halkası
                if (distHead < width * 0.10f && Mathf.Abs(distHead - width * 0.10f) < 2f)
                {
                    pixel = ringLine;
                }
                if (distHead < width * 0.04f)
                {
                    pixel = redCenter;
                }

                // Kenar sınır çizgisi
                if (x < 6 || x > width - 7 || y < 6 || y > height - 7)
                {
                    pixel = Color.Lerp(bgColor, Color.black, 0.25f);
                }

                tex.SetPixel(x, y, pixel);
            }
        }

        tex.Apply();
        return tex;
    }
}
#endif
