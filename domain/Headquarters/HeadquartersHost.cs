using System;

namespace Dvoroviki.Headquarters
{
    public sealed class HeadquartersHost
    {
        private readonly ProfileId profileId;
        private readonly IHeadquartersStore store;
        private readonly HeadquartersStateMachine stateMachine;
        private HeadquartersSnapshot? current;
        private bool loaded;
        private bool reloadRequired;
        private HeadquartersFailure loadFailure;

        public HeadquartersHost(ProfileId profileId, IHeadquartersStore store, HeadquartersRules rules)
        {
            if (!profileId.IsDefined) throw new ArgumentException("Profile id is required.", nameof(profileId));
            this.profileId = profileId;
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            stateMachine = new HeadquartersStateMachine(rules ?? throw new ArgumentNullException(nameof(rules)));
        }

        public HeadquartersSnapshot? CurrentSnapshot => current?.DeepCopy();

        public HeadquartersResponse Reload()
        {
            reloadRequired = false;
            loaded = false;
            current = null;
            HeadquartersFailure failure = LoadCurrent();
            return failure == HeadquartersFailure.None && current != null
                ? HeadquartersResponse.Success(current, false)
                : HeadquartersResponse.Rejected(failure == HeadquartersFailure.None ? HeadquartersFailure.NotFound : failure);
        }

        public HeadquartersResponse EnsureArrival(HeroAssignment assignment, DateTimeOffset nowUtc)
        {
            if (assignment == null) throw new ArgumentNullException(nameof(assignment));
            HeadquartersFailure ready = Prepare(true);
            if (ready != HeadquartersFailure.None) return HeadquartersResponse.Rejected(ready);
            HeadquartersTransition transition = current == null
                ? stateMachine.CreateArrival(profileId, assignment, nowUtc)
                : stateMachine.EnsureExistingAssignment(current, assignment);
            return Commit(transition, current?.Revision ?? 0);
        }

        public HeadquartersResponse ApplyCare(CareCommand command, DateTimeOffset nowUtc)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            HeadquartersFailure ready = Prepare(false);
            if (ready != HeadquartersFailure.None) return HeadquartersResponse.Rejected(ready);
            HeadquartersTransition transition = stateMachine.ApplyCare(current!, command, nowUtc);
            return Commit(transition, current!.Revision);
        }

        public HeadquartersResponse ObserveReturn(DateTimeOffset nowUtc)
        {
            HeadquartersFailure ready = Prepare(false);
            if (ready != HeadquartersFailure.None) return HeadquartersResponse.Rejected(ready);
            HeadquartersTransition transition = stateMachine.ObserveReturn(current!, nowUtc);
            return Commit(transition, current!.Revision);
        }

        private HeadquartersFailure Prepare(bool allowNotFound)
        {
            if (reloadRequired) return HeadquartersFailure.ReloadRequired;
            if (!loaded) _ = LoadCurrent();
            if (loadFailure == HeadquartersFailure.NotFound && allowNotFound) return HeadquartersFailure.None;
            if (loadFailure != HeadquartersFailure.None) return loadFailure;
            if (current == null && !allowNotFound) return HeadquartersFailure.NotInitialized;
            return HeadquartersFailure.None;
        }

        private HeadquartersFailure LoadCurrent()
        {
            StoreLoadResult result = store.Load(profileId);
            loaded = true;
            current = null;
            if (result.Status == StoreLoadStatus.NotFound)
                return loadFailure = HeadquartersFailure.NotFound;
            if (result.Status == StoreLoadStatus.Corrupt)
                return loadFailure = HeadquartersFailure.CorruptSnapshot;
            if (result.Status == StoreLoadStatus.Failure)
                return loadFailure = HeadquartersFailure.StoreFailure;
            if (result.Snapshot == null)
                return loadFailure = HeadquartersFailure.CorruptSnapshot;
            HeadquartersFailure validation = stateMachine.ValidateSnapshot(result.Snapshot, profileId);
            if (validation != HeadquartersFailure.None) return loadFailure = validation;
            current = result.Snapshot.DeepCopy();
            loadFailure = HeadquartersFailure.None;
            return loadFailure;
        }

        private HeadquartersResponse Commit(HeadquartersTransition transition, long expectedRevision)
        {
            if (!transition.Succeeded || transition.Snapshot == null)
                return HeadquartersResponse.Rejected(transition.Failure);
            if (!transition.Changed)
                return HeadquartersResponse.Success(transition.Snapshot, false, transition.IdempotentReplay, transition.CareReceipt);

            HeadquartersFailure validation = stateMachine.ValidateSnapshot(transition.Snapshot, profileId);
            if (validation != HeadquartersFailure.None) return HeadquartersResponse.Rejected(validation);
            StoreSaveStatus saved = store.TrySave(profileId, transition.Snapshot, expectedRevision);
            if (saved == StoreSaveStatus.Saved)
            {
                current = transition.Snapshot.DeepCopy();
                loadFailure = HeadquartersFailure.None;
                return HeadquartersResponse.Success(current, true, transition.IdempotentReplay, transition.CareReceipt);
            }
            reloadRequired = true;
            return HeadquartersResponse.Rejected(
                saved == StoreSaveStatus.Conflict ? HeadquartersFailure.StoreConflict : HeadquartersFailure.StoreFailure);
        }
    }
}
