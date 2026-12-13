using System;
using System.Collections.Generic;
using System.Linq;
using HabitLibrary.Rewards;
using NUnit.Framework;

namespace HabitLibrary.Tests.EditMode
{
    public sealed class DailyRewardProcessorTests
    {
        [Test]
        public void SameDayRequestedTwice_PreservesOriginalReceiptAndSavesOnlyOnce()
        {
            ScheduleRewardState state = new ScheduleRewardState { hp = 10 };
            FakeStore store = new FakeStore();
            DailyRewardProcessor processor = new DailyRewardProcessor(store);
            DailyRewardResult first = processor.Process(state, Request("20261001", new[] { 11L }, "hp"));
            DailyRewardResult repeated = processor.Process(state,
                Request("20261001", new[] { 11L, 12L }, "hp", "magic"));

            Assert.That(first.succeeded, Is.True);
            Assert.That(first.alreadyProcessed, Is.False);
            Assert.That(repeated.succeeded, Is.True);
            Assert.That(repeated.alreadyProcessed, Is.True);
            Assert.That(state.hp, Is.EqualTo(11));
            Assert.That(state.magic, Is.Zero);
            Assert.That(state.gold, Is.EqualTo(5));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(1));
            Assert.That(repeated.receipt.completedTodoIds, Is.EqualTo(new[] { 11L }));
            Assert.That(state.dailyReceipts, Has.Count.EqualTo(1));
            Assert.That(store.SaveCalls, Is.EqualTo(1));
        }

