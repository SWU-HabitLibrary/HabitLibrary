using System;
using System.Collections.Generic;
using System.Linq;

namespace HabitLibrary.Rewards
{
    [Serializable]
    public sealed class ScheduleRewardState
    {
        public int hp;
        public int mp;
        public int intelligence;
        public int creativity;
        public int social;
        public int discipline;
        public int empathy;
        public int mana;
        public int swordsmanship;
        public int magic;
        public int divinity;
        public int alchemy;
        public int survival;
        public int gold;
        public int totalCompletedTodos;
        public List<RewardStatGrowth> statGrowth = new List<RewardStatGrowth>();
        public List<RewardStatGrowth> todoGrowth = new List<RewardStatGrowth>();
        public List<RewardStreak> statStreaks = new List<RewardStreak>();
        public List<RewardReceipt> receipts = new List<RewardReceipt>();
        public List<long> processedIds = new List<long>();
        public List<DailyRewardReceipt> dailyReceipts = new List<DailyRewardReceipt>();

        public int GetStat(string statName)
        {
            switch (statName)
            {
                case "hp": return hp;
                case "mp": return mp;
                case "intelligence": return intelligence;
                case "creativity": return creativity;
                case "social": return social;
                case "discipline": return discipline;
                case "empathy": return empathy;
                case "mana": return mana;
                case "swordsmanship": return swordsmanship;
                case "magic": return magic;
                case "divinity": return divinity;
                case "alchemy": return alchemy;
                case "survival": return survival;
                case "gold": return gold;
                default: return discipline;
            }
        }

        public void SetStat(string statName, int value)
        {
            value = Math.Max(0, value);
            switch (statName)
            {
                case "hp": hp = value; break;
                case "mp": mp = value; break;
                case "intelligence": intelligence = value; break;
                case "creativity": creativity = value; break;
                case "social": social = value; break;
                case "discipline": discipline = value; break;
                case "empathy": empathy = value; break;
                case "mana": mana = value; break;
                case "swordsmanship": swordsmanship = value; break;
                case "magic": magic = value; break;
                case "divinity": divinity = value; break;
                case "alchemy": alchemy = value; break;
                case "survival": survival = value; break;
                case "gold": gold = value; break;
                default: discipline = value; break;
            }
        }

        public int GetGrowth(string statName)
        {
            RewardStatGrowth growth = statGrowth.FirstOrDefault(item => item.statName == statName);
            return growth == null ? 0 : growth.amount;
        }

        public void SetGrowth(string statName, int amount)
        {
            RewardStatGrowth growth = statGrowth.FirstOrDefault(item => item.statName == statName);
            if (growth == null)
            {
                statGrowth.Add(new RewardStatGrowth { statName = statName, amount = Math.Max(0, amount) });
                return;
            }
            growth.amount = Math.Max(0, amount);
        }

        public ScheduleRewardState DeepCopy()
        {
            ScheduleRewardState copy = new ScheduleRewardState();
            copy.CopyFrom(this);
            return copy;
        }

        public void CopyFrom(ScheduleRewardState source)
        {
            hp = source.hp;
            mp = source.mp;
            intelligence = source.intelligence;
            creativity = source.creativity;
            social = source.social;
            discipline = source.discipline;
            empathy = source.empathy;
            mana = source.mana;
            swordsmanship = source.swordsmanship;
            magic = source.magic;
            divinity = source.divinity;
            alchemy = source.alchemy;
            survival = source.survival;
            gold = source.gold;
            totalCompletedTodos = source.totalCompletedTodos;
            statGrowth = source.statGrowth.Select(item => item.DeepCopy()).ToList();
            todoGrowth = source.todoGrowth.Select(item => item.DeepCopy()).ToList();
            statStreaks = source.statStreaks.Select(item => item.DeepCopy()).ToList();
            receipts = source.receipts.Select(item => item.DeepCopy()).ToList();
            processedIds = new List<long>(source.processedIds);
            dailyReceipts = source.dailyReceipts.Select(item => item.DeepCopy()).ToList();
        }
    }

    [Serializable]
    public sealed class RewardStatGrowth
    {
        public string statName = string.Empty;
        public int amount;
        public RewardStatGrowth DeepCopy() => new RewardStatGrowth { statName = statName, amount = amount };
    }

    [Serializable]
    public sealed class RewardStreak
    {
        public string statName = string.Empty;
        public string lastGrowthDayKey = string.Empty;
        public int consecutiveDays;
        public long bonusScheduleId;
        public int lastBonusAmount;
        public RewardStreak DeepCopy() => new RewardStreak
        {
            statName = statName,
            lastGrowthDayKey = lastGrowthDayKey,
            consecutiveDays = consecutiveDays,
            bonusScheduleId = bonusScheduleId,
            lastBonusAmount = lastBonusAmount
        };
    }

    [Serializable]
    public sealed class RewardReceipt
    {
        public long scheduleId;
        public int streakDays;
        public int streakBonus;
        public RewardReceipt DeepCopy() => new RewardReceipt
        {
            scheduleId = scheduleId,
            streakDays = streakDays,
            streakBonus = streakBonus
        };
    }
}
