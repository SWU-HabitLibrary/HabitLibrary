using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.EditMode
{
    // Assembly-CSharp cannot be referenced by this test assembly. Reflection lets
    // these data-only rules be tested without changing the game's assembly layout.
    public sealed class ExplorationChoiceProcessorTests
    {
        [Test]
        public void CalculateRewards_SelectsSuccessfulRewardsWithoutChangingPlayerState()
        {
            object character = New("Character");
            object definition = New("ExplorationEventDefinition");
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "requiredStatName", "magic");
            Set(choice, "requiredStatAmount", 10);
            Set(choice, "statName", "magic");
            Set(choice, "statAmount", 3);
            Set(choice, "goldAmount", 7);
            Set(choice, "itemId", 100);
            Set(choice, "itemAmount", 2);
            Set(choice, "failureStatName", "hp");
            Set(choice, "failureStatAmount", -2);
            string before = JsonUtility.ToJson(character);

            object outcome = Process("CalculateRewards", character, definition, choice);

            Assert.That(Get(outcome, "passedCheck"), Is.True);
            Assert.That(Get(outcome, "statName"), Is.EqualTo("magic"));
            Assert.That(Get(outcome, "statAmount"), Is.EqualTo(3));
            Assert.That(Get(outcome, "goldAmount"), Is.EqualTo(7));
            Assert.That(Get(outcome, "itemAmount"), Is.EqualTo(2));
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
        }

        [Test]
        public void FailedCheck_UsesFailureRewardsAndPreservesExistingRelationshipRoute()
        {
            object character = New("Character");
            Set(character, "gold", 2);
            object relationship = character.GetType().GetMethod("GetNpcRelationship")
                .Invoke(character, new object[] { "npc", true });
            Set(relationship, "endingRoute", "Friend");
            Set(relationship, "affinity", 1);
            Set(relationship, "stage", 2);
            object definition = New("ExplorationEventDefinition");
            Set(definition, "id", "failed-check");
            Set(definition, "npcId", "npc");
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "requiredStatName", "magic");
            Set(choice, "requiredStatAmount", 11);
            Set(choice, "statName", "magic");
            Set(choice, "statAmount", 5);
            Set(choice, "goldAmount", 7);
            Set(choice, "itemId", 100);
            Set(choice, "itemAmount", 2);
            Set(choice, "relationshipRoute", "Marriage");
            Set(choice, "nextNpcStage", 4);
            Set(choice, "failureStatName", "hp");
            Set(choice, "failureStatAmount", -20);
            Set(choice, "failureGoldAmount", -10);
            Set(choice, "failureAffinityAmount", -2);
            Set(choice, "failureResultText", "failure");
            IList inventory = NewInventory();

            object outcome = Process("ApplyNewChoice", character, inventory, definition, choice, "receipt-1");

            Assert.That(Get(outcome, "passedCheck"), Is.False);
            Assert.That(Get(outcome, "resultText"), Is.EqualTo("failure"));
            Assert.That(Get(character, "hp"), Is.Zero);
            Assert.That(Get(character, "magic"), Is.EqualTo(10));
            Assert.That(Get(character, "gold"), Is.Zero);
            Assert.That(inventory, Is.Empty);
            Assert.That(Get(relationship, "affinity"), Is.Zero);
            Assert.That(Get(relationship, "stage"), Is.EqualTo(4));
            Assert.That(Get(relationship, "endingRoute"), Is.EqualTo("Friend"));
            Assert.That(Get(outcome, "relationshipRoute"), Is.EqualTo("Friend"));
            Assert.That((IList)Get(character, "explorationStatGrowth"), Is.Empty);
            Assert.That((IList)Get(character, "processedExplorationRewardIds"), Has.Count.EqualTo(1));
        }

        [Test]
        public void GoldStatAndSeparateGoldReward_PreserveSequentialClamping()
        {
            object character = New("Character");
            Set(character, "gold", 2);
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "statName", "gold");
            Set(choice, "statAmount", -5);
            Set(choice, "goldAmount", 1);

            Process("ApplyNewChoice", character, NewInventory(), New("ExplorationEventDefinition"), choice, "gold-1");

            Assert.That(Get(character, "gold"), Is.EqualTo(1));
            Assert.That((IList)Get(character, "explorationStatGrowth"), Is.Empty);
        }

        [Test]
        public void UnknownRewardStat_UsesDisciplineWithoutAddingCareerGrowth()
        {
            object character = New("Character");
            object choice = New("ExplorationChoiceDefinition");
            Set(choice, "statName", "unrecognized-stat");
            Set(choice, "statAmount", 2);

            object outcome = Process("ApplyNewChoice", character, NewInventory(),
                New("ExplorationEventDefinition"), choice, "unknown-1");

            Assert.That(Get(outcome, "statName"), Is.EqualTo("discipline"));
            Assert.That(Get(character, "discipline"), Is.EqualTo(12));
            Assert.That(character.GetType().GetMethod("GetCareerStatGrowth")
                .Invoke(character, new object[] { "discipline" }), Is.Zero);
            Assert.That(character.GetType().GetMethod("GetStatGrowth")
                .Invoke(character, new object[] { "discipline" }), Is.EqualTo(2));
        }

        private static object New(string name) => Activator.CreateInstance(GameType(name));
        private static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static IList NewInventory() =>
            (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(GameType("ItemData")));
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static object Process(string method, params object[] args) =>
            GameType("ExplorationChoiceProcessor").GetMethod(method, BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, args);
    }
}
