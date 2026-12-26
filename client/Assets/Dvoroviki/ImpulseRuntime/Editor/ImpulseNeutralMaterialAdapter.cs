#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>
    /// Explicit neutral sidecar mapping. These nine names, source colors and image choices
    /// are from the pinned materials.json; raw FBX stock materials are never accepted.
    /// </summary>
    public static class ImpulseNeutralMaterialAdapter
    {
        public const string DerivedMaterialRoot =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Materials";
        public const string ShaderName = "Dvoroviki/ImpulseNeutralPBR";
        public const string HairName = "Neutral_Impulse_Hair_Reference_PBR";

        private sealed class Recipe
        {
            internal Recipe(string name, string albedo, string roughness,
                Color solid, float constantRoughness, bool cullBack = false,
                bool hair = false)
            {
                Name = name; Albedo = albedo; Roughness = roughness;
                Solid = solid; ConstantRoughness = constantRoughness;
                CullBack = cullBack; Hair = hair;
            }
            internal string Name { get; }
            internal string Albedo { get; }
            internal string Roughness { get; }
            internal Color Solid { get; }
            internal float ConstantRoughness { get; }
            internal bool CullBack { get; }
            internal bool Hair { get; }
        }

        private static readonly Recipe[] Recipes =
        {
            new Recipe(HairName,
                "Color_07f59ce418c1_c7c781d4cb.jpg",
                string.Empty, Color.white, .5f, cullBack: true, hair: true),
            new Recipe("Neutral_ART023_Impulse_Base_Skin_And_Neutral_Underlayer",
                "skin_albedo_000.png_68ff1f4cb4.png",
                "skin_roughness_000.png_cb74d3cb71.png", Color.white, .5f),
            // The frozen neutral albedo_Blend factor is zero: source A is selected.
            new Recipe("Neutral_ART023_Impulse_Oral_Inner_Surface",
                "inner_albedo_000.png_3841c10a4f.png",
                "inner_roughness_000.png_e5e8d95a5e.png", Color.white, .5f),
            new Recipe("Neutral_ART023_Impulse_ART019_OralSkin_Derived",
                "lip_albedo_000.png_54b3e3da47.png",
                "lip_roughness_000.png_376e5b0d43.png", Color.white, .5f),
            new Recipe("Neutral_ART023_Impulse_ART019_OralInner_Derived",
                "lip_inner_albedo_000.png_4434bf66ca.png",
                "lip_inner_roughness_000.png_ae271f49fa.png", Color.white, .5f),
            new Recipe("Neutral_ART023_Impulse_Oral_Cavity", string.Empty, string.Empty,
                new Color(.016f, .002f, .004f, 1f), .65f),
            new Recipe("Neutral_ART023_Impulse_Teeth_Ivory", string.Empty, string.Empty,
                new Color(.78f, .735f, .645f, 1f), .34f),
            new Recipe("Neutral_ART023_Impulse_ART021_Tongue", string.Empty, string.Empty,
                new Color(.47f, .115f, .13f, 1f), .43f),
            new Recipe("Neutral_ART023_Impulse_Oral_Gum", string.Empty, string.Empty,
                new Color(.25f, .055f, .055f, 1f), .5f)
        };

        public static IReadOnlyDictionary<string, Material> CreateFreshMaterials()
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
                throw new InvalidOperationException("Owned Impulse neutral shader did not import.");
            if (AssetDatabase.IsValidFolder(DerivedMaterialRoot))
                throw new IOException("Fresh derived material directory is required.");
            const string art = "Assets/Dvoroviki/ImpulseRuntime/Art";
            string derived = art + "/Derived";
            if (AssetDatabase.IsValidFolder(derived))
                throw new IOException("Fresh derived Art directory is required.");
            if (!AssetDatabase.IsValidFolder(art))
                throw new IOException("Pinned Art input root is missing.");
            AssetDatabase.CreateFolder(art, "Derived");
            AssetDatabase.CreateFolder(derived, "Materials");
            var result = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (Recipe recipe in Recipes)
            {
                string path = DerivedMaterialRoot + "/" + recipe.Name + ".mat";
                if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null ||
                    File.Exists(AbsoluteAssetPath(path)))
                    throw new IOException("Derived material target is occupied: " + recipe.Name);
                var material = new Material(shader) { name = recipe.Name };
                material.SetColor("_BaseColor", recipe.Solid);
                material.SetFloat("_Roughness", recipe.ConstantRoughness);
                material.SetFloat("_CullMode", recipe.CullBack ? 2f : 0f);
                if (recipe.Albedo.Length != 0)
                {
                    material.SetTexture("_BaseMap", RequireTexture(recipe.Albedo));
                    material.SetFloat("_UseBaseMap", 1f);
                }
                if (recipe.Roughness.Length != 0)
                {
                    material.SetTexture("_RoughnessMap", RequireTexture(recipe.Roughness));
                    material.SetFloat("_UseRoughnessMap", 1f);
                }
                if (recipe.Hair)
                {
                    material.SetFloat("_HairMode", 1f);
                    material.SetTexture("_ORMMap", RequireTexture(
                        "ORM_07f59ce418c1_401c8bcbe6.jpg"));
                    material.SetFloat("_UseORMMap", 1f);
                    material.SetTexture("_NormalMap", RequireTexture(
                        "NormalGL_07f59ce418c1_df1d4d0d32.png"));
                    material.SetFloat("_UseNormalMap", 1f);
                    material.SetColor("_MainHairColor", new Color(.08f, .028f, .01f, 1f));
                    material.SetColor("_AccentHairColor", new Color(.018f, .45f, .65f, 1f));
                }
                AssetDatabase.CreateAsset(material, path);
                result.Add(recipe.Name, material);
            }
            AssetDatabase.SaveAssets();
            return result;
        }

        public static bool IsKnownMaterial(string name)
        {
            foreach (Recipe recipe in Recipes)
                if (string.Equals(recipe.Name, name, StringComparison.Ordinal)) return true;
            return false;
        }

        private static Texture2D RequireTexture(string file)
        {
            string path = ImpulseNeutralImportPolicy.TextureRoot + file;
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) throw new IOException("Pinned neutral texture did not import: " + file);
            return texture;
        }

        private static string AbsoluteAssetPath(string path)
        {
            if (!path.StartsWith("Assets/Dvoroviki/ImpulseRuntime/Art/Derived/Materials/",
                StringComparison.Ordinal) || path.Contains(".."))
                throw new IOException("Derived material path leaves owned Art.");
            return Path.GetFullPath(Path.Combine(Application.dataPath,
                path.Substring("Assets/".Length)));
        }
    }
}
