using System;
using System.Collections.Generic;
using System.Linq;

[Serializable]
public class Ending
{
    public int id;
    public string name;
    public string description;
    public string category;
    public string primaryStat;
    public string secondaryStat;
    public int minPrimaryGrowth;
    public int minSecondaryGrowth;
    public int minimumCompletedTodos;
    public int minimumActivityDays;
    public int minimumExplorationEvents;
    public int priority;
    public bool hidden;
    public string npcId;
    public int minimumAffinity;
    public int minimumNpcStage;

    public Ending()
    {
        id = 0;
        name = string.Empty;
        description = string.Empty;
        category = "Career";
        primaryStat = string.Empty;
        secondaryStat = string.Empty;
        npcId = string.Empty;
    }
}

public static class EndingResolver
{
    private const int FallbackEndingId = 5000;

    public static Ending Resolve(Character character, List<Ending> definitions)
    {
        if (character == null)
        {
            return null;
        }

        List<Ending> safeDefinitions = definitions ?? new List<Ending>();
        Ending selected = safeDefinitions
            .Where(ending => ending != null &&
                             ending.id != FallbackEndingId &&
                             string.Equals(ending.category, "Career", StringComparison.OrdinalIgnoreCase) &&
                             MeetsCareerConditions(character, ending))
            .OrderByDescending(ending => ending.priority)
            .ThenByDescending(ending => GetConditionScore(character, ending))
            .FirstOrDefault();

        if (selected != null)
        {
            return selected;
        }

        return safeDefinitions.FirstOrDefault(ending => ending != null && ending.id == FallbackEndingId) ??
               new Ending
               {
                   id = FallbackEndingId,
                   name = "마을의 견습생",
                   description = "작은 약속을 지키며 자신에게 맞는 모험의 길을 찾기 시작했습니다."
               };
    }

    public static Ending ResolveMarriage(Character character, List<Ending> definitions)
    {
        if (character == null)
        {
            return null;
        }

        return (definitions ?? new List<Ending>())
            .Where(ending => ending != null &&
                             (string.Equals(ending.category, "Marriage", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(ending.category, "Romance", StringComparison.OrdinalIgnoreCase)) &&
                             MeetsRelationshipConditions(character, ending, "Marriage"))
            .OrderByDescending(ending => ending.priority)
            .ThenByDescending(ending => character.GetNpcRelationship(ending.npcId, false)?.affinity ?? 0)
            .ThenBy(ending => ending.id)
            .FirstOrDefault();
    }

    public static Ending ResolveRomance(Character character, List<Ending> definitions)
    {
        return ResolveMarriage(character, definitions);
    }

    public static Ending ResolveFriendship(Character character, List<Ending> definitions)
    {
        if (character == null)
        {
            return null;
        }

        return (definitions ?? new List<Ending>())
            .Where(ending => ending != null &&
                             string.Equals(ending.category, "Friendship", StringComparison.OrdinalIgnoreCase) &&
                             MeetsFriendshipConditions(character, ending))
            .OrderByDescending(ending =>
                string.Equals(character.GetNpcRelationship(ending.npcId, false)?.endingRoute, "Friend", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(ending => character.GetNpcRelationship(ending.npcId, false)?.affinity ?? 0)
            .ThenByDescending(ending => ending.priority)
            .ThenBy(ending => ending.id)
            .FirstOrDefault();
    }

    private static bool MeetsCareerConditions(Character character, Ending ending)
    {
        return (ending.minimumActivityDays > 0
                   ? character.growthDays >= ending.minimumActivityDays
                   : character.totalCompletedTodos >= ending.minimumCompletedTodos) &&
               character.explorationEventsCompleted >= ending.minimumExplorationEvents &&
               GetGrowth(character, ending.primaryStat) >= ending.minPrimaryGrowth &&
               GetGrowth(character, ending.secondaryStat) >= ending.minSecondaryGrowth;
    }

    private static int GetConditionScore(Character character, Ending ending)
    {
        return GetGrowth(character, ending.primaryStat) +
               GetGrowth(character, ending.secondaryStat) +
               character.growthDays +
               character.explorationEventsCompleted;
    }

    private static bool MeetsRelationshipConditions(Character character, Ending ending, string requiredRoute)
    {
        NpcDefinition npc = ExplorationStoryCatalog.GetNpc(ending.npcId);
        if (npc == null || !npc.romanceable)
        {
            return false;
        }

        NpcRelationship relationship = character.GetNpcRelationship(ending.npcId, false);
        return relationship != null &&
               string.Equals(relationship.endingRoute, requiredRoute, StringComparison.OrdinalIgnoreCase) &&
               relationship.affinity >= ending.minimumAffinity &&
               relationship.stage >= ending.minimumNpcStage;
    }

    private static bool MeetsFriendshipConditions(Character character, Ending ending)
    {
        if (ExplorationStoryCatalog.GetNpc(ending.npcId) == null)
        {
            return false;
        }

        NpcRelationship relationship = character.GetNpcRelationship(ending.npcId, false);
        return relationship != null &&
               (string.Equals(relationship.endingRoute, "Friend", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(relationship.endingRoute, "Marriage", StringComparison.OrdinalIgnoreCase)) &&
               relationship.affinity >= ending.minimumAffinity &&
               relationship.stage >= ending.minimumNpcStage;
    }

    private static int GetGrowth(Character character, string statName)
    {
        return string.IsNullOrEmpty(statName) ? 0 : character.GetCareerStatGrowth(statName);
    }
}
