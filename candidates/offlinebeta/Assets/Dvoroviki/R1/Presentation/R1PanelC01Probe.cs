#nullable enable
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Dvoroviki.R1.Client;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Read-only internal observations. No bearer, signature, recovery
    /// code, private key or plaintext request is returned. The driver exports
    /// only explicitly selected booleans/counts, never this whole object.</summary>
    public sealed class R1C01Probe
    {
        public string ProfileKey = "", PendingHash = "", QaIdentityDigest = "", QaProfileDigest = "", RankingState = "";
        public int PendingCount, PuzzleDraftCount;
        public bool ControlledLossInjected, QaCreatedHere, QaDeleted, QaDisjoint, QaHasOldSession, QaHasRecovery;
        public long Revision, Xp, Sparks;
    }
    public sealed partial class R1Panel
    {
        public R1C01Probe ObserveC01()
        {
            if (!FixtureEnabled || local == null) throw new InvalidOperationException("Explicit owned internal fixture required.");
            var result = new R1C01Probe { ProfileKey = local.ProfileKey ?? "", Revision = profile?.revision ?? -1,
                Xp = profile?.heroes.Sum(hero => Convert.ToInt64(hero.xp)) ?? 0, Sparks = profile?.sparks ?? 0,
                ControlledLossInjected = api?.ControlledLossInjected == true, RankingState = c01LastLeaderboardState,
                PuzzleDraftCount = puzzle?.Route != null ? route.Count : puzzle?.Energy != null ? edges.Count : sequence.Count,
                QaCreatedHere = accountQaCreatedHere, QaDeleted = accountQaDeleted,
                QaDisjoint = accountQaCreatedHere && accountQaKey != local.ProfileKey && accountQaLocal?.ProfileKey == accountQaKey,
                QaHasOldSession = accountQaRevokedLogin != null, QaHasRecovery = accountQaRecovery != null };
            if (local.ProfileKey != null)
            {
                var pending = new ProtectedReceiptQueue(local.QueueRoot, local.ProfileKey).Pending(); result.PendingCount = pending.Count;
                if (pending.Count == 1) result.PendingHash = C01Digest(pending[0].Payload);
            }
            if (accountQaProof != null) result.QaIdentityDigest = C01Digest(Encoding.UTF8.GetBytes(accountQaProof.PublicKeySpkiBase64));
            if (accountQaKey.Length > 0) result.QaProfileDigest = C01Digest(Encoding.UTF8.GetBytes(accountQaKey));
            return result;
        }
        public bool C01PuzzleSolved(string id)
        { if (!FixtureEnabled || local == null) throw new InvalidOperationException(); return local.PuzzleSolved(id); }
        public bool C01StoryCompleted(string id)
        { if (!FixtureEnabled || local == null) throw new InvalidOperationException(); return local.StoryCompleted(id); }
        private static string C01Digest(byte[] value)
        { using SHA256 hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(value)).Replace("-", "").ToLowerInvariant(); }
    }
}
