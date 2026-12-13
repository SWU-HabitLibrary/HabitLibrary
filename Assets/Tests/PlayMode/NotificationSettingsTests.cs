using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class NotificationSettingsTests
    {
        private GameObject host;
        private object service;
        private JSONManager storage;
        private FailingWriter writer;
        private string directory;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), "HabitLibraryNotificationTests", Guid.NewGuid().ToString("N"));
            writer = new FailingWriter();
            storage = new JSONManager(directory, writer);
            host = new GameObject("Notification settings tests");
            host.SetActive(false);
            service = host.AddComponent(Type.GetType("NotificationService, Assembly-CSharp", true));
            Call("Initialize", storage);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Test]
        public void SettingsSaveFailure_KeepsPreviousEnabledStateAndTime_RetryPersists()
        {
            Assert.That(Call("SetPreferences", true, 21, 15), Is.True);
            writer.Fail = true;
            Assert.That(Call("SetPreferences", false, 9, 30), Is.False);
            object preferences = service.GetType().GetProperty("Preferences").GetValue(service);
            Assert.That(Get(preferences, "enabled"), Is.True);
            Assert.That(Get(preferences, "hour"), Is.EqualTo(21));
            Assert.That(Get(preferences, "minute"), Is.EqualTo(15));
            StringAssert.Contains("저장하지 못", (string)service.GetType().GetProperty("LastStatus").GetValue(service));
            writer.Fail = false;
            Assert.That(Call("SetPreferences", false, 9, 30), Is.True);
            object saved = typeof(JSONManager).GetMethod("LoadData")
                .MakeGenericMethod(preferences.GetType()).Invoke(storage, new object[] { "NotificationPreferences" });
            Assert.That(Get(saved, "enabled"), Is.False);
            Assert.That(Get(saved, "hour"), Is.EqualTo(9));
            Assert.That(Get(saved, "minute"), Is.EqualTo(30));
        }

        [Test]
        public void InvalidTime_IsClampedBeforePersisting()
        {
            Assert.That(Call("SetPreferences", true, 99, -1), Is.True);
            object preferences = service.GetType().GetProperty("Preferences").GetValue(service);
            Assert.That(Get(preferences, "hour"), Is.EqualTo(23));
            Assert.That(Get(preferences, "minute"), Is.Zero);
        }

        private object Call(string name, params object[] args) => service.GetType().GetMethod(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Invoke(service, args);
        private static object Get(object target, string name) => target.GetType().GetField(name).GetValue(target);
        private sealed class FailingWriter : IJsonFileWriter
        {
            public bool Fail;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json) => !Fail && actual.Write(path, json);
        }
    }
}
