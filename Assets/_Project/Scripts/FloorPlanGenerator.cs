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

    [Header("2.5 Taktiksel Materyal ve Doku Ölçeği")]
    [Tooltip("Ana duvarlar, kapı/pencere üstü ve altı için URP PBR materyal")]
    public Material wallMaterial;

    [Tooltip("Korkuluklar için opsiyonel materyal (Boş bırakılırsa duvar materyali kullanılır)")]
    public Material railingMaterial;

    [Tooltip("Bina taban zemini için URP PBR materyal")]
    public Material floorMaterial;

    [Tooltip("Bir doku tekrarının dünya uzayında kapladığı metre değeri (duvarlar)")]
    [Min(0.25f)]
    public float wallTileSizeMeters = 2.4f;

    [Tooltip("Bir doku tekrarının dünya uzayında kapladığı metre değeri (zemin)")]
    [Min(0.25f)]
    public float floorTileSizeMeters = 2.0f;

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
    [HideInInspector] public string rescueSourceHash;

    // Yalnızca bu bileşen tarafından üretilen (birleşik veya UV kopyası) mesh'ler
    [SerializeField, HideInInspector]
    private List<Mesh> generatedMeshes = new List<Mesh>();

    private const string FloorContainerName = "--- ZEMIN ---";
    private const string WallsContainerName = "--- DUVARLAR ---";
    private const string OpeningsContainerName = "--- ACIKLIKLAR (KAPI/PENCERE) ---";
    private const string FixturesContainerName = "--- DONATILAR (ESYALAR) ---";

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

        // 1. JSON Parse & Doğrulama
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

        float wallHeight = data.settings != null ? data.settings.wallHeight : 2.8f;
        if (!IsFinitePositive(wallHeight))
        {
            Debug.LogError($"[FloorPlanGenerator] Geçersiz settings.wallHeight değeri: {wallHeight}");
            return;
        }

#if UNITY_EDITOR
        int undoGroup = -1;
        if (!Application.isPlaying)
        {
            Undo.IncrementCurrentGroup();
            undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Build Floor Plan");
        }
