using System;
using System.Collections.Generic;
using System.Globalization;

[Serializable]
public class Character
{
    private const int CurrentStatSchemaVersion = 6;

    public int id;
    public string name;
    public string gender;
    public int age;
    public int month;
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
    public int stress;
    public int gold;
    public int growthDays;
    public int totalCompletedTodos;
    public int explorationEventsCompleted;
    public int explorationEnergy;
    public bool endingAchieved;
    public int careerEndingId;
    public int romanceEndingId;
    public int friendshipEndingId;
    public int statSchemaVersion;

    // DateTime is not supported reliably by Unity's JSON serializer.
    public long lastGrowUpUtcTicks;
    public List<long> processedScheduleIds;
    public List<StatGrowth> statGrowth;
    public List<StatGrowth> todoStatGrowth;
    public List<StatGrowth> explorationStatGrowth;
    public List<StatGrowth> legacyStatGrowth;
    public List<string> processedExplorationRewardIds;
    public List<ExplorationRewardReceipt> explorationRewardReceipts;
    public List<StatStreak> statStreaks;
    public List<ScheduleRewardReceipt> scheduleRewardReceipts;
    public List<NpcRelationship> npcRelationships;
    public List<string> completedExplorationEventIds;
    public List<string> successfulTodoDayKeys;
    public List<string> processedActivityDayKeys;
    public List<string> processedEnergyGrantIds;
    public string lastEnergyRefreshDayKey;

    public Character() : this(0, string.Empty, "소녀", 10)
    {
    }

    public Character(int id, string name, string gender, int age)
    {
        this.id = id;
        this.name = name;
        this.gender = gender;
        this.age = age;
        month = 0;
        stress = 0;
        gold = 1000;
        growthDays = 0;
        totalCompletedTodos = 0;
        explorationEventsCompleted = 0;
        explorationEnergy = 3;
        endingAchieved = false;
        careerEndingId = 0;
        romanceEndingId = 0;
        friendshipEndingId = 0;
        statSchemaVersion = CurrentStatSchemaVersion;
        lastGrowUpUtcTicks = DateTime.UtcNow.Ticks;
        processedScheduleIds = new List<long>();
        statGrowth = new List<StatGrowth>();
        todoStatGrowth = new List<StatGrowth>();
        explorationStatGrowth = new List<StatGrowth>();
        legacyStatGrowth = new List<StatGrowth>();
        processedExplorationRewardIds = new List<string>();
        explorationRewardReceipts = new List<ExplorationRewardReceipt>();
        statStreaks = new List<StatStreak>();
        scheduleRewardReceipts = new List<ScheduleRewardReceipt>();
        npcRelationships = new List<NpcRelationship>();
        completedExplorationEventIds = new List<string>();
        successfulTodoDayKeys = new List<string>();
        processedActivityDayKeys = new List<string>();
        processedEnergyGrantIds = new List<string>();
        lastEnergyRefreshDayKey = GetCurrentGameDayKey();

        hp = CalculateInitialStat(age);
        mp = CalculateInitialStat(age);
        intelligence = CalculateInitialStat(age);
        creativity = CalculateInitialStat(age);
        social = CalculateInitialStat(age);
        discipline = CalculateInitialStat(age);
        empathy = CalculateInitialStat(age);
        mana = CalculateInitialStat(age);
        swordsmanship = CalculateInitialStat(age);
        magic = CalculateInitialStat(age);
        divinity = CalculateInitialStat(age);
        alchemy = CalculateInitialStat(age);
        survival = CalculateInitialStat(age);
    }

