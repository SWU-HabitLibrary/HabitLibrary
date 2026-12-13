using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using HabitLibrary.Rewards;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Random = UnityEngine.Random;

// Offline, synthetic cohorts only. Uses the same selection, growth and outcome rules as the game.
public static class NpcCompletionAnalysis
{
    private const string Output = "Logs/NpcCompletionAnalysis-2026-10-25.json";
    private const string Copy = "docs/data/npc_completion_analysis_2026-10-25.json";
    private const int MainSamples = 300;
    private const int TargetSamples = 150;
    private static readonly DateTime FirstDay = new DateTime(2026, 1, 5);
    private static readonly string[] Profiles = { "routine", "rotating" };
    private static readonly string[] Policies = { "friend-safe", "marriage-safe", "random" };
    private static readonly string[] Rotation = { "산책", "공부", "그림", "친구와 대화", "요리", "마법", "길찾기" };

    [Serializable] public sealed class NpcSummary
    {
        public string id;
        public string name;
        public int met;
        public int chapter1;
        public int chapter2;
        public int chapter3;
        public int chapter4;
        public int marriageQualified;
        public int friendshipQualified;
        public int selectedMarriage;
        public int selectedFriendship;
    }
    [Serializable] public sealed class Cohort
    {
        public string frequency;
        public string profile;
        public string policy;
        public string target;
        public int samples;
        public int baseSeed;
        public int explorationRunsPerCampaign;
        public int anyNpcMet;
        public int anyChapter4;
        public int anyMarriageQualified;
        public int anyFriendshipQualified;
        public int selectedMarriage;
        public int selectedFriendship;
        public int noRelationshipEnding;
        public int prerequisiteCheckFailures;
        public long processedEvents;
        public double averageNpcsMet;
        public double averageChapters4;
        public double elapsedSeconds;
        public List<NpcSummary> npcs = new List<NpcSummary>();
    }
    [Serializable] public sealed class StructuralCheck
    {
        public string npcId;
        public int fourthChapterGate;
        public int guaranteedRouteAffinity;
        public int forcedFailureAffinity;
        public bool noStatCheckPathExists;
        public bool failedThirdChapterStillProgresses;
        public bool marriageAfterFailedCheck;
        public bool friendshipAfterFailedCheck;
    }
    [Serializable] public sealed class Source
    {
        public string path;
        public string sha256;
    }
    [Serializable] public sealed class Report
    {
        public string analysisDate = "2026-10-25";
        public string unityVersion;
        public string executedUtc;
        public string methodology;
        public string limitations;
        public int npcCount;
        public int eventCount;
        public int activeRelationshipEndingCount;
        public int inactiveRelationshipEndingCount;
        public bool marriageSuppressesFriendship = true;
        public bool noExplorationHasNoRelationshipEnding;
        public List<Source> sources = new List<Source>();
        public List<StructuralCheck> structuralChecks = new List<StructuralCheck>();
        public List<Cohort> cohorts = new List<Cohort>();
        public List<string> completedBatches = new List<string>();
    }
    private sealed class MemoryStore : IScheduleRewardStore
    {
        public bool Save(ScheduleRewardState state) { return true; }
        public void Restore(ScheduleRewardState state) { }
    }

    public static void RunLow() { Run("low"); }
    public static void RunDaily() { Run("daily"); }
    public static void RunThree() { Run("three"); }
    public static void RunSix() { Run("six"); }

