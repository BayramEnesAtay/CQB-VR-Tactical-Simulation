using System;
using System.Linq;
using CQB.Rescue;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CQB.Editor
{
    public static class RescueNpcRenderingSetup
    {
        const string Output = "Assets/_Project/HostageRescue/";
        const string RifleSource = "Assets/ThirdParty/Low Poly Weapons VOL.1/Prefabs/AK74.prefab";

        public static void Optimize()
        {
            var diffuse = ConfigureTexture(Output + "EnemyDiffuse.png", false, 2048);
            var normal = ConfigureTexture(Output + "EnemyNormal.png", true, 1024);
            var material = AssetDatabase.LoadAssetAtPath<Material>(Output + "ScenarioNpc.mat");
            if (!material)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) throw new InvalidOperationException("URP Lit shader missing.");
                material = new Material(shader) { name = "ScenarioNpc" };
                AssetDatabase.CreateAsset(material, Output + "ScenarioNpc.mat");
            }
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BaseMap", diffuse);
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Smoothness", 0.24f);
            material.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(material);

            var rifleSource = AssetDatabase.LoadAssetAtPath<GameObject>(RifleSource);
            var parts = rifleSource.GetComponentsInChildren<MeshFilter>(true);
            var rifleMaterial = parts[0].GetComponent<MeshRenderer>().sharedMaterial;
            if (parts.Length < 2 || parts.Any(part => !part.sharedMesh || part.sharedMesh.subMeshCount != 1 ||
                part.GetComponent<MeshRenderer>().sharedMaterial != rifleMaterial))
                throw new InvalidOperationException("Rifle parts must use one shared material and one submesh each.");

            var combined = AssetDatabase.LoadAssetAtPath<Mesh>(Output + "NpcRifleMesh.asset");
            if (!combined)
            {
                combined = new Mesh { name = "NpcRifleMesh" };
                var local = rifleSource.transform.worldToLocalMatrix;
                var instances = parts.Select(part => new CombineInstance
                {
                    mesh = part.sharedMesh,
                    transform = local * part.transform.localToWorldMatrix
                }).ToArray();
                combined.CombineMeshes(instances, true, true, false);
                combined.RecalculateBounds();
                AssetDatabase.CreateAsset(combined, Output + "NpcRifleMesh.asset");
            }
            long sourceTriangles = parts.Sum(part => (long)part.sharedMesh.GetIndexCount(0) / 3);
            if (combined.subMeshCount != 1 || combined.GetIndexCount(0) / 3 != sourceTriangles)
                throw new InvalidOperationException("Combined rifle did not preserve the source triangles.");

            var root = PrefabUtility.LoadPrefabContents(Output + "ScenarioNpc.prefab");
            try
            {
                var skin = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                skin.sharedMaterial = material;
                PrefabUtility.RecordPrefabInstancePropertyModifications(skin);

                var animator = root.GetComponentInChildren<Animator>(true);
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var visual = hand.Find("NPC Rifle");
                var oldMuzzle = visual.Find("NPC Muzzle");
                if (!visual.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh != combined)
                {
                    var replacement = new GameObject("NPC Rifle");
                    replacement.transform.SetParent(hand, false);
                    replacement.transform.localPosition = visual.localPosition;
                    replacement.transform.localRotation = visual.localRotation;
                    replacement.transform.localScale = visual.localScale;
                    replacement.AddComponent<MeshFilter>().sharedMesh = combined;
                    var renderer = replacement.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = rifleMaterial;

                    var muzzle = new GameObject("NPC Muzzle").transform;
                    muzzle.SetParent(replacement.transform, false);
                    muzzle.localPosition = oldMuzzle.localPosition;
                    muzzle.localRotation = oldMuzzle.localRotation;
                    root.GetComponent<EnemyCombat>().Configure(muzzle, root.GetComponent<WeaponAudio>());
                    root.GetComponent<EnemyAnimation>().ConfigureWeapon(replacement.transform);
                    Object.DestroyImmediate(visual.gameObject);
                }
                PrefabUtility.SaveAsPrefabAsset(root, Output + "ScenarioNpc.prefab");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            Debug.Log($"NPC RENDER OPTIMIZATION PASS: rifle {parts.Length} to 1 renderer, {sourceTriangles} triangles preserved; original diffuse and normal maps, Android ASTC 6x6");
        }

        static Texture2D ConfigureTexture(string path, bool normal, int size)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing extracted model texture: " + path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.isReadable = false;
            importer.mipmapEnabled = true;
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = size;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
