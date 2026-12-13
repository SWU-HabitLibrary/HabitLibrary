using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.TestTools;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class ExplorationNpcMarkerTests
    {
        [UnityTest]
        public IEnumerator EventAssignment_IsStableAndMarkerIsVisibleOnlyAfterTheNpcIsMet()
        {
            object character = Activator.CreateInstance(TypeOf("Character"));
            object storyEvent = Activator.CreateInstance(TypeOf("ExplorationEventDefinition"));
            Set(storyEvent, "id", "elara-map-event");
            Set(storyEvent, "npcId", "elara");
            GameObject building = new GameObject("EventBuilding", typeof(RectTransform));
            Component trigger = building.AddComponent(TypeOf("ExplorationEventTrigger"));
            try
            {
                trigger.GetType().GetMethod("Initialize").Invoke(trigger, new[] { storyEvent, character });
                string rewardId = (string)GetProperty(trigger, "RewardId");
                Assert.That(GetProperty(trigger, "AssignedEvent"), Is.SameAs(storyEvent));
                Assert.That(GetProperty(trigger, "ShowsKnownNpc"), Is.False);
                Assert.That(building.transform.Find("KnownNpcMarker"), Is.Null);
                yield return null;
                Assert.That(GetProperty(trigger, "AssignedEvent"), Is.SameAs(storyEvent));
                Assert.That(GetProperty(trigger, "RewardId"), Is.EqualTo(rewardId));

                object relationship = character.GetType().GetMethod("GetNpcRelationship")
                    .Invoke(character, new object[] { "elara", true });
                Set(relationship, "stage", 1);
                trigger.GetType().GetMethod("RefreshMarker").Invoke(trigger, null);
                Assert.That(GetProperty(trigger, "ShowsKnownNpc"), Is.True);
                Assert.That(building.transform.Find("KnownNpcMarker").gameObject.activeSelf, Is.True);
                Assert.That(GetProperty(trigger, "AssignedEvent"), Is.SameAs(storyEvent));
                Assert.That(GetProperty(trigger, "RewardId"), Is.EqualTo(rewardId));
            }
            finally
            {
                UnityEngine.Object.Destroy(building);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReassigningBuilding_HidesPreviousNpcAndDisplaysOnlyItsNewAssignedNpc()
        {
            object character = Activator.CreateInstance(TypeOf("Character"));
            object relationship = character.GetType().GetMethod("GetNpcRelationship")
                .Invoke(character, new object[] { "elara", true });
            Set(relationship, "stage", 1);
            object elaraEvent = Activator.CreateInstance(TypeOf("ExplorationEventDefinition"));
            Set(elaraEvent, "id", "elara-original-event"); Set(elaraEvent, "npcId", "elara");
            object miraEvent = Activator.CreateInstance(TypeOf("ExplorationEventDefinition"));
            Set(miraEvent, "id", "mira-reassigned-event"); Set(miraEvent, "npcId", "mira");
            GameObject building = new GameObject("ReassignedEventBuilding", typeof(RectTransform));
            Component trigger = building.AddComponent(TypeOf("ExplorationEventTrigger"));
            try
            {
                trigger.GetType().GetMethod("Initialize").Invoke(trigger, new[] { elaraEvent, character });
                string previousRewardId = (string)GetProperty(trigger, "RewardId");
                Assert.That(GetProperty(trigger, "ShowsKnownNpc"), Is.True);
                trigger.GetType().GetMethod("Initialize").Invoke(trigger, new[] { miraEvent, character });
                Assert.That(GetProperty(trigger, "ShowsKnownNpc"), Is.False);
                Assert.That(GetProperty(trigger, "AssignedEvent"), Is.SameAs(miraEvent));
                Assert.That(GetProperty(trigger, "RewardId"), Is.Not.EqualTo(previousRewardId));
                yield return null;
                Assert.That(building.transform.Find("KnownNpcMarker"), Is.Null);

                relationship = character.GetType().GetMethod("GetNpcRelationship")
                    .Invoke(character, new object[] { "mira", true });
                Set(relationship, "firstMetDayKey", "20261007");
                trigger.GetType().GetMethod("RefreshMarker").Invoke(trigger, null);
                Transform marker = building.transform.Find("KnownNpcMarker");
                Assert.That(marker.gameObject.activeSelf, Is.True);
                Sprite miraPortrait = Resources.Load<Sprite>("NPC/Portraits/mira");
                if (miraPortrait != null)
                    Assert.That(marker.GetComponent<Image>().sprite, Is.SameAs(miraPortrait));
                else
                    Assert.That(marker.GetComponentInChildren<Text>().text, Is.EqualTo("미라"));
                Assert.That(GetProperty(trigger, "AssignedEvent"), Is.SameAs(miraEvent));
            }
            finally
            {
                UnityEngine.Object.Destroy(building);
            }
            yield return null;
        }

        private static Type TypeOf(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static void Set(object obj, string field, object value) => obj.GetType().GetField(field).SetValue(obj, value);
        private static object GetProperty(object obj, string property) =>
            obj.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance).GetValue(obj);
    }
}
