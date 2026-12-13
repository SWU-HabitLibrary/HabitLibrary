using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public sealed class DailyGrowthRules
{
    public int baseAmount = 1;
    public int goldAmount = 5;
    public string fallbackStat = "discipline";
    public List<ActivityGrowthRule> activities = new List<ActivityGrowthRule>();
}

[Serializable]
public sealed class ActivityGrowthRule
{
    public string id;
    public string label;
    public List<string> keywords = new List<string>();
    public List<string> statNames = new List<string>();
}

// Private completion snapshots use these configurable rules; no prediction is shown in UI.
public static class DailyGrowthRuleCatalog
{
    private static DailyGrowthRules cached;
    public static DailyGrowthRules Rules
    {
        get
        {
            if (cached != null) return cached;
            TextAsset asset = Resources.Load<TextAsset>("Data/daily_growth_rules");
            cached = asset == null ? new DailyGrowthRules() : JsonUtility.FromJson<DailyGrowthRules>(asset.text);
            if (cached == null) cached = new DailyGrowthRules();
            return cached;
        }
    }

    public static IEnumerable<string> GetGrowthStats(string content)
    {
        string text = content ?? string.Empty;
        HashSet<string> stats = new HashSet<string>(StringComparer.Ordinal);
        foreach (ActivityGrowthRule rule in Rules.activities ?? new List<ActivityGrowthRule>())
        {
            if (rule == null || rule.keywords == null || !rule.keywords.Any(word =>
                !string.IsNullOrWhiteSpace(word) && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
            foreach (string stat in rule.statNames ?? new List<string>())
                if (CharacterStatCatalog.TryGetGrowthStat(stat, out _)) stats.Add(stat);
        }
        if (stats.Count == 0) stats.Add(CharacterStatCatalog.ResolveRewardStatName(Rules.fallbackStat));
        return CharacterStatCatalog.GrowthStats.Select(item => item.Name).Where(stats.Contains).ToArray();
    }
}