        [Test]
        public void ManyTodosAndRepeatedCategory_RewardEachCategoryOnlyOncePerDay()
        {
            ScheduleRewardState state = new ScheduleRewardState();
            FakeStore store = new FakeStore();
            DailyRewardRequest request = Request("20261001", new[] { 11L, 12L, 13L, 13L },
                "hp", "hp", "hp", "gold", string.Empty);

            DailyRewardResult result = new DailyRewardProcessor(store).Process(state, request);

            Assert.That(result.succeeded, Is.True);
            Assert.That(state.hp, Is.EqualTo(1));
            Assert.That(state.gold, Is.EqualTo(5));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(3));
            Assert.That(state.processedIds, Is.EquivalentTo(new[] { 11L, 12L, 13L }));
            Assert.That(result.receipt.growth, Has.Count.EqualTo(1));
            Assert.That(result.receipt.growth[0].statName, Is.EqualTo("hp"));
            Assert.That(state.todoGrowth.Single().amount, Is.EqualTo(1));
            Assert.That(state.statGrowth.Single().amount, Is.EqualTo(1));
        }

        [Test]
        public void OneCompletedTodoMayRaiseSeveralStats_EachStatsCategoryPaysOnce()
        {
            ScheduleRewardState state = new ScheduleRewardState();
            DailyRewardResult result = new DailyRewardProcessor(new FakeStore()).Process(state,
                Request("20261001", new[] { 11L }, "hp", "swordsmanship", "survival", "hp"));

            Assert.That(result.succeeded, Is.True);
            Assert.That(state.hp, Is.EqualTo(1));
            Assert.That(state.swordsmanship, Is.EqualTo(1));
            Assert.That(state.survival, Is.EqualTo(1));
            Assert.That(state.gold, Is.EqualTo(5));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(1));
            Assert.That(result.receipt.growth.Select(growth => growth.statName),
                Is.EquivalentTo(new[] { "hp", "swordsmanship", "survival" }));
            Assert.That(state.todoGrowth, Has.Count.EqualTo(3));
        }

        [Test]
        public void FailedSave_RestoresStatsStreaksReceiptsAndCounts_RetryPaysOnce()
        {
            ScheduleRewardState state = new ScheduleRewardState
            {
                hp = 10,
                gold = 20,
                totalCompletedTodos = 2,
                processedIds = new List<long> { 1, 2 },
                statGrowth = new List<RewardStatGrowth> { new RewardStatGrowth { statName = "hp", amount = 4 } },
                todoGrowth = new List<RewardStatGrowth> { new RewardStatGrowth { statName = "hp", amount = 4 } },
                statStreaks = new List<RewardStreak>
                {
                    new RewardStreak { statName = "hp", lastGrowthDayKey = "20260930", consecutiveDays = 3,
                        lastBonusAmount = 1, bonusScheduleId = -new DateTime(2026, 9, 30).Ticks }
                }
            };
            FakeStore store = new FakeStore { FailuresRemaining = 1 };
            DailyRewardProcessor processor = new DailyRewardProcessor(store);
            DailyRewardRequest request = Request("20261001", new[] { 11L }, "hp");

            Assert.That(processor.Process(state, request).succeeded, Is.False);

            Assert.That(state.hp, Is.EqualTo(10));
            Assert.That(state.gold, Is.EqualTo(20));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(2));
            Assert.That(state.processedIds, Is.EqualTo(new[] { 1L, 2L }));
            Assert.That(state.statGrowth.Single().amount, Is.EqualTo(4));
            Assert.That(state.todoGrowth.Single().amount, Is.EqualTo(4));
            Assert.That(state.statStreaks.Single().lastGrowthDayKey, Is.EqualTo("20260930"));
            Assert.That(state.statStreaks.Single().consecutiveDays, Is.EqualTo(3));
            Assert.That(state.statStreaks.Single().lastBonusAmount, Is.EqualTo(1));
            Assert.That(state.dailyReceipts, Is.Empty);
            Assert.That(store.RestoreCalls, Is.EqualTo(1));

            DailyRewardResult retry = processor.Process(state, request);
            Assert.That(retry.succeeded, Is.True);
            Assert.That(retry.receipt.growth.Single().streakBonus, Is.EqualTo(2));
            Assert.That(state.hp, Is.EqualTo(13));
            Assert.That(state.gold, Is.EqualTo(25));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(3));
            Assert.That(state.todoGrowth.Single().amount, Is.EqualTo(7));
            Assert.That(state.statStreaks.Single().consecutiveDays, Is.EqualTo(4));
            Assert.That(state.dailyReceipts, Has.Count.EqualTo(1));
            Assert.That(store.SaveCalls, Is.EqualTo(2));
        }

        [Test]
        public void ReloadSavedReceipt_ReplayingDayDoesNotRepeatGrowthOrGold()
        {
            FakeStore firstStore = new FakeStore();
            DailyRewardRequest request = Request("20261001", new[] { 11L, 12L }, "intelligence", "magic");
            DailyRewardResult first = new DailyRewardProcessor(firstStore)
                .Process(new ScheduleRewardState(), request);
            // The result is a caller-owned copy, not the durable receipt.
            first.receipt.growth[0].amount = 999;
            first.receipt.completedTodoIds.Clear();
            ScheduleRewardState restarted = firstStore.PersistedState.DeepCopy();
            FakeStore restartedStore = new FakeStore();

            DailyRewardResult replay = new DailyRewardProcessor(restartedStore).Process(restarted, request);

            Assert.That(replay.succeeded, Is.True);
            Assert.That(replay.alreadyProcessed, Is.True);
            Assert.That(restarted.intelligence, Is.EqualTo(1));
            Assert.That(restarted.magic, Is.EqualTo(1));
            Assert.That(restarted.gold, Is.EqualTo(5));
            Assert.That(restarted.totalCompletedTodos, Is.EqualTo(2));
            Assert.That(replay.receipt.completedTodoIds, Has.Count.EqualTo(2));
            Assert.That(replay.receipt.growth[0].amount, Is.EqualTo(1));
            Assert.That(restartedStore.SaveCalls, Is.Zero);
        }

        [TestCase(2, 1)]
        [TestCase(4, 2)]
        [TestCase(7, 3)]
        public void ConsecutiveCategoryDays_AddExpectedBonusOnce(int days, int expectedBonus)
        {
            DailyRewardProcessor processor = new DailyRewardProcessor(new FakeStore());
            ScheduleRewardState state = new ScheduleRewardState();
            DailyRewardResult result = null;
            for (int i = 0; i < days; i++)
            {
                string day = new DateTime(2026, 10, 1).AddDays(i).ToString("yyyyMMdd");
                result = processor.Process(state, Request(day, new[] { 100L + i }, "hp", "hp"));
            }

            Assert.That(result.succeeded, Is.True);
            Assert.That(result.receipt.growth.Single().streakDays, Is.EqualTo(days));
            Assert.That(result.receipt.growth.Single().streakBonus, Is.EqualTo(expectedBonus));
            Assert.That(result.receipt.growth.Single().amount, Is.EqualTo(1 + expectedBonus));
            Assert.That(state.statStreaks.Single().consecutiveDays, Is.EqualTo(days));
            Assert.That(state.dailyReceipts, Has.Count.EqualTo(days));
        }

        [Test]
        public void ReturningAfterRest_PreservesEarnedStatsAndRestartsBonusStreak()
        {
            DailyRewardProcessor processor = new DailyRewardProcessor(new FakeStore());
            ScheduleRewardState state = new ScheduleRewardState { hp = 10 };
            processor.Process(state, Request("20261001", new[] { 11L }, "hp"));
            processor.Process(state, Request("20261002", new[] { 12L }, "hp"));
            Assert.That(state.hp, Is.EqualTo(13));

            DailyRewardResult returnDay = processor.Process(state, Request("20261008", new[] { 13L }, "hp"));

            Assert.That(returnDay.succeeded, Is.True);
            Assert.That(state.hp, Is.EqualTo(14));
            Assert.That(state.GetGrowth("hp"), Is.EqualTo(4));
            Assert.That(state.gold, Is.EqualTo(15));
            Assert.That(returnDay.receipt.growth.Single().streakDays, Is.EqualTo(1));
            Assert.That(returnDay.receipt.growth.Single().streakBonus, Is.Zero);
            Assert.That(state.dailyReceipts, Has.Count.EqualTo(3));
        }

        [Test]
        public void DayWithoutCompletedTodo_DoesNotRewardOrCreateActivityReceipt()
        {
            ScheduleRewardState state = new ScheduleRewardState { hp = 10 };
            FakeStore store = new FakeStore();

            DailyRewardResult result = new DailyRewardProcessor(store).Process(state,
                Request("20261001", new long[0], "hp"));

            Assert.That(result.succeeded, Is.False);
            Assert.That(state.hp, Is.EqualTo(10));
            Assert.That(state.gold, Is.Zero);
            Assert.That(state.totalCompletedTodos, Is.Zero);
            Assert.That(state.dailyReceipts, Is.Empty);
            Assert.That(store.SaveCalls, Is.Zero);
        }

        private static DailyRewardRequest Request(string day, long[] ids, params string[] stats)
        {
            return new DailyRewardRequest
            {
                dayKey = day,
                completedTodoIds = new List<long>(ids),
                statNames = new List<string>(stats)
            };
        }

        [Test]
        public void UnknownStatKey_DoesNotSilentlyIncreaseDisciplineOrWriteInvalidGrowth()
        {
            ScheduleRewardState state = new ScheduleRewardState();
            DailyRewardResult result = new DailyRewardProcessor(new FakeStore()).Process(state,
                Request("20261001", new[] { 11L }, "unknown", "concentration", "hp"));
            Assert.That(result.succeeded, Is.True);
            Assert.That(state.hp, Is.EqualTo(1));
            Assert.That(state.discipline, Is.Zero);
            Assert.That(result.receipt.growth, Has.Count.EqualTo(1));
            Assert.That(result.receipt.growth[0].statName, Is.EqualTo("hp"));
        }

        private sealed class FakeStore : IScheduleRewardStore
        {
            public int FailuresRemaining;
            public int SaveCalls;
            public int RestoreCalls;
            public ScheduleRewardState PersistedState;
            public bool Save(ScheduleRewardState state)
            {
                SaveCalls++;
                if (FailuresRemaining > 0)
                {
                    FailuresRemaining--;
                    return false;
                }
                PersistedState = state.DeepCopy();
                return true;
            }
            public void Restore(ScheduleRewardState state)
            {
                RestoreCalls++;
            }
        }
    }
}
