using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

public class NLPManager : MonoBehaviour
{
    public const string UnclassifiedStat = "unclassified";

    public static NLPManager Instance { get; private set; }

    private readonly Dictionary<string, List<string>> keywordsByStat = new Dictionary<string, List<string>>();

    private void Awake()
    {
        LoadKeywords();

        // Multiple scene components are harmless because this service holds no UI state.
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = FindObjectsOfType<NLPManager>().FirstOrDefault(manager => manager != this);
        }
    }

    public Tuple<string, float> ClassifyText(string text)
    {
        // Classification is local so a todo can always be completed offline and
        // the user's private text is not sent to an external API.
        string safeText = text ?? string.Empty;
        float[] scores = CharacterStatCatalog.GrowthStats
            .Select(stat => GetKeywordScore(safeText, GetKeywords(stat.Name)))
            .ToArray();

        float maxScore = scores.Max();
        if (maxScore <= 0f || scores.Count(score => Mathf.Approximately(score, maxScore)) > 1)
        {
            return Tuple.Create(UnclassifiedStat, maxScore);
        }

        int maxIndex = Array.IndexOf(scores, maxScore);
        return Tuple.Create(CharacterStatCatalog.GrowthStats[maxIndex].Name, maxScore);
    }

    private IEnumerable<string> GetKeywords(string statName)
    {
        List<string> keywords;
        return keywordsByStat.TryGetValue(statName, out keywords) ? keywords : Enumerable.Empty<string>();
    }

    private static float GetKeywordScore(string input, IEnumerable<string> keywords)
    {
        float score = 0f;
        foreach (string keyword in keywords.Where(keyword => !string.IsNullOrWhiteSpace(keyword)).Distinct())
        {
            if (input.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // Longer phrases are more specific than a one-syllable match.
                score += 1f + keyword.Length * 0.01f;
            }
        }

        return score;
    }

    private void LoadKeywords()
    {
        TextAsset jsonFile = Resources.Load<TextAsset>("Data/keywords");
        if (jsonFile == null)
        {
            Debug.LogError("Keyword data was not found at Resources/Data/keywords.json.");
            return;
        }

        try
        {
            JObject jsonObject = JObject.Parse(jsonFile.text);
            foreach (CharacterStatDefinition stat in CharacterStatCatalog.GrowthStats)
                keywordsByStat[stat.Name] = ReadKeywords(jsonObject, stat.KeywordKey);
        }
        catch (Exception exception)
        {
            Debug.LogError("Keyword data could not be parsed: " + exception.Message);
        }
    }

    private static List<string> ReadKeywords(JObject jsonObject, string propertyName)
    {
        JArray array = jsonObject[propertyName] as JArray;
        return array == null ? new List<string>() : array.ToObject<List<string>>();
    }
}