    public void EnsureValidRuntimeData()
    {
        if (statSchemaVersion < 2)
        {
            int initialStat = CalculateInitialStat(age);
            mana = initialStat;
            swordsmanship = initialStat;
            magic = initialStat;
            divinity = initialStat;
            alchemy = initialStat;
            survival = initialStat;
        }

        if (statSchemaVersion < 5)
        {
            explorationEnergy = 3;
            lastEnergyRefreshDayKey = GetCurrentGameDayKey();
        }

        if (todoStatGrowth == null) todoStatGrowth = new List<StatGrowth>();
        if (explorationStatGrowth == null) explorationStatGrowth = new List<StatGrowth>();
        if (legacyStatGrowth == null) legacyStatGrowth = new List<StatGrowth>();
        if (processedExplorationRewardIds == null) processedExplorationRewardIds = new List<string>();
        if (explorationRewardReceipts == null) explorationRewardReceipts = new List<ExplorationRewardReceipt>();
        if (statSchemaVersion < 6 && statGrowth != null && legacyStatGrowth.Count == 0)
        {
            // Old saves have no reliable source information. Preserve their progress explicitly.
            foreach (StatGrowth growth in statGrowth)
                if (growth != null) legacyStatGrowth.Add(new StatGrowth(growth.statName, growth.amount));
        }
        statSchemaVersion = CurrentStatSchemaVersion;

        if (lastGrowUpUtcTicks <= 0 || lastGrowUpUtcTicks > DateTime.MaxValue.Ticks)
        {
            lastGrowUpUtcTicks = DateTime.UtcNow.Ticks;
        }

        if (processedScheduleIds == null)
        {
            processedScheduleIds = new List<long>();
        }

        if (statGrowth == null)
        {
            statGrowth = new List<StatGrowth>();
        }

        if (statStreaks == null)
        {
            statStreaks = new List<StatStreak>();
        }

        if (scheduleRewardReceipts == null)
        {
            scheduleRewardReceipts = new List<ScheduleRewardReceipt>();
        }

        if (npcRelationships == null)
        {
            npcRelationships = new List<NpcRelationship>();
        }

        if (completedExplorationEventIds == null)
        {
            completedExplorationEventIds = new List<string>();
        }

        if (successfulTodoDayKeys == null)
        {
            successfulTodoDayKeys = new List<string>();
        }

        if (processedActivityDayKeys == null)
        {
            processedActivityDayKeys = new List<string>();
        }

        if (processedEnergyGrantIds == null)
        {
            processedEnergyGrantIds = new List<string>();
        }

        if (string.IsNullOrEmpty(lastEnergyRefreshDayKey))
        {
            lastEnergyRefreshDayKey = GetCurrentGameDayKey();
        }
    }

    public DateTime GetLastGrowUpUtc()
    {
        EnsureValidRuntimeData();
        return new DateTime(lastGrowUpUtcTicks, DateTimeKind.Utc);
    }

    public void UpdateLastGrowUpTime(DateTime utcTime)
    {
        lastGrowUpUtcTicks = utcTime.ToUniversalTime().Ticks;
    }

    public int GetStatGrowth(string statName)
    {
        EnsureValidRuntimeData();
        StatGrowth growth = statGrowth.Find(item => item.statName == statName);
        return growth == null ? 0 : growth.amount;
    }

    public void SetStatGrowth(string statName, int amount)
    {
        EnsureValidRuntimeData();
        StatGrowth growth = statGrowth.Find(item => item.statName == statName);
        if (growth == null)
        {
            statGrowth.Add(new StatGrowth(statName, MathfMaxZero(amount)));
            return;
        }

        growth.amount = MathfMaxZero(amount);
    }

    public int GetStatValue(string statName)
    {
        switch (statName)
        {
            case "hp": return hp;
            case "intelligence": return intelligence;
            case "mp": return mp;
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
            default: return 0;
        }
    }

    public NpcRelationship GetNpcRelationship(string npcId, bool createIfMissing = true)
    {
        EnsureValidRuntimeData();
        NpcRelationship relationship = npcRelationships.Find(item => item.npcId == npcId);
        if (relationship == null && createIfMissing && !string.IsNullOrEmpty(npcId))
        {
            relationship = new NpcRelationship(npcId);
            npcRelationships.Add(relationship);
        }

        return relationship;
    }

