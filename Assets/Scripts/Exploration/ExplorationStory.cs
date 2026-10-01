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

        foreach (NpcDefinition npc in cachedDatabase.npcs.Where(item => item != null && item.autoGenerateEvents))
        {
            AddGeneratedNpcEvents(cachedDatabase.events, npc);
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

    private static void AddGeneratedNpcEvents(List<ExplorationEventDefinition> events, NpcDefinition npc)
    {
        string firstId = npc.id + "_01_meeting";
        string secretId = npc.id + "_02_confession";
        string crisisId = npc.id + "_03_crisis";
        string promiseId = npc.id + "_04_promise";

        AddEventIfMissing(events, CreateNpcEvent(
            firstId, npc.name + "와의 첫 만남", npc, 0, 0, 0, string.Empty,
            npc.meetingSituation,
            new ExplorationChoiceDefinition
            {
                id = "step_in", text = npc.role + "의 일을 함께 돕는다",
                resultText = npc.name + "와 힘을 합쳐 눈앞의 일을 해결했다. 첫 만남이 좋은 기억으로 남았다.",
                statName = SafeStat(npc.primaryStat), statAmount = 1, goldAmount = 5,
                affinityAmount = 2, nextNpcStage = 1
            },
            new ExplorationChoiceDefinition
            {
                id = "listen", text = "사정을 차분히 듣고 필요한 일을 찾는다",
                resultText = WithTopicParticle(npc.name) + " 재촉하지 않고 이야기를 들어 준 마음을 기억하겠다고 했다.",
                statName = "empathy", statAmount = 1, goldAmount = 5,
                affinityAmount = 1, nextNpcStage = 1
            }));

        AddEventIfMissing(events, CreateNpcEvent(
            secretId, npc.name + "의 감춰 둔 고민", npc, 7, 1, 1, firstId,
            npc.privateConflict,
            new ExplorationChoiceDefinition
            {
                id = "stay", text = "판단하지 않고 끝까지 곁을 지킨다",
                resultText = WithTopicParticle(npc.name) + " 처음으로 혼자 감당하지 않아도 된다는 사실을 받아들였다.",
                statName = "empathy", statAmount = 1, affinityAmount = 2, nextNpcStage = 2
            },
            new ExplorationChoiceDefinition
            {
                id = "plan", text = "함께 해결할 수 있는 작은 계획을 세운다",
                resultText = "막연했던 고민이 실천할 수 있는 순서로 바뀌자 " + npc.name + "의 표정도 밝아졌다.",
                statName = SafeStat(npc.secondaryStat), statAmount = 1, affinityAmount = 1, nextNpcStage = 2
            }));

        AddEventIfMissing(events, CreateNpcEvent(
            crisisId, npc.name + "와 맞선 위기", npc, 14, 2, 2, secretId,
            npc.sharedCrisis,
            new ExplorationChoiceDefinition
            {
                id = "breakthrough", text = "지금까지 기른 힘으로 정면 돌파한다",
                resultText = npc.name + "와 호흡을 맞춰 위기를 넘어섰다. 서로를 믿는 마음이 선명해졌다.",
                statName = SafeStat(npc.primaryStat), statAmount = 2, goldAmount = 10,
                affinityAmount = 2, nextNpcStage = 3,
                requiredStatName = SafeStat(npc.primaryStat), requiredStatAmount = 14,
                failureResultText = "완벽하지는 않았지만 서로의 빈틈을 메우며 무사히 빠져나왔다.",
                failureStatName = SafeStat(npc.secondaryStat), failureStatAmount = 1,
                failureGoldAmount = 5, failureAffinityAmount = 1
            },
            new ExplorationChoiceDefinition
            {
                id = "together", text = npc.name + "와 역할을 나누어 안전한 길을 찾는다",
                resultText = "한 사람의 영웅보다 두 사람의 협력이 강했다. " + WithTopicParticle(npc.name) + " 깊은 신뢰를 보였다.",
                statName = SafeStat(npc.secondaryStat), statAmount = 1, goldAmount = 5,
                affinityAmount = 2, nextNpcStage = 3
            }));

        ExplorationChoiceDefinition firstPromise = new ExplorationChoiceDefinition
        {
            id = npc.romanceable ? "marriage" : "best_friend",
            text = npc.romanceable ? "평생의 동반자가 되어 달라고 약속한다" : "앞으로도 가장 든든한 친구로 함께하자고 약속한다",
            resultText = npc.romanceable
                ? WithTopicParticle(npc.name) + " 당신의 손을 잡고 두 사람이 함께 만들 미래를 선택했다."
                : WithTopicParticle(npc.name) + " 모험이 끝나도 이어질 우정을 굳게 약속했다.",
            statName = SafeStat(npc.primaryStat), statAmount = 1, goldAmount = 10,
            affinityAmount = 2, nextNpcStage = 4,
            relationshipRoute = npc.romanceable ? "Marriage" : "Friend"
        };
        ExplorationChoiceDefinition secondPromise = new ExplorationChoiceDefinition
        {
            id = "friend",
            text = "서로의 길을 응원하는 소중한 친구가 되자고 말한다",
            resultText = WithTopicParticle(npc.name) + " 어떤 길을 택하든 다시 만나 웃을 수 있는 친구가 생겼다고 기뻐했다.",
            statName = "social", statAmount = 1, goldAmount = 10,
            affinityAmount = 2, nextNpcStage = 4, relationshipRoute = "Friend"
        };
        AddEventIfMissing(events, CreateNpcEvent(
            promiseId, npc.name + "와의 변하지 않을 약속", npc, 22, 3, 3, crisisId,
            npc.finalPromise, firstPromise, secondPromise));
    }

    private static ExplorationEventDefinition CreateNpcEvent(
        string id, string title, NpcDefinition npc, int minimumDays, int stage, int minimumAffinity,
        string prerequisite, string situation, params ExplorationChoiceDefinition[] choices)
    {
        return new ExplorationEventDefinition
        {
            id = id,
            title = title,
            npcId = npc.id,
            minimumGrowthDays = minimumDays,
            minimumNpcStage = stage,
            maximumNpcStage = stage,
            minimumAffinity = minimumAffinity,
            prerequisiteEventId = prerequisite,
            repeatable = false,
            weight = 8,
            dialogue = new List<string>
            {
                string.IsNullOrEmpty(situation) ? npc.introduction : situation,
                npc.name + ": ‘이번에는 네 선택을 믿어 볼게.’"
            },
            choices = choices.ToList()
        };
    }

    private static void AddEventIfMissing(List<ExplorationEventDefinition> events, ExplorationEventDefinition item)
    {
        if (events.All(existing => existing == null || existing.id != item.id))
        {
            events.Add(item);
        }
    }

    private static string SafeStat(string statName)
    {
        return string.IsNullOrEmpty(statName) ? "discipline" : statName;
    }

    private static string WithTopicParticle(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        char last = value[value.Length - 1];
        bool hasFinalConsonant = last >= '\uAC00' && last <= '\uD7A3' && (last - '\uAC00') % 28 != 0;
        return value + (hasFinalConsonant ? "은" : "는");
    }

    public static NpcDefinition GetNpc(string npcId)
    {
        if (string.IsNullOrEmpty(npcId))
        {
            return null;
        }

        return Load().npcs.FirstOrDefault(npc => npc != null && npc.id == npcId);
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
            return CreateFallbackDatabase().events[0];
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
