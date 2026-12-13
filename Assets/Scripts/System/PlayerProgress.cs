using System;

[Serializable]
public sealed class PlayerProgress
{
    public string explorationDayKey;
    public int explorationsToday;
    public string lastSeenDayKey;
    public string restMessageDayKey;
    public string lastDailyReviewDayKey;
    public string lastWeeklyReviewKey;
}
