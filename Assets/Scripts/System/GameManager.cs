using System;
using System.Collections.Generic;
using System.Linq;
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

    private PlayerProgress playerProgress;
    public const int DailyExplorationLimit = 6;
    public bool IsGrowingCharacter => curCharacter != null && curCharacter.lifeMode == CharacterLifeMode.Growing;
    public string LastCharacterActionMessage { get; private set; } = string.Empty;
    public PlayerProgress Progress => playerProgress ?? (playerProgress = jsonManager.LoadData<PlayerProgress>(Constants.PlayerProgressData));

    public void NotifyCharacterDataChanged()
    {
        CharacterDataChanged?.Invoke();
    }

    public int GetRemainingDailyExplorations()
    {
        return Progress.explorationDayKey == GetCurrentGameDayKey()
            ? Mathf.Max(0, DailyExplorationLimit - Progress.explorationsToday) : DailyExplorationLimit;
    }

    public bool TryContinueWithCurrentCharacter()
    {
        if (curCharacter == null || !curCharacter.endingAchieved) return false;
        if (!TryApplyDueScheduleRewards()) return false;
        if (!EnsureCurrentEndingRecorded()) return false;
        string checkpoint = JsonUtility.ToJson(curCharacter);
        curCharacter.lifeMode = CharacterLifeMode.Companion;
        curCharacter.endingLetterRead = true;
        if (SaveCurrentCharacter()) return true;
        JsonUtility.FromJsonOverwrite(checkpoint, curCharacter);
        return false;
    }

    public void RequestNewCharacter()
    {
        RequestMainPanel("CreateCharacter");
        if (sceneChanger != null) sceneChanger.ChangeScene("Title");
    }

    public bool TryCreateCharacter(string name, string gender, int age)
    {
        LastCharacterActionMessage = string.Empty;
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (curCharacter != null && !TryApplyDueScheduleRewards())
        {
            LastCharacterActionMessage = "이전 캐릭터의 성장 기록을 저장하지 못했습니다. 다시 시도해 주세요.";
            return false;
        }
        if (curCharacter != null && curCharacter.endingAchieved && !EnsureCurrentEndingRecorded())
        {
            LastCharacterActionMessage = "이전 캐릭터의 엔딩을 저장하지 못했습니다. 다시 시도해 주세요.";
            return false;
        }
        Character previous = curCharacter;
        string previousSnapshot = previous == null ? null : JsonUtility.ToJson(previous);
        List<Schedule> history = jsonManager.LoadDataList<Schedule>(Constants.ScheduleLogData);
        if (previous != null)
        {
            foreach (Schedule row in history.Where(item => item != null && item.rewardOwnerId == 0))
                row.rewardOwnerId = previous.id;
            if (previous.endingAchieved)
            {
                previous.lifeMode = CharacterLifeMode.Companion;
                previous.endingLetterRead = true;
            }
        }
        if (CharacterDatas == null) CharacterDatas = new List<Character>();
        int id = CharacterDatas.Count == 0 ? 1 : CharacterDatas.Max(item => item.id) + 1;
        Character created = new Character(id, name.Trim(), gender, Mathf.Clamp(age, 10, 19));
        if (previous != null)
        {
            created.explorationEnergy = previous.explorationEnergy;
            created.lastEnergyRefreshDayKey = previous.lastEnergyRefreshDayKey;
            previous.explorationEnergy = 0;
            previous.energySuccessorId = created.id;
        }
        CharacterDatas.Add(created);
        curCharacter = created;
        if (!jsonManager.SaveBatch(JsonSaveEntry.List(Constants.CharacterData, CharacterDatas),
                JsonSaveEntry.List(Constants.ScheduleLogData, history)))
        {
            CharacterDatas.Remove(created);
            curCharacter = previous;
            if (previous != null) JsonUtility.FromJsonOverwrite(previousSnapshot, previous);
            LastCharacterActionMessage = "새 캐릭터를 저장하지 못했습니다. 기존 캐릭터와 기록은 유지됩니다.";
            return false;
        }
        LastEndingId = LastRomanceEndingId = LastFriendshipEndingId = 0;
        NotifyCharacterDataChanged();
        return true;
    }

    public bool UnregisterSuccessfulTodoDayIfNoCompletedTodos(string dayKey, List<Schedule> history)
    {
        if (CharacterDatas == null) return false;
        List<Character> changed = new List<Character>();
        foreach (Character character in CharacterDatas)
        {
            character.EnsureValidRuntimeData();
            if (character.processedActivityDayKeys.Contains(dayKey) || !character.successfulTodoDayKeys.Contains(dayKey)) continue;
            bool hasCompletion = history.Any(row => row.date == dayKey && row.progressType == ProgressType.Successful &&
                (row.rewardOwnerId == character.id || row.rewardOwnerId == 0 && character == curCharacter));
            if (hasCompletion) continue;
            character.successfulTodoDayKeys.Remove(dayKey);
            changed.Add(character);
        }
        if (changed.Count == 0) return true;
        if (jsonManager.SaveDataList(Constants.CharacterData, CharacterDatas))
        {
            NotifyCharacterDataChanged();
            return true;
        }
        foreach (Character character in changed) character.successfulTodoDayKeys.Add(dayKey);
        return false;
    }

    public void RecordVisit()
    {
        string day = GetCurrentGameDayKey();
        if (Progress.lastSeenDayKey == day) return;
        string checkpoint = JsonUtility.ToJson(Progress);
        if (GameDay.TryParseKey(Progress.lastSeenDayKey, out DateTime lastSeen) &&
            GameDay.TryParseKey(day, out DateTime current) && (current - lastSeen).TotalDays >= 3)
            Progress.restMessageDayKey = day;
        Progress.lastSeenDayKey = day;
        if (!jsonManager.SaveData(Constants.PlayerProgressData, Progress))
            JsonUtility.FromJsonOverwrite(checkpoint, Progress);
    }
    private string currentExplorationRunId = Guid.NewGuid().ToString("N");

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
        RecordVisit();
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
            RecordVisit();
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (!pauseStatus && Instance == this)
        {
            RefreshDailyEnergy();
            RecordVisit();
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
        CampaignContinuationUI.Install(scene);
        NpcJournalUI.Install(scene);
        GrowthReviewUI.Install(scene);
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
        if (!UpdateCurrentCharacterEntry())
        {
            return false;
        }

        bool saved = jsonManager.SaveDataList(Constants.CharacterData, CharacterDatas);
        if (saved)
        {
            CharacterDataChanged?.Invoke();
        }

        return saved;
    }

    public bool SavePlayerState(bool includeInventory = false, bool includeEndings = false)
    {
        if (!UpdateCurrentCharacterEntry()) return false;
        List<JsonSaveEntry> entries = new List<JsonSaveEntry>
        {
            JsonSaveEntry.List(Constants.CharacterData, CharacterDatas)
        };
        if (includeInventory) entries.Add(JsonSaveEntry.List(Constants.CombatItemData, CombatItemDatas));
        if (includeEndings) entries.Add(JsonSaveEntry.List(Constants.EndingData, EndingDatas));
        if (!jsonManager.SaveBatch(entries.ToArray())) return false;
        CharacterDataChanged?.Invoke();
        return true;
    }

    private bool UpdateCurrentCharacterEntry()
    {
        if (curCharacter == null || CharacterDatas == null) return false;

        int index = CharacterDatas.FindIndex(character => character.id == curCharacter.id);
        if (index < 0) CharacterDatas.Add(curCharacter);
        else CharacterDatas[index] = curCharacter;
        return true;
    }

    public bool TryApplyDueScheduleRewards()
    {
        List<Schedule> history = jsonManager.LoadDataList<Schedule>(Constants.ScheduleLogData);
        bool changed;
        return TryApplyScheduleRewards(history, out changed);
    }

    // Both the planner and the final growth day use the same ordering and retry rules.
    internal bool TryApplyScheduleRewards(List<Schedule> history, out bool changed)
    {
        return DailyScheduleGrowthService.TryApplyDueRewards(this, history, out changed);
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
        if (curCharacter == null) { message = "캐릭터를 먼저 만들어 주세요."; return false; }
        if (!IsGrowingCharacter || curCharacter.endingAchieved)
        {
            message = "현재 캐릭터와는 투두 생활을 계속할 수 있어요. 새 탐험은 새로운 육성에서 시작해 주세요.";
            return false;
        }
        if (GetRemainingDailyExplorations() <= 0)
        {
            message = "오늘의 탐험 6회를 모두 마쳤어요. 남은 에너지는 내일도 사용할 수 있어요.";
            return false;
        }
        RefreshDailyEnergy();
        if (curCharacter.explorationEnergy <= 0)
        {
            message = "탐험 에너지가 부족합니다. 광고를 보거나 에너지 묶음을 구매할 수 있습니다.";
            return false;
        }
        int previousEnergy = curCharacter.explorationEnergy;
        string progressCheckpoint = JsonUtility.ToJson(Progress);
        string dayKey = GetCurrentGameDayKey();
        if (Progress.explorationDayKey != dayKey)
        {
            Progress.explorationDayKey = dayKey;
            Progress.explorationsToday = 0;
        }
        curCharacter.explorationEnergy--;
        Progress.explorationsToday++;
        UpdateCurrentCharacterEntry();
        if (!jsonManager.SaveBatch(JsonSaveEntry.List(Constants.CharacterData, CharacterDatas),
                JsonSaveEntry.Data(Constants.PlayerProgressData, Progress)))
        {
            curCharacter.explorationEnergy = previousEnergy;
            JsonUtility.FromJsonOverwrite(progressCheckpoint, Progress);
            message = "에너지 사용 상태를 저장하지 못했습니다.";
            return false;
        }
        NotifyCharacterDataChanged();
        ExplorationEnergyChanged?.Invoke();
        message = "탐험 에너지 1개를 사용했습니다.";
        return true;
    }

    public bool TryGrantExplorationEnergy(int amount, string grantId)
    {
        return curCharacter != null && TryGrantExplorationEnergy(amount, grantId, curCharacter.id);
    }

    public bool TryGrantExplorationEnergy(int amount, string grantId, int ownerId)
    {
        Character owner = CharacterDatas == null ? null : CharacterDatas.Find(item => item.id == ownerId);
        if (owner == null || amount <= 0 || string.IsNullOrEmpty(grantId))
        {
            return false;
        }

        // Keep the transaction's original owner for deduplication. Unspent energy follows generations.
        if (CharacterDatas.Any(character => character.processedEnergyGrantIds != null &&
                                           character.processedEnergyGrantIds.Contains(grantId))) return true;

        owner.EnsureValidRuntimeData();
        if (owner.processedEnergyGrantIds.Contains(grantId))
        {
            return true;
        }

        Character beneficiary = owner;
        HashSet<int> visited = new HashSet<int>();
        while (beneficiary.energySuccessorId > 0)
        {
            if (!visited.Add(beneficiary.id)) return false;
            beneficiary = CharacterDatas.Find(item => item.id == beneficiary.energySuccessorId);
            if (beneficiary == null) return false;
        }
        int oldEnergy = beneficiary.explorationEnergy;
        if (oldEnergy < 0 || amount > int.MaxValue - oldEnergy) return false;
        beneficiary.explorationEnergy += amount;
        owner.processedEnergyGrantIds.Add(grantId);
        if (!jsonManager.SaveDataList(Constants.CharacterData, CharacterDatas))
        {
            beneficiary.explorationEnergy = oldEnergy;
            owner.processedEnergyGrantIds.Remove(grantId);
            return false;
        }

        if (beneficiary == curCharacter)
        {
            CharacterDataChanged?.Invoke();
            ExplorationEnergyChanged?.Invoke();
        }
        return true;
    }

    public bool RegisterSuccessfulTodoDay(string dayKey)
    {
        if (!IsGrowingCharacter || !IsValidDayKey(dayKey))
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
        return GameDay.GetKey(DateTime.Now);
    }

    public static bool TryParseGameDayKey(string dayKey, out DateTime gameDate)
    {
        return GameDay.TryParseKey(dayKey, out gameDate);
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
            statName = CharacterStatCatalog.ResolveRewardStatName(statName),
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
        ExplorationChoiceOutcome ignored;
        return ApplyExplorationChoice(
            new ExplorationEventDefinition { id = "legacy_reward", repeatable = true },
            new ExplorationChoiceDefinition { id = "reward", statName = statName,
                statAmount = amount, goldAmount = goldAmount }, out ignored);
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
        string rewardId = currentExplorationRunId + ":" + CurrentExplorationEventCount;
        return ApplyExplorationChoice(explorationEvent, choice, rewardId, out outcome);
    }

    public bool ApplyExplorationChoice(
        ExplorationEventDefinition explorationEvent,
        ExplorationChoiceDefinition choice,
        string rewardId,
        out ExplorationChoiceOutcome outcome)
    {
        outcome = new ExplorationChoiceOutcome();
        if (curCharacter == null || explorationEvent == null || choice == null ||
            string.IsNullOrEmpty(rewardId))
        {
            outcome.errorMessage = "이벤트 결과를 적용할 수 없습니다.";
            return false;
        }

        curCharacter.EnsureValidRuntimeData();
        if (curCharacter.processedExplorationRewardIds.Contains(rewardId))
        {
            ExplorationRewardReceipt receipt = curCharacter.explorationRewardReceipts
                .Find(item => item.rewardId == rewardId);
            if (receipt != null) outcome = JsonUtility.FromJson<ExplorationChoiceOutcome>(JsonUtility.ToJson(receipt.outcome));
            return true;
        }
        if (!IsGrowingCharacter || curCharacter.endingAchieved)
        {
            outcome.errorMessage = "새 탐험은 새로운 캐릭터 육성에서 시작해 주세요.";
            return false;
        }
        if (!explorationEvent.repeatable &&
            curCharacter.completedExplorationEventIds.Contains(explorationEvent.id))
        {
            outcome.errorMessage = "이미 완료한 이벤트입니다.";
            return false;
        }

        string checkpoint = JsonUtility.ToJson(curCharacter);
        if (CombatItemDatas == null) CombatItemDatas = new List<ItemData>();
        List<ItemData> inventoryCheckpoint = CombatItemDatas
            .Select(item => new ItemData(item.id, item.count)).ToList();

        outcome = ExplorationChoiceProcessor.ApplyNewChoice(
            curCharacter, CombatItemDatas, explorationEvent, choice, rewardId);

        if (SavePlayerState(includeInventory: true)) return true;
        JsonUtility.FromJsonOverwrite(checkpoint, curCharacter);
        CombatItemDatas.Clear();
        CombatItemDatas.AddRange(inventoryCheckpoint);
        outcome = new ExplorationChoiceOutcome { errorMessage = "탐험 결과를 저장하지 못했습니다. 같은 선택으로 다시 시도해 주세요." };
        return false;
    }

    public void BeginExplorationRun()
    {
        currentExplorationRunId = Guid.NewGuid().ToString("N");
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

    public void UnlockEnding(int endingId)
    {
        if (curCharacter != null)
            TryCommitEndings(endingId, curCharacter.romanceEndingId, curCharacter.friendshipEndingId);
    }

    public void UnlockRomanceEnding(int endingId)
    {
        if (curCharacter != null) TryCommitEndings(curCharacter.careerEndingId, endingId, 0);
    }

    public void UnlockFriendshipEnding(int endingId)
    {
        if (curCharacter != null) TryCommitEndings(curCharacter.careerEndingId, 0, endingId);
    }

    public bool TryCommitEndings(int careerId, int romanceId, int friendshipId)
    {
        if (curCharacter == null) return false;
        string checkpoint = JsonUtility.ToJson(curCharacter);
        if (EndingDatas == null) EndingDatas = new List<ItemData>();
        List<ItemData> endingCheckpoint = EndingDatas.Select(item => new ItemData(item.id, item.count)).ToList();
        curCharacter.careerEndingId = careerId;
        curCharacter.romanceEndingId = romanceId;
        curCharacter.friendshipEndingId = friendshipId;
        foreach (int id in new[] { careerId, romanceId, friendshipId })
        {
            if (id <= 0) continue;
            ItemData ending = EndingDatas.Find(item => item.id == id);
            if (ending == null) EndingDatas.Add(new ItemData(id, 1));
            else ending.count = Mathf.Max(1, ending.count);
        }

        if (!SavePlayerState(includeEndings: true))
        {
            JsonUtility.FromJsonOverwrite(checkpoint, curCharacter);
            EndingDatas.Clear();
            EndingDatas.AddRange(endingCheckpoint);
            return false;
        }
        LastEndingId = careerId;
        LastRomanceEndingId = romanceId;
        LastFriendshipEndingId = friendshipId;
        return true;
    }

    public bool EnsureCurrentEndingRecorded()
    {
        if (curCharacter == null || !curCharacter.endingAchieved) return false;
        if (curCharacter.careerEndingId > 0) return true;
        List<Ending> definitions = endingObject == null ? null : endingObject.dataList;
        Ending career = EndingResolver.Resolve(curCharacter, definitions);
        Ending marriage = EndingResolver.ResolveMarriage(curCharacter, definitions);
        Ending friendship = marriage == null ? EndingResolver.ResolveFriendship(curCharacter, definitions) : null;
        return TryCommitEndings(career?.id ?? 5000, marriage?.id ?? 0, friendship?.id ?? 0);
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
