using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public class ExplorationStoryDatabase
{
    public List<NpcDefinition> npcs = new List<NpcDefinition>();
    public List<ExplorationEventDefinition> events = new List<ExplorationEventDefinition>();
}

[Serializable]
public class NpcDefinition
{
    public string id;
    public string name;
    public string gender;
    public string role;
    public string introduction;
    public int age;
    public string personality;
    public string speechStyle;
    public string background;
    public string coreConflict;
    public string arcTheme;
    public string portraitResourcePath;
    public string marriageFutureLetter;
    public string friendFutureLetter;
    public bool romanceable;
    public int marriageEndingId;
    public int friendEndingId;
    public bool autoGenerateEvents;
    public string primaryStat;
    public string secondaryStat;
    public string meetingSituation;
    public string privateConflict;
    public string sharedCrisis;
    public string finalPromise;

    // Kept so existing data made before the marriage/friend split still loads.
    public int romanceEndingId;
}

[Serializable]
public class ExplorationEventDefinition
{
    public string id;
    public string title;
    public string npcId;
    public int minimumGrowthDays;
    public int maximumGrowthDays = -1;
    public int minimumNpcStage;
    public int maximumNpcStage = -1;
    public int minimumAffinity;
    public string prerequisiteEventId;
    public bool repeatable;
    public int weight = 1;
    public List<string> dialogue = new List<string>();
    public List<ExplorationChoiceDefinition> choices = new List<ExplorationChoiceDefinition>();
}

[Serializable]
public class ExplorationChoiceDefinition
{
    public string id;
    public string text;
    public string resultText;
    public string statName;
    public int statAmount;
    public int goldAmount;
    public int itemId;
    public int itemAmount;
    public int affinityAmount;
    public int nextNpcStage = -1;
    public string requiredStatName;
    public int requiredStatAmount;
    public string failureResultText;
    public string failureStatName;
    public int failureStatAmount;
    public int failureGoldAmount;
    public int failureAffinityAmount;
    public string relationshipRoute;
    // Authored narrative intent, for scenario review. Never displayed as a stat hint.
    public string choiceMeaning;
}

[Serializable]
public class ExplorationChoiceOutcome
{
    public bool passedCheck;
    public string resultText;
    public string statName;
    public int statAmount;
    public int goldAmount;
    public int itemId;
    public int itemAmount;
    public string npcId;
    public int affinityAmount;
    public int totalAffinity;
    public string relationshipRoute;
    public string errorMessage;
}

public static class ExplorationStoryCatalog
{
    private static readonly string[] ResourcePaths =
    {
        "Data/exploration_story",
        "Data/additional_npcs",
        "Data/exploration_world_events"
    };
    private static ExplorationStoryDatabase cachedDatabase;

    public static ExplorationStoryDatabase Load()
    {
        if (cachedDatabase != null)
        {
            return cachedDatabase;
        }

        cachedDatabase = new ExplorationStoryDatabase();
        foreach (string resourcePath in ResourcePaths)
        {
            MergeResource(resourcePath, cachedDatabase);
        }

        if (cachedDatabase.events.Count == 0)
        {
            cachedDatabase = CreateFallbackDatabase();
            return cachedDatabase;
        }

        return cachedDatabase;
    }

