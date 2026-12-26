using System;

namespace Dvoroviki.Headquarters
{
    public enum StoreLoadStatus
    {
        NotFound = 0,
        Found = 1,
        Corrupt = 2,
        Failure = 3
    }

    public enum StoreSaveStatus
    {
        Saved = 0,
        Conflict = 1,
        Failure = 2
    }

    public sealed class StoreLoadResult
    {
        private StoreLoadResult(StoreLoadStatus status, HeadquartersSnapshot? snapshot)
        {
            Status = status;
            Snapshot = snapshot?.DeepCopy();
        }

        public StoreLoadStatus Status { get; }
        public HeadquartersSnapshot? Snapshot { get; }

        public static StoreLoadResult NotFound() => new StoreLoadResult(StoreLoadStatus.NotFound, null);
        public static StoreLoadResult Found(HeadquartersSnapshot snapshot) =>
            new StoreLoadResult(StoreLoadStatus.Found, snapshot ?? throw new ArgumentNullException(nameof(snapshot)));
        public static StoreLoadResult Corrupt() => new StoreLoadResult(StoreLoadStatus.Corrupt, null);
        public static StoreLoadResult Failure() => new StoreLoadResult(StoreLoadStatus.Failure, null);
    }

    public interface IHeadquartersStore
    {
        StoreLoadResult Load(ProfileId profileId);
        StoreSaveStatus TrySave(ProfileId profileId, HeadquartersSnapshot candidate, long expectedRevision);
    }
}
