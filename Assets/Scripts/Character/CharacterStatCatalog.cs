using System;
using System.Collections.Generic;

// Serialized Character fields keep their existing names. This catalog holds the
// shared mapping used by rewards, keyword classification, and stat labels.
public static class CharacterStatCatalog
{
    public static IReadOnlyList<CharacterStatDefinition> GrowthStats { get; } = Array.AsReadOnly(new[]
    {
        new CharacterStatDefinition("hp", "체력", "strength", c => c.hp, (c, value) => c.hp = value),
        new CharacterStatDefinition("intelligence", "지력", "intelligence", c => c.intelligence, (c, value) => c.intelligence = value),
        new CharacterStatDefinition("mp", "집중력", "focus", c => c.mp, (c, value) => c.mp = value),
        new CharacterStatDefinition("creativity", "창의력", "creativity", c => c.creativity, (c, value) => c.creativity = value),
        new CharacterStatDefinition("social", "사교력", "social", c => c.social, (c, value) => c.social = value),
        new CharacterStatDefinition("discipline", "성실성", "discipline", c => c.discipline, (c, value) => c.discipline = value),
        new CharacterStatDefinition("empathy", "공감성", "empathy", c => c.empathy, (c, value) => c.empathy = value),
        new CharacterStatDefinition("mana", "마력", "mana", c => c.mana, (c, value) => c.mana = value),
        new CharacterStatDefinition("swordsmanship", "검술", "swordsmanship", c => c.swordsmanship, (c, value) => c.swordsmanship = value),
        new CharacterStatDefinition("magic", "마법", "spellcraft", c => c.magic, (c, value) => c.magic = value),
        new CharacterStatDefinition("divinity", "신성력", "divinity", c => c.divinity, (c, value) => c.divinity = value),
        new CharacterStatDefinition("alchemy", "연금술", "alchemy", c => c.alchemy, (c, value) => c.alchemy = value),
        new CharacterStatDefinition("survival", "생존술", "survival", c => c.survival, (c, value) => c.survival = value)
    });

    private static readonly Dictionary<string, CharacterStatDefinition> DefinitionsByName = BuildLookup();

    public static bool TryGetGrowthStat(string statName, out CharacterStatDefinition definition)
    {
        definition = null;
        return statName != null && DefinitionsByName.TryGetValue(statName, out definition);
    }

    public static CharacterStatDefinition GetGrowthStatOrDefault(string statName)
    {
        CharacterStatDefinition definition;
        return TryGetGrowthStat(statName, out definition) ? definition : DefinitionsByName["discipline"];
    }

    public static string ResolveRewardStatName(string statName)
    {
        // Gold remains a separate currency reward, rather than a growth stat.
        return statName == "gold" ? "gold" : GetGrowthStatOrDefault(statName).Name;
    }

    public static string GetDisplayName(string statName)
    {
        return GetGrowthStatOrDefault(statName).DisplayName;
    }

    private static Dictionary<string, CharacterStatDefinition> BuildLookup()
    {
        var definitions = new Dictionary<string, CharacterStatDefinition>(StringComparer.Ordinal);
        foreach (CharacterStatDefinition definition in GrowthStats)
            definitions.Add(definition.Name, definition);
        return definitions;
    }
}

public sealed class CharacterStatDefinition
{
    public string Name { get; }
    public string DisplayName { get; }
    public string KeywordKey { get; }

    private readonly Func<Character, int> getValue;
    private readonly Action<Character, int> setValue;

    internal CharacterStatDefinition(
        string name,
        string displayName,
        string keywordKey,
        Func<Character, int> getValue,
        Action<Character, int> setValue)
    {
        Name = name;
        DisplayName = displayName;
        KeywordKey = keywordKey;
        this.getValue = getValue;
        this.setValue = setValue;
    }

    public int GetValue(Character character)
    {
        return getValue(character);
    }

    public void SetValue(Character character, int value)
    {
        setValue(character, value);
    }
}
