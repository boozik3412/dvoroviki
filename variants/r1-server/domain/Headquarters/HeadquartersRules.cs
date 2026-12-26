using System;
using System.Collections.Generic;
using Dvoroviki.Progression;

namespace Dvoroviki.Headquarters
{
    public sealed class HeadquartersRules
    {
        public HeadquartersRules(
            BalanceRules progressionRules,
            int needMinimum,
            int needMaximum,
            int initialNeed,
            TimeSpan screenDecayPeriod,
            int screenDecayAmount,
            TimeSpan offlineRecoveryAfter,
            int offlineSatietyFloor,
            int offlineEnergyTarget,
            int offlineMoodFloor,
            int feedIncrease,
            int playIncrease,
            int cleanIncrease,
            int restTarget,
            int trustPerUniqueAction,
            int careTrustDailyCap,
            IEnumerable<int> trustMilestones)
        {
            ProgressionRules = progressionRules ?? throw new ArgumentNullException(nameof(progressionRules));
            if (needMinimum < 0) throw new ArgumentOutOfRangeException(nameof(needMinimum));
            if (needMaximum <= needMinimum) throw new ArgumentOutOfRangeException(nameof(needMaximum));
            ValidateNeed(initialNeed, needMinimum, needMaximum, nameof(initialNeed));
            if (screenDecayPeriod <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(screenDecayPeriod));
            if (screenDecayAmount <= 0) throw new ArgumentOutOfRangeException(nameof(screenDecayAmount));
            if (offlineRecoveryAfter < screenDecayPeriod) throw new ArgumentOutOfRangeException(nameof(offlineRecoveryAfter));
            ValidateNeed(offlineSatietyFloor, needMinimum, needMaximum, nameof(offlineSatietyFloor));
            ValidateNeed(offlineEnergyTarget, needMinimum, needMaximum, nameof(offlineEnergyTarget));
            ValidateNeed(offlineMoodFloor, needMinimum, needMaximum, nameof(offlineMoodFloor));
            if (feedIncrease <= 0) throw new ArgumentOutOfRangeException(nameof(feedIncrease));
            if (playIncrease <= 0) throw new ArgumentOutOfRangeException(nameof(playIncrease));
            if (cleanIncrease <= 0) throw new ArgumentOutOfRangeException(nameof(cleanIncrease));
            ValidateNeed(restTarget, needMinimum, needMaximum, nameof(restTarget));
            if (trustPerUniqueAction <= 0) throw new ArgumentOutOfRangeException(nameof(trustPerUniqueAction));
            if (careTrustDailyCap <= 0 || careTrustDailyCap > progressionRules.Care.TrustDailyCap)
                throw new ArgumentOutOfRangeException(nameof(careTrustDailyCap));
            if (progressionRules.Care.Xp != 0 || progressionRules.Care.Sparks != 0)
                throw new ArgumentException("Care progression rules must grant zero XP and zero sparks.", nameof(progressionRules));
            if (trustMilestones == null) throw new ArgumentNullException(nameof(trustMilestones));
            var milestones = new List<int>(trustMilestones);
            if (milestones.Count != 3) throw new ArgumentException("Exactly three trust milestones are required.", nameof(trustMilestones));
            for (int index = 0; index < milestones.Count; index++)
            {
                if (milestones[index] <= 0) throw new ArgumentOutOfRangeException(nameof(trustMilestones));
                if (index > 0 && milestones[index] <= milestones[index - 1])
                    throw new ArgumentException("Trust milestones must increase.", nameof(trustMilestones));
            }

            NeedMinimum = needMinimum;
            NeedMaximum = needMaximum;
            InitialNeed = initialNeed;
            ScreenDecayPeriod = screenDecayPeriod;
            ScreenDecayAmount = screenDecayAmount;
            OfflineRecoveryAfter = offlineRecoveryAfter;
            OfflineSatietyFloor = offlineSatietyFloor;
            OfflineEnergyTarget = offlineEnergyTarget;
            OfflineMoodFloor = offlineMoodFloor;
            FeedIncrease = feedIncrease;
            PlayIncrease = playIncrease;
            CleanIncrease = cleanIncrease;
            RestTarget = restTarget;
            TrustPerUniqueAction = trustPerUniqueAction;
            CareTrustDailyCap = careTrustDailyCap;
            TrustMilestones = milestones.AsReadOnly();
        }

        public BalanceRules ProgressionRules { get; }
        public int NeedMinimum { get; }
        public int NeedMaximum { get; }
        public int InitialNeed { get; }
        public TimeSpan ScreenDecayPeriod { get; }
        public int ScreenDecayAmount { get; }
        public TimeSpan OfflineRecoveryAfter { get; }
        public int OfflineSatietyFloor { get; }
        public int OfflineEnergyTarget { get; }
        public int OfflineMoodFloor { get; }
        public int FeedIncrease { get; }
        public int PlayIncrease { get; }
        public int CleanIncrease { get; }
        public int RestTarget { get; }
        public int TrustPerUniqueAction { get; }
        public int CareTrustDailyCap { get; }
        public IReadOnlyList<int> TrustMilestones { get; }

        internal int ClampNeed(long value)
        {
            if (value < NeedMinimum) return NeedMinimum;
            if (value > NeedMaximum) return NeedMaximum;
            return (int)value;
        }

        private static void ValidateNeed(int value, int minimum, int maximum, string parameter)
        {
            if (value < minimum || value > maximum) throw new ArgumentOutOfRangeException(parameter);
        }
    }
}
