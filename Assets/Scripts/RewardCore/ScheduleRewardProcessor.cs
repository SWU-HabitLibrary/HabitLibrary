using System;
using System.Globalization;
using System.Linq;

namespace HabitLibrary.Rewards
{
    public interface IScheduleRewardStore
    {
        bool Save(ScheduleRewardState state);
        void Restore(ScheduleRewardState state);
    }

    public sealed class ScheduleRewardRequest
    {
        public long scheduleId;
        public string statName = "discipline";
        public int amount;
        public int completionGold = 5;
        public string growthDayKey = string.Empty;
    }

    public sealed class ScheduleRewardResult
    {
        public bool succeeded;
        public bool alreadyProcessed;
        public int appliedAmount;
        public int streakDays;
        public int streakBonus;
    }

    public sealed class ScheduleRewardProcessor
    {
        private readonly IScheduleRewardStore store;

        public ScheduleRewardProcessor(IScheduleRewardStore store)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        public ScheduleRewardResult Process(ScheduleRewardState state, ScheduleRewardRequest request)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            RewardReceipt existing = state.receipts.FirstOrDefault(item => item.scheduleId == request.scheduleId);
            if (state.processedIds.Contains(request.scheduleId))
            {
                return new ScheduleRewardResult
                {
                    succeeded = true,
                    alreadyProcessed = true,
                    streakDays = existing == null ? 0 : existing.streakDays,
                    streakBonus = existing == null ? 0 : existing.streakBonus
                };
            }

            ScheduleRewardState checkpoint = state.DeepCopy();
            ScheduleRewardResult result = ApplyRules(state, request);
            if (store.Save(state))
            {
                result.succeeded = true;
                return result;
            }

            state.CopyFrom(checkpoint);
            store.Restore(checkpoint);
            return new ScheduleRewardResult();
        }

        private static ScheduleRewardResult ApplyRules(ScheduleRewardState state, ScheduleRewardRequest request)
        {
            string statName = NormalizeStatName(request.statName);
            int appliedAmount = request.amount;
            int streakDays = 0;
            int streakBonus = 0;

            if (request.amount > 0 && statName != "gold")
            {
                RewardStreak streak = state.statStreaks.FirstOrDefault(item => item.statName == statName);
                if (streak == null)
                {
                    streak = new RewardStreak { statName = statName };
                    state.statStreaks.Add(streak);
                }

                ApplyStreak(streak, request.growthDayKey, request.scheduleId, out streakDays, out streakBonus);
                appliedAmount += streakBonus;
            }

            state.SetStat(statName, state.GetStat(statName) + appliedAmount);
            if (request.amount > 0 && statName != "gold")
            {
                state.gold += Math.Max(0, request.completionGold);
                state.totalCompletedTodos++;
                state.SetGrowth(statName, state.GetGrowth(statName) + appliedAmount);
                RewardStatGrowth todo = state.todoGrowth.FirstOrDefault(item => item.statName == statName);
                if (todo == null) state.todoGrowth.Add(new RewardStatGrowth { statName = statName, amount = appliedAmount });
                else todo.amount += appliedAmount;
            }

            state.receipts.Add(new RewardReceipt
            {
                scheduleId = request.scheduleId,
                streakDays = streakDays,
                streakBonus = streakBonus
            });
            state.processedIds.Add(request.scheduleId);

            return new ScheduleRewardResult
            {
                appliedAmount = appliedAmount,
                streakDays = streakDays,
                streakBonus = streakBonus
            };
        }

        private static void ApplyStreak(
            RewardStreak streak,
            string growthDayKey,
            long scheduleId,
            out int streakDays,
            out int streakBonus)
        {
            if (streak.lastGrowthDayKey == growthDayKey)
            {
                streakDays = streak.consecutiveDays;
                streakBonus = streak.bonusScheduleId == scheduleId ? streak.lastBonusAmount : 0;
                return;
            }

            streak.consecutiveDays = AreConsecutiveDays(streak.lastGrowthDayKey, growthDayKey)
                ? streak.consecutiveDays + 1
                : 1;
            streak.lastGrowthDayKey = growthDayKey;
            streak.lastBonusAmount = GetStreakBonus(streak.consecutiveDays);
            streak.bonusScheduleId = streak.lastBonusAmount > 0 ? scheduleId : 0;
            streakDays = streak.consecutiveDays;
            streakBonus = streak.lastBonusAmount;
        }

        private static int GetStreakBonus(int consecutiveDays)
        {
            if (consecutiveDays >= 7) return 3;
            if (consecutiveDays >= 4) return 2;
            return consecutiveDays >= 2 ? 1 : 0;
        }

        private static bool AreConsecutiveDays(string previousDayKey, string currentDayKey)
        {
            DateTime previous;
            DateTime current;
            return DateTime.TryParseExact(previousDayKey, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out previous) &&
                   DateTime.TryParseExact(currentDayKey, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out current) &&
                   current == previous.AddDays(1);
        }

        private static string NormalizeStatName(string statName)
        {
            switch (statName)
            {
                case "hp":
                case "mp":
                case "intelligence":
                case "creativity":
                case "social":
                case "discipline":
                case "empathy":
                case "mana":
                case "swordsmanship":
                case "magic":
                case "divinity":
                case "alchemy":
                case "survival":
                case "gold":
                    return statName;
                default:
                    return "discipline";
            }
        }
    }
}
