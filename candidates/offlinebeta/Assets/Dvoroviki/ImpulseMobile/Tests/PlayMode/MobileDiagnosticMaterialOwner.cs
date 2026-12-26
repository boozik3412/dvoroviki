#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.PlayMode
{
    // Test fixture owns this material and both neutral SRVs; MobileDqPrototype borrows it.
    public sealed class MobileDiagnosticMaterialOwner : IDisposable
    {
        private GraphicsBuffer? neutralDq;
        private GraphicsBuffer? neutralPost;
        private bool disposed;

        public MobileDiagnosticMaterialOwner(Shader shader, Color color)
        {
            Material = new Material(shader ?? throw new ArgumentNullException(nameof(shader)));
            try
            {
                neutralDq = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 82, 16);
                neutralPost = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, 12);
                neutralDq.SetData(new Vector4[82]);
                neutralPost.SetData(new Vector3[1]);
                Material.SetColor("_BaseColor", color);
                Material.SetBuffer("_DQPalette", neutralDq);
                Material.SetBuffer("_PostNormalPalette", neutralPost);
                Material.SetFloat("_UseDQ", 0f);
                Material.SetFloat("_UsePostNormals", 0f);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public Material Material { get; }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (Application.isPlaying) UnityEngine.Object.Destroy(Material);
            else UnityEngine.Object.DestroyImmediate(Material);
            neutralDq?.Dispose();
            neutralPost?.Dispose();
        }
    }
}
