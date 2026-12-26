#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobilePoseLoaderTests
    {
        [Test]
        public void PinnedPackageOwnsMatricesMaskAndRandomSeekState()
        {
            Fixture fixture=Fixture.Create();
            MobilePosePackage package=MobilePoseLoader.Load(fixture.Root,fixture.ManifestHash);
            Assert.AreEqual(120,package.FrameCount);
            Assert.AreEqual(41,package.BoneCount);
            Assert.AreEqual(86374,package.SourceVertexCount);
            Assert.AreEqual("Root",package.BoneName(0));
            Assert.AreEqual("Head",package.BoneName(24));
            Assert.AreEqual(1,package.ProtectedBits(0));
            byte[] detached=package.CopyProtectedMask();
            detached[0]=0;
            Assert.AreEqual(1,package.ProtectedBits(0));

            var palette=new Matrix4x4[41];
            package.CopyRigPalette(0,palette);
            Assert.That(palette[24].m03,Is.EqualTo(0f).Within(0.000001f));
            using(var cursor=new MobilePoseCursor(package))
            {
                Assert.IsTrue(cursor.TrySeek(119,palette));
                Assert.AreEqual(119,cursor.Ordinal);
                Assert.That(palette[24].m03,Is.EqualTo(0.25f).Within(0.000001f));
                Assert.IsFalse(cursor.TrySeek(120,palette));
                Assert.AreEqual(119,cursor.Ordinal);
                Assert.Throws<ArgumentException>(()=>cursor.TrySeek(2,new Matrix4x4[1]));
                Assert.AreEqual(119,cursor.Ordinal);
            }

            byte[] modified=File.ReadAllBytes(fixture.Blob("pose_global.f32.bin"));
            modified[0]^=1;
            File.WriteAllBytes(fixture.Blob("pose_global.f32.bin"),modified);
            package.CopyRigPalette(119,palette);
            Assert.That(palette[24].m03,Is.EqualTo(0.25f).Within(0.000001f));
            Assert.AreEqual(MobileLoadFailure.HashMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(fixture.Root,fixture.ManifestHash))!.Code);
        }

        [Test]
        public void InterchangeManifestLoadsTheSamePinnedRigWithoutSeparatePoseCopy()
        {
            Fixture fixture=Fixture.Create();
            string nested=fixture.ReadManifest().Replace(
                "NUMERIC_PREPARED_RENDERER_AND_SKIN_TRANSFER_NOT_RUN",
                "EXACT_SAVED_POSES_120_WITH_STABLE_BIND_IDENTITY");
            fixture.RewriteManifest("{\"schema\":\"DV-IMPULSE-MOBILE-INTERCHANGE-001\","+
                "\"skeleton\":"+nested+"}");
            MobilePosePackage package=MobilePoseLoader.LoadInterchange(
                fixture.Root,fixture.ManifestHash);
            Assert.AreEqual(120,package.FrameCount);
            Assert.AreEqual(41,package.BoneCount);
            var palette=new Matrix4x4[41];
            package.CopyRigPalette(119,palette);
            Assert.That(palette[24].m03,Is.EqualTo(0.25f).Within(0.000001f));
        }

        [Test]
        public void MissingTruncatedAndOversizedBlobFailBeforeMatrixAllocation()
        {
            Fixture missing=Fixture.Create();
            File.Move(missing.Blob("pose_global.f32.bin"),missing.Blob("pose-held.bin"));
            Assert.AreEqual(MobileLoadFailure.MissingFile,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(missing.Root,missing.ManifestHash))!.Code);

            Fixture shortFile=Fixture.Create();
            using(var stream=new FileStream(shortFile.Blob("pose_global.f32.bin"),
                FileMode.Open,FileAccess.Write,FileShare.None)) stream.SetLength(314879);
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(shortFile.Root,shortFile.ManifestHash))!.Code);

            Fixture longFile=Fixture.Create();
            using(var stream=new FileStream(longFile.Blob("pose_global.f32.bin"),
                FileMode.Open,FileAccess.Write,FileShare.None)) stream.SetLength(314881);
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(longFile.Root,longFile.ManifestHash))!.Code);
        }

        [Test]
        public void ManifestPinDuplicateKeyUtf8AndSizeGuardsFailClosed()
        {
            Fixture changed=Fixture.Create();
            changed.RewriteManifest(changed.ReadManifest().Replace(
                "\"action\":\"Impulse_Idle003_Sequence\"",
                "\"action\":\"Other\""));
            Assert.AreEqual(MobileLoadFailure.HashMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(changed.Root,changed.OriginalManifestHash))!.Code);

            Fixture duplicate=Fixture.Create();
            duplicate.RewriteManifest(duplicate.ReadManifest().Replace(
                "{\"schema\":", "{\"schema\":\"duplicate\",\"schema\":"));
            Assert.AreEqual(MobileLoadFailure.ManifestInvalid,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(duplicate.Root,duplicate.ManifestHash))!.Code);

            Fixture invalidUtf8=Fixture.Create();
            invalidUtf8.RewriteManifestBytes(new byte[]{0xFF,0xFE,0xFF});
            Assert.AreEqual(MobileLoadFailure.ManifestInvalid,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(invalidUtf8.Root,invalidUtf8.ManifestHash))!.Code);

            Fixture oversized=Fixture.Create();
            oversized.RewriteManifestBytes(new byte[MobilePoseLoader.ManifestLimitBytes+1]);
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(oversized.Root,oversized.ManifestHash))!.Code);
        }

        [Test]
        public void NonFiniteProjectiveAndInvalidMaskRejectAfterExactHashValidation()
        {
            Fixture nonFinite=Fixture.Create();
            byte[] pose=File.ReadAllBytes(nonFinite.Blob("pose_global.f32.bin"));
            WriteFloat(pose,0,float.NaN);
            nonFinite.RewriteBlob("pose_global.f32.bin",pose);
            Assert.AreEqual(MobileLoadFailure.NonFinite,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(nonFinite.Root,nonFinite.ManifestHash))!.Code);

            Fixture projective=Fixture.Create();
            pose=File.ReadAllBytes(projective.Blob("pose_global.f32.bin"));
            WriteFloat(pose,12*4,1f);
            projective.RewriteBlob("pose_global.f32.bin",pose);
            Assert.AreEqual(MobileLoadFailure.InvalidMatrix,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(projective.Root,projective.ManifestHash))!.Code);

            Fixture mask=Fixture.Create();
            byte[] bits=File.ReadAllBytes(mask.Blob("protected_regions.u8.bin"));
            bits[0]=8;
            mask.RewriteBlob("protected_regions.u8.bin",bits);
            Assert.AreEqual(MobileLoadFailure.InvalidMask,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(mask.Root,mask.ManifestHash))!.Code);
        }

        [Test]
        public void HierarchyShapeAndUnsafeRootRejectBeforeUse()
        {
            Fixture hierarchy=Fixture.Create();
            hierarchy.RewriteManifest(hierarchy.ReadManifest().Replace(
                "\"parents\":[-1,0,1", "\"parents\":[-1,40,1"));
            Assert.AreEqual(MobileLoadFailure.InvalidHierarchy,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(hierarchy.Root,hierarchy.ManifestHash))!.Code);

            Fixture shape=Fixture.Create();
            shape.RewriteManifest(shape.ReadManifest().Replace(
                "\"shape\":[120,41,4,4]", "\"shape\":[120,40,4,4]"));
            Assert.AreEqual(MobileLoadFailure.SchemaMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(shape.Root,shape.ManifestHash))!.Code);

            Assert.AreEqual(MobileLoadFailure.InvalidArgument,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load("relative",new string('a',64)))!.Code);
            Assert.AreEqual(MobileLoadFailure.InvalidArgument,
                Assert.Throws<MobilePackageException>(()=>
                    MobilePoseLoader.Load(shape.Root,"bad-pin"))!.Code);
        }

        private static void WriteFloat(byte[] target,int offset,float value) =>
            Buffer.BlockCopy(BitConverter.GetBytes(value),0,target,offset,4);

        private sealed class Fixture
        {
            private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
            private Fixture(string root)
            {
                Root=root;
                ManifestPath=Path.Combine(root,"manifest.json");
            }

            public string Root {get;}
            public string ManifestPath {get;}
            public string ManifestHash => Hash(File.ReadAllBytes(ManifestPath));
            public string OriginalManifestHash {get;private set;}=string.Empty;
            public string Blob(string name) => Path.Combine(Root,name);
            public string ReadManifest() => File.ReadAllText(ManifestPath,Utf8);
            public void RewriteManifest(string text) => File.WriteAllText(ManifestPath,text,Utf8);
            public void RewriteManifestBytes(byte[] bytes) => File.WriteAllBytes(ManifestPath,bytes);

            public void RewriteBlob(string name,byte[] bytes)
            {
                string old=Hash(File.ReadAllBytes(Blob(name)));
                File.WriteAllBytes(Blob(name),bytes);
                RewriteManifest(ReadManifest().Replace(old,Hash(bytes)));
            }

            public static Fixture Create()
            {
                string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
                string root=Path.Combine(repo,"builds","DV-IMPULSE-MOBILE001-UNITY",
                    "source-fixtures",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                var fixture=new Fixture(root);
                byte[] pose=Matrices(120*41);
                WriteFloat(pose,(119*41+24)*64+3*4,0.25f);
                byte[] rest=Matrices(41);
                byte[] roots=Matrices(120);
                byte[] bind=Matrices(1);
                byte[] mask=new byte[86374];
                mask[0]=1;mask[1]=2;mask[2]=4;
                File.WriteAllBytes(fixture.Blob("pose_global.f32.bin"),pose);
                File.WriteAllBytes(fixture.Blob("rest_global.f32.bin"),rest);
                File.WriteAllBytes(fixture.Blob("root_world.f32.bin"),roots);
                File.WriteAllBytes(fixture.Blob("rig_bind_world.f32.bin"),bind);
                File.WriteAllBytes(fixture.Blob("protected_regions.u8.bin"),mask);
                string[] names=Enumerable.Range(0,41).Select(index=>"Bone"+index).ToArray();
                names[0]="Root";names[24]="Head";names[30]="L_Hand";names[40]="R_Hand";
                int[] parents=Enumerable.Range(0,41).Select(index=>index-1).ToArray();
                string nameList=string.Join(",",names.Select(name=>"\""+name+"\""));
                string parentList=string.Join(",",parents);
                string files=string.Join(",",new[]{
                    FileEntry("pose_global.f32.bin","f32",pose,120,41,4,4),
                    FileEntry("rest_global.f32.bin","f32",rest,41,4,4),
                    FileEntry("root_world.f32.bin","f32",roots,120,4,4),
                    FileEntry("rig_bind_world.f32.bin","f32",bind,4,4),
                    FileEntry("protected_regions.u8.bin","u8",mask,86374)});
                string manifest="{\"schema\":\"DV-IMPULSE-MOBILE-SAVED-POSE-PREP-001\","+
                    "\"action\":\"Impulse_Idle003_Sequence\",\"state\":\"NUMERIC_PREPARED_RENDERER_AND_SKIN_TRANSFER_NOT_RUN\","+
                    "\"matrix_layout\":\"row_major; pose_global matrices in rig space, not local TRS and not skinning palette\","+
                    "\"skin_formula\":\"palette = pose_global @ inverse(rest_global); mesh_to_rig and root/basis remain explicit\","+
                    "\"source_vertex_identity\":\"original Impulse_Base IDs retained, no deletion or renumbering\","+
                    "\"fps\":30,\"frames\":[1,120],\"bone_names\":["+nameList+"],\"parents\":["+parentList+"],"+
                    "\"coordinate_basis\":[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1],"+
                    "\"coordinate_basis_sha256\":\""+new string('a',64)+"\","+
                    "\"source_basis_sha256\":\""+new string('b',64)+"\","+
                    "\"original_weight_indices_sha256\":\""+new string('c',64)+"\","+
                    "\"original_weight_values_sha256\":\""+new string('d',64)+"\","+
                    "\"protected_mask_bits\":{\"1\":\"head_face_neck\",\"2\":\"left_hand\",\"4\":\"right_hand\"},"+
                    "\"clothing_bind_identity\":{\"bone_names\":["+nameList+"],\"parents\":["+parentList+"],"+
                    "\"rest_pose_sha256\":\""+Hash(rest)+"\",\"rig_bind_world_sha256\":\""+Hash(bind)+"\","+
                    "\"space\":\"native rig space; apply supplied coordinate basis exactly once\"},"+
                    "\"clothing_bind_identity_sha256\":\""+new string('e',64)+"\",\"files\":{"+files+"}}";
                fixture.RewriteManifest(manifest);
                fixture.OriginalManifestHash=fixture.ManifestHash;
                return fixture;
            }

            private static byte[] Matrices(int count)
            {
                var bytes=new byte[count*64];
                for(int matrix=0;matrix<count;matrix++)
                    foreach(int index in new[]{0,5,10,15})
                        WriteFloat(bytes,matrix*64+index*4,1f);
                return bytes;
            }

            private static string FileEntry(string name,string dtype,byte[] bytes,params int[] shape) =>
                "\""+name+"\":{\"bytes\":"+bytes.Length+",\"dtype\":\""+dtype+
                "\",\"sha256\":\""+Hash(bytes)+"\",\"shape\":["+string.Join(",",shape)+"]}";

            private static string Hash(byte[] bytes)
            {
                using SHA256 sha=SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant();
            }
        }
    }
}
