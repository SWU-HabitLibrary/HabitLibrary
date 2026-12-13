using System;
using System.Collections.Generic;

[Serializable]
public class Schedule
{
    public long id;
    public string content;
    public string date;
    public string time;
    public ProgressType progressType;

    // Resolution data makes todo rewards recoverable and idempotent.
    public string rewardStat;
    public List<string> rewardStats = new List<string>();
    public int rewardAmount;
    public int streakDays;
    public int streakBonus;
    public bool rewardApplied;
    public long resolvedUtcTicks;
    public long rewardAvailableUtcTicks;
    public bool hiddenFromHistory;
    public string sourceType;
    public string sourceKey;
    public int rewardOwnerId;
    public long sortOrder;

    public Schedule()
    {
        id = 0;
        content = string.Empty;
        date = string.Empty;
        time = string.Empty;
        progressType = ProgressType.InProgress;
        rewardStat = string.Empty;
        rewardAmount = 0;
        streakDays = 0;
        streakBonus = 0;
        rewardApplied = false;
        resolvedUtcTicks = 0;
        rewardAvailableUtcTicks = 0;
        hiddenFromHistory = false;
        sourceType = string.Empty;
        sourceKey = string.Empty;
    }

    public Schedule(long id, string content, string date, string time, ProgressType progressType)
        : this()
    {
        this.id = id;
        this.content = content;
        this.date = date;
        this.time = time;
        this.progressType = progressType;
    }
}

public enum ProgressType
{
    InProgress,
    Successful,
    Failed,
    Expired,
    Cancelled,
    CarriedOver
}

[Serializable]
public class RoutineData
{
    public string name = "나의 루틴";
    public List<string> items = new List<string>();
    public string lastAppliedDayKey = string.Empty;
    // Sunday is bit 0, Saturday is bit 6. Existing routines keep running every day.
    public int weekdayMask = 127;
}

[Serializable]
public class SchedulePlannerState
{
    public string lastYesterdayImportDayKey = string.Empty;
    public bool autoCarryOverIncomplete;
    public bool completedItemsCollapsed;
}
