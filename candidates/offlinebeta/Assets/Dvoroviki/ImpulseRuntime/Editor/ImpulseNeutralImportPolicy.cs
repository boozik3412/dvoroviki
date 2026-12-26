using System;
using UnityEditor;

namespace Dvoroviki.ImpulseRuntime.Editor
{
    /// <summary>Only these exact owned art paths receive source-preserving import settings.</summary>
    public sealed class ImpulseNeutralImportPolicy : AssetPostprocessor
    {
        public const string FbxPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Impulse_Neutral.fbx";
        public const string Repair30FbxPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Home29/Repair30/Impulse_Home29_Invite_Static.fbx";
        public const string Armfix31FbxPath =
            "Assets/Dvoroviki/ImpulseRuntime/Art/Home31/Armfix31/Impulse_Home29_Invite_Static.fbx";
        public const string TextureRoot =
            "Assets/Dvoroviki/ImpulseRuntime/Art/textures/";

        private void OnPreprocessModel()
        {
            if (!string.Equals(assetPath, FbxPath, StringComparison.Ordinal) &&
                !string.Equals(assetPath, Repair30FbxPath, StringComparison.Ordinal) &&
                !string.Equals(assetPath, Armfix31FbxPath, StringComparison.Ordinal)) return;
            var model = (ModelImporter)assetImporter;
            // Preserve the 26 source mesh identities; do not split large Repair30 meshes into 16-bit parts.
            if (string.Equals(assetPath, Repair30FbxPath, StringComparison.Ordinal) ||
                string.Equals(assetPath, Armfix31FbxPath, StringComparison.Ordinal))
            {
                model.indexFormat = ModelImporterIndexFormat.UInt32;
                // Distinct source vertices at identical positions carry different UV/normal seams.
                model.weldVertices = false;
                // importAnimation=false disables clips, but Legacy still generates Animation.
                model.animationType = ModelImporterAnimationType.None;
            }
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
