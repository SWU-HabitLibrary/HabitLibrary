using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

public class NLPManager : MonoBehaviour
{
    public const string UnclassifiedStat = "unclassified";

    public static NLPManager Instance { get; private set; }

    private List<string> strengthKeywords = new List<string>();
    private List<string> intelligenceKeywords = new List<string>();
    private List<string> focusKeywords = new List<string>();
    private List<string> creativityKeywords = new List<string>();
    private List<string> socialKeywords = new List<string>();
    private List<string> disciplineKeywords = new List<string>();
    private List<string> empathyKeywords = new List<string>();
    private List<string> manaKeywords = new List<string>();
    private List<string> swordsmanshipKeywords = new List<string>();
    private List<string> spellcraftKeywords = new List<string>();
    private List<string> divinityKeywords = new List<string>();
    private List<string> alchemyKeywords = new List<string>();
    private List<string> survivalKeywords = new List<string>();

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

    public IEnumerator AnalyzeText(string text, Action<Tuple<string, float>> callback)
    {
        // Classification is local so a todo can always be completed offline and
        // the user's private text is not sent to an external API.
        callback?.Invoke(ClassifyText(text));
        yield break;
    }

    public Tuple<string, float> ClassifyText(string text)
    {
        string safeText = text ?? string.Empty;
        float[] scores =
        {
            GetKeywordScore(safeText, strengthKeywords),
            GetKeywordScore(safeText, intelligenceKeywords),
            GetKeywordScore(safeText, focusKeywords),
            GetKeywordScore(safeText, creativityKeywords),
            GetKeywordScore(safeText, socialKeywords),
            GetKeywordScore(safeText, disciplineKeywords),
            GetKeywordScore(safeText, empathyKeywords),
            GetKeywordScore(safeText, manaKeywords),
            GetKeywordScore(safeText, swordsmanshipKeywords),
            GetKeywordScore(safeText, spellcraftKeywords),
            GetKeywordScore(safeText, divinityKeywords),
            GetKeywordScore(safeText, alchemyKeywords),
            GetKeywordScore(safeText, survivalKeywords)
        };
        string[] statNames =
        {
            "hp", "intelligence", "mp", "creativity", "social", "discipline", "empathy",
            "mana", "swordsmanship", "magic", "divinity", "alchemy", "survival"
        };

        float maxScore = scores.Max();
        if (maxScore <= 0f || scores.Count(score => Mathf.Approximately(score, maxScore)) > 1)
        {
            return Tuple.Create(UnclassifiedStat, maxScore);
        }

        int maxIndex = Array.IndexOf(scores, maxScore);
        return Tuple.Create(statNames[maxIndex], maxScore);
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
            strengthKeywords = ReadKeywords(jsonObject, "strength");
            intelligenceKeywords = ReadKeywords(jsonObject, "intelligence");
            focusKeywords = ReadKeywords(jsonObject, "focus");
            creativityKeywords = ReadKeywords(jsonObject, "creativity");
            socialKeywords = ReadKeywords(jsonObject, "social");
            disciplineKeywords = ReadKeywords(jsonObject, "discipline");
            empathyKeywords = ReadKeywords(jsonObject, "empathy");
            manaKeywords = ReadKeywords(jsonObject, "mana");
            swordsmanshipKeywords = ReadKeywords(jsonObject, "swordsmanship");
            spellcraftKeywords = ReadKeywords(jsonObject, "spellcraft");
            divinityKeywords = ReadKeywords(jsonObject, "divinity");
            alchemyKeywords = ReadKeywords(jsonObject, "alchemy");
            survivalKeywords = ReadKeywords(jsonObject, "survival");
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
