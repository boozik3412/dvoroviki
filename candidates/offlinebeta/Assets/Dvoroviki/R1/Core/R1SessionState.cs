#nullable enable
using System;

namespace Dvoroviki.R1.Client
{
    public enum R1ConnectionStatus { Offline, Connecting, Authenticated, Reconnecting, Expired, UpgradeRequired, Failed }
    public sealed class R1SessionState
    {
        public string Slot { get; private set; } = "A";
        public string ProfileId { get; private set; } = string.Empty;
        public long Generation { get; private set; }
        public long Revision { get; private set; } = -1;
        public long ExpiresUnixSeconds { get; private set; }
        public R1ConnectionStatus Status { get; private set; } = R1ConnectionStatus.Offline;

        public long SelectSlot(string slot)
        {
            if (slot != "A" && slot != "B") throw new ArgumentException("Unknown local profile slot.");
            Slot = slot; ProfileId = string.Empty; Revision = -1; ExpiresUnixSeconds = 0;
            Generation = checked(Generation + 1); Status = R1ConnectionStatus.Connecting;
            return Generation;
        }

        public bool Authenticate(long generation, string profileId, long expiresUnixSeconds)
        {
            if (generation != Generation || string.IsNullOrWhiteSpace(profileId) || expiresUnixSeconds <= 0 ||
                (ProfileId.Length != 0 && ProfileId != profileId)) return false;
            ProfileId = profileId; ExpiresUnixSeconds = expiresUnixSeconds;
            Status = R1ConnectionStatus.Authenticated; return true;
        }

        public bool AcceptRevision(long generation, string profileId, long revision, long nowUnixSeconds)
        {
            if (generation != Generation || ProfileId.Length == 0 || profileId != ProfileId ||
                Status != R1ConnectionStatus.Authenticated) return false;
            if (nowUnixSeconds >= ExpiresUnixSeconds) { Status = R1ConnectionStatus.Expired; return false; }
            if (revision < 0 || revision <= Revision) return false;
            Revision = revision; return true;
        }

        public long Reconnect()
        {
            Generation = checked(Generation + 1);
            Status = R1ConnectionStatus.Reconnecting; return Generation;
        }

        public void Offline()
        { Generation = checked(Generation + 1); Status = R1ConnectionStatus.Offline; }
        public void RequireUpgrade()
        { Generation = checked(Generation + 1); Status = R1ConnectionStatus.UpgradeRequired; }
        public void Fail()
        { Generation = checked(Generation + 1); Status = R1ConnectionStatus.Failed; }
    }
}
