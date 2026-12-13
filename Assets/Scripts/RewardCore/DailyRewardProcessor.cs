using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HabitLibrary.Rewards
{
    public sealed class DailyRewardRequest
    {
        public string dayKey;
        public List<long> completedTodoIds = new List<long>();
        public List<string> statNames = new List<string>();
        public int baseAmount = 1;
        public int goldAmount = 5;
    }

    [Serializable]
    public sealed class DailyStatReward
    {
        public string statName;
        public int amount;
        public int streakDays;
        public int streakBonus;
        public DailyStatReward DeepCopy() => (DailyStatReward)MemberwiseClone();
    }

    [Serializable]
    public sealed class DailyRewardReceipt
    {
        public string dayKey;
        public List<long> completedTodoIds = new List<long>();
        public List<DailyStatReward> growth = new List<DailyStatReward>();
        public int goldAmount;
        public DailyRewardReceipt DeepCopy() => new DailyRewardReceipt
        {
            dayKey = dayKey,
            completedTodoIds = new List<long>(completedTodoIds ?? new List<long>()),
            growth = (growth ?? new List<DailyStatReward>()).Select(item => item.DeepCopy()).ToList(),
            goldAmount = goldAmount
        };
    }

    public sealed class DailyRewardResult
    {
        public bool succeeded;
        public bool alreadyProcessed;
        public DailyRewardReceipt receipt;
    }

    // A day is the reward unit. Splitting a task or repeating a keyword adds no growth.
    public sealed class DailyRewardProcessor
    {
        private static readonly HashSet<string> GrowthStats = new HashSet<string>(StringComparer.Ordinal)
        {
            "hp", "mp", "intelligence", "creativity", "social", "discipline", "empathy",
            "mana", "swordsmanship", "magic", "divinity", "alchemy", "survival"
        };
        private readonly IScheduleRewardStore store;
        public DailyRewardProcessor(IScheduleRewardStore store)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
        }

        public DailyRewardResult Process(ScheduleRewardState state, DailyRewardRequest request)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.completedTodoIds == null || !request.completedTodoIds.Any(id => id > 0) ||
                request.statNames == null) return new DailyRewardResult();
            if (!DateTime.TryParseExact(request.dayKey, "yyyyMMdd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTime day)) return new DailyRewardResult();
            DailyRewardReceipt existing = state.dailyReceipts.Find(item => item.dayKey == request.dayKey);
            if (existing != null)
                return new DailyRewardResult { succeeded = true, alreadyProcessed = true, receipt = existing.DeepCopy() };

            ScheduleRewardState checkpoint = state.DeepCopy();
            DailyRewardReceipt receipt = new DailyRewardReceipt
            {
                dayKey = request.dayKey,
                completedTodoIds = request.completedTodoIds.Where(id => id > 0).Distinct().ToList(),
                goldAmount = Math.Max(0, request.goldAmount)
            };
            foreach (string stat in request.statNames.Where(name => name != null && GrowthStats.Contains(name)).Distinct())
            {
                RewardStreak streak = state.statStreaks.Find(item => item.statName == stat);
                if (streak == null)
                {
                    streak = new RewardStreak { statName = stat };
                    state.statStreaks.Add(streak);
                }
                if (streak.lastGrowthDayKey != request.dayKey)
                {
                    bool consecutive = DateTime.TryParseExact(streak.lastGrowthDayKey, "yyyyMMdd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime previous) && previous.AddDays(1) == day;
                    streak.consecutiveDays = consecutive ? streak.consecutiveDays + 1 : 1;
                    streak.lastGrowthDayKey = request.dayKey;
                    streak.lastBonusAmount = streak.consecutiveDays >= 7 ? 3 : streak.consecutiveDays >= 4 ? 2 : streak.consecutiveDays >= 2 ? 1 : 0;
                    streak.bonusScheduleId = -day.Ticks;
                }
                int bonus = streak.bonusScheduleId == -day.Ticks ? streak.lastBonusAmount : 0;
                int amount = Math.Max(0, request.baseAmount) + bonus;
                state.SetStat(stat, state.GetStat(stat) + amount);
                state.SetGrowth(stat, state.GetGrowth(stat) + amount);
                RewardStatGrowth growth = state.todoGrowth.Find(item => item.statName == stat);
                if (growth == null) state.todoGrowth.Add(new RewardStatGrowth { statName = stat, amount = amount });
                else growth.amount += amount;
                receipt.growth.Add(new DailyStatReward { statName = stat, amount = amount,
                    streakDays = streak.consecutiveDays, streakBonus = bonus });
            }
            int freshTodos = receipt.completedTodoIds.Count(id => !state.processedIds.Contains(id));
            state.totalCompletedTodos += freshTodos;
            state.gold += receipt.goldAmount;
            foreach (long id in receipt.completedTodoIds)
                if (!state.processedIds.Contains(id)) state.processedIds.Add(id);
            state.dailyReceipts.Add(receipt);
            if (store.Save(state)) return new DailyRewardResult { succeeded = true, receipt = receipt.DeepCopy() };
            state.CopyFrom(checkpoint);
            store.Restore(checkpoint);
            return new DailyRewardResult();
        }
    }
}
