#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Dvoroviki.ImpulseMobile;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime
{
    [Serializable] public sealed class Home33File
    {
        public string path = string.Empty;
        public string sha256 = string.Empty;
        public long bytes;
    }
    [Serializable] public sealed class Home33Materials { public Material[] slots = Array.Empty<Material>(); }

    // Materializer supplies exact producer pins. No machine-specific path is stored in the asset.
    [CreateAssetMenu(menuName = "Dvoroviki/Home33 Idle Binding")]
    public sealed class Home33IdleBinding : ScriptableObject
    {
        public string packageSha256 = string.Empty;
        public Home33File[] files = Array.Empty<Home33File>();
        public string bodyManifestSha256 = string.Empty;
        public string triangleManifestSha256 = string.Empty;
        public string normalMapSha256 = string.Empty;
        public string[] normalFrameSha256 = Array.Empty<string>();
        public int normalVectorCount;
        public int otherNormalVectorCount;
        public string otherNormalMapSha256 = string.Empty;
        public string[] otherNormalFrameSha256 = Array.Empty<string>();
        public Matrix4x4[] otherCapturedMeshWorld = Array.Empty<Matrix4x4>();
        public int headBone;
        public Matrix4x4 hairRestInUnityStage = Matrix4x4.identity;
        public Matrix4x4 capturedBodyMeshWorld = Matrix4x4.identity;
        public Bounds fullLoopBounds; // Conservative renderer culling bounds, including producer padding.
        public Bounds framingBounds; // Same actual CalmB union before the culling-only padding.
        public Vector3 viewDirection = new Vector3(0, 0, 1);
        public Home33Materials[] bodyMaterials = Array.Empty<Home33Materials>();
        public Mesh? canonicalHair;
        public Material[] hairMaterials = Array.Empty<Material>();
        public Shader? bodyShader, hairShader, diagnosticShader;

        public void Validate()
        {
            if (!ValidSha(packageSha256) || !ValidSha(bodyManifestSha256) ||
                !ValidSha(triangleManifestSha256) || !ValidSha(normalMapSha256) ||
                files.Length < 250 || files.Length > 300 || normalFrameSha256.Length != 120 ||
                normalVectorCount < 1 || normalVectorCount > 354188 || bodyMaterials.Length != 25 ||
                otherNormalVectorCount < 1 || otherNormalVectorCount > 47073 ||
                !ValidSha(otherNormalMapSha256) || otherNormalFrameSha256.Length != 120 ||
                otherCapturedMeshWorld.Length != 24 ||
                canonicalHair == null || hairMaterials.Length != canonicalHair.subMeshCount ||
                bodyShader == null || hairShader == null || diagnosticShader == null ||
                !Finite(fullLoopBounds.center) || !Finite(fullLoopBounds.size) ||
                fullLoopBounds.size.x <= 0 || fullLoopBounds.size.y <= 0 || fullLoopBounds.size.z <= 0 ||
                !Finite(framingBounds.center) || !Finite(framingBounds.size) ||
                framingBounds.size.x <= 0 || framingBounds.size.y <= 0 || framingBounds.size.z <= 0 ||
                !fullLoopBounds.Contains(framingBounds.min) || !fullLoopBounds.Contains(framingBounds.max) ||
                !Finite(viewDirection) || viewDirection.sqrMagnitude < .5f)
                throw new InvalidDataException("Home33 binding is incomplete.");
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (Home33File file in files)
            {
                if (file == null || !ValidPath(file.path) || !paths.Add(file.path) ||
                    !ValidSha(file.sha256) || file.bytes < 1 || file.bytes > 64L * 1024 * 1024)
                    throw new InvalidDataException("Home33 file pin is invalid.");
                total = checked(total + file.bytes);
            }
            if (total > 512L * 1024 * 1024) throw new InvalidDataException("Home33 package size limit.");
            foreach (string sha in normalFrameSha256)
                if (!ValidSha(sha)) throw new InvalidDataException("Home33 normal frame pin.");
        }

        public Home33DqActor CreateActor(string root, Transform stage)
        {
            using var steps = CreateActorSteps(root, stage);
            while (steps.MoveNext()) if (steps.Current != null) return steps.Current;
            throw new InvalidDataException("Home33 actor preparation did not produce an actor.");
        }

        // Same verified loaders and geometry law, with explicit yield points for the Home owner.
        // Disposing this enumerator cancels partial preparation and closes the geometry package.
        public IEnumerator<Home33DqActor?> CreateActorSteps(string root, Transform stage)
        {
            Validate();
            string bodyRoot = Path.Combine(root, "body");
            MobilePosePackage poses = MobilePoseLoader.LoadInterchange(bodyRoot, bodyManifestSha256);
            yield return null;
            using MobileGeometryPackage geometry = MobileGeometryReader.Open(bodyRoot, bodyManifestSha256);
            yield return null;
            var sources = new MobileMeshSource[25];
            var materials = new Material[25][];
            for (int i = 0; i < sources.Length; i++)
            {
                sources[i] = MobileMeshSourceReader.Load(geometry, i);
                materials[i] = bodyMaterials[i].slots;
                yield return null;
            }
            var triangles = MobileSparseTrianglePatch.Open(Path.Combine(root, "triangles"),
                triangleManifestSha256, geometry, sources[0]);
            yield return null;
            string normalRoot = Path.Combine(root, "normals");
            var normals = new Home33NormalFrames(normalRoot, normalFrameSha256, normalVectorCount,
                File.ReadAllBytes(Path.Combine(normalRoot, "normal-map.u32.bin")), normalMapSha256);
            yield return null;
            string otherRoot = Path.Combine(root, "other-normals");
            var otherMatrices = new Matrix4x4[24];
            for (int i = 0; i < 24; i++)
                otherMatrices[i] = (poses.CoordinateBasis * otherCapturedMeshWorld[i]).inverse.transpose;
            var otherNormals = new Home33NormalFrames(otherRoot, otherNormalFrameSha256, otherNormalVectorCount,
                File.ReadAllBytes(Path.Combine(otherRoot, "normal-map.u32.bin")), otherNormalMapSha256,
                47073);
            yield return null;
            yield return new Home33DqActor(poses, sources, stage, materials, bodyShader!, diagnosticShader!,
                hairShader!, normals, otherNormals, canonicalHair!, hairMaterials, headBone, hairRestInUnityStage,
                capturedBodyMeshWorld, otherMatrices, fullLoopBounds, triangles);
        }
        public static bool ValidSha(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char c in value) if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }
        private static bool ValidPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length > 160 || Path.IsPathRooted(path)) return false;
            foreach (char c in path)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_' || c == '.' || c == '/')) return false;
            foreach (string segment in path.Split('/'))
                if (segment.Length == 0 || segment == "." || segment == "..") return false;
            return true;
        }
        private static bool Finite(Vector3 p) => !(float.IsNaN(p.x) || float.IsInfinity(p.x) ||
            float.IsNaN(p.y) || float.IsInfinity(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.z));
    }
}
