#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

internal static class TirWeaponRackLayout
{
    private const string GridPrefabPath =
        "Assets/Tirgames/ShootingRangeInteriors/Models/Interior/Grids/Prefabs/Grid01.prefab";
    private const string TablePrefabPath =
        "Assets/Tirgames/ShootingRangeInteriors/Models/Interior/Tables/Prefabs/TableLong1.prefab";
    private const string MarkerMaterialPath =
        "Assets/Tirgames/ShootingRangeInteriors/Materials/Plastic/PlasticYellow1.mat";

    // Measured on the rear face of ShootingRange01 at the environment origin.
    private const float RearWallX = -16.376f;

    internal static bool Place(Transform environment, IEnumerable<GameObject> weapons)
    {
        var grabs = weapons.Select(weapon => weapon.GetComponent<XRGrabInteractable>())
            .Where(grab => grab != null).ToArray();
        var rifles = grabs.Where(grab => grab.name.StartsWith("AK74")).ToArray();
        var pistols = grabs.Where(grab => grab.name.StartsWith("M1911")).ToArray();
        if (environment == null || rifles.Length != 1 || pistols.Length != 2)
            return false;

        var gridPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GridPrefabPath);
        var tablePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TablePrefabPath);
        if (gridPrefab == null || tablePrefab == null)
            return false;

        var rack = new GameObject("Rear Wall Weapon Rack").transform;
        rack.SetParent(environment, false);
        rack.localPosition = new Vector3(RearWallX, 1.31f, -1.24f);
        PlaceFixtures(rack, gridPrefab, tablePrefab);

        var rifleSocket = AddSocket(rack, "AK74 Socket", -0.96f, 1.05f, rifles[0], rifles);
        AddSocket(rack, "M1911 Left Socket", 0.24f, 0.45f, pistols[0], pistols);
        var pistolSocket = AddSocket(rack, "M1911 Right Socket", 1.02f, 0.45f, pistols[1], pistols);
        var markerMaterial = AssetDatabase.LoadAssetAtPath<Material>(MarkerMaterialPath);
        AddEmptySocket(rack, rifleSocket, "AK74 Spare Socket", 2.05f, markerMaterial);
        AddEmptySocket(rack, pistolSocket, "M1911 Spare Socket", 3.17f, markerMaterial);
        return true;
    }

    private static void PlaceFixtures(Transform rack, GameObject gridPrefab, GameObject tablePrefab)
    {
        // Range 1's Props placements expressed relative to this rack.
        float[] gridOffsets = { -1.961f, -0.254f, 1.478f, 3.185f };
        var gridRotation = Quaternion.Euler(0f, 90f, 0f);
        for (int i = 0; i < gridOffsets.Length; i++)
        {
            var grid = PlaceFixture(rack, gridPrefab, $"Grid01 ({i + 1})",
                new Vector3(0.012f, 0.47f, gridOffsets[i]), gridRotation);
            // The wall already provides collision. The grid's solid box obstructs grabbing through it.
            var collider = grid.GetComponent<BoxCollider>();
            collider.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        }

        var tableRotation = Quaternion.Euler(-90f, 0f, 0f);
        PlaceFixture(rack, tablePrefab, "TableLong1 (1)",
            new Vector3(0.294153f, -1.2875f, -0.033f), tableRotation);
        PlaceFixture(rack, tablePrefab, "TableLong1 (2)",
            new Vector3(0.294153f, -1.287f, 3.972f), tableRotation);
    }

    private static GameObject PlaceFixture(Transform rack, GameObject prefab, string name,
        Vector3 position, Quaternion rotation)
    {
        var fixture = (GameObject)PrefabUtility.InstantiatePrefab(prefab, rack);
        fixture.name = name;
        fixture.transform.SetLocalPositionAndRotation(position, rotation);
        PrefabUtility.RecordPrefabInstancePropertyModifications(fixture);
        PrefabUtility.RecordPrefabInstancePropertyModifications(fixture.transform);
        return fixture;
    }

    private static XRSocketInteractor AddSocket(Transform rack, string name, float offset, float width,
        XRGrabInteractable initialWeapon, XRGrabInteractable[] allowedWeapons)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(rack, false);
        holder.transform.localPosition = new Vector3(0.21f, 0f, offset);

        var weapon = initialWeapon.transform;
        weapon.SetPositionAndRotation(holder.transform.position, rack.rotation);
        var meshes = weapon.GetComponentsInChildren<MeshRenderer>()
            .Where(renderer => renderer.enabled && renderer.TryGetComponent<MeshFilter>(out _))
            .ToArray();
        var bounds = meshes[0].bounds;
        foreach (var mesh in meshes)
            bounds.Encapsulate(mesh.bounds);

        var center = holder.transform.position;
        var wallClearance = rack.TransformPoint(new Vector3(0.15f, 0f, offset));
        var correction = rack.InverseTransformVector(center - bounds.center);
        correction.x = Vector3.Dot(wallClearance - bounds.center, rack.right) + bounds.extents.x;
        weapon.position += rack.TransformVector(correction);

        var volume = holder.AddComponent<BoxCollider>();
        volume.isTrigger = true;
        volume.size = new Vector3(0.42f, 0.35f, width);
        var socket = holder.AddComponent<XRSocketInteractor>();
        var grip = initialWeapon.attachTransform != null ? initialWeapon.attachTransform : weapon;
        var attach = new GameObject("Attach").transform;
        attach.SetParent(holder.transform, false);
        attach.SetPositionAndRotation(grip.position, grip.rotation);
        socket.attachTransform = attach;
        socket.startingSelectedInteractable = initialWeapon;
        socket.interactionLayers = initialWeapon.interactionLayers;

        var filter = holder.AddComponent<WeaponRackSocketFilter>();
        var serializedFilter = new SerializedObject(filter);
        var allowed = serializedFilter.FindProperty("allowedWeapons");
        allowed.arraySize = allowedWeapons.Length;
        for (int i = 0; i < allowedWeapons.Length; i++)
            allowed.GetArrayElementAtIndex(i).objectReferenceValue = allowedWeapons[i];
        serializedFilter.ApplyModifiedPropertiesWithoutUndo();
        socket.startingHoverFilters.Add(filter);
        socket.startingSelectFilters.Add(filter);
        return socket;
    }

    private static void AddEmptySocket(Transform rack, XRSocketInteractor template, string name,
        float offset, Material markerMaterial)
    {
        var socket = Object.Instantiate(template, rack, false);
        socket.name = name;
        var position = socket.transform.localPosition;
        position.z = offset;
        socket.transform.localPosition = position;
        socket.startingSelectedInteractable = null;

        var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.name = "Empty Socket Marker";
        marker.transform.SetParent(socket.transform, false);
        marker.transform.localPosition = new Vector3(-0.062f, -0.29f, 0f);
        marker.transform.localScale = new Vector3(0.1f, 0.035f, 0.15f);
        var renderer = marker.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = markerMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Object.DestroyImmediate(marker.GetComponent<BoxCollider>());
    }
}
#endif
