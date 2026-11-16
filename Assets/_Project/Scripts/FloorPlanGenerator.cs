using System.Collections.Generic;
using UnityEngine;
using FloorPlan3D;

#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class FloorPlanGenerator : MonoBehaviour
{
    [Header("1. JSON Verisi")]
    [Tooltip("Masaüstü uygulamasından dışa aktarılan *_unity.json dosyasını buraya sürükleyin")]
    public TextAsset sceneJson;

    [Header("2. Mimari Prefablar")]
    [Tooltip("Duvarlar için kullanılacak prefab (1x1x1 birimlik standart küp veya özel duvar mesh'i)")]
    public GameObject wallPrefab;

    [Tooltip("Balkon/teras korkulukları için opsiyonel prefab (Boş bırakılırsa duvar prefabı kullanılır)")]
    public GameObject railingPrefab;

    [Tooltip("Kapı açıklıkları için prefab")]
    public GameObject doorPrefab;

    [Tooltip("Pencereler için prefab (Opsiyonel)")]
    public GameObject windowPrefab;

    [Tooltip("Bina taban zemini için prefab")]
    public GameObject floorPrefab;

    [Header("3. Eşya / Donatı Prefabları (Opsiyonel)")]
    public GameObject toiletPrefab;
    public GameObject sinkPrefab;
    public GameObject closetPrefab;

    [Header("4. VR Optimizasyon Ayarları (Meta Quest)")]
    [Tooltip("Tüm duvar mesh'lerini tek bir birleşik Mesh'e dönüştürür (Draw call sayısını 1'e indirir). VR için şiddetle tavsiye edilir!")]
    public bool combineWallMeshes = true;

    [Tooltip("Oluşturulan mimari nesneleri 'Static' olarak işaretler (Occlusion Culling, NavMesh ve Static Batching için şarttır).")]
    public bool setStaticFlags = true;

    [Tooltip("Fiziksel çarpışmalar ve mermi vuruşları için BoxCollider / MeshCollider ekler.")]
    public bool generateColliders = true;

    public string wallLayerName = "Default";

    // Önbelleklenen son sahne verisi
    [HideInInspector]
    public FloorPlanScene lastLoadedScene;

    /// <summary>
    /// JSON verisini okur ve sahneyi VR standartlarında 3B olarak inşa eder.
    /// </summary>
    [ContextMenu("🧱 Haritayı İnşa Et")]
    public void BuildScene()
    {
        if (sceneJson == null)
        {
            Debug.LogError("[FloorPlanGenerator] Lütfen önce 'Scene Json' alanına bir .json dosyası atayın!");
            return;
        }

        ClearScene();

        // 1. JSON Parse
        FloorPlanScene data;
        try
        {
            data = JsonUtility.FromJson<FloorPlanScene>(sceneJson.text);
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[FloorPlanGenerator] JSON dosyası çözümlenemedi: {ex.Message}");
            return;
        }

        if (data == null || data.walls == null)
        {
            Debug.LogError("[FloorPlanGenerator] JSON geçerli bir FloorPlanScene yapısı içermiyor!");
            return;
        }

        lastLoadedScene = data;
        int wallLayer = LayerMask.NameToLayer(wallLayerName);
        if (wallLayer == -1) wallLayer = 0;

        // 2. Kapsayıcı Hiyerarşi
        Transform floorContainer = GetOrCreateContainer("--- ZEMIN ---");
        Transform wallsContainer = GetOrCreateContainer("--- DUVARLAR ---");
        Transform openingsContainer = GetOrCreateContainer("--- ACIKLIKLAR (KAPI/PENCERE) ---");
        Transform fixturesContainer = GetOrCreateContainer("--- DONATILAR (ESYALAR) ---");

        // 3. Zemin Plakası
        if (data.bounds != null)
        {
            Vector3 floorPos = new Vector3(0f, -0.05f, 0f);
            Vector3 floorScale = new Vector3(data.bounds.size.x + 0.5f, 0.1f, data.bounds.size.z + 0.5f);

            GameObject floorObj;
            if (floorPrefab != null)
            {
                floorObj = SpawnObject(floorPrefab, floorPos, Quaternion.identity, floorContainer);
            }
            else
            {
                floorObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floorObj.transform.SetParent(floorContainer, false);
                floorObj.transform.position = floorPos;
#if UNITY_EDITOR
                if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(floorObj, "Create Floor Slab");
#endif
            }

            floorObj.name = "Building_Floor_Slab";
            floorObj.transform.localScale = floorScale;
            ApplyStaticAndLayer(floorObj, wallLayer);
        }

        // 4. Duvarları İnşa Et
        List<GameObject> createdWallObjects = new List<GameObject>();
        foreach (Wall w in data.walls)
        {
            bool isRailing = w.kind == "railing";
            GameObject targetPrefab = (isRailing && railingPrefab != null) ? railingPrefab : wallPrefab;

            Vector3 wallPos = new Vector3(w.center.x, w.height / 2f, w.center.z);
            Quaternion wallRot = Quaternion.Euler(0f, w.rotationY, 0f);

            GameObject wallObj;
            if (targetPrefab != null)
            {
                wallObj = SpawnObject(targetPrefab, wallPos, wallRot, wallsContainer);
            }
            else
            {
                wallObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wallObj.transform.SetParent(wallsContainer, false);
                wallObj.transform.position = wallPos;
                wallObj.transform.rotation = wallRot;
#if UNITY_EDITOR
                if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(wallObj, "Create Wall");
#endif
            }

            wallObj.name = $"{w.id} ({w.kind})";
            wallObj.layer = wallLayer;
            wallObj.transform.localScale = new Vector3(w.length, w.height, w.thickness);

            if (generateColliders && wallObj.GetComponent<Collider>() == null)
            {
                wallObj.AddComponent<BoxCollider>();
            }

            createdWallObjects.Add(wallObj);
        }

        // --- VR MESH BATCHING / COMBINING OPTİMİZASYONU ---
        if (combineWallMeshes && createdWallObjects.Count > 1)
        {
            CombineWallMeshes(wallsContainer, createdWallObjects, wallLayer);
        }
        else
        {
            foreach (var w in createdWallObjects)
            {
                ApplyStaticAndLayer(w, wallLayer);
            }
        }

        // 5. Kapı ve Pencereleri İnşa Et
        int spawnedOpenings = 0;
        if (data.openings != null)
        {
            foreach (Opening op in data.openings)
            {
                bool isDoor = op.kind == "door";
                GameObject targetPrefab = isDoor ? doorPrefab : windowPrefab;

                float yPos = op.bottom + (op.height / 2f);
                Vector3 opPos = new Vector3(op.center.x, yPos, op.center.z);
                Quaternion opRot = Quaternion.Euler(0f, op.rotationY, 0f);

                GameObject opObj = null;
                if (targetPrefab != null)
                {
                    opObj = SpawnObject(targetPrefab, opPos, opRot, openingsContainer);
                    opObj.transform.localScale = new Vector3(op.width, op.height, op.depth);
                }
                else
                {
                    opObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    opObj.transform.SetParent(openingsContainer, false);
                    opObj.transform.position = opPos;
                    opObj.transform.rotation = opRot;
                    opObj.transform.localScale = new Vector3(op.width, op.height, op.depth * 1.05f);
#if UNITY_EDITOR
                    if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(opObj, "Create Opening Marker");
#endif
                }

                if (opObj != null)
                {
                    opObj.name = $"{op.id} ({op.kind})";
                    ApplyStaticAndLayer(opObj, wallLayer);
                    spawnedOpenings++;
                }
            }
        }

        // 6. Eşyaları (Fixtures) İnşa Et
        int spawnedFixtures = 0;
        if (data.fixtures != null)
        {
            foreach (Fixture fix in data.fixtures)
            {
                GameObject prefab = GetFixturePrefab(fix.classId, fix.className);
                if (prefab == null) continue;

                Vector3 fixPos = new Vector3(fix.center.x, fix.depth / 2f, fix.center.z);
                Quaternion fixRot = Quaternion.Euler(0f, fix.rotationY, 0f);

                GameObject fixObj = SpawnObject(prefab, fixPos, fixRot, fixturesContainer);
                if (fixObj != null)
                {
                    fixObj.name = $"{fix.id}_{fix.className}";
                    ApplyStaticAndLayer(fixObj, wallLayer);
                    spawnedFixtures++;
                }
            }
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorUtility.SetDirty(gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif

        string optTag = combineWallMeshes ? "<color=cyan>[VR Mesh Combined: 1 Draw Call]</color>" : "";
        Debug.Log($"<color=green><b>[FloorPlanGenerator] Başarıyla Tamamlandı!</b></color> {optTag}\n" +
                  $"Duvar: {data.walls.Length} | Açıklık: {spawnedOpenings} | Eşya: {spawnedFixtures}");
    }

    /// <summary>
    /// VR Optimizasyonu: Birbirinden bağımsız duvarları tek bir birleşik Mesh'e dönüştürür.
    /// Bu işlem Draw Call sayısını 30-50'den 1'e düşürür.
    /// </summary>
    private void CombineWallMeshes(Transform wallsParent, List<GameObject> wallObjects, int layer)
    {
        Material sharedMat = null;
        List<CombineInstance> combineList = new List<CombineInstance>();

        for (int i = 0; i < wallObjects.Count; i++)
        {
            GameObject obj = wallObjects[i];
            MeshFilter mf = obj.GetComponent<MeshFilter>();
            MeshRenderer mr = obj.GetComponent<MeshRenderer>();

            if (mf != null && mf.sharedMesh != null && mr != null)
            {
                if (sharedMat == null) sharedMat = mr.sharedMaterial;

                CombineInstance ci = new CombineInstance();
                ci.mesh = mf.sharedMesh;
                ci.transform = wallsParent.worldToLocalMatrix * obj.transform.localToWorldMatrix;
                combineList.Add(ci);
            }
        }

        if (combineList.Count == 0) return;

        // Birleşik ana nesneyi oluştur
        GameObject combinedWallObj = new GameObject("Combined_Walls_VR_Optimized");
        combinedWallObj.transform.SetParent(wallsParent, false);
        combinedWallObj.transform.localPosition = Vector3.zero;
        combinedWallObj.transform.localRotation = Quaternion.identity;
        combinedWallObj.transform.localScale = Vector3.one;

        MeshFilter combinedMf = combinedWallObj.AddComponent<MeshFilter>();
        MeshRenderer combinedMr = combinedWallObj.AddComponent<MeshRenderer>();

        Mesh finalMesh = new Mesh();
        finalMesh.name = "Combined_FloorPlan_Walls";
        finalMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        finalMesh.CombineMeshes(combineList.ToArray(), true, true);
        combinedMf.sharedMesh = finalMesh;
        combinedMr.sharedMaterial = sharedMat;

        ApplyStaticAndLayer(combinedWallObj, layer);

        // Orijinal nesnelerin çizicilerini kaldır, sadece BoxCollider'ları kalsın (Fizik ve VR elleri için)
        for (int i = 0; i < wallObjects.Count; i++)
        {
            GameObject obj = wallObjects[i];
            MeshRenderer mr = obj.GetComponent<MeshRenderer>();
            MeshFilter mf = obj.GetComponent<MeshFilter>();
            if (mr != null) DestroyImmediate(mr);
            if (mf != null) DestroyImmediate(mf);
            ApplyStaticAndLayer(obj, layer);
        }

#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(combinedWallObj, "Combine Wall Meshes");
#endif
    }

    private void ApplyStaticAndLayer(GameObject obj, int layer)
    {
        obj.layer = layer;
        if (setStaticFlags)
        {
#if UNITY_EDITOR
            GameObjectUtility.SetStaticEditorFlags(
                obj,
                StaticEditorFlags.BatchingStatic |
                StaticEditorFlags.OccluderStatic |
                StaticEditorFlags.OccludeeStatic |
                StaticEditorFlags.OffMeshLinkGeneration |
                StaticEditorFlags.ReflectionProbeStatic
            );
#endif
            obj.isStatic = true;
        }
    }

    [ContextMenu("🧹 Sahneyi Temizle")]
    public void ClearScene()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.DestroyObjectImmediate(child);
            }
            else
            {
                Destroy(child);
            }
#else
            Destroy(child);
#endif
        }
    }

    private Transform GetOrCreateContainer(string containerName)
    {
        Transform container = transform.Find(containerName);
        if (container == null)
        {
            GameObject go = new GameObject(containerName);
            go.transform.SetParent(this.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.RegisterCreatedObjectUndo(go, "Create Sub Container");
            }
#endif
            container = go.transform;
        }
        return container;
    }

    private GameObject SpawnObject(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
    {
        if (prefab == null) return null;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            if (instance != null)
            {
                instance.transform.position = position;
                instance.transform.rotation = rotation;
                Undo.RegisterCreatedObjectUndo(instance, "Generate Floor Plan Object");
                return instance;
            }
        }
#endif
        return Instantiate(prefab, position, rotation, parent);
    }

    private GameObject GetFixturePrefab(int classId, string className)
    {
        if (classId == 5 || className == "Toilet") return toiletPrefab;
        if (classId == 6 || className == "Sink") return sinkPrefab;
        if (classId == 3 || className == "Closet") return closetPrefab;
        return null;
    }
}
