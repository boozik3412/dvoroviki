using System;
using System.Collections.Generic;

namespace Dvoroviki.Headquarters.Checks
{
    internal sealed class InMemoryHeadquartersStore : IHeadquartersStore
    {
        private readonly Dictionary<ProfileId, HeadquartersSnapshot> snapshots =
            new Dictionary<ProfileId, HeadquartersSnapshot>();
        private readonly HashSet<ProfileId> corruptProfiles = new HashSet<ProfileId>();

        public int LoadAttempts { get; private set; }
        public int SaveAttempts { get; private set; }
        public int SuccessfulSaves { get; private set; }
        public bool FailNextSave { get; set; }
        public bool ConflictNextSave { get; set; }
        public bool FailNextLoad { get; set; }

        public StoreLoadResult Load(ProfileId profileId)
        {
            LoadAttempts++;
            if (FailNextLoad)
            {
                FailNextLoad = false;
                return StoreLoadResult.Failure();
            }
            if (corruptProfiles.Contains(profileId)) return StoreLoadResult.Corrupt();
            return snapshots.TryGetValue(profileId, out HeadquartersSnapshot? snapshot)
                ? StoreLoadResult.Found(snapshot.DeepCopy())
                : StoreLoadResult.NotFound();
        }

        public StoreSaveStatus TrySave(ProfileId profileId, HeadquartersSnapshot candidate, long expectedRevision)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            SaveAttempts++;
            if (FailNextSave)
            {
                FailNextSave = false;
                return StoreSaveStatus.Failure;
            }
            if (ConflictNextSave)
            {
                ConflictNextSave = false;
                return StoreSaveStatus.Conflict;
            }
            if (candidate.ProfileId != profileId) return StoreSaveStatus.Failure;
            if (candidate.Revision != checked(expectedRevision + 1)) return StoreSaveStatus.Failure;
            if (snapshots.TryGetValue(profileId, out HeadquartersSnapshot? current))
            {
                if (current.Revision != expectedRevision) return StoreSaveStatus.Conflict;
            }
            else if (expectedRevision != 0)
            {
                return StoreSaveStatus.Conflict;
            }

            snapshots[profileId] = candidate.DeepCopy();
            corruptProfiles.Remove(profileId);
            SuccessfulSaves++;
            return StoreSaveStatus.Saved;
        }

        public void Inject(ProfileId key, HeadquartersSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            snapshots[key] = snapshot.DeepCopy();
            corruptProfiles.Remove(key);
        }

        public void InjectCorrupt(ProfileId key)
        {
            snapshots.Remove(key);
            corruptProfiles.Add(key);
        }

        public HeadquartersSnapshot? Peek(ProfileId key) =>
            snapshots.TryGetValue(key, out HeadquartersSnapshot? snapshot) ? snapshot.DeepCopy() : null;
    }
}
