using System.Security.Cryptography;
using System.Text;

namespace Dvoroviki.R1;

public static class AuthCrypto
{
    public static bool Verify(string publicSpkiBase64, string signingText, string signatureBase64)
    {
        if (publicSpkiBase64.Length > 512 || signingText.Length is < 1 or > 4096 || signatureBase64.Length > 256) return false;
        try
        {
            byte[] spki = Convert.FromBase64String(publicSpkiBase64);
            byte[] signature = Convert.FromBase64String(signatureBase64);
            if (signature.Length != 64) return false;
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(spki, out int consumed);
            if (consumed != spki.Length || key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7") return false;
            return key.VerifyData(Encoding.UTF8.GetBytes(signingText), signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (Exception error) when (error is FormatException or CryptographicException or ArgumentException) { return false; }
    }

    public static string Fingerprint(string publicSpkiBase64)
    {
        byte[] spki = Convert.FromBase64String(publicSpkiBase64);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(spki, out int consumed);
        if (consumed != spki.Length || key.KeySize != 256 || key.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7") throw new CryptographicException("P256 public SPKI required");
        return Convert.ToHexString(SHA256.HashData(key.ExportSubjectPublicKeyInfo())).ToLowerInvariant();
    }

    public static string HashSecret(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();
    public static string NewSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
