using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HabitLibrary.Rewards;

public static class GrowthReviewService
{
    public static string BuildDaily(GameManager manager, DateTime localNow)
    {
        string today = GameDay.GetKey(localNow);
        bool returning = manager.Progress.restMessageDayKey == today;
        string day = GameDay.GetDate(localNow).AddDays(-1).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        DailyRewardReceipt receipt = manager.curCharacter?.dailyRewardReceipts.Find(item => item.dayKey == day);
        StringBuilder text = new StringBuilder();
        if (returning) text.AppendLine("푹 쉰 덕분에 기운이 넘쳐! 뭐든지 다 잘할 수 있을 것 같아.\n오늘은 작은 일 하나부터 함께 시작해 볼까?\n");
        text.AppendLine("어제의 성장 이야기");
        if (receipt == null)
        {
            text.AppendLine(manager.IsGrowingCharacter
                ? "우리의 속도대로 하루를 보내도 괜찮아. 오늘의 작은 실천이 쌓이면 다음 아침에 함께 이야기를 나누자."
                : "새로운 목표를 서두르지 않아도 괜찮아. 오늘도 네 곁에서 일상을 함께할게.");
            return text.ToString();
        }
        text.AppendLine("어제 지킨 " + receipt.completedTodoIds.Count + "개의 작은 약속이 오늘의 나를 만들었어.");
        if (receipt.growth.Count > 0) text.AppendLine(GetStory(receipt.growth[0].statName));
        foreach (DailyStatReward growth in receipt.growth)
            text.AppendLine("· " + CharacterStatCatalog.GetDisplayName(growth.statName) + " +" + growth.amount +
                (growth.streakBonus > 0 ? " (" + growth.streakDays + "일 연속 실천)" : string.Empty));
        return text.ToString();
    }

    public static string BuildWeekly(GameManager manager, DateTime localNow)
    {
        DateTime today = GameDay.GetDate(localNow);
        int sinceMonday = ((int)today.DayOfWeek + 6) % 7;
        string first = today.AddDays(-sinceMonday).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string last = today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        Func<string, bool> inWeek = key => string.CompareOrdinal(key, first) >= 0 && string.CompareOrdinal(key, last) <= 0;
        List<Schedule> completed = manager.jsonManager.LoadDataList<Schedule>(Constants.ScheduleLogData)
            .Where(item => item != null && item.progressType == ProgressType.Successful && !item.hiddenFromHistory && inWeek(item.date))
            .OrderBy(item => item.date).ThenBy(item => item.time).ToList();
        StringBuilder text = new StringBuilder("이번 주, 우리가 함께 쌓은 시간\n\n");
        text.AppendLine("실천한 일 · " + completed.Count + "개");
        foreach (Schedule row in completed.Take(12)) text.AppendLine("✓ " + row.content);
        if (completed.Count > 12) text.AppendLine("그 밖에도 " + (completed.Count - 12) + "개의 약속을 지켰어.");
        if (completed.Count == 0) text.AppendLine("아직 실천 기록이 없어도 괜찮아. 이번 주의 이야기는 지금부터 시작하면 돼.");
        text.AppendLine("\n성장한 분야");
        var growth = (manager.curCharacter?.dailyRewardReceipts ?? new List<DailyRewardReceipt>())
            .Where(item => inWeek(item.dayKey)).SelectMany(item => item.growth)
            .GroupBy(item => item.statName).OrderByDescending(group => group.Sum(item => item.amount)).ToList();
        foreach (var group in growth) text.AppendLine("· " + CharacterStatCatalog.GetDisplayName(group.Key) + " +" + group.Sum(item => item.amount));
        if (growth.Count == 0) text.AppendLine("성장 결과는 아침에 함께 확인하자. 실천의 가치는 숫자가 없어도 그대로야.");
        text.AppendLine("\n새로 생긴 인연");
        var npcs = ExplorationStoryCatalog.Load().npcs;
        List<NpcRelationship> newFriends = (manager.curCharacter?.npcRelationships ?? new List<NpcRelationship>())
            .Where(item => inWeek(item.firstMetDayKey) && npcs.Any(npc => npc.id == item.npcId)).ToList();
        foreach (NpcRelationship relationship in newFriends)
            text.AppendLine("· " + npcs.Find(npc => npc.id == relationship.npcId).name + "와 처음 이야기를 나눴어.");
        if (newFriends.Count == 0) text.AppendLine("익숙한 일상도 소중한 시간이야. 만남은 서두르지 않아도 괜찮아.");
        return text.ToString();
    }

    private static string GetStory(string stat)
    {
        switch (stat)
        {
            case "hp": return "아침의 돌계단을 오르는데 발걸음이 조금 가벼웠어. 어제 움직인 시간이 내 몸에 남아 있었나 봐.";
            case "intelligence": return "도서관의 낯선 문장을 하나 이해했어. 어제 배운 것이 작은 실마리가 되어 주었어.";
            case "mp": return "분주한 도서관에서도 한 페이지에 마음을 모을 수 있었어. 차분히 보낸 시간이 도움이 되었어.";
            case "creativity": return "텅 빈 책갈피에 새로운 무늬가 떠올랐어. 어제 만든 작은 생각이 오늘의 상상이 되었어.";
            case "social": return "처음 보는 이에게 먼저 인사를 건넸어. 어제의 대화가 오늘의 용기를 만들어 주었어.";
            case "discipline": return "책상 위의 일을 하나씩 차근차근 해냈어. 작은 약속을 지키는 손길이 익숙해지고 있어.";
            case "empathy": return "말없이 앉아 있는 여행자의 마음을 조금 헤아릴 수 있었어. 들어 주었던 시간이 따뜻하게 남았어.";
            case "mana": return "손끝에서 작은 빛이 오래 머물렀어. 어제 쌓은 배움과 회복이 내 안에 힘이 되었나 봐.";
            case "swordsmanship": return "훈련용 검을 들고 자세를 잡았어. 어제 움직였던 몸이 오늘의 균형을 기억하고 있었어.";
            case "magic": return "빛의 주문을 한 번 더 시도했더니 어제보다 부드럽게 이어졌어. 천천히 익힌 감각이 남아 있었어.";
            case "divinity": return "작은 등불 앞에서 마음을 가다듬었어. 누군가를 향한 좋은 뜻이 빛처럼 남아 있었어.";
            case "alchemy": return "작업대의 재료를 섞는 손길이 조금 익숙해졌어. 어제의 시도가 오늘의 발견을 도왔어.";
            case "survival": return "갈림길에서 발자국을 살피고 길을 골랐어. 어제 챙긴 작은 지혜가 오늘도 나를 지켜 주었어.";
            default: return "작은 실천 하나가 내 안에 남아 있었어. 우리의 속도로 조금씩 자라고 있어.";
        }
    }
}
