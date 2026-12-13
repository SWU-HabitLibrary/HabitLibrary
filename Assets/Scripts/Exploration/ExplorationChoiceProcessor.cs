using System;
using System.Collections.Generic;

/// <summary>
/// Exploration reward rules and character changes, independent of UI and file storage.
/// GameManager owns duplicate checks and the transaction that saves or restores these changes.
/// </summary>
public static class ExplorationChoiceProcessor
{
    /// <summary>Selects success or failure rewards without changing player state.</summary>
    public static ExplorationChoiceOutcome CalculateRewards(
        Character character,
        ExplorationEventDefinition explorationEvent,
        ExplorationChoiceDefinition choice)
    {
        bool passedCheck = string.IsNullOrEmpty(choice.requiredStatName) ||
            character.GetStatValue(choice.requiredStatName) >= choice.requiredStatAmount;
        string statName = passedCheck ? choice.statName : choice.failureStatName;

        return new ExplorationChoiceOutcome
        {
            passedCheck = passedCheck,
            resultText = passedCheck || string.IsNullOrEmpty(choice.failureResultText)
                ? choice.resultText : choice.failureResultText,
            statName = string.IsNullOrEmpty(statName)
                ? string.Empty : CharacterStatCatalog.ResolveRewardStatName(statName),
            statAmount = passedCheck ? choice.statAmount : choice.failureStatAmount,
            goldAmount = passedCheck ? choice.goldAmount : choice.failureGoldAmount,
            itemId = passedCheck ? choice.itemId : 0,
            itemAmount = passedCheck ? choice.itemAmount : 0,
            npcId = explorationEvent.npcId,
            affinityAmount = passedCheck ? choice.affinityAmount : choice.failureAffinityAmount
        };
    }

    // Only apply after GameManager has validated the request and ruled out a duplicate.
    public static ExplorationChoiceOutcome ApplyNewChoice(
        Character character,
        List<ItemData> inventory,
        ExplorationEventDefinition explorationEvent,
        ExplorationChoiceDefinition choice,
        string rewardId)
    {
        ExplorationChoiceOutcome outcome = CalculateRewards(character, explorationEvent, choice);
        ApplyStatRewards(character, outcome);
        ApplyRelationshipRewards(character, choice, outcome);
        ApplyItemReward(inventory, outcome);
        RecordEventReward(character, explorationEvent.id, rewardId, outcome);
        return outcome;
    }

    private static void ApplyStatRewards(Character character, ExplorationChoiceOutcome outcome)
    {
        if (outcome.statName == "gold")
        {
            character.gold = Math.Max(0, character.gold + outcome.statAmount);
        }
        else if (!string.IsNullOrEmpty(outcome.statName))
        {
            CharacterStatDefinition stat = CharacterStatCatalog.GetGrowthStatOrDefault(outcome.statName);
            stat.SetValue(character, Math.Max(0, stat.GetValue(character) + outcome.statAmount));
            character.AddExplorationGrowth(outcome.statName, outcome.statAmount);
        }

        // Gold can be a stat reward as well as a separate reward; preserve both clamps.
        character.gold = Math.Max(0, character.gold + outcome.goldAmount);
    }

    private static void ApplyRelationshipRewards(
        Character character,
        ExplorationChoiceDefinition choice,
        ExplorationChoiceOutcome outcome)
    {
        NpcRelationship relationship = character.GetNpcRelationship(outcome.npcId);
        if (relationship != null)
        {
            string dayKey = GameDay.GetKey(DateTime.Now);
            if (string.IsNullOrEmpty(relationship.firstMetDayKey))
                relationship.firstMetDayKey = dayKey;
            relationship.lastMetDayKey = dayKey;
            relationship.affinity = Math.Max(0, relationship.affinity + outcome.affinityAmount);
            if (choice.nextNpcStage >= 0)
                relationship.stage = Math.Max(relationship.stage, choice.nextNpcStage);
            relationship.lastChoiceId = choice.id ?? string.Empty;
            if (outcome.passedCheck && !string.IsNullOrEmpty(choice.relationshipRoute))
                relationship.endingRoute = choice.relationshipRoute;
        }

        outcome.totalAffinity = relationship == null ? 0 : relationship.affinity;
        outcome.relationshipRoute = relationship == null ? string.Empty : relationship.endingRoute;
    }

    private static void ApplyItemReward(List<ItemData> inventory, ExplorationChoiceOutcome outcome)
    {
        if (outcome.itemId <= 0 || outcome.itemAmount <= 0) return;

        ItemData item = inventory.Find(entry => entry.id == outcome.itemId);
        if (item == null)
        {
            item = new ItemData(outcome.itemId, 0);
            inventory.Add(item);
        }
        item.count += outcome.itemAmount;
    }

    private static void RecordEventReward(
        Character character,
        string eventId,
        string rewardId,
        ExplorationChoiceOutcome outcome)
    {
        character.explorationEventsCompleted++;
        if (!string.IsNullOrEmpty(eventId) && !character.completedExplorationEventIds.Contains(eventId))
            character.completedExplorationEventIds.Add(eventId);

        character.processedExplorationRewardIds.Add(rewardId);
        character.explorationRewardReceipts.Add(new ExplorationRewardReceipt
        {
            rewardId = rewardId,
            outcome = outcome
        });
    }
}
