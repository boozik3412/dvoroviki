#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ImpulseDataPilot.Tests.Editor
{
    public sealed class ImpulseDataReaderTests
    {
        [Test]
        public void DirectFloat32ReconstructionKeepsExactBitsAndDefensiveState()
        {
            using var source = new ImpulseDataSyntheticPackage();
            Assert.IsTrue(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            Assert.IsNotNull(package);
            Assert.IsTrue(package!.TryGetSnapshot("S0-pre", out ImpulseDataSnapshot? first));
            Assert.IsNotNull(first);
            Assert.AreEqual(3, first!.Positions.Length);
            Assert.AreEqual(3, first.CornerNormals.Length);
            Assert.AreEqual(BitConverter.ToInt32(BitConverter.GetBytes(0.1f), 0),
                BitConverter.ToInt32(BitConverter.GetBytes(first.Positions[0].x), 0));
            Vector3[] exposed = first.Positions;
            exposed[0] = new Vector3(99f, 99f, 99f);
            int[] exposedTopology = first.CornerVertexIndices;
            exposedTopology[0] = 99;
            string[] exposedIds = package.SnapshotIds;
            exposedIds[0] = "mutated";
            Assert.IsTrue(package.TryGetSnapshot("S0-pre", out ImpulseDataSnapshot? again));
            Assert.AreEqual(0.1f, again!.Positions[0].x);
            Assert.AreEqual(0, again.CornerVertexIndices[0]);
            CollectionAssert.AreEqual(new[] { "S0-pre" }, package.SnapshotIds);
        }

        [Test]
        public void IndexedFloat32PoolExpandsLosslesslyByCorner()
        {
            using var source = new ImpulseDataSyntheticPackage(indexed: true);
            Assert.IsTrue(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            Assert.IsTrue(package!.TryGetSnapshot("S0-pre", out ImpulseDataSnapshot? snapshot));
            Vector3[] values = snapshot!.CornerNormals;
            CollectionAssert.AreEqual(new[] { new Vector3(0,0,1),
                new Vector3(1,0,0), new Vector3(0,0,1) }, values);
            Assert.IsTrue(snapshot.HasExactTriangles);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, snapshot.TriangleCornerIndices);
        }

        [Test]
        public void PreviewSelectsOnlyMeasuredSnapshotAndLeavesStateOnUnknownId()
        {
            using var source = new ImpulseDataSyntheticPackage();
            Assert.IsTrue(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            using var preview = new ImpulseDataPreviewController(package!);
            Assert.IsTrue(preview.TrySelect("S0-pre", out ImpulseDataPreviewStatus status));
            Assert.AreEqual(ImpulseDataPreviewStatus.Ready, status);
            Assert.IsNotNull(preview.CurrentMesh);
            Assert.AreEqual(3, preview.CurrentMesh!.vertexCount);
            Assert.IsFalse(preview.TrySelect("not-measured", out status));
            Assert.AreEqual(ImpulseDataPreviewStatus.MissingSnapshot, status);
            Assert.AreEqual("S0-pre", preview.CurrentSnapshotId);
            Assert.IsNotNull(preview.CurrentMesh);
        }

        [Test]
        public void StandardMatrixPreviewDoesNotAlterStoredNativeFloat32()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.SetBasis(new double[] {
                -1, 0, 0, 0, 0, 1, 0, 0,
                0, 0, 1, 0, 0, 0, 0, 1
            });
            Assert.IsTrue(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            Assert.IsTrue(package!.TryGetSnapshot("S0-pre", out ImpulseDataSnapshot? raw));
            Assert.AreEqual(0.1f, raw!.Positions[0].x);
            using var preview = new ImpulseDataPreviewController(package);
            Assert.IsTrue(preview.TrySelect("S0-pre", out ImpulseDataPreviewStatus status));
            Assert.AreEqual(ImpulseDataPreviewStatus.Ready, status);
            Assert.AreEqual(-0.1f, preview.CurrentMesh!.vertices[0].x);
            CollectionAssert.AreEqual(new[] { 0, 2, 1 }, preview.CurrentMesh.triangles);
            Assert.AreEqual(0.1f, raw.Positions[0].x);
        }

        [Test]
        public void MissingExactTrianglesIsExplicitlyNotReadyWithoutGuessing()
        {
            using var source = new ImpulseDataSyntheticPackage(triangles: false);
            Assert.IsTrue(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error),
                error.ToString());
            Assert.IsFalse(package!.TopologyReady);
            using var preview = new ImpulseDataPreviewController(package);
            Assert.IsFalse(preview.TrySelect("S0-pre", out ImpulseDataPreviewStatus status));
            Assert.AreEqual(ImpulseDataPreviewStatus.MissingExactTriangles, status);
            Assert.AreEqual(string.Empty, preview.CurrentSnapshotId);
            Assert.IsNull(preview.CurrentMesh);
        }

        [TestCase("../outside.gz")]
        [TestCase("X:/outside/payload.gz")]
        [TestCase("\\\\server\\share\\payload.gz")]
        [TestCase("blocks/../../outside.gz")]
        public void HostileRelativePathCannotEscapePackage(string hostile)
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.Block("positions").relative_path = hostile;
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.UnsafePath);
        }

        [Test]
        public void ManifestHashIsIndependentTrustRoot()
        {
            using var source = new ImpulseDataSyntheticPackage();
            string path = Path.Combine(source.Root, "manifest.json");
            byte[] bytes = File.ReadAllBytes(path);
            bytes[bytes.Length - 2] ^= 1;
            File.WriteAllBytes(path, bytes);
            Refuses(source, ImpulseDataReadError.ManifestHashMismatch);
        }

        [Test]
        public void ChangedSourceCommitRefusesWithRehashedManifest()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.Manifest.source_commit =
                "cccccccccccccccccccccccccccccccccccccccc";
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.ProvenanceMismatch);
        }

        [Test]
        public void BasisBytesAndDeclaredHashMustAgree()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.Manifest.native_to_unity_basis_row_major[0] = 2d;
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.BasisInvalid);
        }

        [Test]
        public void UnlistedSourceFileIsNotPayload()
        {
            using var source = new ImpulseDataSyntheticPackage();
            File.WriteAllText(Path.Combine(source.Root, "unexpected.cs"), "not numeric payload");
            Refuses(source, ImpulseDataReadError.UnexpectedFile);
        }

        [Test]
        public void MissingDeclaredBlockRefusesBeforePartialIssue()
        {
            using var source = new ImpulseDataSyntheticPackage();
            File.Delete(source.BlockPath("positions"));
            Refuses(source, ImpulseDataReadError.MissingFile);
        }

        [Test]
        public void StoredHashMismatchRefuses()
        {
            using var source = new ImpulseDataSyntheticPackage();
            string path = source.BlockPath("normals");
            byte[] bytes = File.ReadAllBytes(path);
            bytes[5] ^= 1;
            File.WriteAllBytes(path, bytes);
            Refuses(source, ImpulseDataReadError.StoredMismatch);
        }

        [Test]
        public void RawHashMismatchRefusesWithRehashedManifest()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.Block("positions").raw_sha256 = new string('0', 64);
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.RawMismatch);
        }

        [Test]
        public void TruncatedGzipCannotPassItsOwnUpdatedStoredHash()
        {
            using var source = new ImpulseDataSyntheticPackage();
            string path = source.BlockPath("normals");
            byte[] stored = File.ReadAllBytes(path);
            Array.Resize(ref stored, stored.Length - 1);
            File.WriteAllBytes(path, stored);
            source.Block("normals").stored_bytes = stored.Length;
            source.Block("normals").stored_sha256 =
                ImpulseDataSyntheticPackage.Sha(stored);
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.CompressionInvalid);
        }

        [Test]
        public void AppendedGzipBytesAreRejectedAsTrailingData()
        {
            using var source = new ImpulseDataSyntheticPackage();
            string path = source.BlockPath("normals");
            byte[] stored = File.ReadAllBytes(path);
            Array.Resize(ref stored, stored.Length + 1);
            stored[stored.Length - 1] = 0x7f;
            File.WriteAllBytes(path, stored);
            source.Block("normals").stored_bytes = stored.Length;
            source.Block("normals").stored_sha256 =
                ImpulseDataSyntheticPackage.Sha(stored);
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.CompressionInvalid);
        }

        [Test]
        public void ExpandedGzipCannotExceedDeclaredRawBudget()
        {
            using var source = new ImpulseDataSyntheticPackage();
            byte[] larger = ImpulseDataSyntheticPackage.Floats(
                0,0,1, 0,0,1, 0,0,1, 0,0,1);
            byte[] stored = Gzip(larger);
            File.WriteAllBytes(source.BlockPath("normals"), stored);
            source.Block("normals").stored_bytes = stored.Length;
            source.Block("normals").stored_sha256 =
                ImpulseDataSyntheticPackage.Sha(stored);
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.CompressionOverflow);
        }

        [Test]
        public void CountAndPackageCapsRejectBeforeDecompression()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.Block("positions").count = long.MaxValue;
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.CountLimit);
            source.Block("positions").count = 3;
            source.Block("positions").stored_bytes = 64L * 1024L * 1024L + 1L;
            source.RewriteManifest();
            Refuses(source, ImpulseDataReadError.PackageLimit);
        }

        [Test]
        public void NonFiniteFloatWithValidHashIsNotIssued()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.ReplaceRaw("positions", ImpulseDataSyntheticPackage.Floats(
                float.NaN,0,0, 1,0,0, 0,1,0));
            Refuses(source, ImpulseDataReadError.NonFinite);
        }

        [Test]
        public void InvalidCornerVertexIndexWithValidHashIsNotIssued()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.ReplaceRaw("corners", ImpulseDataSyntheticPackage.UInts(0, 1, 3));
            Refuses(source, ImpulseDataReadError.IndexOutOfRange);
        }

        [Test]
        public void InvalidTriangleCornerIndexWithValidHashIsNotIssued()
        {
            using var source = new ImpulseDataSyntheticPackage();
            source.ReplaceRaw("triangles", ImpulseDataSyntheticPackage.UInts(0, 1, 3));
            Refuses(source, ImpulseDataReadError.IndexOutOfRange);
        }

        [Test]
        public void InvalidIndexedPoolReferenceWithValidHashIsNotIssued()
        {
            using var source = new ImpulseDataSyntheticPackage(indexed: true);
            source.ReplaceRaw("normal_indices", ImpulseDataSyntheticPackage.UInts(0, 2, 0));
            Refuses(source, ImpulseDataReadError.IndexOutOfRange);
        }

        [TestCase("schema")]
        [TestCase("encoding")]
        [TestCase("stage")]
        public void UnknownContractFieldsAreRejected(string field)
        {
            using var source = new ImpulseDataSyntheticPackage();
            switch (field)
            {
                case "schema": source.Manifest.schema = "unknown"; break;
                case "encoding": source.Manifest.snapshots[0].normal_encoding = "packed"; break;
                default: source.Manifest.snapshots[0].stage = "future"; break;
            }
            source.RewriteManifest();
            Refuses(source, field == "schema" ? ImpulseDataReadError.ManifestInvalid :
                ImpulseDataReadError.SnapshotInvalid);
        }

        [Test]
        public void FailedReloadDoesNotMutatePreviouslyValidatedPackage()
        {
            using var source = new ImpulseDataSyntheticPackage();
            Assert.IsTrue(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? accepted, out ImpulseDataReadError error),
                error.ToString());
            source.Block("positions").raw_sha256 = new string('0', 64);
            source.RewriteManifest();
            Assert.IsFalse(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? rejected, out error));
            Assert.AreEqual(ImpulseDataReadError.RawMismatch, error);
            Assert.IsNull(rejected);
            Assert.IsTrue(accepted!.TryGetSnapshot("S0-pre", out ImpulseDataSnapshot? snapshot));
            Assert.AreEqual(3, snapshot!.Positions.Length);
        }

        private static void Refuses(ImpulseDataSyntheticPackage source,
            ImpulseDataReadError expected)
        {
            Assert.IsFalse(ImpulseDataReader.TryRead(source.Root, source.Pins,
                out ImpulseDataPackage? package, out ImpulseDataReadError error));
            Assert.AreEqual(expected, error);
            Assert.IsNull(package);
        }

        private static byte[] Gzip(byte[] raw)
        {
            using var memory = new MemoryStream();
            using (var gzip = new GZipStream(memory,
                System.IO.Compression.CompressionLevel.Optimal, true))
                gzip.Write(raw, 0, raw.Length);
            return memory.ToArray();
        }
    }
}
