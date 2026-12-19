#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using FloorPlan3D;
using UnityEditor;
using UnityEngine;

public static class ValidateFloorPlanGenerator
{
    private const string SyntheticJson = @"{
      ""schemaVersion"": ""1.0"",
      ""settings"": {
        ""wallHeight"": 2.8,
        ""planScale"": 1.0,
        ""doorHeight"": 2.1,
        ""windowSillHeight"": 0.9,
        ""windowHeight"": 1.2,
        ""railingHeight"": 1.0
      },
      ""bounds"": {
        ""min"": { ""x"": -5.0, ""z"": -3.0 },
        ""max"": { ""x"": 5.0, ""z"": 3.0 },
        ""size"": { ""x"": 10.0, ""z"": 6.0 }
      },
      ""stats"": { ""wallCount"": 3, ""railingCount"": 0, ""doorCount"": 1, ""windowCount"": 1, ""roomCount"": 1, ""fixtureCount"": 0, ""totalFloorArea"": 60.0 },
      ""walls"": [
        { ""id"": ""wall_left"", ""kind"": ""wall"", ""classId"": 2, ""center"": { ""x"": -2.75, ""z"": 0.0 }, ""length"": 4.5, ""thickness"": 0.2, ""height"": 2.8, ""rotationY"": 0.0 },
        { ""id"": ""wall_mid"", ""kind"": ""wall"", ""classId"": 2, ""center"": { ""x"": 1.0, ""z"": 0.0 }, ""length"": 1.0, ""thickness"": 0.2, ""height"": 2.8, ""rotationY"": 0.0 },
        { ""id"": ""wall_right"", ""kind"": ""wall"", ""classId"": 2, ""center"": { ""x"": 3.85, ""z"": 0.0 }, ""length"": 2.3, ""thickness"": 0.2, ""height"": 2.8, ""rotationY"": 0.0 }
      ],
      ""openings"": [
        { ""id"": ""door_1"", ""kind"": ""door"", ""classId"": 2, ""hostWallId"": ""wall_left"", ""center"": { ""x"": 0.0, ""z"": 0.0 }, ""width"": 1.0, ""depth"": 0.2, ""rotationY"": 0.0, ""bottom"": 0.0, ""height"": 2.1 },
        { ""id"": ""win_1"", ""kind"": ""window"", ""classId"": 1, ""hostWallId"": ""wall_mid"", ""center"": { ""x"": 2.1, ""z"": 0.0 }, ""width"": 1.2, ""depth"": 0.2, ""rotationY"": 0.0, ""bottom"": 0.9, ""height"": 1.2 }
      ],
      ""rooms"": [],
      ""fixtures"": []
    }";

    private const string InvalidHeightJson = @"{
      ""settings"": { ""wallHeight"": -1.0 },
      ""bounds"": { ""min"": { ""x"": -1, ""z"": -1 }, ""max"": { ""x"": 1, ""z"": 1 }, ""size"": { ""x"": 2, ""z"": 2 } },
      ""walls"": [],
      ""openings"": []
    }";

    public static object Run()
    {
        var checks = new List<string>();
        var warnings = new List<string>();
        Action<bool, string> check = (ok, name) =>
        {
            if (!ok) throw new Exception("FAIL: " + name);
            checks.Add(name);
        };

        GameObject root = new GameObject("FloorPlan_Validation_Temp");
        root.transform.position = new Vector3(1000f, 0f, 1000f); // Isolate physics probes from active scene
        FloorPlanGenerator gen = root.AddComponent<FloorPlanGenerator>();

        try
        {
            // Keep a non-owned marker under the generator to verify ClearScene/BuildScene preserves it.
            GameObject marker = new GameObject("User_Custom_Marker");
            marker.transform.SetParent(root.transform, false);

            // --- Test 1, 2, 3: Synthetic door, window, scale, VR combine, user marker ---
            gen.sceneJson = new TextAsset(SyntheticJson);
            gen.combineWallMeshes = true;
            gen.setStaticFlags = true;
            gen.generateColliders = true;
            gen.BuildScene();
            Physics.SyncTransforms();

            Vector3 origin = root.transform.position;

            Collider[] doorHits = Physics.OverlapBox(origin + new Vector3(0.0f, 1.05f, 0.0f), new Vector3(0.35f, 0.9f, 0.25f));
            check(doorHits.Length == 0, "Door center opening is clear of colliders (hits=" + doorHits.Length + ")");

            Transform wallsContainer = root.transform.Find("--- DUVARLAR ---");
            check(wallsContainer != null, "Walls container created");

            Transform doorLintel = wallsContainer.Find("door_1_lintel");
            check(doorLintel != null && Mathf.Abs(doorLintel.localScale.y - 0.7f) < 0.001f, "Door lintel created with height 0.7m");
            Collider[] doorLintelHits = Physics.OverlapBox(origin + new Vector3(0.0f, 2.45f, 0.0f), new Vector3(0.35f, 0.2f, 0.08f));
            check(doorLintelHits.Length >= 1, "Door lintel has active collider");

            Transform winSill = wallsContainer.Find("win_1_sill");
            check(winSill != null && Mathf.Abs(winSill.localScale.y - 0.9f) < 0.001f, "Window sill created with height 0.9m");
            Collider[] winSillHits = Physics.OverlapBox(origin + new Vector3(2.1f, 0.45f, 0.0f), new Vector3(0.45f, 0.35f, 0.08f));
            check(winSillHits.Length >= 1, "Window sill has active collider");

            Collider[] winOpenHits = Physics.OverlapBox(origin + new Vector3(2.1f, 1.5f, 0.0f), new Vector3(0.45f, 0.45f, 0.25f));
            check(winOpenHits.Length == 0, "Window cutout opening is clear of colliders");

            Transform winLintel = wallsContainer.Find("win_1_lintel");
            check(winLintel != null && Mathf.Abs(winLintel.localScale.y - 0.7f) < 0.001f, "Window lintel created with height 0.7m");
            Collider[] winLintelHits = Physics.OverlapBox(origin + new Vector3(2.1f, 2.45f, 0.0f), new Vector3(0.45f, 0.2f, 0.08f));
            check(winLintelHits.Length >= 1, "Window lintel has active collider");

            Transform floorSlab = root.transform.Find("--- ZEMIN ---/Building_Floor_Slab");
            check(floorSlab != null, "Building_Floor_Slab created");
            check(
                Mathf.Abs(floorSlab.localScale.x - 10.5f) < 0.001f &&
                Mathf.Abs(floorSlab.localScale.y - 0.1f) < 0.001f &&
                Mathf.Abs(floorSlab.localScale.z - 6.5f) < 0.001f,
                "Floor slab metric scale matches bounds + 0.5m"
            );

            Transform combined = wallsContainer.Find("Combined_Walls_VR_Optimized");
            check(combined != null, "Combined_Walls_VR_Optimized created");
            MeshFilter combinedMf = combined.GetComponent<MeshFilter>();
            MeshRenderer[] wallRenderers = wallsContainer.GetComponentsInChildren<MeshRenderer>(true);
            check(combinedMf != null && combinedMf.sharedMesh != null && combinedMf.sharedMesh.vertexCount > 0, "Combined wall mesh has vertices");
            check(wallRenderers.Length == 1, "Single MeshRenderer after VR wall combining (found=" + wallRenderers.Length + ")");

            // Verify metric world-space box UVs and valid tangents for URP normal maps
            Vector2[] uvs = combinedMf.sharedMesh.uv;
            float minU = float.MaxValue, maxU = float.MinValue;
            for (int i = 0; i < uvs.Length; i++)
            {
                if (uvs[i].x < minU) minU = uvs[i].x;
                if (uvs[i].x > maxU) maxU = uvs[i].x;
            }
            check(uvs.Length == combinedMf.sharedMesh.vertexCount && (maxU - minU) > 1.0f,
                  $"Metric box UVs span > 1.0 (span={maxU - minU:F2})");
            check(combinedMf.sharedMesh.tangents.Length == combinedMf.sharedMesh.vertexCount,
                  "Combined wall mesh has valid tangents for URP normal maps");

            check(root.transform.Find("User_Custom_Marker") != null, "Non-owned User_Custom_Marker preserved");

            // --- Test 4: generateColliders = false ---
            gen.generateColliders = false;
            gen.BuildScene();
            Physics.SyncTransforms();
            int enabledColliders = 0;
            foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
            {
                if (col.enabled) enabledColliders++;
            }
            check(enabledColliders == 0, "generateColliders=false produces 0 enabled colliders (found=" + enabledColliders + ")");

            // --- Test 5: Corrupt / invalid JSON preserves existing map ---
            gen.generateColliders = true;
            gen.BuildScene();
            Transform savedWalls = root.transform.Find("--- DUVARLAR ---");
            int savedWallChildren = savedWalls.childCount;
            FloorPlanScene savedScene = gen.lastLoadedScene;

            string[] badPayloads = { "{bad json", "{}", InvalidHeightJson };
            foreach (string bad in badPayloads)
            {
                gen.sceneJson = new TextAsset(bad);
                gen.BuildScene();
            }
            Transform afterBadWalls = root.transform.Find("--- DUVARLAR ---");
            check(afterBadWalls == savedWalls && afterBadWalls.childCount == savedWallChildren, "Corrupt/invalid JSON preserves existing containers");
            check(gen.lastLoadedScene == savedScene, "Corrupt/invalid JSON preserves lastLoadedScene");

            // --- Test 6: Real Hybrid kroki_unity.json physical validation ---
            TextAsset krokiAsset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/FloorPlans/kroki_unity.json");
            check(krokiAsset != null, "Loaded Assets/_Project/FloorPlans/kroki_unity.json");
            gen.sceneJson = krokiAsset;
            gen.combineWallMeshes = true;
            gen.generateColliders = true;
            gen.BuildScene();
            Physics.SyncTransforms();

            check(gen.lastLoadedScene.stats != null &&
                  gen.lastLoadedScene.stats.wallCount > 0 &&
                  gen.lastLoadedScene.stats.doorCount == 9 &&
                  gen.lastLoadedScene.stats.windowCount == 10,
                  "Real kroki_unity.json stats match (walls=" + (gen.lastLoadedScene.stats != null ? gen.lastLoadedScene.stats.wallCount : 0) + ", 9 doors, 10 windows)");

            Transform krokiFloor = root.transform.Find("--- ZEMIN ---/Building_Floor_Slab");
            float expectedFloorX = gen.lastLoadedScene.bounds.size.x + 0.5f;
            float expectedFloorZ = gen.lastLoadedScene.bounds.size.z + 0.5f;
            check(krokiFloor != null &&
                  Mathf.Abs(krokiFloor.localScale.x - expectedFloorX) < 0.02f &&
                  Mathf.Abs(krokiFloor.localScale.z - expectedFloorZ) < 0.02f &&
                  Mathf.Abs(expectedFloorX - 20.98f) < 0.05f &&
                  Mathf.Abs(expectedFloorZ - 16.10f) < 0.05f,
                  $"Real kroki_unity.json floor slab matches VR scale ({expectedFloorX:F2}m x {expectedFloorZ:F2}m)");

            List<string> narrowDoors = new List<string>();
            if (gen.lastLoadedScene.openings != null)
            {
                foreach (Opening op in gen.lastLoadedScene.openings)
                {
                    if (op != null && op.kind == "door" && op.width < 0.75f)
                        narrowDoors.Add($"{op.id}={op.width:F2}m");
                }
            }
            check(narrowDoors.Count == 0, "All 9 real kroki doors are walkable VR width (>=0.75m)" + (narrowDoors.Count > 0 ? ": " + string.Join(", ", narrowDoors) : ""));

            Transform krokiWalls = root.transform.Find("--- DUVARLAR ---");
            check(krokiWalls != null &&
                  krokiWalls.Find("Combined_Walls_VR_Optimized") != null &&
                  krokiWalls.GetComponentsInChildren<MeshRenderer>(true).Length == 1,
                  "Real kroki_unity.json combined into 1 MeshRenderer");

            List<string> blockedDoors = new List<string>();
            if (gen.lastLoadedScene.openings != null)
            {
                foreach (Opening op in gen.lastLoadedScene.openings)
                {
                    if (op == null || op.kind != "door") continue;
                    Vector3 probeCenter = origin + new Vector3(op.center.x, op.bottom + op.height * 0.5f, op.center.z);
                    Vector3 halfExtents = new Vector3(Mathf.Min(0.25f, op.width * 0.35f), op.height * 0.4f, op.depth * 0.6f + 0.15f);
                    Collider[] hits = Physics.OverlapBox(probeCenter, halfExtents, Quaternion.Euler(0f, op.rotationY, 0f));
                    if (hits.Length > 0)
                    {
                        var names = new List<string>();
                        foreach (Collider h in hits) names.Add(h.gameObject.name);
                        blockedDoors.Add($"{op.id} ({op.center.x:F2},{op.center.z:F2}) hit [{string.Join(", ", names)}]");
                    }
                }
            }
            check(blockedDoors.Count == 0, "All 9 real kroki door passages clear of wall colliders" + (blockedDoors.Count > 0 ? ": " + string.Join("; ", blockedDoors) : ""));

            return new { passed = checks.Count, checks, warnings };
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            Physics.SyncTransforms();
        }
    }
}
#endif
