#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.ImpulseRuntime
{
    /// <summary>
    /// Optional, scene-referenced neutral static model. An Editor import step must verify
    /// source-file pins before saving this asset; a digest string alone is not proof.
    /// </summary>
    public sealed class ImpulseNeutralBinding : ScriptableObject
    {
        [SerializeField] private GameObject? neutralPrefab;
        [SerializeField] private string sourceFbxSha256 = string.Empty;
        [SerializeField] private string bodyRootPath = string.Empty;
        [SerializeField] private string hairRootPath = string.Empty;
        [SerializeField] private Vector3 viewDirection = Vector3.forward;

        public GameObject? NeutralPrefab => neutralPrefab;
        public string SourceFbxSha256 => sourceFbxSha256;
        public string BodyRootPath => bodyRootPath;
        public string HairRootPath => hairRootPath;
        public Vector3 ViewDirection => viewDirection;

        public void Configure(GameObject prefab, string fbxSha256, string bodyPath,
            string hairPath, Vector3 cameraDirection)
        {
            neutralPrefab = prefab;
            sourceFbxSha256 = fbxSha256;
            bodyRootPath = bodyPath;
            hairRootPath = hairPath;
            viewDirection = cameraDirection;
            if (!TryValidate(out string reason))
                throw new ArgumentException("Invalid neutral preview binding: " + reason);
        }

        public bool TryValidate(out string reason)
        {
            if (neutralPrefab == null) { reason = "missing_prefab"; return false; }
            if (!IsLowerSha256(sourceFbxSha256)) { reason = "unverified_fbx_pin"; return false; }
            if ((bodyRootPath != "." && !ValidNodePath(bodyRootPath)) ||
                !ValidNodePath(hairRootPath) ||
                string.Equals(bodyRootPath, hairRootPath, StringComparison.Ordinal))
            { reason = "body_hair_paths"; return false; }
            if (!Finite(viewDirection.x) || !Finite(viewDirection.y) ||
                !Finite(viewDirection.z) || viewDirection.sqrMagnitude < 0.01f ||
                Mathf.Abs(Vector3.Dot(viewDirection.normalized, Vector3.up)) > 0.98f)
            { reason = "camera_direction"; return false; }

            Transform body = bodyRootPath == "." ? neutralPrefab.transform :
                neutralPrefab.transform.Find(bodyRootPath);
            Transform hair = neutralPrefab.transform.Find(hairRootPath);
            if (body == null || hair == null || body == hair || body.IsChildOf(hair))
            { reason = "body_hair_separation"; return false; }
            int bodyCount = 0;
            int hairCount = 0;
            foreach (Component component in neutralPrefab.GetComponentsInChildren<Component>(true))
            {
                // The first preview is an evaluated static bake. No scripts, animated skin,
                // embedded cameras, lights or foreign behaviour may execute in the UI fixture.
                if (component == null || !(component is Transform) &&
                    !(component is MeshFilter) && !(component is MeshRenderer))
                { reason = "non_static_component"; return false; }
                if (!(component is MeshRenderer renderer)) continue;
                if (!renderer.gameObject.activeSelf)
                { reason = "inactive_renderer"; return false; }
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                Mesh? mesh = filter == null ? null : filter.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0 ||
                    renderer.sharedMaterials.Length < mesh.subMeshCount)
                { reason = "mesh_or_material_missing"; return false; }
                bool hasIndices = false;
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                {
                    if (mesh.GetTopology(submesh) != MeshTopology.Triangles)
                    { reason = "non_triangle_mesh"; return false; }
                    if (mesh.GetIndexCount(submesh) > 0) hasIndices = true;
                }
                if (!hasIndices) { reason = "mesh_empty"; return false; }
                foreach (Material material in renderer.sharedMaterials)
                    if (material == null || material.shader == null)
                    { reason = "material_missing"; return false; }
                if (renderer.transform.IsChildOf(hair)) hairCount++;
                else if (renderer.transform.IsChildOf(body)) bodyCount++;
                else { reason = "unclassified_mesh"; return false; }
            }
            if (bodyCount == 0 || hairCount == 0)
            { reason = "body_or_hair_empty"; return false; }
            reason = string.Empty;
            return true;
        }

        public static bool IsLowerSha256(string? value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (char digit in value)
                if (!(digit >= '0' && digit <= '9') && !(digit >= 'a' && digit <= 'f'))
                    return false;
            return true;
        }

        private static bool ValidNodePath(string? value) =>
            !string.IsNullOrWhiteSpace(value) && !value.StartsWith("/", StringComparison.Ordinal) &&
            !value.EndsWith("/", StringComparison.Ordinal) &&
            !value.Contains("..") && !value.Contains("\\") && !value.Contains("//");

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
