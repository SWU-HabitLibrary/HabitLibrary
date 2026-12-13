using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[DefaultExecutionOrder(100)]
public class GrowUp : MonoBehaviour
{
    private const int MaxAge = 20;
    private const int CampaignDays = 30;
    private const int MaxMonth = 3;

    private SceneChange sceneChanger;
    private float nextTimeCheck;
    private bool endingTransitionStarted;

    private void Start()
    {
        sceneChanger = GameManager.Instance.sceneChanger;
        ProcessElapsedGrowth();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextTimeCheck)
        {
            return;
        }

        nextTimeCheck = Time.unscaledTime + 30f;
        ProcessElapsedGrowth();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && GameManager.Instance != null)
        {
            ProcessElapsedGrowth();
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (!pauseStatus && GameManager.Instance != null)
        {
            ProcessElapsedGrowth();
        }
    }

    public void ProcessElapsedGrowth()
    {
        if (GameManager.Instance == null) return;
        Character character = GameManager.Instance.curCharacter;
        if (character == null)
        {
            return;
        }

        if (character.lifeMode == CharacterLifeMode.Companion) return;

        if (character.endingAchieved)
        {
            if (!GameManager.Instance.TryApplyDueScheduleRewards()) return;
            StartEndingIfNeeded(character);
            return;
        }

        character.EnsureValidRuntimeData();
        bool changed = false;
        DateTime nowLocal = DateTime.Now;
        List<string> pendingActivityDays = character.successfulTodoDayKeys
            .Where(dayKey => !character.processedActivityDayKeys.Contains(dayKey))
            .Select(dayKey => new { DayKey = dayKey, Date = ParseGameDate(dayKey) })
            .Where(item => item.Date.HasValue &&
                           item.Date.Value.AddDays(1).AddHours(GameDay.BoundaryHour) <= nowLocal)
            .OrderBy(item => item.Date.Value)
            .Select(item => item.DayKey)
            .ToList();

        // Apply the completed day's rewards before judging its career ending.
        if (pendingActivityDays.Count > 0 && !GameManager.Instance.TryApplyDueScheduleRewards()) return;
        string checkpoint = JsonUtility.ToJson(character);

        foreach (string activityDayKey in pendingActivityDays)
        {
            DateTime gameDate;
            if (!GameManager.TryParseGameDayKey(activityDayKey, out gameDate))
            {
                continue;
            }

            ApplyOneGrowth(
                character,
                activityDayKey,
                gameDate.AddDays(1).AddHours(GameDay.BoundaryHour).ToUniversalTime());
            changed = true;
            if (character.endingAchieved)
            {
                break;
            }
        }

        if (changed)
        {
            if (!GameManager.Instance.SaveCurrentCharacter())
            {
                JsonUtility.FromJsonOverwrite(checkpoint, character);
                return;
            }
            UpdateCharacterAppearance();
            StartEndingIfNeeded(character);
        }
    }

    // Kept public for the existing development button in Main.
    public void IncreaseMonth()
    {
        Character character = GameManager.Instance.curCharacter;
        if (character == null || character.endingAchieved || character.lifeMode == CharacterLifeMode.Companion)
        {
            return;
        }

#if UNITY_EDITOR
        string checkpoint = JsonUtility.ToJson(character);
        ApplyOneGrowth(character, "debug-" + DateTime.UtcNow.Ticks, DateTime.UtcNow);
        if (!GameManager.Instance.SaveCurrentCharacter())
        {
            JsonUtility.FromJsonOverwrite(checkpoint, character);
            return;
        }
        UpdateCharacterAppearance();
        StartEndingIfNeeded(character);
#endif
    }

    private static void ApplyOneGrowth(Character character, string activityDayKey, DateTime boundaryUtc)
    {
        if (character.processedActivityDayKeys.Contains(activityDayKey))
        {
            return;
        }

        character.processedActivityDayKeys.Add(activityDayKey);
        character.month++;
        character.growthDays++;
        if (character.month >= MaxMonth && character.age < MaxAge)
        {
            character.age++;
            character.month = 0;
        }
        else if (character.age >= MaxAge)
        {
            character.age = MaxAge;
            character.month = 0;
        }

        character.UpdateLastGrowUpTime(boundaryUtc);
        if (character.growthDays >= CampaignDays)
        {
            character.age = Mathf.Min(character.age, MaxAge);
            character.month = 0;
            character.endingAchieved = true;
        }
    }

    private static DateTime? ParseGameDate(string dayKey)
    {
        DateTime parsed;
        return GameDay.TryParseKey(dayKey, out parsed) ? parsed : (DateTime?)null;
    }

    private void UpdateCharacterAppearance()
    {
        CharacterAppearence appearance = GetComponent<CharacterAppearence>();
        if (appearance != null)
        {
            appearance.UpdateCharacterAppearance();
        }
    }

    private void StartEndingIfNeeded(Character character)
    {
        if (!character.endingAchieved || endingTransitionStarted)
        {
            return;
        }

        if (!GameManager.Instance.EnsureCurrentEndingRecorded()) return;
        if (sceneChanger == null)
        {
            sceneChanger = GameManager.Instance.sceneChanger;
        }
        if (sceneChanger != null)
        {
            endingTransitionStarted = true;
            sceneChanger.ChangeScene("Ending");
        }
    }
}
