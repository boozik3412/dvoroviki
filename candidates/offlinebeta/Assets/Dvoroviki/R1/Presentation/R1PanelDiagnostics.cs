#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
namespace Dvoroviki.R1.Presentation
{
    public sealed partial class R1Panel
    {
        public string RoomCode => local?.RestoreMatch()?.room_code ?? string.Empty;
        public string LastErrorCode { get; private set; } = string.Empty;
        private void SavePublicProof(string name, JObject result)
        {
            if (!FixtureEnabled || !System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-z0-9-]{1,40}$")) throw new InvalidOperationException("Owned fixture proof only.");
            // Only explicitly constructed non-secret outcomes; never credentials,
            // signatures, keys, recovery values, exception payloads or user input.
            string directory = MvpMigration.Contained(storageRoot, "public-c01-proof");
            Directory.CreateDirectory(directory); result["schema"] = 1; result["utc"] = DateTimeOffset.UtcNow.ToString("o");
            File.WriteAllText(MvpMigration.Contained(directory, name + ".json"), result.ToString(), new UTF8Encoding(false));
        }
        private async Task VerifyPlatformSecurity()
        {
            if (!FixtureEnabled || local == null || api == null || credentials == null) throw new InvalidOperationException("Connected owned profile required.");
            signer ??= R1PlatformSecurity.DeviceProof(local.DeviceRoot, false);
            string publicBefore = signer.PublicKeySpkiBase64;
            using R1Credentials accepted = await api.AuthenticateAsync(signer, local.ProfileKey, "profile_login", lifetime.Token);
            using IDeviceProof reopened = R1PlatformSecurity.DeviceProof(local.DeviceRoot, false);
            if (reopened.PublicKeySpkiBase64 != publicBefore) throw new CryptographicException("Reopen changed device identity.");
            using R1Credentials reaccepted = await api.AuthenticateAsync(reopened, local.ProfileKey, "profile_login", lifetime.Token);
            string nonce = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            Challenge challenge = await api.PostAsync<ChallengeRequest, Challenge>("/v1/auth/challenges", new ChallengeRequest
            { public_key_spki_base64 = publicBefore, client_nonce = nonce, profile_key = local.ProfileKey, purpose = "profile_login" }, null, lifetime.Token);
            bool changedChallengeRejected = false;
            try { using R1Credentials unexpected = R1Credentials.FromSession(await api.PostAsync<SessionRequest, Session>("/v1/auth/sessions", new SessionRequest
                { challenge_id = challenge.challenge_id, signature_base64 = signer.Sign(challenge.signing_text + "#changed") }, null, lifetime.Token), api.Endpoint); }
            catch (R1ApiException failure) when (failure.Code == "challenge_invalid" || failure.Code == "credential_invalid") { changedChallengeRejected = true; }
            string foreign = new R1LocalProfile(storageRoot, slot == "A" ? "B" : "A").ProfileKey ?? Guid.NewGuid().ToString("D");
            bool changedProfileRejected = false;
            try { using R1Credentials unexpected = await api.AuthenticateAsync(signer, foreign, "profile_login", lifetime.Token); }
            catch (R1ApiException failure) when (failure.Code == "forbidden" || failure.Code == "credential_invalid" || failure.Code == "not_found") { changedProfileRejected = true; }
            IPayloadProtector protector = R1PlatformSecurity.PayloadProtector("C01-proof:" + local.DeviceRoot);
            byte[] plain = Encoding.UTF8.GetBytes("C01-nonsecret-integrity-vector");
            byte[] encrypted = protector.Protect(plain), second = protector.Protect(plain);
            bool roundtrip = protector.Unprotect(encrypted).SequenceEqual(plain);
            bool randomized = !encrypted.SequenceEqual(second) && !encrypted.SequenceEqual(plain);
            byte[] tampered = (byte[])encrypted.Clone(); tampered[tampered.Length - 1] ^= 1;
            bool tamperRejected = false;
            try { protector.Unprotect(tampered); }
            catch (Exception failure) when (failure is CryptographicException || failure is System.ComponentModel.Win32Exception) { tamperRejected = true; }
            bool wrongScopeRejected = false;
            try { R1PlatformSecurity.PayloadProtector("C01-foreign-scope:" + local.DeviceRoot).Unprotect(encrypted); }
            catch (Exception failure) when (failure is CryptographicException || failure is System.ComponentModel.Win32Exception) { wrongScopeRejected = true; }
            using R1Credentials? restored = new R1LocalProfile(storageRoot, slot).RestoreSession(api.Endpoint);
            bool sessionReopened = restored?.ProfileKey == credentials.ProfileKey;
            if (!changedChallengeRejected || !changedProfileRejected || !roundtrip || !randomized || !tamperRejected || !wrongScopeRejected || !sessionReopened)
                throw new CryptographicException("Platform security proof failed; no secret values logged.");
            SavePublicProof("platform-security", new JObject { ["provider"] = signer.GetType().Name,
                ["platform"] = UnityEngine.Application.platform.ToString(), ["protected_extension"] = R1PlatformSecurity.ProtectedExtension,
                ["server_accepted_signed_device"] = true, ["reopened_same_public_identity"] = true,
                ["server_accepted_reopened_identity"] = true, ["changed_challenge_rejected"] = changedChallengeRejected,
                ["changed_profile_rejected"] = changedProfileRejected, ["protected_roundtrip"] = roundtrip,
                ["randomized_ciphertext"] = randomized, ["tamper_rejected"] = tamperRejected,
                ["other_scope_rejected"] = wrongScopeRejected, ["encrypted_session_reopened"] = sessionReopened,
                ["private_values_exported"] = false });
            feedback = "Защищённый вход проверен сервером. Подмена запроса и чтение чужого защищённого состояния отклонены."; ShowAccount();
        }
    }
}
