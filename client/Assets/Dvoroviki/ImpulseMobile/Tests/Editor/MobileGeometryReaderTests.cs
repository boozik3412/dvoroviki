#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobileGeometryReaderTests
    {
        [Test]
        public void PinnedGeometryUsesOwnedVerifiedCacheWithoutMutableExposure()
        {
            Fixture fixture=Fixture.Create(true);
            using MobileGeometryPackage package=MobileGeometryReader.Open(fixture.Root,fixture.ManifestHash);
            Assert.AreEqual(1,package.MeshCount);
            Assert.AreEqual(11,package.BufferCount);
            Assert.AreEqual("TestMesh",package.MeshName(0));
            Assert.AreEqual(3,package.Mesh(0).Vertices);
            Assert.IsFalse(package.HasNativeTrianglesForAllOriginalMeshes);
            CollectionAssert.IsEmpty(package.CopyMissingNativeTriangles());
            byte[] positions=package.CopyBuffer("TestMesh/positions");
            Assert.AreEqual(36,positions.Length);
            positions[0]=0xFF;
            Assert.AreNotEqual(0xFF,package.CopyBuffer("TestMesh/positions")[0]);
            Assert.AreEqual(36,package.VerifiedCacheBytes);
            MobileGeometryIndices.ValidateLoopVertices(package.CopyBuffer("TestMesh/loop_vertices"),3,3);
            MobileGeometryIndices.ValidateTriangleCorners(package.CopyBuffer("TestMesh/triangles_frame1"),3);
            MobileMeshSource source=MobileMeshSourceReader.Load(package,0);
            Assert.AreEqual(3,source.SourceVertexCount);
            Assert.AreEqual(3,source.CornerCount);
            Assert.AreEqual(1,source.TriangleCount);
            Assert.AreEqual(0,source.AuxiliaryEntries);

            byte[] changed=File.ReadAllBytes(fixture.GeometryPath);
            changed[0]^=1;
            File.WriteAllBytes(fixture.GeometryPath,changed);
            Assert.AreNotEqual(changed[0],package.CopyBuffer("TestMesh/positions")[0]);
            Assert.AreEqual(MobileLoadFailure.HashMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryReader.Open(fixture.Root,fixture.ManifestHash))!.Code);
            package.Dispose();
            Assert.Throws<ObjectDisposedException>(()=>package.CopyBuffer("TestMesh/positions"));
        }

        [Test]
        public void MissingNativeTrianglesStayAnExplicitGap()
        {
            Fixture fixture=Fixture.Create(false);
            using MobileGeometryPackage package=MobileGeometryReader.Open(fixture.Root,fixture.ManifestHash);
            Assert.AreEqual(1,package.MeshCount);
            CollectionAssert.AreEqual(new[]{"TestMesh"},package.CopyMissingNativeTriangles());
            Assert.IsFalse(package.HasNativeTrianglesForAllOriginalMeshes);
            Assert.Throws<ArgumentOutOfRangeException>(()=>package.CopyBuffer("TestMesh/triangles_frame1"));
        }

        [Test]
        public void DescriptorOverlapAndOversizedManifestRefuseBeforeGeometryUse()
        {
            Fixture overlap=Fixture.Create(true);
            overlap.RewriteManifest(overlap.ReadManifest().Replace("\"offset\":36,", "\"offset\":0,"));
            Assert.AreEqual(MobileLoadFailure.SchemaMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryReader.Open(overlap.Root,overlap.ManifestHash))!.Code);

            Fixture oversized=Fixture.Create(true);
            File.WriteAllBytes(oversized.ManifestPath,new byte[MobileGeometryReader.ManifestLimitBytes+1]);
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryReader.Open(oversized.Root,oversized.ManifestHash))!.Code);
        }

        [Test]
        public void WholeFileAndSliceHashesRemainIndependent()
        {
            Fixture fixture=Fixture.Create(true);
            byte[] changed=File.ReadAllBytes(fixture.GeometryPath);
            changed[0]^=1;
            File.WriteAllBytes(fixture.GeometryPath,changed);
            Assert.AreEqual(MobileLoadFailure.HashMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryReader.Open(fixture.Root,fixture.ManifestHash))!.Code);
            fixture.RepinWholeGeometry();
            using MobileGeometryPackage package=MobileGeometryReader.Open(fixture.Root,fixture.ManifestHash);
            Assert.AreEqual(MobileLoadFailure.HashMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    package.CopyBuffer("TestMesh/positions"))!.Code);
        }

        private sealed class Fixture
        {
            private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
            private Fixture(string root)
            {
                Root=root;
                ManifestPath=Path.Combine(root,"manifest.json");
                GeometryPath=Path.Combine(root,"geometry.bin");
            }

            public string Root {get;}
            public string ManifestPath {get;}
            public string GeometryPath {get;}
            public string OriginalGeometryHash {get;private set;}=string.Empty;
            public string ManifestHash => Hash(File.ReadAllBytes(ManifestPath));
            public string ReadManifest() => File.ReadAllText(ManifestPath,Utf8);
            public void RewriteManifest(string text) => File.WriteAllText(ManifestPath,text,Utf8);

            public void RepinWholeGeometry()
            {
                string manifest=ReadManifest();
                RewriteManifest(manifest.Replace(OriginalGeometryHash,
                    Hash(File.ReadAllBytes(GeometryPath))));
            }

            public static Fixture Create(bool exactTriangles)
            {
                string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
                string root=Path.Combine(repo,"builds","DV-IMPULSE-MOBILE001-UNITY",
                    "geometry-fixtures",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                var fixture=new Fixture(root);
                using var geometry=new MemoryStream();
                var entries=new List<string>();
                Add(geometry,entries,"TestMesh/positions","f32",Floats(
                    0f,0f,0f,1f,0f,0f,0f,1f,0f),3,3);
                Add(geometry,entries,"TestMesh/loop_vertices","i32",Ints(0,1,2),3,1);
                Add(geometry,entries,"TestMesh/corner_normals","f32",Floats(
                    0f,0f,1f,0f,0f,1f,0f,0f,1f),3,3);
                Add(geometry,entries,"TestMesh/mesh_to_rig","f64",Doubles(
                    1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1),4,4);
                Add(geometry,entries,"TestMesh/weight_indices","i32",Ints(0,0,1,0,2,0),3,2);
                Add(geometry,entries,"TestMesh/weight_values","f32",Floats(1f,1f,1f),3);
                Add(geometry,entries,"TestMesh/polygon_starts","i32",Ints(0),1,1);
                Add(geometry,entries,"TestMesh/polygon_totals","i32",Ints(3),1,1);
                Add(geometry,entries,"TestMesh/polygon_materials","i32",Ints(0),1,1);
                Add(geometry,entries,"TestMesh/uv/Primary","f32",Floats(0f,0f,1f,0f,0f,1f),3,2);
                if(exactTriangles)
                    Add(geometry,entries,"TestMesh/triangles_frame1","u32",Unsigned(0,1,2),1,3);
                byte[] geometryBytes=geometry.ToArray();
                File.WriteAllBytes(fixture.GeometryPath,geometryBytes);
                fixture.OriginalGeometryHash=Hash(geometryBytes);
                string reference="{\"source_sha256\":\""+new string('a',64)+"\",\"frames\":["+
                    string.Join(",",Enumerable.Range(1,120).Select(frame=>"{\"frame\":"+frame+"}"))+ "]}";
                byte[] referenceBytes=Utf8.GetBytes(reference);
                File.WriteAllBytes(Path.Combine(root,"reference120.json"),referenceBytes);
                string trianglePart=exactTriangles
                    ? ",\"triangles_frame1\":\"TestMesh/triangles_frame1\",\"triangulation\":\"native frame1 reference\""
                    : ",\"triangulation\":\"OPEN_EXACT_NATIVE_LOOP_TRIANGLES_NOT_CAPTURED\"";
                string mesh="{\"name\":\"TestMesh\",\"vertices\":3,\"corners\":3,\"polygon_count\":1,"+
                    "\"weight_count\":3,\"protected_all\":false,\"geometry_reduction\":\"NONE\","+
                    "\"source_vertex_ids\":\"identity 0..vertex_count-1; none removed or reordered\","+
                    "\"positions\":\"TestMesh/positions\",\"loop_vertices\":\"TestMesh/loop_vertices\","+
                    "\"corner_normals\":\"TestMesh/corner_normals\",\"mesh_to_rig\":\"TestMesh/mesh_to_rig\","+
                    "\"weight_indices\":\"TestMesh/weight_indices\",\"weight_values\":\"TestMesh/weight_values\","+
                    "\"polygon_starts\":\"TestMesh/polygon_starts\",\"polygon_totals\":\"TestMesh/polygon_totals\","+
                    "\"polygon_materials\":\"TestMesh/polygon_materials\",\"groups\":[\"Root\"],"+
                    "\"group_bone_indices\":[0],\"uv_layers\":[{\"name\":\"Primary\","+
                    "\"buffer\":\"TestMesh/uv/Primary\"}],\"material_slots\":[\"Material0\"],\"morphs\":[]"+
                    trianglePart+"}";
                string manifest="{\"schema\":\"DV-IMPULSE-MOBILE-INTERCHANGE-001\","+
                    "\"endianness\":\"little\",\"state\":\"DATA_READY_WITH_EXPLICIT_TRIANGULATION_GAP\","+
                    "\"geometry_file\":{\"name\":\"geometry.bin\",\"bytes\":"+geometryBytes.Length+
                    ",\"sha256\":\""+Hash(geometryBytes)+"\"},\"reference_file\":{\"name\":\"reference120.json\","+
                    "\"sha256\":\""+Hash(referenceBytes)+"\"},\"buffers\":{"+string.Join(",",entries)+
                    "},\"meshes\":["+mesh+"]}";
                fixture.RewriteManifest(manifest);
                return fixture;
            }

            private static void Add(MemoryStream target,List<string> entries,string name,
                string dtype,byte[] bytes,params int[] shape)
            {
                long offset=target.Position;
                target.Write(bytes,0,bytes.Length);
                entries.Add("\""+name+"\":{\"bytes\":"+bytes.Length+",\"dtype\":\""+dtype+
                    "\",\"endianness\":\"little\",\"offset\":"+offset+
                    ",\"sha256\":\""+Hash(bytes)+"\",\"shape\":["+string.Join(",",shape)+"]}");
            }

            private static byte[] Floats(params float[] values) =>
                values.SelectMany(value=>BitConverter.GetBytes(value)).ToArray();
            private static byte[] Doubles(params double[] values) =>
                values.SelectMany(value=>BitConverter.GetBytes(value)).ToArray();
            private static byte[] Ints(params int[] values) =>
                values.SelectMany(value=>BitConverter.GetBytes(value)).ToArray();
            private static byte[] Unsigned(params uint[] values) =>
                values.SelectMany(value=>BitConverter.GetBytes(value)).ToArray();

            private static string Hash(byte[] bytes)
            {
                using SHA256 sha=SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();
            }
        }
    }
}