    private static void Run(string frequency)
    {
        Random.State previousRandom = Random.state;
        var timer = Stopwatch.StartNew();
        try
        {
            var database = ExplorationStoryCatalog.Load();
            var table = AssetDatabase.LoadAssetAtPath<EndingObject>("Assets/ScriptableObjects/Ending.asset");
            Require(table != null, "Ending definitions are missing.");
            var report = File.Exists(Output) ? JsonUtility.FromJson<Report>(File.ReadAllText(Output)) : new Report();
            Require(report != null && report.analysisDate == "2026-10-25", "Unexpected existing analysis report.");
            report.unityVersion = Application.unityVersion;
            report.executedUtc = DateTime.UtcNow.ToString("O");
            report.methodology = "Actual ExplorationStoryCatalog.SelectEvent, ExplorationChoiceProcessor.ApplyNewChoice, " +
                "DailyRewardProcessor and EndingResolver. 30 consecutive synthetic completion days; age 10 initial stats; " +
                "explore at growthDays 0..29, settle day 30 before final relationship resolution. " +
                "Three distinct events are preassigned before applying any choices, exactly as CreateMap does. " +
                "Low frequency is one run on days 0,3,...27 (10 runs); daily/three/six are 30/90/180 runs. " +
                "Main cohorts have 300 independent seeds; targeted cohorts have 150 each for all 8 NPCs. " +
                "Safe policies select an unchecked choice when available; random selects uniformly. " +
                "Target changes final route choice only: target Marriage, others Friend; it never weights event selection.";
            report.limitations = "Synthetic rule simulation is not a human-play or iPhone test. All three assigned event points " +
                "are assumed found and visited with no early return, scene/load failure or app interruption. No maze generation " +
                "or movement timing is simulated. Six runs assumes three additional daily energy from ads/purchases; daily " +
                "3 runs needs no ads/purchases. Every calendar day is a completion day, so rest-gap streak effects are not included. " +
                "Actual runtime met-day strings use the execution clock, not the synthetic calendar; these strings do not gate " +
                "event selection or relationship endings. Profiles use current keyword mappings, not the proposed new 19-career rules. " +
                "Safe choices know the condition table, an optimistic policy; random provides a less informed comparison. " +
                "Sampling can estimate probabilities but a finite zero is not structural impossibility.";
            report.npcCount = database.npcs.Count;
            report.eventCount = database.events.Count;
            HashSet<string> activeIds = new HashSet<string>(database.npcs.Select(n => n.id));
            var relationshipEndings = table.dataList.Where(e => e.category != "Career").ToList();
            report.activeRelationshipEndingCount = relationshipEndings.Count(e => activeIds.Contains(e.npcId));
            report.inactiveRelationshipEndingCount = relationshipEndings.Count(e => !activeIds.Contains(e.npcId));
            report.sources = Sources();
            report.structuralChecks = StructuralChecks(database, table.dataList);
            var noExploration = new Character(1, "Synthetic", "소녀", 10) { growthDays = 30, endingAchieved = true };
            report.noExplorationHasNoRelationshipEnding = EndingResolver.ResolveMarriage(noExploration, table.dataList) == null &&
                EndingResolver.ResolveFriendship(noExploration, table.dataList) == null;
            report.cohorts.RemoveAll(c => c.frequency == frequency);
            int frequencyIndex = Array.IndexOf(new[] { "low", "daily", "three", "six" }, frequency);
            int seed = 542500 + frequencyIndex * 100000;
            foreach (string profile in Profiles)
                foreach (string policy in Policies)
                    report.cohorts.Add(Simulate(database, table.dataList, frequency, profile, policy, "", MainSamples, seed += 1000));
            // Targeted policy is useful at both paid-free daily and maximum free daily frequency.
            if (frequency == "daily" || frequency == "three")
                foreach (NpcDefinition npc in database.npcs)
                    report.cohorts.Add(Simulate(database, table.dataList, frequency, "routine", "target-safe", npc.id, TargetSamples, seed += 1000));
            if (!report.completedBatches.Contains(frequency)) report.completedBatches.Add(frequency);
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            Directory.CreateDirectory(Path.GetDirectoryName(Copy));
            string json = JsonUtility.ToJson(report, true);
            File.WriteAllText(Output, json, new UTF8Encoding(false));
            File.WriteAllText(Copy, json, new UTF8Encoding(false));
            Debug.Log("NPC_COMPLETION_ANALYSIS batch=" + frequency + " cohorts=" + report.cohorts.Count +
                " elapsedSeconds=" + timer.Elapsed.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture) + " output=" + Output);
        }
        finally { Random.state = previousRandom; }
    }

    private static Cohort Simulate(ExplorationStoryDatabase database, List<Ending> endings,
        string frequency, string profile, string policy, string target, int samples, int seed)
    {
        var watch = Stopwatch.StartNew();
        var result = new Cohort { frequency = frequency, profile = profile, policy = policy, target = target,
            samples = samples, baseSeed = seed, explorationRunsPerCampaign = frequency == "low" ? 10 : frequency == "daily" ? 30 : frequency == "three" ? 90 : 180,
            npcs = database.npcs.Select(n => new NpcSummary { id = n.id, name = n.name }).ToList() };
        var perNpcEndings = database.npcs.ToDictionary(n => n.id, n => endings.Where(e => e.npcId == n.id).ToList());
        int metTotal = 0, chapterTotal = 0;
        for (int sample = 0; sample < samples; sample++)
        {
            Random.InitState(seed + sample);
            var character = new Character(1, "Synthetic", "소녀", 10);
            var inventory = new List<ItemData>();
            int runId = 0;
            for (int day = 0; day < 30; day++)
            {
                if (day > 0) SettleDay(character, profile, day - 1);
                character.growthDays = day;
                int runs = frequency == "low" ? (day % 3 == 0 ? 1 : 0) : frequency == "daily" ? 1 : frequency == "three" ? 3 : 6;
                for (int run = 0; run < runs; run++)
                {
                    runId++;
                    var reserved = new HashSet<string>();
                    var assigned = new List<ExplorationEventDefinition>();
                    for (int slot = 0; slot < 3; slot++)
                    {
                        ExplorationEventDefinition selected = ExplorationStoryCatalog.SelectEvent(character, reserved);
                        if (selected == null) break;
                        assigned.Add(selected); reserved.Add(selected.id);
                    }
                    // For full runs, visiting a known target first can affect small stat checks only.
                    if (policy == "target-safe" && ExplorationStoryCatalog.HasMetNpc(character, target))
                        assigned = assigned.OrderByDescending(e => e.npcId == target).ToList();
                    for (int slot = 0; slot < assigned.Count; slot++)
                    {
                        var e = assigned[slot];
                        ExplorationChoiceDefinition choice = Choose(e, policy, target);
                        Require(choice != null, "Event has no choice: " + e.id);
                        var outcome = ExplorationChoiceProcessor.ApplyNewChoice(character, inventory, e, choice, runId + ":" + slot);
                        if (!outcome.passedCheck) result.prerequisiteCheckFailures++;
                        result.processedEvents++;
                    }
                }
            }
            SettleDay(character, profile, 29);
            character.growthDays = 30; character.endingAchieved = true;
            Ending marriage = EndingResolver.ResolveMarriage(character, endings);
            // Actual GameManager contract: only one relationship result; marriage suppresses friendship.
            Ending friendship = marriage == null ? EndingResolver.ResolveFriendship(character, endings) : null;
            if (marriage != null) result.selectedMarriage++;
            if (friendship != null) result.selectedFriendship++;
            if (marriage == null && friendship == null) result.noRelationshipEnding++;
            bool anyMet = false, anyFour = false, anyMarriage = false, anyFriend = false;
            foreach (NpcSummary npc in result.npcs)
            {
                NpcRelationship relation = character.GetNpcRelationship(npc.id, false);
                if (relation != null && relation.stage > 0) { npc.met++; metTotal++; anyMet = true; }
                if (relation != null && relation.stage >= 1) npc.chapter1++;
                if (relation != null && relation.stage >= 2) npc.chapter2++;
                if (relation != null && relation.stage >= 3) npc.chapter3++;
                if (relation != null && relation.stage >= 4) { npc.chapter4++; chapterTotal++; anyFour = true; }
                if (EndingResolver.ResolveMarriage(character, perNpcEndings[npc.id]) != null) { npc.marriageQualified++; anyMarriage = true; }
                if (EndingResolver.ResolveFriendship(character, perNpcEndings[npc.id]) != null) { npc.friendshipQualified++; anyFriend = true; }
                if (marriage != null && marriage.npcId == npc.id) npc.selectedMarriage++;
                if (friendship != null && friendship.npcId == npc.id) npc.selectedFriendship++;
            }
            if (anyMet) result.anyNpcMet++;
            if (anyFour) result.anyChapter4++;
            if (anyMarriage) result.anyMarriageQualified++;
            if (anyFriend) result.anyFriendshipQualified++;
        }
        result.averageNpcsMet = (double)metTotal / samples;
        result.averageChapters4 = (double)chapterTotal / samples;
        result.elapsedSeconds = watch.Elapsed.TotalSeconds;
        Require(result.selectedMarriage + result.selectedFriendship + result.noRelationshipEnding == samples, "Ending result counts mismatch.");
        Require(result.npcs.All(n => n.chapter1 >= n.chapter2 && n.chapter2 >= n.chapter3 && n.chapter3 >= n.chapter4), "Chapter progression counts mismatch.");
        return result;
    }

    private static ExplorationChoiceDefinition Choose(ExplorationEventDefinition e, string policy, string target)
    {
        if (policy == "random") return e.choices[Random.Range(0, e.choices.Count)];
        string route = policy == "friend-safe" || policy == "target-safe" && e.npcId != target ? "Friend" : "Marriage";
        ExplorationChoiceDefinition routed = e.choices.FirstOrDefault(c => c.relationshipRoute == route);
        return routed ?? e.choices.FirstOrDefault(c => string.IsNullOrEmpty(c.requiredStatName)) ?? e.choices.FirstOrDefault();
    }

    private static void SettleDay(Character character, string profile, int completedDay)
    {
        string content = profile == "routine" ? "오늘 루틴 지키기" : Rotation[completedDay % Rotation.Length];
        ScheduleRewardState state = CharacterScheduleRewardAdapter.ToState(character);
        DailyRewardResult result = new DailyRewardProcessor(new MemoryStore()).Process(state, new DailyRewardRequest
        {
            dayKey = FirstDay.AddDays(completedDay).ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            completedTodoIds = new List<long> { completedDay + 1 },
            statNames = DailyGrowthRuleCatalog.GetGrowthStats(content).ToList(),
            baseAmount = DailyGrowthRuleCatalog.Rules.baseAmount,
            goldAmount = DailyGrowthRuleCatalog.Rules.goldAmount
        });
        Require(result.succeeded, "Synthetic daily growth failed.");
        CharacterScheduleRewardAdapter.ApplyToCharacter(state, character);
    }

    private static List<StructuralCheck> StructuralChecks(ExplorationStoryDatabase database, List<Ending> endings)
    {
        var checks = new List<StructuralCheck>();
        foreach (NpcDefinition npc in database.npcs)
        {
            var events = database.events.Where(e => e.npcId == npc.id).OrderBy(e => e.minimumNpcStage).ToList();
            Require(events.Count == 4, "Expected four chapters for " + npc.id);
            var safe = new Character(1, "Synthetic", "소녀", 10);
            var failed = new Character(1, "Synthetic", "소녀", 10);
            var inventory = new List<ItemData>();
            bool thirdFailed = false;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                safe.growthDays = failed.growthDays = e.minimumGrowthDays;
                var safeChoice = Choose(e, "marriage-safe", "");
                ExplorationChoiceProcessor.ApplyNewChoice(safe, inventory, e, safeChoice, "safe-" + i);
                var chosen = i == 2 ? e.choices.First(c => !string.IsNullOrEmpty(c.requiredStatName)) : safeChoice;
                if (i == 2) CharacterStatCatalog.GetGrowthStatOrDefault(chosen.requiredStatName).SetValue(failed, 0);
                var outcome = ExplorationChoiceProcessor.ApplyNewChoice(failed, inventory, e, chosen, "fail-" + i);
                if (i == 2) thirdFailed = !outcome.passedCheck && failed.GetNpcRelationship(npc.id, false).stage == 3;
            }
            var definitions = endings.Where(e => e.npcId == npc.id).ToList();
            checks.Add(new StructuralCheck
            {
                npcId = npc.id, fourthChapterGate = events[3].minimumGrowthDays,
                guaranteedRouteAffinity = safe.GetNpcRelationship(npc.id, false).affinity,
                forcedFailureAffinity = failed.GetNpcRelationship(npc.id, false).affinity,
                noStatCheckPathExists = events.All(e => e.choices.Any(c => string.IsNullOrEmpty(c.requiredStatName))),
                failedThirdChapterStillProgresses = thirdFailed,
                marriageAfterFailedCheck = EndingResolver.ResolveMarriage(failed, definitions) != null,
                friendshipAfterFailedCheck = EndingResolver.ResolveFriendship(failed, definitions) != null
            });
        }
        return checks;
    }

    private static List<Source> Sources()
    {
        string[] paths = { "Assets/Resources/Data/exploration_story.json", "Assets/Resources/Data/additional_npcs.json",
            "Assets/Resources/Data/exploration_world_events.json", "Assets/Resources/Data/daily_growth_rules.json",
            "Assets/ScriptableObjects/Ending.asset", "Assets/Scripts/Exploration/ExplorationStory.cs",
            "Assets/Scripts/Exploration/ExplorationChoiceProcessor.cs", "Assets/Scripts/RewardCore/DailyRewardProcessor.cs",
            "Assets/Scripts/System/GameManager.cs", "Assets/Scripts/Exploration/CreateMap.cs" };
        using (var hash = SHA256.Create())
            return paths.Select(p => new Source { path = p,
                sha256 = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(p))).Replace("-", "").ToLowerInvariant() }).ToList();
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