#endif

        ClearScene();

        lastLoadedScene = data;
        rescueSourceHash = null;
        int wallLayer = LayerMask.NameToLayer(wallLayerName);
        if (wallLayer == -1) wallLayer = 0;

        // 2. Kapsayıcı Hiyerarşi
        Transform floorContainer = GetOrCreateContainer(FloorContainerName);
        Transform wallsContainer = GetOrCreateContainer(WallsContainerName);
        Transform openingsContainer = GetOrCreateContainer(OpeningsContainerName);
        Transform fixturesContainer = GetOrCreateContainer(FixturesContainerName);

        // 3. Zemin Plakası
        if (data.bounds != null && data.bounds.size != null &&
            IsFinitePositive(data.bounds.size.x) && IsFinitePositive(data.bounds.size.z))
        {
            float floorCenterX = 0f;
            float floorCenterZ = 0f;
            if (data.bounds.min != null && data.bounds.max != null &&
                IsFinite(data.bounds.min.x) && IsFinite(data.bounds.min.z) &&
                IsFinite(data.bounds.max.x) && IsFinite(data.bounds.max.z))
            {
                floorCenterX = (data.bounds.min.x + data.bounds.max.x) * 0.5f;
                floorCenterZ = (data.bounds.min.z + data.bounds.max.z) * 0.5f;
            }

            Vector3 floorPos = new Vector3(floorCenterX, -0.05f, floorCenterZ);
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
                floorObj.transform.localPosition = floorPos;
                floorObj.transform.localRotation = Quaternion.identity;
#if UNITY_EDITOR
                if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(floorObj, "Create Floor Slab");
#endif
            }

            floorObj.name = "Building_Floor_Slab";
            floorObj.transform.localScale = floorScale;
            ApplyMaterialAndBoxUVs(floorObj, floorMaterial, floorTileSizeMeters, floorPrefab == null);
            ConfigureColliders(floorObj, false);
            ApplyStaticAndLayer(floorObj, wallLayer);
        }

        // 4. Duvarları İnşa Et
        List<GameObject> standardWallObjects = new List<GameObject>();
        List<GameObject> railingWallObjects = new List<GameObject>();
        List<GameObject> allWallObjects = new List<GameObject>();
        int spawnedWalls = 0;
        foreach (Wall w in data.walls)
        {
            if (w == null || w.center == null ||
                !IsFinite(w.center.x) || !IsFinite(w.center.z) || !IsFinite(w.rotationY) ||
                !IsFinitePositive(w.length) || !IsFinitePositive(w.height) || !IsFinitePositive(w.thickness))
            {
                Debug.LogWarning($"[FloorPlanGenerator] Geçersiz duvar verisi atlandı: {(w != null ? w.id : "null")}");
                continue;
            }

            bool isRailing = w.kind == "railing";
            GameObject targetPrefab = (isRailing && railingPrefab != null) ? railingPrefab : wallPrefab;

            Vector3 wallPos = new Vector3(w.center.x, w.height / 2f, w.center.z);
            Quaternion wallRot = Quaternion.Euler(0f, w.rotationY, 0f);
            Vector3 wallScale = new Vector3(w.length, w.height, w.thickness);

            GameObject wallObj = CreateWallPiece(targetPrefab, wallPos, wallRot, wallScale, $"{w.id} ({w.kind})", wallsContainer, wallLayer, "Create Wall");
            allWallObjects.Add(wallObj);
            if (isRailing && railingMaterial != null && railingMaterial != wallMaterial)
                railingWallObjects.Add(wallObj);
            else
                standardWallObjects.Add(wallObj);
            spawnedWalls++;
        }

        // 5. Kapı ve Pencereleri İnşa Et
        int spawnedOpenings = 0;
        if (data.openings != null)
        {
            foreach (Opening op in data.openings)
            {
                if (op == null || op.center == null ||
                    !IsFinite(op.center.x) || !IsFinite(op.center.z) || !IsFinite(op.rotationY) ||
                    !IsFinitePositive(op.width) || !IsFinitePositive(op.depth) || !IsFinitePositive(op.height) ||
                    !IsFiniteNonNegative(op.bottom))
                {
                    Debug.LogWarning($"[FloorPlanGenerator] Geçersiz açıklık verisi atlandı: {(op != null ? op.id : "null")}");
                    continue;
                }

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
                    ConfigureColliders(opObj, false);
                }
                else
                {
                    opObj = new GameObject($"{op.id} ({op.kind})");
                    opObj.transform.SetParent(openingsContainer, false);
                    opObj.transform.localPosition = opPos;
                    opObj.transform.localRotation = opRot;
                    opObj.transform.localScale = new Vector3(op.width, op.height, op.depth);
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

                // Açıklık altı (sill) ve üstü (lintel) duvar parçaları
                if (op.bottom > 0f)
                {
                    Vector3 sillPos = new Vector3(op.center.x, op.bottom / 2f, op.center.z);
                    Vector3 sillScale = new Vector3(op.width, op.bottom, op.depth);
                    GameObject sillObj = CreateWallPiece(wallPrefab, sillPos, opRot, sillScale, $"{op.id}_sill", wallsContainer, wallLayer, "Create Opening Sill");
                    standardWallObjects.Add(sillObj);
                    allWallObjects.Add(sillObj);
                }

                float lintelHeight = wallHeight - op.bottom - op.height;
                if (lintelHeight > 0f)
                {
                    Vector3 lintelPos = new Vector3(op.center.x, op.bottom + op.height + (lintelHeight / 2f), op.center.z);
                    Vector3 lintelScale = new Vector3(op.width, lintelHeight, op.depth);
                    GameObject lintelObj = CreateWallPiece(wallPrefab, lintelPos, opRot, lintelScale, $"{op.id}_lintel", wallsContainer, wallLayer, "Create Opening Lintel");
                    standardWallObjects.Add(lintelObj);
                    allWallObjects.Add(lintelObj);
                }
            }
        }

        // --- VR MESH BATCHING / COMBINING OPTİMİZASYONU ---
        if (combineWallMeshes && allWallObjects.Count > 1)
        {
            if (standardWallObjects.Count > 0)
            {
                CombineWallMeshes(
                    wallsContainer,
                    standardWallObjects,
                    wallLayer,
                    "Combined_Walls_VR_Optimized",
                    wallMaterial
                );
            }
            if (railingWallObjects.Count > 0)
            {
                CombineWallMeshes(
                    wallsContainer,
                    railingWallObjects,
                    wallLayer,
                    "Combined_Railings_VR_Optimized",
                    railingMaterial
                );
            }
        }
        else
        {
            foreach (var w in standardWallObjects)
            {
                ApplyMaterialAndBoxUVs(w, wallMaterial, wallTileSizeMeters, wallPrefab == null);
                ApplyStaticAndLayer(w, wallLayer);
            }
            foreach (var r in railingWallObjects)
            {
                Material mat = railingMaterial != null ? railingMaterial : wallMaterial;
                ApplyMaterialAndBoxUVs(r, mat, wallTileSizeMeters, railingPrefab == null && wallPrefab == null);
                ApplyStaticAndLayer(r, wallLayer);
            }
        }

        // 6. Eşyaları (Fixtures) İnşa Et
        int spawnedFixtures = 0;
        if (data.fixtures != null)
        {
            foreach (Fixture fix in data.fixtures)
            {
                if (fix == null || fix.center == null ||
                    !IsFinite(fix.center.x) || !IsFinite(fix.center.z) ||
                    !IsFinite(fix.depth) || !IsFinite(fix.rotationY))
                {
                    Debug.LogWarning($"[FloorPlanGenerator] Geçersiz donatı verisi atlandı: {(fix != null ? fix.id : "null")}");
                    continue;
                }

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

        Physics.SyncTransforms();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (undoGroup >= 0)
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
            EditorUtility.SetDirty(gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif

        string optTag = combineWallMeshes ? "<color=cyan>[VR Mesh Combined: 1 Draw Call]</color>" : "";
        Debug.Log($"<color=green><b>[FloorPlanGenerator] Başarıyla Tamamlandı!</b></color> {optTag}\n" +
                  $"Duvar: {spawnedWalls} | Açıklık: {spawnedOpenings} | Eşya: {spawnedFixtures}");
    }

    private GameObject CreateWallPiece(
        GameObject targetPrefab,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale,
        string objectName,
        Transform parent,
        int layer,
        string undoLabel)
    {
        GameObject pieceObj;
        if (targetPrefab != null)
        {
            pieceObj = SpawnObject(targetPrefab, position, rotation, parent);
        }
        else
        {
            pieceObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pieceObj.transform.SetParent(parent, false);
            pieceObj.transform.localPosition = position;
            pieceObj.transform.localRotation = rotation;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(pieceObj, undoLabel);
#endif
        }

        pieceObj.name = objectName;
        pieceObj.layer = layer;
        pieceObj.transform.localScale = scale;
        ConfigureColliders(pieceObj, true);
        return pieceObj;
    }

    private void ConfigureColliders(GameObject obj, bool ensureBoxCollider)
    {
        Collider[] colliders = obj.GetComponentsInChildren<Collider>(true);
        if (!generateColliders)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null) continue;
                col.enabled = false;
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    if (!PrefabUtility.IsPartOfPrefabInstance(col))
                    {
                        Undo.DestroyObjectImmediate(col);
                    }
                    continue;
                }
#endif
                Destroy(col);
            }
            return;
        }

        if (ensureBoxCollider && colliders.Length == 0)
        {
            obj.AddComponent<BoxCollider>();
        }
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinitePositive(float value)
    {
        return IsFinite(value) && value > 0f;
    }

    private static bool IsFiniteNonNegative(float value)
    {
        return IsFinite(value) && value >= 0f;
    }

    private static bool IsOwnedContainerName(string containerName)
    {
        return containerName == FloorContainerName ||
               containerName == WallsContainerName ||
               containerName == OpeningsContainerName ||
               containerName == FixturesContainerName;
    }

    /// <summary>
    /// VR Optimizasyonu: Birbirinden bağımsız duvarları tek bir birleşik Mesh'e dönüştürür
    /// ve dünya uzayında metrik kutu UV (box-projection) uygulayarak doku esnemesini önler.
    /// </summary>
    private void CombineWallMeshes(
        Transform wallsParent,
        List<GameObject> wallObjects,
        int layer,
        string combinedName,
        Material overrideMaterial)
    {
        Material sharedMat = overrideMaterial;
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
        GameObject combinedWallObj = new GameObject(combinedName);
        combinedWallObj.transform.SetParent(wallsParent, false);
        combinedWallObj.transform.localPosition = Vector3.zero;
        combinedWallObj.transform.localRotation = Quaternion.identity;
        combinedWallObj.transform.localScale = Vector3.one;

        MeshFilter combinedMf = combinedWallObj.AddComponent<MeshFilter>();
        MeshRenderer combinedMr = combinedWallObj.AddComponent<MeshRenderer>();

        Mesh finalMesh = new Mesh();
        finalMesh.name = combinedName + "_Mesh";
        finalMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        finalMesh.CombineMeshes(combineList.ToArray(), true, true);
        ApplyBoxProjectedUVs(finalMesh, wallTileSizeMeters);
        TrackGeneratedMesh(finalMesh, "Create Combined Wall Mesh");
        combinedMf.sharedMesh = finalMesh;
        combinedMr.sharedMaterial = sharedMat;

        ApplyStaticAndLayer(combinedWallObj, layer);

        // Orijinal nesnelerin çizicilerini kaldır, sadece BoxCollider'ları kalsın (Fizik ve VR elleri için)
        for (int i = 0; i < wallObjects.Count; i++)
        {
            GameObject obj = wallObjects[i];
            MeshRenderer mr = obj.GetComponent<MeshRenderer>();
            MeshFilter mf = obj.GetComponent<MeshFilter>();
#if UNITY_EDITOR
            if (!Application.isPlaying && PrefabUtility.IsPartOfPrefabInstance(obj))
            {
                if (mr != null) mr.enabled = false;
                ApplyStaticAndLayer(obj, layer);
                continue;
            }
#endif
            if (mr != null) DestroyImmediate(mr);
            if (mf != null) DestroyImmediate(mf);
            ApplyStaticAndLayer(obj, layer);
        }

#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(combinedWallObj, "Combine Wall Meshes");
#endif
    }

    public static void ApplyBoxProjectedUVs(Mesh mesh, float tileMeters, Vector3? bakeScale = null, Vector3? uvOffset = null)
    {
        if (mesh == null) return;
        float tile = Mathf.Max(0.25f, tileMeters);
        Vector3[] verts = mesh.vertices;
        Vector3[] normals = mesh.normals;
        if (normals == null || normals.Length != verts.Length)
        {
            mesh.RecalculateNormals();
            normals = mesh.normals;
        }

        Vector3 scale = bakeScale ?? Vector3.one;
        Vector3 offset = uvOffset ?? Vector3.zero;
        Vector2[] uvs = new Vector2[verts.Length];

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p = Vector3.Scale(verts[i], scale) + offset;
            Vector3 n = normals[i];
            float ax = Mathf.Abs(n.x);
            float ay = Mathf.Abs(n.y);
            float az = Mathf.Abs(n.z);

            if (ay >= ax && ay >= az)
                uvs[i] = new Vector2(p.x / tile, p.z / tile);
            else if (ax >= az)
                uvs[i] = new Vector2(p.z / tile, p.y / tile);
            else
                uvs[i] = new Vector2(p.x / tile, p.y / tile);
        }

        mesh.uv = uvs;
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
    }

    private void ApplyMaterialAndBoxUVs(GameObject obj, Material mat, float tileMeters, bool cloneMeshForUV)
    {
        if (obj == null) return;
        MeshRenderer mr = obj.GetComponent<MeshRenderer>();
        if (mr != null && mat != null)
        {
            mr.sharedMaterial = mat;
        }

        if (cloneMeshForUV)
        {
            MeshFilter mf = obj.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Mesh copy = Instantiate(mf.sharedMesh);
                copy.name = obj.name + "_UVMesh";
                ApplyBoxProjectedUVs(copy, tileMeters, obj.transform.localScale, obj.transform.localPosition);
                TrackGeneratedMesh(copy, "Create Box UV Mesh");
                mf.sharedMesh = copy;
            }
        }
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
            if (!IsOwnedContainerName(child.name))
            {
                continue;
            }

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                Undo.DestroyObjectImmediate(child);
            }
            else
            {
                child.SetActive(false);
                child.transform.SetParent(null, false);
                Destroy(child);
            }
