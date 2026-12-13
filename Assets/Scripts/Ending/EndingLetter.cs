using System.Collections.Generic;
using System.Linq;

// Builds the saved ending's letter, rather than resolving a new ending each time it is opened.
public static class EndingLetter
{
    public static string Build(Character character, IList<Ending> definitions)
    {
        if (character == null) return "편지를 불러오지 못했어요. 다시 시작해주세요.";
        Ending career = Find(definitions, character.careerEndingId) ?? new Ending
        {
            name = "마을의 견습생",
            description = "작은 약속을 지키며 자신에게 맞는 모험의 길을 찾기 시작했습니다."
        };
        Ending marriage = Find(definitions, character.romanceEndingId);
        Ending friend = marriage == null ? Find(definitions, character.friendshipEndingId) : null;
        string greeting = "과거의 나와 함께해 준 당신에게.\n\n" +
                          "안녕! 먼 훗날의 " + character.name + "이야. " +
                          "우리가 작은 약속을 실천한 서른 번의 활동일을 아직도 기억해. " +
                          "쉬었던 날까지 모두 내 삶의 소중한 일부가 되었어.\n\n";
        string careerLife = "지금 나는 '" + career.name + "'의 길을 걷고 있어.\n" +
                            career.description + "\n\n";
        string relationshipLife;
        if (marriage != null)
        {
            relationshipLife = "어른이 된 뒤, 소중한 사람과 서로의 삶을 함께하기로 약속했어.\n" +
                               GetRelationshipStory(marriage, true) + "\n\n";
        }
        else if (friend != null)
        {
            relationshipLife = "시간이 흘러도 함께 웃고 마음을 나누는 친구가 곁에 있어.\n" +
                               GetRelationshipStory(friend, false) + "\n\n";
        }
        else
        {
            relationshipLife = "아직 쓰지 않은 이야기와 앞으로 만날 인연도 많이 남아 있어. " +
                               "지금의 나에게는 내 속도로 살아갈 힘이 있어.\n\n";
        }
        return greeting + careerLife + relationshipLife +
               "오늘의 작은 실천을 함께해 줘서 고마워. 그 시간이 이런 미래를 만들었어.\n\n" +
               "미래의 " + character.name + "으로부터";
    }

    public static string GetResultTitle(Character character, IList<Ending> definitions)
    {
        if (character == null) return "미래에서 온 편지";
        Ending career = Find(definitions, character.careerEndingId);
        Ending marriage = Find(definitions, character.romanceEndingId);
        Ending friend = marriage == null ? Find(definitions, character.friendshipEndingId) : null;
        return "첫 직업 · " + (career == null ? "마을의 견습생" : career.name) +
               (marriage != null ? "\n미래의 결혼 · " + marriage.name :
                friend != null ? "\n평생의 친구 · " + friend.name : string.Empty);
    }

    private static string GetRelationshipStory(Ending ending, bool marriage)
    {
        NpcDefinition npc = ExplorationStoryCatalog.Load().npcs
            .FirstOrDefault(item => item != null && item.id == ending.npcId);
        string future = npc == null ? null : marriage ? npc.marriageFutureLetter : npc.friendFutureLetter;
        return string.IsNullOrWhiteSpace(future) ? ending.description : future;
    }

    private static Ending Find(IList<Ending> definitions, int id)
    {
        return id == 0 || definitions == null ? null :
            definitions.FirstOrDefault(ending => ending != null && ending.id == id);
    }
}