    private static void MergeResource(string resourcePath, ExplorationStoryDatabase target)
    {
        TextAsset asset = Resources.Load<TextAsset>(resourcePath);
        if (asset == null)
        {
            Debug.LogWarning("Exploration data was not found: Resources/" + resourcePath + ".json");
            return;
        }

        try
        {
            ExplorationStoryDatabase source = JsonUtility.FromJson<ExplorationStoryDatabase>(asset.text);
            if (source == null)
            {
                return;
            }

            foreach (NpcDefinition npc in source.npcs ?? new List<NpcDefinition>())
            {
                if (npc != null && !string.IsNullOrEmpty(npc.id) &&
                    target.npcs.All(existing => existing == null || existing.id != npc.id))
                {
                    if (npc.marriageEndingId == 0)
                    {
                        npc.marriageEndingId = npc.romanceEndingId;
                    }
                    target.npcs.Add(npc);
                }
            }

            foreach (ExplorationEventDefinition storyEvent in source.events ?? new List<ExplorationEventDefinition>())
            {
                if (storyEvent != null && !string.IsNullOrEmpty(storyEvent.id) &&
                    target.events.All(existing => existing == null || existing.id != storyEvent.id))
                {
                    target.events.Add(storyEvent);
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("Exploration data could not be parsed (" + resourcePath + "): " + exception.Message);
        }
    }

    public static NpcDefinition GetNpc(string npcId)
    {
        if (string.IsNullOrEmpty(npcId))
        {
            return null;
        }

        return Load().npcs.FirstOrDefault(npc => npc != null && npc.id == npcId);
    }

    public static bool HasMetNpc(Character character, string npcId)
    {
        if (character == null || GetNpc(npcId) == null) return false;
        NpcRelationship relationship = character.GetNpcRelationship(npcId, false);
        return relationship != null && (!string.IsNullOrEmpty(relationship.firstMetDayKey) ||
                                        relationship.stage > 0 || relationship.affinity > 0 ||
                                        !string.IsNullOrEmpty(relationship.lastChoiceId));
    }

    public static List<NpcDefinition> GetMetNpcs(Character character)
    {
        return Load().npcs.Where(npc => npc != null && HasMetNpc(character, npc.id)).ToList();
    }

    public static ExplorationEventDefinition SelectEvent(Character character, ICollection<string> usedEventIds)
    {
        if (character == null)
        {
            return null;
        }

        character.EnsureValidRuntimeData();
        List<ExplorationEventDefinition> eligible = Load().events
            .Where(item => item != null && IsEligible(item, character, usedEventIds))
            .ToList();

        List<ExplorationEventDefinition> storyEvents = eligible.Where(item => !item.repeatable).ToList();
        List<ExplorationEventDefinition> worldEvents = eligible.Where(item => item.repeatable).ToList();
        if (storyEvents.Count > 0 && (worldEvents.Count == 0 || UnityEngine.Random.value < 0.7f))
        {
            eligible = storyEvents;
        }
        else if (worldEvents.Count > 0)
        {
            eligible = worldEvents;
        }

        if (eligible.Count == 0)
        {
            ExplorationEventDefinition fallback = CreateFallbackDatabase().events[0];
            return usedEventIds != null && usedEventIds.Contains(fallback.id) ? null : fallback;
        }

        int totalWeight = eligible.Sum(item => Mathf.Max(1, item.weight));
        int roll = UnityEngine.Random.Range(0, totalWeight);
        foreach (ExplorationEventDefinition item in eligible)
        {
            roll -= Mathf.Max(1, item.weight);
            if (roll < 0)
            {
                return item;
            }
        }

        return eligible[eligible.Count - 1];
    }

    private static bool IsEligible(
        ExplorationEventDefinition item,
        Character character,
        ICollection<string> usedEventIds)
    {
        if (string.IsNullOrEmpty(item.id) || usedEventIds != null && usedEventIds.Contains(item.id))
        {
            return false;
        }

        if (!item.repeatable && character.completedExplorationEventIds.Contains(item.id))
        {
            return false;
        }

        if (character.growthDays < item.minimumGrowthDays ||
            item.maximumGrowthDays >= 0 && character.growthDays > item.maximumGrowthDays)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(item.prerequisiteEventId) &&
            !character.completedExplorationEventIds.Contains(item.prerequisiteEventId))
        {
            return false;
        }

        if (string.IsNullOrEmpty(item.npcId))
        {
            return true;
        }

        if (GetNpc(item.npcId) == null) return false;

        NpcRelationship relationship = character.GetNpcRelationship(item.npcId, false);
        int stage = relationship == null ? 0 : relationship.stage;
        int affinity = relationship == null ? 0 : relationship.affinity;
        return stage >= item.minimumNpcStage &&
               (item.maximumNpcStage < 0 || stage <= item.maximumNpcStage) &&
               affinity >= item.minimumAffinity;
    }

    private static ExplorationStoryDatabase CreateFallbackDatabase()
    {
        return new ExplorationStoryDatabase
        {
            events = new List<ExplorationEventDefinition>
            {
                new ExplorationEventDefinition
                {
                    id = "fallback_lost_satchel",
                    title = "길 잃은 여행자의 가방",
                    repeatable = true,
                    dialogue = new List<string>
                    {
                        "갈림길 한가운데에 낡은 여행 가방이 놓여 있다.",
                        "주인을 찾을 단서와 아직 쓸 수 있는 물건이 함께 들어 있다."
                    },
                    choices = new List<ExplorationChoiceDefinition>
                    {
                        new ExplorationChoiceDefinition
                        {
                            id = "return",
                            text = "주인을 찾아 돌려준다",
                            resultText = "멀지 않은 곳에서 여행자를 찾아 가방을 돌려주었다.",
                            statName = "empathy",
                            statAmount = 1,
                            goldAmount = 5
                        },
                        new ExplorationChoiceDefinition
                        {
                            id = "mark",
                            text = "발견 장소를 지도에 표시한다",
                            resultText = "안전한 위치에 가방을 두고 지도에 표시했다.",
                            statName = "survival",
                            statAmount = 1,
                            goldAmount = 5
                        }
                    }
                }
            }
        };
    }
}
