using System;
using System.IO;
using System.Collections.Generic;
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
        public sealed class SaveRow
        {
            public int value;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CorruptedOrMissingPrimary_RestoresPreviousBackup(bool deletePrimary)
        {
            JSONManager manager = new JSONManager(testDirectory);
            Assert.That(manager.SaveData("State", new SaveRow { value = 10 }), Is.True);
            Assert.That(manager.SaveData("State", new SaveRow { value = 20 }), Is.True);
            string path = Path.Combine(testDirectory, "State.json");
            if (deletePrimary) File.Delete(path);
            else File.WriteAllText(path, "{ broken json");
            LogAssert.Expect(LogType.Warning, "Recovered save data from backup: State");

            Assert.That(manager.LoadData<SaveRow>("State").value, Is.EqualTo(10));
            Assert.That(new JSONManager(testDirectory).LoadData<SaveRow>("State").value, Is.EqualTo(10));
            Assert.That(File.ReadAllText(path + ".backup"), Does.Contain("10"));
        }

        [Test]
        public void ValidJsonWithMissingList_IsRecoveredFromBackup()
        {
            JSONManager manager = new JSONManager(testDirectory);
            manager.SaveDataList("Rows", new List<SaveRow> { new SaveRow { value = 7 } });
            manager.SaveDataList("Rows", new List<SaveRow> { new SaveRow { value = 9 } });
            File.WriteAllText(Path.Combine(testDirectory, "Rows.json"), "{}");
            LogAssert.Expect(LogType.Warning, "Recovered save data from backup: Rows");
            Assert.That(manager.LoadDataList<SaveRow>("Rows")[0].value, Is.EqualTo(7));
        }

        [Test]
        public void TransactionInterruptedBetweenFiles_RestartCompletesBothWithoutAddingAgain()
        {
            FailingWriter writer = new FailingWriter { FailedFileName = "Character.json" };
            JSONManager manager = new JSONManager(testDirectory, writer);
            Assert.That(manager.SaveBatch(
                JsonSaveEntry.Data("Inventory", new SaveRow { value = 1 }),
                JsonSaveEntry.Data("Character", new SaveRow { value = 12 })), Is.True);
            Assert.That(File.Exists(Path.Combine(testDirectory, "__pending_transaction.json")), Is.True);
            Assert.That(manager.LoadData<SaveRow>("Character").value, Is.EqualTo(12));
            // An unrelated write cannot replace the unresolved transaction.
            Assert.That(manager.SaveData("Other", new SaveRow()), Is.False);

            JSONManager restarted = new JSONManager(testDirectory);
            Assert.That(restarted.LoadData<SaveRow>("Character").value, Is.EqualTo(12));
            Assert.That(restarted.LoadData<SaveRow>("Inventory").value, Is.EqualTo(1));
            Assert.That(restarted.RecoverPendingTransaction(), Is.True);
            Assert.That(restarted.LoadData<SaveRow>("Inventory").value, Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(testDirectory, "__pending_transaction.json")), Is.False);
        }

        [Test]
        public void JournalWriteFails_NoTargetFileIsWritten_AndRetrySucceeds()
        {
            FailingWriter writer = new FailingWriter { FailedFileName = "__pending_transaction.json" };
            JSONManager manager = new JSONManager(testDirectory, writer);
            JsonSaveEntry[] entries = { JsonSaveEntry.Data("Character", new SaveRow { value = 12 }),
                JsonSaveEntry.Data("Inventory", new SaveRow { value = 1 }) };
            Assert.That(manager.SaveBatch(entries), Is.False);
            Assert.That(File.Exists(Path.Combine(testDirectory, "Character.json")), Is.False);
            Assert.That(File.Exists(Path.Combine(testDirectory, "Inventory.json")), Is.False);
            writer.FailedFileName = null;
            Assert.That(manager.SaveBatch(entries), Is.True);
            Assert.That(manager.LoadData<SaveRow>("Inventory").value, Is.EqualTo(1));
        }

        private sealed class FailingWriter : IJsonFileWriter
        {
            public string FailedFileName;
            private readonly AtomicJsonFileWriter actual = new AtomicJsonFileWriter();
            public bool Write(string path, string json)
            {
                return Path.GetFileName(path) != FailedFileName && actual.Write(path, json);
            }
        }

        [Test]
        public void CorruptedJournal_BlocksWritesWithoutReplacingPlayerSave()
        {
            JSONManager manager = new JSONManager(testDirectory);
            Assert.That(manager.SaveData("State", new SaveRow { value = 42 }), Is.True);
            string path = Path.Combine(testDirectory, "State.json");
            string original = File.ReadAllText(path);
            File.WriteAllText(Path.Combine(testDirectory, "__pending_transaction.json"), "{ broken json");
            LogAssert.Expect(LogType.Error, new Regex("Pending transaction could not be recovered"));
            Assert.That(manager.SaveData("State", new SaveRow { value = 99 }), Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo(original));
            Assert.That(File.Exists(Path.Combine(testDirectory, "__pending_transaction.json")), Is.True);
        }

        [Test]
        public void JournalSnapshotChanged_ChecksumBlocksPartialRecovery()
        {
            JSONManager manager = new JSONManager(testDirectory, new FailingWriter { FailedFileName = "State.json" });
            Assert.That(manager.SaveBatch(JsonSaveEntry.Data("State", new SaveRow { value = 42 })), Is.True);
            string journal = Path.Combine(testDirectory, "__pending_transaction.json");
            File.WriteAllText(journal, File.ReadAllText(journal).Replace("42", "99"));
            Assert.Throws<InvalidDataException>(() => new JSONManager(testDirectory).RecoverPendingTransaction());
            Assert.That(File.Exists(Path.Combine(testDirectory, "State.json")), Is.False);
            Assert.That(File.Exists(journal), Is.True);
        }

        [Test]
        public void ListSaveAndTransactionSnapshot_UseTheSameJsonFormat()
        {
            JSONManager manager = new JSONManager(testDirectory);
            List<SaveRow> rows = new List<SaveRow> { new SaveRow { value = 7 } };
            JsonSaveEntry snapshot = JsonSaveEntry.List("BatchRows", rows);

            Assert.That(manager.SaveDataList("Rows", rows), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(testDirectory, "Rows.json")), Is.EqualTo(snapshot.json));
            Assert.That(manager.SaveBatch(snapshot), Is.True);
            Assert.That(manager.LoadDataList<SaveRow>("BatchRows")[0].value, Is.EqualTo(7));
        }

        [Test]
        public void SingleSaveAndTransaction_UseTheSameCanonicalFileName()
        {
            JSONManager manager = new JSONManager(testDirectory);
            string aliasedName = Path.Combine("ignored", "State.json.json");
            Assert.That(manager.SaveData(aliasedName, new SaveRow { value = 7 }), Is.True);
            Assert.That(manager.SaveBatch(JsonSaveEntry.Data("State.json", new SaveRow { value = 9 })), Is.True);

            Assert.That(manager.LoadData<SaveRow>(aliasedName).value, Is.EqualTo(9));
            Assert.That(Directory.GetFiles(testDirectory, "*.json"), Has.Length.EqualTo(1));
        }

        [Test]
        public void InvalidLaterJournalEntry_IsRejectedBeforeAnyTargetIsWritten()
        {
            JSONManager manager = new JSONManager(testDirectory, new FailingWriter { FailedFileName = "First.json" });
            Assert.That(manager.SaveBatch(
                JsonSaveEntry.Data("First", new SaveRow { value = 7 }),
                JsonSaveEntry.Data("Second", new SaveRow { value = 9 })), Is.True);

            string journalPath = Path.Combine(testDirectory, "__pending_transaction.json");
            TestTransaction transaction = JsonUtility.FromJson<TestTransaction>(File.ReadAllText(journalPath));
            transaction.entries[1].json = JsonUtility.ToJson(new SaveRow { value = 99 }, true);
            File.WriteAllText(journalPath, JsonUtility.ToJson(transaction, true));

            Assert.Throws<InvalidDataException>(() => new JSONManager(testDirectory).RecoverPendingTransaction());
            Assert.That(File.Exists(Path.Combine(testDirectory, "First.json")), Is.False);
            Assert.That(File.Exists(Path.Combine(testDirectory, "Second.json")), Is.False);
            Assert.That(File.Exists(journalPath), Is.True);
        }

        [TestCase("State:payload")]
        [TestCase("CON")]
        [TestCase("nul.json")]
        [TestCase("COM1")]
        [TestCase("bad?name")]
        [TestCase("trailing.")]
        [TestCase("bad\nname")]
        public void UnsafePortableFileName_IsRejectedBeforeWriting(string name)
        {
            JSONManager manager = new JSONManager(testDirectory);
            Assert.Throws<ArgumentException>(() => manager.SaveData(name, new SaveRow { value = 1 }));
            Assert.That(Directory.GetFiles(testDirectory), Is.Empty);
        }

        [Test]
        public void SingleSave_CannotOverwriteInternalPendingJournal()
        {
            JSONManager manager = new JSONManager(testDirectory,
                new FailingWriter { FailedFileName = "State.json" });
            Assert.That(manager.SaveBatch(JsonSaveEntry.Data("State", new SaveRow { value = 42 })), Is.True);
            string journal = Path.Combine(testDirectory, "__pending_transaction.json");
            string before = File.ReadAllText(journal);
            Assert.Throws<ArgumentException>(() => manager.SaveData("__pending_transaction.json", new SaveRow()));
            Assert.Throws<ArgumentException>(() => manager.LoadData<SaveRow>("__pending_transaction"));
            Assert.That(File.ReadAllText(journal), Is.EqualTo(before));
        }

        [Test]
        public void PendingSnapshot_ExistsAndLoadsThroughCaseAliasBeforeTargetCanBeWritten()
        {
            JSONManager manager = new JSONManager(testDirectory,
                new FailingWriter { FailedFileName = "State.json" });
            Assert.That(manager.SaveBatch(JsonSaveEntry.Data("State", new SaveRow { value = 42 })), Is.True);
            Assert.That(File.Exists(Path.Combine(testDirectory, "State.json")), Is.False);
            Assert.That(manager.CheckDataExists("state"), Is.True);
            Assert.That(manager.LoadData<SaveRow>("sTaTe").value, Is.EqualTo(42));
            Assert.That(File.Exists(Path.Combine(testDirectory, "state.json")), Is.False);
        }

        [Serializable]
        private sealed class TestTransaction
        {
            public List<JsonSaveEntry> entries;
        }

        [Serializable]
        private sealed class TestSaveRow
        {
            public int value;
        }
    }
}
