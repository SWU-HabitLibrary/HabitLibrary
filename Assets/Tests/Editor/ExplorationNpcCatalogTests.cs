using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace HabitLibrary.Tests.EditMode
{
    public sealed class ExplorationNpcCatalogTests
    {
        [Test]
        public void LaunchRoster_HasFourWomenAndFourMenWithDistinctCompleteProfiles()
        {
            IList npcs = Npcs();
            Assert.That(npcs.Count, Is.EqualTo(8));
            Assert.That(npcs.Cast<object>().Count(npc => (string)Get(npc, "gender") == "Female"), Is.EqualTo(4));
            Assert.That(npcs.Cast<object>().Count(npc => (string)Get(npc, "gender") == "Male"), Is.EqualTo(4));
            CollectionAssert.AreEquivalent(new[] { "elara", "mira", "talia", "viola", "philip", "rowan", "kael", "asher" },
                npcs.Cast<object>().Select(npc => (string)Get(npc, "id")));
            HashSet<int> endingIds = new HashSet<int>();
            foreach (object npc in npcs)
            {
                Assert.That(Get(npc, "age"), Is.GreaterThanOrEqualTo(18));
                Assert.That(Get(npc, "autoGenerateEvents"), Is.False);
                Assert.That(Get(npc, "romanceable"), Is.True);
                foreach (string field in new[] { "name", "role", "introduction", "personality", "speechStyle", "background",
                    "coreConflict", "arcTheme", "portraitResourcePath", "marriageFutureLetter", "friendFutureLetter" })
                    Assert.That((string)Get(npc, field), Is.Not.Null.And.Not.Empty, (string)Get(npc, "id") + ": " + field);
                Assert.That(endingIds.Add((int)Get(npc, "marriageEndingId")), Is.True);
                Assert.That(endingIds.Add((int)Get(npc, "friendEndingId")), Is.True);
            }
        }

        [Test]
        public void AllEvents_ReferenceExistingNpcsPrerequisitesAndUniqueChoices()
        {
            IList events = Events();
            HashSet<string> npcIds = new HashSet<string>(Npcs().Cast<object>().Select(npc => (string)Get(npc, "id")));
            HashSet<string> eventIds = new HashSet<string>();
            foreach (object storyEvent in events)
                Assert.That(eventIds.Add((string)Get(storyEvent, "id")), Is.True, "Duplicate event ID");
            foreach (object storyEvent in events)
            {
                string npcId = (string)Get(storyEvent, "npcId");
                if (!string.IsNullOrEmpty(npcId)) Assert.That(npcIds.Contains(npcId), Is.True);
                string prerequisite = (string)Get(storyEvent, "prerequisiteEventId");
                if (!string.IsNullOrEmpty(prerequisite)) Assert.That(eventIds.Contains(prerequisite), Is.True);
                IList choices = (IList)Get(storyEvent, "choices");
                Assert.That(choices.Count, Is.GreaterThanOrEqualTo(2));
                HashSet<string> choiceIds = new HashSet<string>();
                foreach (object choice in choices)
                {
                    Assert.That(choiceIds.Add((string)Get(choice, "id")), Is.True);
                    Assert.That((string)Get(choice, "text"), Is.Not.Null.And.Not.Empty);
                    Assert.That((string)Get(choice, "resultText"), Is.Not.Null.And.Not.Empty);
                    foreach (string field in new[] { "statName", "requiredStatName", "failureStatName" })
                    {
                        string statName = (string)Get(choice, field);
                        if (string.IsNullOrEmpty(statName) || statName == "gold") continue;
                        CollectionAssert.Contains(new[] { "hp", "intelligence", "mp", "creativity", "social",
                            "discipline", "empathy", "mana", "swordsmanship", "magic", "divinity", "alchemy", "survival" },
                            statName, (string)Get(storyEvent, "id") + ": " + field);
                    }
                    if (!string.IsNullOrEmpty(npcId))
                        Assert.That((string)Get(choice, "choiceMeaning"), Is.Not.Null.And.Not.Empty);
                }
            }
        }

        [Test]
        public void EachNpc_HasAuthoredFourStageArcWithMarriageAndFriendChoice()
        {
            foreach (object npc in Npcs())
            {
                string npcId = (string)Get(npc, "id");
                object[] arc = Events().Cast<object>().Where(e => (string)Get(e, "npcId") == npcId)
                    .OrderBy(e => (int)Get(e, "minimumNpcStage")).ToArray();
                Assert.That(arc.Length, Is.EqualTo(4), npcId);
                for (int stage = 0; stage < 4; stage++)
                {
                    Assert.That(Get(arc[stage], "minimumNpcStage"), Is.EqualTo(stage));
                    Assert.That(Get(arc[stage], "maximumNpcStage"), Is.EqualTo(stage));
                    Assert.That(Get(arc[stage], "repeatable"), Is.False);
                    if (stage > 0)
                        Assert.That(Get(arc[stage], "prerequisiteEventId"), Is.EqualTo(Get(arc[stage - 1], "id")));
                    foreach (object choice in (IList)Get(arc[stage], "choices"))
                        Assert.That(Get(choice, "nextNpcStage"), Is.EqualTo(stage + 1));
                }
                CollectionAssert.AreEquivalent(new[] { "Marriage", "Friend" },
                    ((IList)Get(arc[3], "choices")).Cast<object>().Select(c => (string)Get(c, "relationshipRoute")));
            }
        }

        [TestCase("Marriage")]
        [TestCase("Friend")]
        public void EachNpc_CanReachFutureEndingWithStartingStatsAndEitherNarrativePath(string route)
        {
            foreach (object npc in Npcs())
            {
                object character = New("Character");
                object inventory = Activator.CreateInstance(typeof(List<>).MakeGenericType(TypeOf("ItemData")));
                string npcId = (string)Get(npc, "id");
                object[] arc = Events().Cast<object>().Where(e => (string)Get(e, "npcId") == npcId)
                    .OrderBy(e => (int)Get(e, "minimumNpcStage")).ToArray();
                // Choosing the specialist option with initial stats may fail its check,
                // but still leads to the final promise and an eligible ending.
                for (int stage = 0; stage < 4; stage++)
                {
                    IList choices = (IList)Get(arc[stage], "choices");
                    object choice = stage < 3 ? choices[0] : choices.Cast<object>()
                        .Single(c => (string)Get(c, "relationshipRoute") == route);
                    Static("ExplorationChoiceProcessor", "ApplyNewChoice", character, inventory,
                        arc[stage], choice, npcId + "-" + stage);
                }
                object relationship = character.GetType().GetMethod("GetNpcRelationship")
                    .Invoke(character, new object[] { npcId, false });
                Assert.That(Get(relationship, "stage"), Is.EqualTo(4));
                Assert.That(Get(relationship, "affinity"), Is.GreaterThanOrEqualTo(7));
                Assert.That(Get(relationship, "firstMetDayKey"), Is.Not.Null.And.Not.Empty);
                object ending = New("Ending");
                Set(ending, "id", Get(npc, route == "Marriage" ? "marriageEndingId" : "friendEndingId"));
                Set(ending, "npcId", npcId);
                Set(ending, "category", route == "Marriage" ? "Marriage" : "Friendship");
                Set(ending, "minimumNpcStage", 4);
                Set(ending, "minimumAffinity", 7);
                IList definitions = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TypeOf("Ending")));
                definitions.Add(ending);
                Assert.That(Static("EndingResolver", route == "Marriage" ? "ResolveMarriage" : "ResolveFriendship",
                    character, definitions), Is.SameAs(ending), npcId);
            }
        }

        [Test]
        public void RetiredNpc_HasNoNewAppearanceOrEndingButItsOldRelationshipRemains()
        {
            object character = New("Character");
            object relationship = character.GetType().GetMethod("GetNpcRelationship")
                .Invoke(character, new object[] { "seraphine", true });
            Set(relationship, "stage", 4);
            Set(relationship, "affinity", 20);
            Set(relationship, "endingRoute", "Marriage");
            Assert.That(Static("ExplorationStoryCatalog", "GetNpc", "seraphine"), Is.Null);
            Assert.That((IList)Static("ExplorationStoryCatalog", "GetMetNpcs", character), Is.Empty);
            object ending = New("Ending");
            Set(ending, "npcId", "seraphine");
            Set(ending, "category", "Marriage");
            IList definitions = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TypeOf("Ending")));
            definitions.Add(ending);
            Assert.That(Static("EndingResolver", "ResolveMarriage", character, definitions), Is.Null);
            Assert.That(((IList)Get(character, "npcRelationships")).Count, Is.EqualTo(1));
            Assert.That(Get(relationship, "affinity"), Is.EqualTo(20));
        }

        [Test]
        public void Journal_HidesUnmetPeopleAndTheirLaterConflictsWithoutMeetingHints()
        {
            object character = New("Character");
            Assert.That((IList)Static("ExplorationStoryCatalog", "GetMetNpcs", character), Is.Empty);
            object relationship = character.GetType().GetMethod("GetNpcRelationship")
                .Invoke(character, new object[] { "talia", true });
            Set(relationship, "stage", 1);
            Assert.That((IList)Static("ExplorationStoryCatalog", "GetMetNpcs", character), Has.Count.EqualTo(1));
            object npc = Static("ExplorationStoryCatalog", "GetNpc", "talia");
            string profile = (string)Static("NpcJournalUI", "GetProfileText", npc, 1, "");
            Assert.That(profile, Does.Not.Contain((string)Get(npc, "background")));
            Assert.That(profile, Does.Not.Contain((string)Get(npc, "coreConflict")));
            Assert.That(profile, Does.Not.Contain((string)Get(npc, "meetingSituation")));
            profile = (string)Static("NpcJournalUI", "GetProfileText", npc, 2, "");
            Assert.That(profile, Does.Contain((string)Get(npc, "background")));
            Assert.That(profile, Does.Not.Contain((string)Get(npc, "coreConflict")));
        }

        [Test]
        public void Journal_RemembersAnActualMeetingEvenWithoutAffinityOrStageIncrease()
        {
            object character = New("Character");
            object relationship = character.GetType().GetMethod("GetNpcRelationship")
                .Invoke(character, new object[] { "mira", true });
            Set(relationship, "firstMetDayKey", "20261007");
            Assert.That(Static("ExplorationStoryCatalog", "HasMetNpc", character, "mira"), Is.True);
        }

        [Test]
        public void EndingCollection_HidesRetiredLockedSlotsAndPreservesUnlockedHistory()
        {
            object career = New("Ending"); Set(career, "id", 5001);
            object activeNpc = New("Ending"); Set(activeNpc, "id", 6002); Set(activeNpc, "npcId", "elara");
            object retiredUnlocked = New("Ending"); Set(retiredUnlocked, "id", 6005); Set(retiredUnlocked, "npcId", "seraphine");
            object retiredLocked = New("Ending"); Set(retiredLocked, "id", 6006); Set(retiredLocked, "npcId", "neris");
            IList definitions = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TypeOf("Ending")));
            foreach (object entry in new[] { career, activeNpc, retiredUnlocked, retiredLocked }) definitions.Add(entry);
            IList records = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(TypeOf("ItemData")));
            records.Add(Activator.CreateInstance(TypeOf("ItemData"), new object[] { 6005, 1 }));
            records.Add(Activator.CreateInstance(TypeOf("ItemData"), new object[] { 6006, 0 }));
            IList visible = (IList)Static("EndingBook", "GetVisibleEndings", definitions, records);
            CollectionAssert.AreEqual(new[] { career, activeNpc, retiredUnlocked }, visible);
            Assert.That(definitions.Count, Is.EqualTo(4), "Collection filtering must not remove archived definitions.");
            Assert.That(records.Count, Is.EqualTo(2), "Historical unlock records must remain untouched.");
        }

        [Test]
        public void MapSelection_ReservesEachEventOnlyOnceIncludingFallback()
        {
            object character = New("Character");
            HashSet<string> reserved = new HashSet<string>(Events().Cast<object>().Select(e => (string)Get(e, "id")));
            object fallback = Static("ExplorationStoryCatalog", "SelectEvent", character, reserved);
            Assert.That(fallback, Is.Not.Null);
            reserved.Add((string)Get(fallback, "id"));
            Assert.That(Static("ExplorationStoryCatalog", "SelectEvent", character, reserved), Is.Null);
        }

        private static IList Npcs() => (IList)Get(Static("ExplorationStoryCatalog", "Load"), "npcs");
        private static IList Events() => (IList)Get(Static("ExplorationStoryCatalog", "Load"), "events");
        private static Type TypeOf(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object New(string name) => Activator.CreateInstance(TypeOf(name));
        private static object Get(object obj, string field) => obj.GetType().GetField(field).GetValue(obj);
        private static void Set(object obj, string field, object value) => obj.GetType().GetField(field).SetValue(obj, value);
        private static object Static(string type, string method, params object[] args) =>
            TypeOf(type).GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);
    }
}
