using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HabitLibrary.Tests.EditMode
{
    public sealed class JSONManagerCorruptionTests
    {
        private string testDirectory;

        [SetUp]
        public void SetUp()
        {
            testDirectory = Path.Combine(
                Path.GetTempPath(),
                "HabitLibraryTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(testDirectory))
            {
                Directory.Delete(testDirectory, true);
            }
        }

        [Test]
        public void CorruptedSave_IsBackedUpAndReplacedWithUsableEmptyData()
        {
            string savePath = Path.Combine(testDirectory, "BrokenSchedules.json");
            File.WriteAllText(savePath, "{ this is not valid json");
            JSONManager manager = new JSONManager(testDirectory);
            LogAssert.Expect(LogType.Error, new Regex("Save data was corrupted and has been reset"));

            var loaded = manager.LoadDataList<TestSaveRow>("BrokenSchedules");

            Assert.That(loaded, Is.Empty);
            Assert.That(File.Exists(savePath), Is.True);
            Assert.That(
                Directory.GetFiles(testDirectory, "BrokenSchedules.json.corrupt-*"),
                Has.Length.EqualTo(1));

            var loadedAgain = manager.LoadDataList<TestSaveRow>("BrokenSchedules");
            Assert.That(loadedAgain, Is.Empty);
        }

        [Serializable]
        private sealed class TestSaveRow
        {
            public int value;
        }
    }
}
