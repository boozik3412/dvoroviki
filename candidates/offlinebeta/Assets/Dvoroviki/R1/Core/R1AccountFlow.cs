#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Wire;

namespace Dvoroviki.R1.Client
{
    /// <summary>Canonical fresh-proof account operations. No family role or cached
    /// login token is upgraded to account authority. Secrets stay in memory.</summary>
    public sealed class R1AccountFlow
    {
        private readonly R1HttpApi api;
        public R1AccountFlow(R1HttpApi api) { this.api = api ?? throw new ArgumentNullException(nameof(api)); }
        public async Task<RecoveryKit> CreateRecoveryKit(IDeviceProof currentProof, string profileKey, CancellationToken cancel)
        {
            RequireProfile(profileKey);
            using R1Credentials manage = await api.AuthenticateAsync(currentProof, profileKey, "account_manage", cancel);
            RecoveryKit kit = await api.PostAsync<Empty, RecoveryKit>("/v1/auth/recovery-kit", new Empty(), manage, cancel);
            if (!kit.one_time || string.IsNullOrWhiteSpace(kit.recovery_code)) throw new R1ApiException("protocol_error", 0);
            return kit;
        }
        public async Task<R1Credentials> Recover(IDeviceProof replacementProof, string profileKey, string recoveryCode, CancellationToken cancel)
        {
            RequireProfile(profileKey);
            if (string.IsNullOrWhiteSpace(recoveryCode) || recoveryCode.Length > 256) throw new ArgumentException("Recovery code required.");
            MutationResult mutation = await api.PostAsync<RecoveryRequest, MutationResult>("/v1/auth/recovery",
                new RecoveryRequest { recovery_code = recoveryCode, new_public_key_spki_base64 = replacementProof.PublicKeySpkiBase64 }, null, cancel);
            if (mutation.status != "credential_recovered_login_required") throw new R1ApiException("protocol_error", 0);
            // The replacement key must actually prove the SAME selected profile.
            return await api.AuthenticateAsync(replacementProof, profileKey, "profile_login", cancel);
        }
        public async Task Revoke(R1Credentials login, CancellationToken cancel)
        {
            MutationResult result = await api.PostAsync<Empty, MutationResult>("/v1/auth/revoke", new Empty(), login, cancel);
            if (result.status != "revoked") throw new R1ApiException("protocol_error", 0);
        }
        public async Task DeleteProfile(IDeviceProof proof, string profileKey, string confirmedProfileKey, CancellationToken cancel)
        {
            RequireProfile(profileKey);
            if (confirmedProfileKey != profileKey) throw new InvalidOperationException("Explicit selected-profile confirmation required.");
            using R1Credentials manage = await api.AuthenticateAsync(proof, profileKey, "account_manage", cancel);
            MutationResult result = await api.DeleteAsync<MutationResult>("/v1/profile", manage, cancel);
            if (result.status != "deleted") throw new R1ApiException("protocol_error", 0);
        }
        private static void RequireProfile(string profileKey)
        { if (!Guid.TryParseExact(profileKey, "D", out _)) throw new ArgumentException("Selected server profile required."); }
    }
}
