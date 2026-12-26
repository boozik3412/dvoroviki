#nullable enable
using System;
using NUnit.Framework;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class MobileGeometryIndicesTests
    {
        [Test]
        public void OriginalCornerAndSparseWeightReferencesStayInBounds()
        {
            byte[] loops=Ints(0,1,2,0);
            byte[] triangles=Unsigned(0,1,2,2,3,0);
            byte[] indices=Ints(0,0,1,1,2,0);
            byte[] values=Floats(0.5f,0.75f,1f);
            Assert.DoesNotThrow(()=>MobileGeometryIndices.ValidateLoopVertices(loops,3,4));
            Assert.DoesNotThrow(()=>MobileGeometryIndices.ValidateTriangleCorners(triangles,4));
            Assert.DoesNotThrow(()=>MobileGeometryIndices.ValidateSparseWeights(indices,values,3,2));
            Assert.DoesNotThrow(()=>MobileGeometryIndices.ValidateFloatVectors(
                Floats(0f,1f,2f),1,3));
        }

        [Test]
        public void InvalidVertexCornerGroupAndNonFiniteWeightReject()
        {
            Assert.AreEqual(MobileLoadFailure.SchemaMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateLoopVertices(Ints(3),3,1))!.Code);
            Assert.AreEqual(MobileLoadFailure.SchemaMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateTriangleCorners(Unsigned(0,1,4),4))!.Code);
            Assert.AreEqual(MobileLoadFailure.SchemaMismatch,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateSparseWeights(Ints(0,2),Floats(1f),3,2))!.Code);
            Assert.AreEqual(MobileLoadFailure.NonFinite,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateSparseWeights(Ints(0,0),Floats(float.NaN),3,2))!.Code);
            Assert.AreEqual(MobileLoadFailure.NonFinite,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateFloatVectors(Floats(0f,float.PositiveInfinity),1,2))!.Code);
        }

        [Test]
        public void TruncatedBuffersRefuseBeforeDecode()
        {
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateLoopVertices(new byte[3],3,1))!.Code);
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateTriangleCorners(new byte[11],3))!.Code);
            Assert.AreEqual(MobileLoadFailure.FileSize,
                Assert.Throws<MobilePackageException>(()=>
                    MobileGeometryIndices.ValidateSparseWeights(Ints(0,0),new byte[3],3,1))!.Code);
        }

        private static byte[] Ints(params int[] values)
        {
            var bytes=new byte[values.Length*4];
            for(int index=0;index<values.Length;index++)
                Buffer.BlockCopy(BitConverter.GetBytes(values[index]),0,bytes,index*4,4);
            return bytes;
        }

        private static byte[] Unsigned(params uint[] values)
        {
            var bytes=new byte[values.Length*4];
            for(int index=0;index<values.Length;index++)
                Buffer.BlockCopy(BitConverter.GetBytes(values[index]),0,bytes,index*4,4);
            return bytes;
        }

        private static byte[] Floats(params float[] values)
        {
            var bytes=new byte[values.Length*4];
            for(int index=0;index<values.Length;index++)
                Buffer.BlockCopy(BitConverter.GetBytes(values[index]),0,bytes,index*4,4);
            return bytes;
        }
    }
}
