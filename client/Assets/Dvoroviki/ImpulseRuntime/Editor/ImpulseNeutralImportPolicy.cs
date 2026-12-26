using System;
using UnityEditor;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>Only these exact owned art paths receive source-preserving import settings.</summary>
    public sealed class ImpulseNeutralImportPolicy : AssetPostprocessor
    {
        public const string FbxPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Impulse_Neutral.fbx";
        public const string TextureRoot =
            "Assets/Dvoroviki/ImpulseRuntime/Art/textures/";

        private void OnPreprocessModel()
        {
            if (!string.Equals(assetPath, FbxPath, StringComparison.Ordinal)) return;
            var model = (ModelImporter)assetImporter;
            model.importNormals = ModelImporterNormals.Import;
            model.meshCompression = ModelImporterMeshCompression.Off;
            model.generateSecondaryUV = false; // UV2 is the signed ART025 region mask.
            model.isReadable = true; // Exact Editor correspondence gate needs vertex data.
            model.importAnimation = false; // This candidate is evaluated static neutral only.
            model.importCameras = false;
            model.importLights = false;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TextureRoot, StringComparison.Ordinal)) return;
            var texture = (TextureImporter)assetImporter;
            string name = assetPath.Substring(TextureRoot.Length);
            bool normal = name.StartsWith("NormalGL_", StringComparison.Ordinal);
            bool orm = name.StartsWith("ORM_", StringComparison.Ordinal);
            bool roughness = name.IndexOf("roughness", StringComparison.OrdinalIgnoreCase) >= 0;
            texture.sRGBTexture = !normal && !orm && !roughness;
            texture.textureType = normal ? TextureImporterType.NormalMap :
                TextureImporterType.Default;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.maxTextureSize = name.StartsWith("Color_", StringComparison.Ordinal) ?
                8192 : normal || orm ? 4096 : 2048;
            texture.mipmapEnabled = true;
        }
    }
}
