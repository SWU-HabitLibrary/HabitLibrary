using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.EditMode
{
    // Reflection keeps the scene scripts in Assembly-CSharp and avoids a broad
    // assembly migration solely to exercise this small catalog/classifier change.
    public sealed class CharacterStatClassificationTests
    {
        private GameObject host;
        private object classifier;
        private Type classifierType;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("Stat classification tests");
            host.SetActive(false);
            classifierType = Type.GetType("NLPManager, Assembly-CSharp", true);
            classifier = host.AddComponent(classifierType);
            classifierType.GetMethod("LoadKeywords", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(classifier, null);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
        }

        [TestCase("스쿼트", "hp")]
        [TestCase("독서", "intelligence")]
        [TestCase("명상", "mp")]
        [TestCase("드로잉", "creativity")]
        [TestCase("네트워킹", "social")]
        [TestCase("루틴", "discipline")]
        [TestCase("경청", "empathy")]
        [TestCase("숙면", "mana")]
        [TestCase("검술", "swordsmanship")]
        [TestCase("마법", "magic")]
        [TestCase("기도", "divinity")]
        [TestCase("연금술", "alchemy")]
        [TestCase("생존술", "survival")]
        public void RealKeywordData_PreservesAllStatMappings(string text, string expectedStat)
        {
            Assert.That(Classify(text).Item1, Is.EqualTo(expectedStat));
        }

        [Test]
        public void AmbiguousKeywords_AreUnclassified_AndDuplicateKeywordsDoNotAddWeight()
        {
            var keywords = (IDictionary<string, List<string>>)classifierType
                .GetField("keywordsByStat", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(classifier);
            keywords.Clear();
            keywords.Add("hp", new List<string> { "foo", "foo", "", " " });
            keywords.Add("mp", new List<string> { "bar" });

            Tuple<string, float> ambiguous = Classify("FOO bar");
            Assert.That(ambiguous.Item1, Is.EqualTo("unclassified"));
            Assert.That(ambiguous.Item2, Is.EqualTo(1.03f).Within(0.0001f));
            Assert.That(Classify("FOO").Item1, Is.EqualTo("hp"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("zzzz_unknown_text")]
        public void MissingKeywordMatch_RemainsUnclassified(string text)
        {
            Assert.That(Classify(text).Item1, Is.EqualTo("unclassified"));
            Assert.That(Classify(text).Item2, Is.Zero);
        }

        [Test]
        public void CatalogAccess_PreservesSerializedFieldsAndCurrencyFallbacks()
        {
            Type characterType = Type.GetType("Character, Assembly-CSharp", true);
            Type catalogType = Type.GetType("CharacterStatCatalog, Assembly-CSharp", true);
            object character = Activator.CreateInstance(characterType);
            IEnumerable definitions = (IEnumerable)catalogType.GetProperty("GrowthStats").GetValue(null);
            var names = new HashSet<string>();
            foreach (object definition in definitions)
            {
                Type definitionType = definition.GetType();
                string name = (string)definitionType.GetProperty("Name").GetValue(definition);
                Assert.That(names.Add(name), Is.True, "Every growth stat must have a unique field name.");
                Assert.That(characterType.GetField(name).GetValue(character), Is.EqualTo(10));
                int value = 100 + names.Count;
                definitionType.GetMethod("SetValue").Invoke(definition, new[] { character, (object)value });
                Assert.That(characterType.GetField(name).GetValue(character), Is.EqualTo(value));
                Assert.That(characterType.GetMethod("GetStatValue").Invoke(character, new object[] { name }), Is.EqualTo(value));
            }
            Assert.That(names.Count, Is.EqualTo(13));
            Assert.That(characterType.GetField("gold").GetValue(character), Is.EqualTo(1000));
            foreach (string unknown in new[] { "gold", "unknown", null })
            {
                Assert.That(characterType.GetMethod("GetStatValue").Invoke(character, new object[] { unknown }), Is.Zero);
                Assert.That(catalogType.GetMethod("GetDisplayName").Invoke(null, new object[] { unknown }), Is.EqualTo("성실성"));
            }
            Assert.That(catalogType.GetMethod("ResolveRewardStatName").Invoke(null, new object[] { "gold" }), Is.EqualTo("gold"));
            Assert.That(catalogType.GetMethod("ResolveRewardStatName").Invoke(null, new object[] { "unknown" }), Is.EqualTo("discipline"));
        }

        private Tuple<string, float> Classify(string text)
        {
            return (Tuple<string, float>)classifierType.GetMethod("ClassifyText")
                .Invoke(classifier, new object[] { text });
        }
    }
}