#else
            child.SetActive(false);
            child.transform.SetParent(null, false);
            Destroy(child);
#endif
        }

        CleanupGeneratedMeshes(allowEditorUndo: true);
        Physics.SyncTransforms();
    }

    private void OnDestroy()
    {
        // Play Mode'da üretilen runtime mesh'leri temizle.
        // Edit Mode'da OnDestroy sırasında DestroyImmediate çağrısı Undo ile geri getirilen
        // GameObject'lerin mesh referanslarını bozabileceği ve Undo.DestroyObjectImmediate
        // OnDestroy içinde güvenli olmadığı için burada mesh silinmez.
        if (Application.isPlaying)
        {
            CleanupGeneratedMeshes(allowEditorUndo: false);
        }
    }

    private void TrackGeneratedMesh(Mesh mesh, string undoLabel)
    {
        if (mesh == null) return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Undo.RegisterCreatedObjectUndo(mesh, undoLabel);
            Undo.RecordObject(this, undoLabel);
        }
#endif
        if (generatedMeshes == null)
        {
            generatedMeshes = new List<Mesh>();
        }
        generatedMeshes.Add(mesh);
    }

    private void CleanupGeneratedMeshes(bool allowEditorUndo)
    {
        if (generatedMeshes == null || generatedMeshes.Count == 0) return;

#if UNITY_EDITOR
        bool useEditorUndo = !Application.isPlaying && allowEditorUndo;
        if (useEditorUndo)
        {
            Undo.RecordObject(this, "Clear Generated Meshes");
        }
#endif

        for (int i = generatedMeshes.Count - 1; i >= 0; i--)
        {
            Mesh mesh = generatedMeshes[i];
            if (!IsSafeToDestroyGeneratedMesh(mesh)) continue;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                if (useEditorUndo)
                {
                    Undo.DestroyObjectImmediate(mesh);
                }
                else
                {
                    DestroyImmediate(mesh);
                }
                continue;
            }
#endif
            Destroy(mesh);
        }

        generatedMeshes.Clear();
    }

    private static bool IsSafeToDestroyGeneratedMesh(Mesh mesh)
    {
        if (mesh == null) return false;
#if UNITY_EDITOR
        if (EditorUtility.IsPersistent(mesh)) return false;
        if (!string.IsNullOrEmpty(AssetDatabase.GetAssetPath(mesh))) return false;
#endif
        return true;
    }

    private Transform GetOrCreateContainer(string containerName)
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name == containerName)
            {
                return child;
            }
        }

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
        return go.transform;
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
                instance.transform.localPosition = position;
                instance.transform.localRotation = rotation;
                Undo.RegisterCreatedObjectUndo(instance, "Generate Floor Plan Object");
                return instance;
            }
        }
#endif
        GameObject runtimeInstance = Instantiate(prefab, parent);
        runtimeInstance.transform.localPosition = position;
        runtimeInstance.transform.localRotation = rotation;
        return runtimeInstance;
    }

    private GameObject GetFixturePrefab(int classId, string className)
    {
        if (classId == 5 || className == "Toilet") return toiletPrefab;
        if (classId == 6 || className == "Sink") return sinkPrefab;
        if (classId == 3 || className == "Closet") return closetPrefab;
        return null;
    }
}
