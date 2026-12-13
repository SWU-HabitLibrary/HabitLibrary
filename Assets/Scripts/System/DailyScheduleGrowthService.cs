using System;
using System.Collections.Generic;
using System.Linq;
using HabitLibrary.Rewards;
using UnityEngine;

public static class DailyScheduleGrowthService
{
    public static bool TryApplyDueRewards(GameManager manager, List<Schedule> history, out bool changed)
    {
        changed = false;
        long now = DateTime.UtcNow.Ticks;
        var groups = history.Where(item => item != null && !item.rewardApplied &&
                item.rewardAvailableUtcTicks <= now)
            .GroupBy(item => new { item.date, Owner = item.rewardOwnerId == 0 ? manager.curCharacter?.id ?? 0 : item.rewardOwnerId })
            .OrderBy(group => group.Key.date).ThenBy(group => group.Key.Owner).ToList();
        foreach (var group in groups)
        {
            Character owner = manager.CharacterDatas?.Find(item => item.id == group.Key.Owner);
            if (owner == null) return false; // Preserve unresolved rewards rather than assigning a new character.
            owner.EnsureValidRuntimeData();
            List<Schedule> rows = group.ToList();
            List<Schedule> successful = rows.Where(item => item.progressType == ProgressType.Successful).ToList();
            string checkpoint = JsonUtility.ToJson(owner);
            bool[] applied = rows.Select(item => item.rewardApplied).ToArray();
            var legacy = history.Where(item => item.date == group.Key.date &&
                item.progressType == ProgressType.Successful && owner.processedScheduleIds.Contains(item.id)).ToList();
            HashSet<string> previouslyGranted = new HashSet<string>(legacy.Select(item =>
                CharacterStatCatalog.ResolveRewardStatName(item.rewardStat)));
            List<string> statNames = successful.Where(item => !owner.processedScheduleIds.Contains(item.id))
                .SelectMany(item => item.rewardStats != null && item.rewardStats.Count > 0
                    ? item.rewardStats : new List<string> { CharacterStatCatalog.ResolveRewardStatName(item.rewardStat) })
                .Where(name => CharacterStatCatalog.TryGetGrowthStat(name, out _) && !previouslyGranted.Contains(name))
                .Distinct().ToList();
            foreach (Schedule row in rows) row.rewardApplied = true;
            bool growing = owner.lifeMode == CharacterLifeMode.Growing;
            DailyRewardRequest request = new DailyRewardRequest
            {
                dayKey = group.Key.date,
                completedTodoIds = successful.Select(item => item.id).ToList(),
                statNames = growing ? statNames : new List<string>(),
                baseAmount = DailyGrowthRuleCatalog.Rules.baseAmount,
                goldAmount = growing && legacy.Count == 0 ? DailyGrowthRuleCatalog.Rules.goldAmount : 0
            };
            bool saved;
            if (successful.Count > 0 && growing)
            {
                if (GameDay.TryParseKey(group.Key.date, out _) && !owner.successfulTodoDayKeys.Contains(group.Key.date))
                    owner.successfulTodoDayKeys.Add(group.Key.date);
                ScheduleRewardState state = CharacterScheduleRewardAdapter.ToState(owner);
                var store = new DailyGrowthStore(manager, owner, history);
                DailyRewardResult result = new DailyRewardProcessor(store).Process(state, request);
                saved = result.succeeded && (!result.alreadyProcessed || store.Save(state));
            }
            else
            {
                saved = manager.jsonManager.SaveBatch(JsonSaveEntry.List(Constants.CharacterData, manager.CharacterDatas),
                    JsonSaveEntry.List(Constants.ScheduleLogData, history));
            }
            if (!saved)
            {
                JsonUtility.FromJsonOverwrite(checkpoint, owner);
                for (int i = 0; i < rows.Count; i++) rows[i].rewardApplied = applied[i];
                return false; // Keep chronological streak order on retry.
            }
            changed = true;
            manager.NotifyCharacterDataChanged();
        }
        return true;
    }

    private sealed class DailyGrowthStore : IScheduleRewardStore
    {
        private readonly GameManager manager;
        private readonly Character owner;
        private readonly List<Schedule> history;
        public DailyGrowthStore(GameManager manager, Character owner, List<Schedule> history)
        {
            this.manager = manager;
            this.owner = owner;
            this.history = history;
        }
        public bool Save(ScheduleRewardState state)
        {
            CharacterScheduleRewardAdapter.ApplyToCharacter(state, owner);
            return manager.jsonManager.SaveBatch(JsonSaveEntry.List(Constants.CharacterData, manager.CharacterDatas),
                JsonSaveEntry.List(Constants.ScheduleLogData, history));
        }
        public void Restore(ScheduleRewardState state) => CharacterScheduleRewardAdapter.ApplyToCharacter(state, owner);
    }
}
