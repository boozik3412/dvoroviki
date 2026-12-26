#nullable enable
using System;
using System.Collections.Generic;

namespace Dvoroviki.Headquarters.Client
{
    public enum SyntheticProfileSlot { A = 0, B = 1 }

    /// <summary>Internal fixture, never a credential, permission, or real account.</summary>
    public sealed class SyntheticProfile
    {
        internal SyntheticProfile(string suffix)
        {
            ProfileId = new ProfileId("internal-hq-demo-" + suffix);
            StorageNamespace = "hq-demo-" + suffix;
            Assignment = new HeroAssignment(
                new AssignmentId("internal-hq-assignment-" + suffix),
                new HeroId("internal-impulse-" + suffix), HeroArchetype.Impulse,
                0, 0, 0, Array.Empty<string>());
        }

        public ProfileId ProfileId { get; }
        public string StorageNamespace { get; }
        public HeroAssignment Assignment { get; }
        public string Boundary => "INTERNAL / SYNTHETIC";
    }

    /// <summary>
    /// Two explicit external fixture assignments. Reading a fixture does not
    /// initialize a save or replace a missing/corrupt assignment.
    /// </summary>
    public sealed class SyntheticProfileProvider
    {
        private static readonly IReadOnlyList<SyntheticProfile> profiles =
            Array.AsReadOnly(new[] { new SyntheticProfile("a"), new SyntheticProfile("b") });

        public IReadOnlyList<SyntheticProfile> Profiles => profiles;

        public SyntheticProfile Get(SyntheticProfileSlot slot)
        {
            if (slot != SyntheticProfileSlot.A && slot != SyntheticProfileSlot.B)
                throw new ArgumentOutOfRangeException(nameof(slot));
            return profiles[(int)slot];
        }

        public bool TryGet(ProfileId profileId, out SyntheticProfile? profile)
        {
            foreach (SyntheticProfile candidate in profiles)
            {
                if (candidate.ProfileId == profileId)
                {
                    profile = candidate;
                    return true;
                }
            }
            profile = null;
            return false;
        }
    }
}
