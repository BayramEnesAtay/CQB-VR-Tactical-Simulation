#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class FloorPlanMaterialSetup
{
    public const string WallConcreteMatPath = "Assets/_Project/Materials/CQB_Wall_Concrete.mat";
    public const string WallPlasterMatPath = "Assets/_Project/Materials/CQB_Wall_Plaster.mat";
    public const string FloorConcreteMatPath = "Assets/_Project/Materials/CQB_Floor_Concrete.mat";
    public const string RailingSteelMatPath = "Assets/_Project/Materials/CQB_Railing_Steel.mat";

    private const string ConcreteWallDiff = "Assets/_Project/Textures/Duvar/concrete_slab_wall_02_diff_2k 1.png";
    private const string ConcreteWallNorm = "Assets/_Project/Textures/Duvar/concrete_slab_wall_02_nor_dx_2k 1.png";
    private const string PlasterDiff = "Assets/_Project/Textures/Yer/white_stucco_02_diff_2k.png";
    private const string PlasterNorm = "Assets/_Project/Textures/Yer/white_stucco_02_nor_dx_2k.png";
    private const string FloorGravelDiff = "Assets/_Project/Textures/Yer/gravel_embedded_concrete_02_diff_2k.png";
    private const string FloorGravelNorm = "Assets/_Project/Textures/Yer/gravel_embedded_concrete_02_nor_dx_2k.png";
    private const string FloorCrackedNorm = "Assets/_Project/Textures/Yer/cracked_concrete_nor_dx_2k.png";

    public static object EnsureTacticalMaterials()
    {
        List<string> updatedTextures = new List<string>();
        string[] normalMaps = { ConcreteWallNorm, PlasterNorm, FloorGravelNorm, FloorCrackedNorm };
        string[] diffuseMaps = { ConcreteWallDiff, PlasterDiff, FloorGravelDiff };

        foreach (string path in normalMaps)
        {
            if (ConfigureTextureImporter(path, true))
                updatedTextures.Add(path);
        }

        foreach (string path in diffuseMaps)
        {
            if (ConfigureTextureImporter(path, false))
                updatedTextures.Add(path);
        }

        Material wallConcrete = CreateOrUpdateLitMaterial(
            WallConcreteMatPath,
            ConcreteWallDiff,
            ConcreteWallNorm,
            new Color(0.84f, 0.83f, 0.81f, 1f),
            0.65f,
            0.0f,
            0.18f
        );

        Material wallPlaster = CreateOrUpdateLitMaterial(
            WallPlasterMatPath,
            PlasterDiff,
            PlasterNorm,
            new Color(0.86f, 0.85f, 0.82f, 1f),
            0.50f,
            0.0f,
            0.14f
        );

        Material floorConcrete = CreateOrUpdateLitMaterial(
            FloorConcreteMatPath,
            FloorGravelDiff,
            FloorGravelNorm,
            new Color(0.70f, 0.70f, 0.69f, 1f),
            0.55f,
            0.0f,
            0.22f
        );

        Material railingSteel = CreateOrUpdateLitMaterial(
            RailingSteelMatPath,
            null,
            null,
            new Color(0.26f, 0.28f, 0.30f, 1f),
            0.0f,
            0.45f,
            0.38f
        );

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return new
        {
            updatedTextures,
            materials = new[]
            {
                AssetDatabase.GetAssetPath(wallConcrete),
                AssetDatabase.GetAssetPath(wallPlaster),
                AssetDatabase.GetAssetPath(floorConcrete),
                AssetDatabase.GetAssetPath(railingSteel),
            }
        };
    }

    private static bool ConfigureTextureImporter(string assetPath, bool isNormalMap)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return false;

        bool changed = false;
        TextureImporterType desiredType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != desiredType)
        {
            importer.textureType = desiredType;
            changed = true;
        }
        bool desiredSrgb = !isNormalMap;
        if (importer.sRGBTexture != desiredSrgb)
        {
            importer.sRGBTexture = desiredSrgb;
            changed = true;
        }
        if (importer.anisoLevel != 8)
        {
            importer.anisoLevel = 8;
            changed = true;
        }
        if (importer.wrapMode != TextureWrapMode.Repeat)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            changed = true;
        }

        if (changed)
            importer.SaveAndReimport();

        return changed;
    }

    private static Material CreateOrUpdateLitMaterial(
        string matPath,
        string diffusePath,
        string normalPath,
        Color baseColor,
        float bumpScale,
        float metallic,
        float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            throw new System.Exception("Universal Render Pipeline/Lit shader not found.");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        // Never leave a grayscale roughness map plugged into URP's MetallicGlossMap.
        mat.SetTexture("_MetallicGlossMap", null);
        mat.DisableKeyword("_METALLICSPECGLOSSMAP");

        Texture2D diffTex = !string.IsNullOrEmpty(diffusePath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath) : null;
        mat.SetTexture("_BaseMap", diffTex);
        mat.SetTextureScale("_BaseMap", Vector2.one);
        mat.SetTextureOffset("_BaseMap", Vector2.zero);

        Texture2D normTex = !string.IsNullOrEmpty(normalPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) : null;
        mat.SetTexture("_BumpMap", normTex);
        if (normTex != null)
        {
            mat.SetFloat("_BumpScale", bumpScale);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.DisableKeyword("_NORMALMAP");
        }

        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
#endif
