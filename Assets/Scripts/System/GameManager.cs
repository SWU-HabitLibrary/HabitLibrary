using System;
using System.Collections.Generic;
using System.Globalization;
using HabitLibrary.Rewards;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class GameManager : MonoBehaviour
{
    private const int TodoGoldReward = 5;
    private const int EventsPerExplorationRun = 3;
    public const int BaseExplorationEnergy = 3;

    public static GameManager Instance { get; private set; }

    [Header("[Game Data]")]
    public JSONManager jsonManager;
    public SceneChange sceneChanger;
    public ScenarioObject scenarioObject;
    public CombatItemObject combatItemObject;
    public EndingObject endingObject;

    public List<Character> CharacterDatas { get; set; }
    public List<ItemData> CombatItemDatas { get; set; }
    public List<ItemData> EndingDatas { get; set; }

    [Header("[Player Data]")]
    public Character curCharacter;

    public string RequestedMainPanel { get; private set; }
    public int LastEndingId { get; private set; }
    public int LastRomanceEndingId { get; private set; }
    public int LastFriendshipEndingId { get; private set; }
    public int CurrentExplorationEventCount { get; private set; }
    public event Action CharacterDataChanged;
    public event Action ExplorationEnergyChanged;

    private readonly HashSet<string> currentExplorationEventIds = new HashSet<string>();

    private void Awake()
    {
        if (!InitializeSingleton())
        {
            return;
        }

        InitializeGameData();
    }

    private bool InitializeSingleton()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return false;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += HandleSceneLoaded;
        return true;
    }

    private void InitializeGameData()
    {
        jsonManager = new JSONManager();
        sceneChanger = GetComponent<SceneChange>();

        LoadOrCreatePlayerCharacter();
        LoadItemData();
        EnsurePlatformServices();
        RefreshDailyEnergy();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && Instance == this)
        {
            RefreshDailyEnergy();
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (!pauseStatus && Instance == this)
        {
            RefreshDailyEnergy();
        }
    }

    private void EnsurePlatformServices()
    {
        NotificationService notificationService = GetComponent<NotificationService>();
        if (notificationService == null)
        {
            notificationService = gameObject.AddComponent<NotificationService>();
        }
        notificationService.Initialize(jsonManager);

        EnergyMonetizationService monetizationService = GetComponent<EnergyMonetizationService>();
        if (monetizationService == null)
        {
            monetizationService = gameObject.AddComponent<EnergyMonetizationService>();
        }
        monetizationService.Initialize();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshDailyEnergy();
        GameServicesUI.Install(scene);
    }

    private void LoadOrCreatePlayerCharacter()
    {
        CharacterDatas = jsonManager.LoadDataList<Character>(Constants.CharacterData);
        if (CharacterDatas == null)
        {
            CharacterDatas = new List<Character>();
        }

        if (CharacterDatas.Count == 0)
        {
            curCharacter = null;
            return;
        }

        curCharacter = CharacterDatas[CharacterDatas.Count - 1];
        curCharacter.EnsureValidRuntimeData();
        SaveCurrentCharacter();
    }

    private void LoadItemData()
    {
        CombatItemDatas = jsonManager.LoadDataList<ItemData>(Constants.CombatItemData);
        EndingDatas = jsonManager.LoadDataList<ItemData>(Constants.EndingData);
    }

    public bool SaveCurrentCharacter()
    {
        if (curCharacter == null || CharacterDatas == null)
        {
            return false;
        }

        int index = CharacterDatas.FindIndex(character => character.id == curCharacter.id);
        if (index < 0)
        {
            CharacterDatas.Add(curCharacter);
        }
        else
        {
            CharacterDatas[index] = curCharacter;
        }

        bool saved = jsonManager.SaveDataList(Constants.CharacterData, CharacterDatas);
        if (saved)
        {
            CharacterDataChanged?.Invoke();
        }

        return saved;
    }

    public int GetExplorationEnergy()
    {
        return curCharacter == null ? 0 : Mathf.Max(0, curCharacter.explorationEnergy);
    }

    public string GetExplorationEnergyDisplay()
    {
        return GetExplorationEnergy() + "/" + BaseExplorationEnergy;
    }

    public bool RefreshDailyEnergy()
    {
        if (curCharacter == null)
        {
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        string dayKey = GetCurrentGameDayKey();
        if (curCharacter.lastEnergyRefreshDayKey == dayKey)
        {
            return false;
        }

        int oldEnergy = curCharacter.explorationEnergy;
        string oldDayKey = curCharacter.lastEnergyRefreshDayKey;
        curCharacter.explorationEnergy = Mathf.Max(BaseExplorationEnergy, oldEnergy);
        curCharacter.lastEnergyRefreshDayKey = dayKey;
        if (!SaveCurrentCharacter())
        {
            curCharacter.explorationEnergy = oldEnergy;
            curCharacter.lastEnergyRefreshDayKey = oldDayKey;
            return false;
        }

        ExplorationEnergyChanged?.Invoke();
        return true;
    }

    public bool TryConsumeExplorationEnergy(out string message)
    {
        message = string.Empty;
        if (curCharacter == null)
        {
            message = "캐릭터를 먼저 만들어 주세요.";
            return false;
        }

        RefreshDailyEnergy();
        if (curCharacter.explorationEnergy <= 0)
        {
            message = "탐험 에너지가 부족합니다. 광고를 보거나 에너지 묶음을 구매할 수 있습니다.";
            return false;
        }

        int oldEnergy = curCharacter.explorationEnergy;
        curCharacter.explorationEnergy--;
        if (!SaveCurrentCharacter())
        {
            curCharacter.explorationEnergy = oldEnergy;
            message = "에너지 사용 상태를 저장하지 못했습니다.";
            return false;
        }

        ExplorationEnergyChanged?.Invoke();
        message = "탐험 에너지 1개를 사용했습니다.";
        return true;
    }

    public bool TryGrantExplorationEnergy(int amount, string grantId)
    {
        if (curCharacter == null || amount <= 0 || string.IsNullOrEmpty(grantId))
        {
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        if (curCharacter.processedEnergyGrantIds.Contains(grantId))
        {
            return true;
        }

        int oldEnergy = curCharacter.explorationEnergy;
        curCharacter.explorationEnergy += amount;
        curCharacter.processedEnergyGrantIds.Add(grantId);
        if (!SaveCurrentCharacter())
        {
            curCharacter.explorationEnergy = oldEnergy;
            curCharacter.processedEnergyGrantIds.Remove(grantId);
            return false;
        }

        ExplorationEnergyChanged?.Invoke();
        return true;
    }

    public bool RegisterSuccessfulTodoDay(string dayKey)
    {
        if (curCharacter == null || !IsValidDayKey(dayKey))
        {
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        if (curCharacter.successfulTodoDayKeys.Contains(dayKey))
        {
            return true;
        }

        curCharacter.successfulTodoDayKeys.Add(dayKey);
        if (SaveCurrentCharacter())
        {
            return true;
        }

        curCharacter.successfulTodoDayKeys.Remove(dayKey);
        return false;
    }

    public static string GetCurrentGameDayKey()
    {
        return DateTime.Now.AddHours(-6).ToString("yyyyMMdd");
    }

    public static bool TryParseGameDayKey(string dayKey, out DateTime gameDate)
    {
        return DateTime.TryParseExact(
            dayKey,
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out gameDate);
    }

    private static bool IsValidDayKey(string dayKey)
    {
        DateTime ignored;
        return TryParseGameDayKey(dayKey, out ignored);
    }

    public bool ApplyScheduleReward(
        long scheduleId,
        string statName,
        int amount,
        string growthDayKey,
        out int streakDays,
        out int streakBonus)
    {
        if (curCharacter == null)
        {
            streakDays = 0;
            streakBonus = 0;
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        ScheduleRewardState state = CharacterScheduleRewardAdapter.ToState(curCharacter);
        ScheduleRewardProcessor processor = new ScheduleRewardProcessor(
            new CharacterScheduleRewardStore(this, curCharacter));
        ScheduleRewardResult result = processor.Process(state, new ScheduleRewardRequest
        {
            scheduleId = scheduleId,
            statName = ResolveCharacterStatName(statName),
            amount = amount,
            completionGold = TodoGoldReward,
            growthDayKey = growthDayKey
        });
        streakDays = result.streakDays;
        streakBonus = result.streakBonus;
        return result.succeeded;
    }

    public bool SaveCombatItems()
    {
        return jsonManager.SaveDataList(Constants.CombatItemData, CombatItemDatas);
    }

    public bool ApplyExplorationReward(string statName, int amount, int goldAmount)
    {
        if (curCharacter == null)
        {
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        string resolvedStatName = ResolveCharacterStatName(statName);
        int oldStat = GetCharacterStat(curCharacter, resolvedStatName);
        int oldGrowth = curCharacter.GetStatGrowth(resolvedStatName);
        int oldGold = curCharacter.gold;
        int oldEventCount = curCharacter.explorationEventsCompleted;

        SetCharacterStat(curCharacter, resolvedStatName, Mathf.Max(0, oldStat + amount));
        if (amount > 0)
        {
            curCharacter.SetStatGrowth(resolvedStatName, oldGrowth + amount);
        }
        curCharacter.gold = Mathf.Max(0, curCharacter.gold + goldAmount);
        curCharacter.explorationEventsCompleted++;

        if (SaveCurrentCharacter())
        {
            return true;
        }

        SetCharacterStat(curCharacter, resolvedStatName, oldStat);
        curCharacter.SetStatGrowth(resolvedStatName, oldGrowth);
        curCharacter.gold = oldGold;
        curCharacter.explorationEventsCompleted = oldEventCount;
        return false;
    }

    public ExplorationEventDefinition SelectExplorationEvent()
    {
        ExplorationEventDefinition selected = ExplorationStoryCatalog.SelectEvent(
            curCharacter,
            currentExplorationEventIds);
        if (selected != null && !string.IsNullOrEmpty(selected.id))
        {
            currentExplorationEventIds.Add(selected.id);
        }

        return selected;
    }

    public bool ApplyExplorationChoice(
        ExplorationEventDefinition explorationEvent,
        ExplorationChoiceDefinition choice,
        out ExplorationChoiceOutcome outcome)
    {
        outcome = new ExplorationChoiceOutcome();
        if (curCharacter == null || explorationEvent == null || choice == null)
        {
            outcome.errorMessage = "이벤트 결과를 적용할 수 없습니다.";
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        bool passedCheck = string.IsNullOrEmpty(choice.requiredStatName) ||
                           curCharacter.GetStatValue(choice.requiredStatName) >= choice.requiredStatAmount;
        string statName = passedCheck ? choice.statName : choice.failureStatName;
        int statAmount = passedCheck ? choice.statAmount : choice.failureStatAmount;
        int goldAmount = passedCheck ? choice.goldAmount : choice.failureGoldAmount;
        int affinityAmount = passedCheck ? choice.affinityAmount : choice.failureAffinityAmount;
        int itemId = passedCheck ? choice.itemId : 0;
        int itemAmount = passedCheck ? choice.itemAmount : 0;

        string resolvedStatName = string.IsNullOrEmpty(statName)
            ? string.Empty
            : ResolveCharacterStatName(statName);
        int oldStat = string.IsNullOrEmpty(resolvedStatName)
            ? 0
            : GetCharacterStat(curCharacter, resolvedStatName);
        int oldGrowth = string.IsNullOrEmpty(resolvedStatName)
            ? 0
            : curCharacter.GetStatGrowth(resolvedStatName);
        int oldGold = curCharacter.gold;
        int oldEventCount = curCharacter.explorationEventsCompleted;

        NpcRelationship relationship = null;
        bool relationshipCreated = false;
        int oldAffinity = 0;
        int oldStage = 0;
        string oldChoiceId = string.Empty;
        string oldEndingRoute = string.Empty;
        if (!string.IsNullOrEmpty(explorationEvent.npcId))
        {
            relationship = curCharacter.GetNpcRelationship(explorationEvent.npcId, false);
            relationshipCreated = relationship == null;
            relationship = relationship ?? curCharacter.GetNpcRelationship(explorationEvent.npcId);
            oldAffinity = relationship.affinity;
            oldStage = relationship.stage;
            oldChoiceId = relationship.lastChoiceId;
            oldEndingRoute = relationship.endingRoute;
        }

        if (!string.IsNullOrEmpty(resolvedStatName) && statAmount != 0)
        {
            SetCharacterStat(curCharacter, resolvedStatName, Mathf.Max(0, oldStat + statAmount));
            if (statAmount > 0)
            {
                curCharacter.SetStatGrowth(resolvedStatName, oldGrowth + statAmount);
            }
        }

        curCharacter.gold = Mathf.Max(0, curCharacter.gold + goldAmount);
        curCharacter.explorationEventsCompleted++;
        bool eventIdAdded = !string.IsNullOrEmpty(explorationEvent.id) &&
                            !curCharacter.completedExplorationEventIds.Contains(explorationEvent.id);
        if (eventIdAdded)
        {
            curCharacter.completedExplorationEventIds.Add(explorationEvent.id);
        }

        if (relationship != null)
        {
            relationship.affinity = Mathf.Max(0, relationship.affinity + affinityAmount);
            if (choice.nextNpcStage >= 0)
            {
                relationship.stage = Mathf.Max(relationship.stage, choice.nextNpcStage);
            }
            relationship.lastChoiceId = choice.id ?? string.Empty;
            if (!string.IsNullOrEmpty(choice.relationshipRoute))
            {
                relationship.endingRoute = choice.relationshipRoute;
            }
        }

        if (CombatItemDatas == null)
        {
            CombatItemDatas = new List<ItemData>();
        }

        ItemData itemData = null;
        bool itemCreated = false;
        int oldItemCount = 0;
        if (itemId > 0 && itemAmount > 0)
        {
            itemData = CombatItemDatas.Find(item => item.id == itemId);
            itemCreated = itemData == null;
            if (itemCreated)
            {
                itemData = new ItemData(itemId, 0);
                CombatItemDatas.Add(itemData);
            }
            oldItemCount = itemData.count;
            itemData.count += itemAmount;
        }

        bool inventorySaved = itemData == null || SaveCombatItems();
        bool characterSaved = inventorySaved && SaveCurrentCharacter();
        if (!characterSaved)
        {
            if (!string.IsNullOrEmpty(resolvedStatName))
            {
                SetCharacterStat(curCharacter, resolvedStatName, oldStat);
                curCharacter.SetStatGrowth(resolvedStatName, oldGrowth);
            }
            curCharacter.gold = oldGold;
            curCharacter.explorationEventsCompleted = oldEventCount;
            if (eventIdAdded)
            {
                curCharacter.completedExplorationEventIds.Remove(explorationEvent.id);
            }

            if (relationship != null)
            {
                if (relationshipCreated)
                {
                    curCharacter.npcRelationships.Remove(relationship);
                }
                else
                {
                    relationship.affinity = oldAffinity;
                    relationship.stage = oldStage;
                    relationship.lastChoiceId = oldChoiceId;
                    relationship.endingRoute = oldEndingRoute;
                }
            }

            if (itemData != null)
            {
                if (itemCreated)
                {
                    CombatItemDatas.Remove(itemData);
                }
                else
                {
                    itemData.count = oldItemCount;
                }
                SaveCombatItems();
            }

            outcome.errorMessage = "탐험 결과를 저장하지 못했습니다.";
            return false;
        }

        outcome.passedCheck = passedCheck;
        outcome.resultText = passedCheck || string.IsNullOrEmpty(choice.failureResultText)
            ? choice.resultText
            : choice.failureResultText;
        outcome.statName = resolvedStatName;
        outcome.statAmount = statAmount;
        outcome.goldAmount = goldAmount;
        outcome.itemId = itemId;
        outcome.itemAmount = itemAmount;
        outcome.npcId = explorationEvent.npcId;
        outcome.affinityAmount = affinityAmount;
        outcome.totalAffinity = relationship == null ? 0 : relationship.affinity;
        outcome.relationshipRoute = relationship == null ? string.Empty : relationship.endingRoute;
        return true;
    }

    public void BeginExplorationRun()
    {
        CurrentExplorationEventCount = 0;
        currentExplorationEventIds.Clear();
    }

    public bool RegisterExplorationEvent()
    {
        CurrentExplorationEventCount++;
        return CurrentExplorationEventCount >= EventsPerExplorationRun;
    }

    public void EndExplorationRun()
    {
        CurrentExplorationEventCount = 0;
        currentExplorationEventIds.Clear();
    }

    private static int GetCharacterStat(Character character, string statName)
    {
        switch (statName)
        {
            case "hp": return character.hp;
            case "intelligence": return character.intelligence;
            case "mp": return character.mp;
            case "creativity": return character.creativity;
            case "social": return character.social;
            case "discipline": return character.discipline;
            case "empathy": return character.empathy;
            case "mana": return character.mana;
            case "swordsmanship": return character.swordsmanship;
            case "magic": return character.magic;
            case "divinity": return character.divinity;
            case "alchemy": return character.alchemy;
            case "survival": return character.survival;
            default: return character.discipline;
        }
    }

    private static void SetCharacterStat(Character character, string statName, int value)
    {
        switch (statName)
        {
            case "hp": character.hp = value; break;
            case "intelligence": character.intelligence = value; break;
            case "mp": character.mp = value; break;
            case "creativity": character.creativity = value; break;
            case "social": character.social = value; break;
            case "discipline": character.discipline = value; break;
            case "empathy": character.empathy = value; break;
            case "mana": character.mana = value; break;
            case "swordsmanship": character.swordsmanship = value; break;
            case "magic": character.magic = value; break;
            case "divinity": character.divinity = value; break;
            case "alchemy": character.alchemy = value; break;
            case "survival": character.survival = value; break;
            default: character.discipline = value; break;
        }
    }

    private static string ResolveCharacterStatName(string statName)
    {
        switch (statName)
        {
            case "hp":
            case "intelligence":
            case "mp":
            case "creativity":
            case "social":
            case "discipline":
            case "empathy":
            case "mana":
            case "swordsmanship":
            case "magic":
            case "divinity":
            case "alchemy":
            case "survival":
            case "gold":
                return statName;
            default:
                return "discipline";
        }
    }

    public void UnlockEnding(int endingId)
    {
        LastEndingId = endingId;
        if (curCharacter != null)
        {
            curCharacter.careerEndingId = endingId;
            SaveCurrentCharacter();
        }
        UnlockEndingCollectionEntry(endingId);
    }

    public void UnlockRomanceEnding(int endingId)
    {
        LastRomanceEndingId = endingId;
        LastFriendshipEndingId = 0;
        if (curCharacter != null)
        {
            curCharacter.romanceEndingId = endingId;
            curCharacter.friendshipEndingId = 0;
            SaveCurrentCharacter();
        }
        UnlockEndingCollectionEntry(endingId);
    }

    public void UnlockFriendshipEnding(int endingId)
    {
        LastFriendshipEndingId = endingId;
        LastRomanceEndingId = 0;
        if (curCharacter != null)
        {
            curCharacter.friendshipEndingId = endingId;
            curCharacter.romanceEndingId = 0;
            SaveCurrentCharacter();
        }
        UnlockEndingCollectionEntry(endingId);
    }

    private void UnlockEndingCollectionEntry(int endingId)
    {
        if (EndingDatas == null)
        {
            EndingDatas = new List<ItemData>();
        }

        ItemData existing = EndingDatas.Find(item => item.id == endingId);
        if (existing == null)
        {
            EndingDatas.Add(new ItemData(endingId, 1));
        }
        else
        {
            existing.count = Mathf.Max(1, existing.count);
        }

        jsonManager.SaveDataList(Constants.EndingData, EndingDatas);
    }

    public void RequestMainPanel(string panelName)
    {
        RequestedMainPanel = panelName;
    }

    public string ConsumeRequestedMainPanel()
    {
        string panelName = RequestedMainPanel;
        RequestedMainPanel = null;
        return panelName;
    }

    [ContextMenu("Update Game Data From Spreadsheets")]
    public void UpdateGameDataFromSpreadSheet()
    {
#if UNITY_EDITOR
        int updatedCount = 0;
        const int totalCount = 3;

        Action onUpdateComplete = () =>
        {
            updatedCount++;
            if (updatedCount < totalCount)
            {
                return;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Spreadsheet data update complete.");
        };

        scenarioObject.UpdateScenarioData(onUpdateComplete);
        combatItemObject.UpdateCombatItemData(onUpdateComplete);
        endingObject.UpdateEndingData(onUpdateComplete);
#else
        Debug.LogWarning("Spreadsheet updates are available only in the Unity Editor.");
#endif
    }
}
