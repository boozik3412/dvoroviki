#nullable enable
using System;
using UnityEngine;

namespace Dvoroviki.ImpulseMobile
{
    // Rigid dual-quaternion math only. Non-rigid matrix components are measured and gated.
    public readonly struct MobileDualQuaternion
    {
        public MobileDualQuaternion(Quaternion real, Quaternion dual)
        {
            Real = real;
            Dual = dual;
        }

        public Quaternion Real { get; }
        public Quaternion Dual { get; }

        public static MobileDualQuaternion FromNearRigid(Matrix4x4 matrix,
            float maximumResidual, out float observedResidual)
        {
            if (maximumResidual <= 0f || float.IsNaN(maximumResidual) ||
                float.IsInfinity(maximumResidual))
                throw new ArgumentOutOfRangeException(nameof(maximumResidual));
            Vector3 right = new Vector3(matrix[0, 0], matrix[1, 0], matrix[2, 0]);
            Vector3 up = new Vector3(matrix[0, 1], matrix[1, 1], matrix[2, 1]);
            Vector3 forward = new Vector3(matrix[0, 2], matrix[1, 2], matrix[2, 2]);
            Vector3 translation = new Vector3(matrix[0, 3], matrix[1, 3], matrix[2, 3]);
            float determinant = matrix.determinant;
            float rightLength = right.magnitude;
            float upLength = up.magnitude;
            float forwardLength = forward.magnitude;
            if (!Finite(rightLength) || !Finite(upLength) || !Finite(forwardLength) ||
                !Finite(translation.x) || !Finite(translation.y) || !Finite(translation.z) ||
                !Finite(determinant) || determinant <= 0f ||
                rightLength < 0.5f || upLength < 0.5f || forwardLength < 0.5f ||
                Mathf.Abs(matrix[3, 0]) > 0.000001f ||
                Mathf.Abs(matrix[3, 1]) > 0.000001f ||
                Mathf.Abs(matrix[3, 2]) > 0.000001f ||
                Mathf.Abs(matrix[3, 3] - 1f) > 0.000001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            right /= rightLength;
            up /= upLength;
            forward /= forwardLength;
            observedResidual = Mathf.Abs(rightLength - 1f);
            observedResidual = Mathf.Max(observedResidual, Mathf.Abs(upLength - 1f));
            observedResidual = Mathf.Max(observedResidual, Mathf.Abs(forwardLength - 1f));
            observedResidual = Mathf.Max(observedResidual, Mathf.Abs(Vector3.Dot(right, up)));
            observedResidual = Mathf.Max(observedResidual, Mathf.Abs(Vector3.Dot(right, forward)));
            observedResidual = Mathf.Max(observedResidual, Mathf.Abs(Vector3.Dot(up, forward)));
            observedResidual = Mathf.Max(observedResidual, Mathf.Abs(determinant - 1f));
            if (observedResidual > maximumResidual)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            Quaternion real = Quaternion.LookRotation(forward, up);
            if (real.w < 0f) real = Negate(real);
            Quaternion translated = new Quaternion(translation.x, translation.y,
                translation.z, 0f);
            Quaternion product = Multiply(translated, real);
            Quaternion dual = Scale(product, 0.5f);
            return new MobileDualQuaternion(real, dual);
        }

        public static MobileDualQuaternion Blend(MobileDualQuaternion[] palette,
            byte[] boneIndices, float[] boneWeights, int start, int count)
        {
            if (palette == null || boneIndices == null || boneWeights == null ||
                count < 1 || count > 4 || start < 0 ||
                start > boneIndices.Length - count || start > boneWeights.Length - count)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            if ((uint)boneIndices[start] >= (uint)palette.Length)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            Quaternion reference = palette[boneIndices[start]].Real;
            Vector4 realSum = Vector4.zero;
            Vector4 dualSum = Vector4.zero;
            float weightSum = 0f;
            for (int influence = start; influence < start + count; influence++)
            {
                int bone = boneIndices[influence];
                if ((uint)bone >= (uint)palette.Length)
                    throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
                float weight = boneWeights[influence];
                if (!Finite(weight) || weight < 0f)
                    throw new MobilePackageException(MobileLoadFailure.NonFinite);
                MobileDualQuaternion item = palette[bone];
                float signedWeight = Quaternion.Dot(reference, item.Real) < 0f ?
                    -weight : weight;
                realSum += signedWeight * AsVector(item.Real);
                dualSum += signedWeight * AsVector(item.Dual);
                weightSum += weight;
            }
            if (Mathf.Abs(weightSum - 1f) > 0.001f)
                throw new MobilePackageException(MobileLoadFailure.SchemaMismatch);
            float length = realSum.magnitude;
            if (!Finite(length) || length < 0.000001f)
                throw new MobilePackageException(MobileLoadFailure.InvalidMatrix);
            realSum /= length;
            dualSum /= length;
            dualSum -= Vector4.Dot(realSum, dualSum) * realSum;
            return new MobileDualQuaternion(AsQuaternion(realSum), AsQuaternion(dualSum));
        }

        public Vector3 TransformPoint(Vector3 point)
        {
            Quaternion translation = Multiply(Dual, Conjugate(Real));
            return Real * point + new Vector3(translation.x, translation.y,
                translation.z) * 2f;
        }

        public Vector3 TransformNormal(Vector3 normal) => (Real * normal).normalized;

        public static Quaternion Multiply(Quaternion first, Quaternion second) =>
            new Quaternion(
                first.w * second.x + first.x * second.w + first.y * second.z -
                    first.z * second.y,
                first.w * second.y - first.x * second.z + first.y * second.w +
                    first.z * second.x,
                first.w * second.z + first.x * second.y - first.y * second.x +
                    first.z * second.w,
                first.w * second.w - first.x * second.x - first.y * second.y -
                    first.z * second.z);

        private static Quaternion Conjugate(Quaternion value) =>
            new Quaternion(-value.x, -value.y, -value.z, value.w);

        private static Quaternion Negate(Quaternion value) =>
            new Quaternion(-value.x, -value.y, -value.z, -value.w);

        private static Quaternion Scale(Quaternion value, float factor) =>
            new Quaternion(value.x * factor, value.y * factor,
                value.z * factor, value.w * factor);

        private static Vector4 AsVector(Quaternion value) =>
            new Vector4(value.x, value.y, value.z, value.w);

        private static Quaternion AsQuaternion(Vector4 value) =>
            new Quaternion(value.x, value.y, value.z, value.w);

        private static bool Finite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