    public int GetCareerStatGrowth(string statName)
    {
        EnsureValidRuntimeData();
        StatGrowth todo = todoStatGrowth.Find(item => item.statName == statName);
        StatGrowth legacy = legacyStatGrowth.Find(item => item.statName == statName);
        return (todo == null ? 0 : todo.amount) + (legacy == null ? 0 : legacy.amount);
    }

    public void AddExplorationGrowth(string statName, int amount)
    {
        EnsureValidRuntimeData();
        if (amount <= 0) return;
        StatGrowth growth = explorationStatGrowth.Find(item => item.statName == statName);
        if (growth == null) explorationStatGrowth.Add(new StatGrowth(statName, amount));
        else growth.amount += amount;
        SetStatGrowth(statName, GetStatGrowth(statName) + amount);
    }

    private static int MathfMaxZero(int value)
    {
        return value < 0 ? 0 : value;
    }

    private static int CalculateInitialStat(int age)
    {
        return 10 + (age - 10) * 5;
    }

    private static string GetCurrentGameDayKey()
    {
        return DateTime.Now.AddHours(-6).ToString("yyyyMMdd");
    }
}

[Serializable]
public class ExplorationRewardReceipt
{
    public string rewardId;
    public ExplorationChoiceOutcome outcome;
}

[Serializable]
public class NpcRelationship
{
    public string npcId;
    public int affinity;
    public int stage;
    public string lastChoiceId;
    public string endingRoute;

    public NpcRelationship(string npcId)
    {
        this.npcId = npcId;
        affinity = 0;
        stage = 0;
        lastChoiceId = string.Empty;
        endingRoute = string.Empty;
    }
}

[Serializable]
public class StatGrowth
{
    public string statName;
    public int amount;

    public StatGrowth(string statName, int amount)
    {
        this.statName = statName;
        this.amount = amount;
    }
}

[Serializable]
public class StatStreak
{
    public string statName;
    public string lastGrowthDayKey;
    public int consecutiveDays;
    public long bonusScheduleId;
    public int lastBonusAmount;

    public StatStreak(string statName)
    {
        this.statName = statName;
        lastGrowthDayKey = string.Empty;
        consecutiveDays = 0;
        bonusScheduleId = 0;
        lastBonusAmount = 0;
    }
}

[Serializable]
public class ScheduleRewardReceipt
{
    public long scheduleId;
    public int streakDays;
    public int streakBonus;

    public ScheduleRewardReceipt(long scheduleId, int streakDays, int streakBonus)
    {
        this.scheduleId = scheduleId;
        this.streakDays = streakDays;
        this.streakBonus = streakBonus;
    }
}

public static class StatStreakRules
{
    public static void ApplyGrowth(
        StatStreak streak,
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
        streak.lastBonusAmount = GetBonus(streak.consecutiveDays);
        streak.bonusScheduleId = streak.lastBonusAmount > 0 ? scheduleId : 0;
        streakDays = streak.consecutiveDays;
        streakBonus = streak.lastBonusAmount;
    }

    public static int GetBonus(int consecutiveDays)
    {
        if (consecutiveDays >= 7)
        {
            return 3;
        }

        if (consecutiveDays >= 4)
        {
            return 2;
        }

        return consecutiveDays >= 2 ? 1 : 0;
    }

    private static bool AreConsecutiveDays(string previousDayKey, string currentDayKey)
    {
        DateTime previousDay;
        DateTime currentDay;
        return DateTime.TryParseExact(
                   previousDayKey,
                   "yyyyMMdd",
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.None,
                   out previousDay) &&
               DateTime.TryParseExact(
                   currentDayKey,
                   "yyyyMMdd",
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.None,
                   out currentDay) &&
               currentDay == previousDay.AddDays(1);
    }
}
