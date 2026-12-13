using System.Linq;
using HabitLibrary.Rewards;

public static class CharacterScheduleRewardAdapter
{
    public static ScheduleRewardState ToState(Character character)
    {
        character.EnsureValidRuntimeData();
        return new ScheduleRewardState
        {
            hp = character.hp,
            mp = character.mp,
            intelligence = character.intelligence,
            creativity = character.creativity,
            social = character.social,
            discipline = character.discipline,
            empathy = character.empathy,
            mana = character.mana,
            swordsmanship = character.swordsmanship,
            magic = character.magic,
            divinity = character.divinity,
            alchemy = character.alchemy,
            survival = character.survival,
            gold = character.gold,
            totalCompletedTodos = character.totalCompletedTodos,
            statGrowth = character.statGrowth.Select(item => new RewardStatGrowth
            {
                statName = item.statName,
                amount = item.amount
            }).ToList(),
            todoGrowth = character.todoStatGrowth.Select(item => new RewardStatGrowth
            {
                statName = item.statName,
                amount = item.amount
            }).ToList(),
            statStreaks = character.statStreaks.Select(item => new RewardStreak
            {
                statName = item.statName,
                lastGrowthDayKey = item.lastGrowthDayKey,
                consecutiveDays = item.consecutiveDays,
                bonusScheduleId = item.bonusScheduleId,
                lastBonusAmount = item.lastBonusAmount
            }).ToList(),
            receipts = character.scheduleRewardReceipts.Select(item => new RewardReceipt
            {
                scheduleId = item.scheduleId,
                streakDays = item.streakDays,
                streakBonus = item.streakBonus
            }).ToList(),
            processedIds = character.processedScheduleIds.ToList(),
            dailyReceipts = character.dailyRewardReceipts.Select(item => item.DeepCopy()).ToList()
        };
    }

    public static void ApplyToCharacter(ScheduleRewardState state, Character character)
    {
        character.hp = state.hp;
        character.mp = state.mp;
        character.intelligence = state.intelligence;
        character.creativity = state.creativity;
        character.social = state.social;
        character.discipline = state.discipline;
        character.empathy = state.empathy;
        character.mana = state.mana;
        character.swordsmanship = state.swordsmanship;
        character.magic = state.magic;
        character.divinity = state.divinity;
        character.alchemy = state.alchemy;
        character.survival = state.survival;
        character.gold = state.gold;
        character.totalCompletedTodos = state.totalCompletedTodos;
        character.statGrowth = state.statGrowth.Select(item => new StatGrowth(item.statName, item.amount)).ToList();
        character.todoStatGrowth = state.todoGrowth.Select(item => new StatGrowth(item.statName, item.amount)).ToList();
        character.statStreaks = state.statStreaks.Select(item => new StatStreak(item.statName)
        {
            lastGrowthDayKey = item.lastGrowthDayKey,
            consecutiveDays = item.consecutiveDays,
            bonusScheduleId = item.bonusScheduleId,
            lastBonusAmount = item.lastBonusAmount
        }).ToList();
        character.scheduleRewardReceipts = state.receipts.Select(item => new ScheduleRewardReceipt(
            item.scheduleId,
            item.streakDays,
            item.streakBonus)).ToList();
        character.processedScheduleIds = state.processedIds.ToList();
        character.dailyRewardReceipts = state.dailyReceipts.Select(item => item.DeepCopy()).ToList();
    }
}

public sealed class CharacterScheduleRewardStore : IScheduleRewardStore
{
    private readonly GameManager gameManager;
    private readonly Character character;

    public CharacterScheduleRewardStore(GameManager gameManager, Character character)
    {
        this.gameManager = gameManager;
        this.character = character;
    }

    public bool Save(ScheduleRewardState state)
    {
        CharacterScheduleRewardAdapter.ApplyToCharacter(state, character);
        return gameManager.SaveCurrentCharacter();
    }

    public void Restore(ScheduleRewardState state)
    {
        CharacterScheduleRewardAdapter.ApplyToCharacter(state, character);
    }
}
