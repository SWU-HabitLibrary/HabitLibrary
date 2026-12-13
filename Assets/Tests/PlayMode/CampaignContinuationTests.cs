using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class CampaignContinuationTests
    {
        private GameObject host;
        private object manager;
        private object character;
        private Type characterType;
        private Type managerType;
        private JSONManager storage;
        private FailingWriter writer;
        private string directory;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryCampaignTests", Guid.NewGuid().ToString("N"));
            writer = new FailingWriter();
            storage = new JSONManager(directory, writer);
            characterType = Type.GetType("Character, Assembly-CSharp", true);
            managerType = Type.GetType("GameManager, Assembly-CSharp", true);
            character = Activator.CreateInstance(characterType);
            Set(character, "id", 1);
            Set(character, "name", "우리");
            host = new GameObject("Campaign continuation tests");
            host.SetActive(false);
            manager = host.AddComponent(managerType);
            managerType.GetProperty("Instance").SetValue(null, manager);
            Set(manager, "jsonManager", storage);
            Set(manager, "curCharacter", character);
            IList characters = NewList(characterType);
            characters.Add(character);
            managerType.GetProperty("CharacterDatas").SetValue(manager, characters);
            Type itemType = Type.GetType("ItemData, Assembly-CSharp", true);
            managerType.GetProperty("CombatItemDatas").SetValue(manager, NewList(itemType));
            managerType.GetProperty("EndingDatas").SetValue(manager, NewList(itemType));
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            managerType.GetProperty("Instance").SetValue(null, null);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void ContinueBeforeEnding_DoesNotSkipGrowthCampaign()
        {
            Assert.That(Call(manager, "TryContinueWithCurrentCharacter"), Is.False);
            Assert.That(Get(character, "lifeMode").ToString(), Is.EqualTo("Growing"));
            Assert.That(Get(character, "endingLetterRead"), Is.False);
        }

        [Test]
        public void ContinueSaveFailure_RollsBackAndRetryPersistsCompanionChoice()
        {
            Set(character, "endingAchieved", true);
            Set(character, "careerEndingId", 5011);
            writer.FailedName = "Character.json";
            Assert.That(Call(manager, "TryContinueWithCurrentCharacter"), Is.False);
            Assert.That(Get(character, "lifeMode").ToString(), Is.EqualTo("Growing"));
            Assert.That(Get(character, "endingLetterRead"), Is.False);

            writer.FailedName = null;
            Assert.That(Call(manager, "TryContinueWithCurrentCharacter"), Is.True);
            IList reloaded = LoadList(storage, characterType, "Character");
            Assert.That(Get(reloaded[0], "lifeMode").ToString(), Is.EqualTo("Companion"));
            Assert.That(Get(reloaded[0], "endingLetterRead"), Is.True);
            Assert.That(Get(reloaded[0], "careerEndingId"), Is.EqualTo(5011));
        }

        [Test]
        public void NewCharacterSaveFailure_KeepsOriginalCharacterAndSharedSchedules()
        {
            WriteSharedSchedules();
            string todos = File.ReadAllText(Path.Combine(directory, "Schedule.json"));
            string history = File.ReadAllText(Path.Combine(directory, "ScheduleLog.json"));
            writer.FailedName = "__pending_transaction.json";

            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 12), Is.False);

            Assert.That(Get(manager, "curCharacter"), Is.SameAs(character));
            Assert.That(((IList)managerType.GetProperty("CharacterDatas").GetValue(manager)).Count, Is.EqualTo(1));
            Assert.That(File.ReadAllText(Path.Combine(directory, "Schedule.json")), Is.EqualTo(todos));
            Assert.That(File.ReadAllText(Path.Combine(directory, "ScheduleLog.json")), Is.EqualTo(history));
        }

        [Test]
        public void NewCharacter_PreservesPastEndingAndGlobalTodoHistory()
        {
            Set(character, "endingAchieved", true);
            Set(character, "careerEndingId", 5011);
            WriteSharedSchedules();
            Assert.That(Call(manager, "TryCreateCharacter", "다음", "소년", 12), Is.True);

            object next = Get(manager, "curCharacter");
            Assert.That(Get(next, "id"), Is.EqualTo(2));
            Assert.That(Get(next, "name"), Is.EqualTo("다음"));
            Assert.That(Get(next, "lifeMode").ToString(), Is.EqualTo("Growing"));
            Assert.That(Get(next, "growthDays"), Is.Zero);
            IList characters = LoadList(storage, characterType, "Character");
            Assert.That(characters.Count, Is.EqualTo(2));
            Assert.That(Get(characters[0], "careerEndingId"), Is.EqualTo(5011));
            Assert.That(LoadList(storage, RuntimeType("Schedule"), "Schedule").Count, Is.EqualTo(1));
            Assert.That(LoadList(storage, RuntimeType("Schedule"), "ScheduleLog").Count, Is.EqualTo(1));
        }

        [TestCase("Growing")]
        [TestCase("Companion")]
        public void TitleStart_EndedCharacterDoesNotForceNewCharacterPanel(string mode)
        {
            Set(character, "endingAchieved", true);
            Set(character, "lifeMode", Enum.Parse(RuntimeType("CharacterLifeMode"), mode));
            object creation = host.AddComponent(RuntimeType("CharacterManager"));
            GameObject panel = new GameObject("Create character test panel");
            panel.transform.SetParent(host.transform);
            panel.SetActive(false);
            Set(creation, "Panel_CreateCharacter", panel);

            Call(creation, "StartButton");

            Assert.That(panel.activeSelf, Is.False);
            Assert.That(Get(manager, "curCharacter"), Is.SameAs(character));
        }

        [Test]
        public void FutureLetter_UsesSavedCareerAndAdultFutureMarriageWithoutMutatingCharacter()
        {
            Set(character, "age", 10);
            Set(character, "careerEndingId", 5011);
            Set(character, "romanceEndingId", 6011);
            IList endings = NewList(RuntimeType("Ending"));
            object career = New("Ending");
            Set(career, "id", 5011);
            Set(career, "name", "숲의 기사");
            Set(career, "description", "숲을 지키며 살고 있어.");
            endings.Add(career);
            object marriage = New("Ending");
            Set(marriage, "id", 6011);
            Set(marriage, "name", "함께 걷는 길");
            Set(marriage, "description", "소중한 사람과 행복한 일상을 보내고 있어.");
            endings.Add(marriage);
            string before = JsonUtility.ToJson(character);

            string letter = (string)RuntimeType("EndingLetter").GetMethod("Build")
                .Invoke(null, new object[] { character, endings });

            StringAssert.Contains("숲의 기사", letter);
            StringAssert.Contains("서른 번의 활동일", letter);
            StringAssert.Contains("어른이 된 뒤", letter);
            StringAssert.Contains("행복한 일상", letter);
            Assert.That(JsonUtility.ToJson(character), Is.EqualTo(before));
        }

        [Test]
        public void EndingView_ShowsScrollableLetterAndWiresBothChoices()
        {
            GameObject canvas = new GameObject("Ending test canvas", typeof(RectTransform), typeof(Canvas));
            canvas.transform.SetParent(host.transform);
            int continued = 0;
            int created = 0;
            object view = RuntimeType("EndingContinuationView").GetMethod("Create")
                .Invoke(null, new object[] { canvas.transform, null });
            Call(view, "Show", "첫 직업", "미래 편지 내용", (Action)(() => continued++), (Action)(() => created++));
            Transform root = ((Component)view).transform;

            Assert.That(root.Find("LetterScroll").GetComponent<ScrollRect>().horizontal, Is.False);
            Assert.That(root.Find("LetterScroll/Viewport/Letter").GetComponent<Text>().text, Is.EqualTo("미래 편지 내용"));
            root.Find("ContinueCurrent").GetComponent<Button>().onClick.Invoke();
            root.Find("NewCharacter").GetComponent<Button>().onClick.Invoke();

            Assert.That(continued, Is.EqualTo(1));
            Assert.That(created, Is.EqualTo(1));
        }

        private void WriteSharedSchedules()
        {
            Type type = RuntimeType("Schedule");
            IList todos = NewList(type);
            object todo = New("Schedule");
            Set(todo, "id", 77L);
            Set(todo, "date", DateTime.Now.ToString("yyyyMMdd"));
            Set(todo, "content", "공유된 할 일");
            todos.Add(todo);
            SaveList(type, "Schedule", todos);
            IList history = NewList(type);
            object old = New("Schedule");
            Set(old, "id", 70L);
            Set(old, "date", DateTime.Now.AddDays(-1).ToString("yyyyMMdd"));
            Set(old, "content", "지난 기록");
            history.Add(old);
            SaveList(type, "ScheduleLog", history);
        }

        private void SaveList(Type type, string name, IList list)
        {
            Assert.That(typeof(JSONManager).GetMethod("SaveDataList").MakeGenericMethod(type)
                .Invoke(storage, new object[] { name, list }), Is.True);
        }

        private static Type RuntimeType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
        private static object New(string name) => Activator.CreateInstance(RuntimeType(name));
        private static IList NewList(Type type) => (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(type));
        private static IList LoadList(JSONManager storage, Type type, string name) => (IList)typeof(JSONManager).GetMethod("LoadDataList").MakeGenericMethod(type).Invoke(storage, new object[] { name });
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name).SetValue(target, value);
        private static object Call(object target, string name, params object[] args)
        {
            foreach (MethodInfo method in target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (method.Name == name && method.GetParameters().Length == args.Length) return method.Invoke(target, args);
            throw new MissingMethodException(target.GetType().Name, name);
        }

        private sealed class FailingWriter : IJsonFileWriter
        {
            public string FailedName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json) => Path.GetFileName(path) != FailedName && actual.Write(path, json);
        }
    }
}
