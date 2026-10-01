using HabitLibrary.Rewards;
using NUnit.Framework;

namespace HabitLibrary.Tests.EditMode
{
    public sealed class ScheduleRewardProcessorTests
    {
        [Test]
        public void SameRewardIdTwice_AppliesAndSavesOnlyOnce()
        {
            ScheduleRewardState state = NewState();
            FakeRewardStore store = new FakeRewardStore();
            ScheduleRewardProcessor processor = new ScheduleRewardProcessor(store);
            ScheduleRewardRequest request = NewRequest(1001);

            ScheduleRewardResult first = processor.Process(state, request);
            ScheduleRewardResult second = processor.Process(state, request);

            Assert.That(first.succeeded, Is.True);
            Assert.That(first.alreadyProcessed, Is.False);
            Assert.That(second.succeeded, Is.True);
            Assert.That(second.alreadyProcessed, Is.True);
            Assert.That(state.discipline, Is.EqualTo(12));
            Assert.That(state.gold, Is.EqualTo(5));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(1));
            Assert.That(state.processedIds, Is.EquivalentTo(new[] { 1001L }));
            Assert.That(state.receipts, Has.Count.EqualTo(1));
            Assert.That(store.SaveCalls, Is.EqualTo(1));
        }

        [Test]
        public void SaveFails_RollsBackEveryRuleChange_AndRetryAppliesOnce()
        {
            ScheduleRewardState state = NewState();
            FakeRewardStore store = new FakeRewardStore { FailuresRemaining = 1 };
            ScheduleRewardProcessor processor = new ScheduleRewardProcessor(store);
            ScheduleRewardRequest request = NewRequest(1002);

            ScheduleRewardResult failed = processor.Process(state, request);

            Assert.That(failed.succeeded, Is.False);
            Assert.That(state.discipline, Is.EqualTo(10));
            Assert.That(state.gold, Is.Zero);
            Assert.That(state.totalCompletedTodos, Is.Zero);
            Assert.That(state.statGrowth, Is.Empty);
            Assert.That(state.todoGrowth, Is.Empty);
            Assert.That(state.statStreaks, Is.Empty);
            Assert.That(state.processedIds, Is.Empty);
            Assert.That(state.receipts, Is.Empty);
            Assert.That(store.RestoreCalls, Is.EqualTo(1));

            ScheduleRewardResult retried = processor.Process(state, request);

            Assert.That(retried.succeeded, Is.True);
            Assert.That(retried.alreadyProcessed, Is.False);
            Assert.That(state.discipline, Is.EqualTo(12));
            Assert.That(state.gold, Is.EqualTo(5));
            Assert.That(state.totalCompletedTodos, Is.EqualTo(1));
            Assert.That(state.processedIds, Is.EquivalentTo(new[] { 1002L }));
            Assert.That(state.todoGrowth[0].amount, Is.EqualTo(2));
            Assert.That(store.SaveCalls, Is.EqualTo(2));
        }

        [Test]
        public void RestartAfterSuccessfulSave_ReplayedRewardIdDoesNotDuplicateReward()
        {
            ScheduleRewardState firstSessionState = NewState();
            FakeRewardStore firstSessionStore = new FakeRewardStore();
            ScheduleRewardRequest request = NewRequest(1003);

            ScheduleRewardResult first = new ScheduleRewardProcessor(firstSessionStore)
                .Process(firstSessionState, request);
            Assert.That(first.succeeded, Is.True);
            Assert.That(firstSessionStore.PersistedState, Is.Not.Null);

            ScheduleRewardState restartedState = firstSessionStore.PersistedState.DeepCopy();
            FakeRewardStore restartedStore = new FakeRewardStore();
            ScheduleRewardResult replayed = new ScheduleRewardProcessor(restartedStore)
                .Process(restartedState, request);

            Assert.That(replayed.succeeded, Is.True);
            Assert.That(replayed.alreadyProcessed, Is.True);
            Assert.That(restartedState.discipline, Is.EqualTo(12));
            Assert.That(restartedState.gold, Is.EqualTo(5));
            Assert.That(restartedState.totalCompletedTodos, Is.EqualTo(1));
            Assert.That(restartedState.receipts, Has.Count.EqualTo(1));
            Assert.That(restartedStore.SaveCalls, Is.Zero);
        }

        private static ScheduleRewardState NewState()
        {
            return new ScheduleRewardState { discipline = 10 };
        }

        private static ScheduleRewardRequest NewRequest(long scheduleId)
        {
            return new ScheduleRewardRequest
            {
                scheduleId = scheduleId,
                statName = "discipline",
                amount = 2,
                completionGold = 5,
                growthDayKey = "20260920"
            };
        }

        private sealed class FakeRewardStore : IScheduleRewardStore
        {
            public int FailuresRemaining { get; set; }
            public int SaveCalls { get; private set; }
            public int RestoreCalls { get; private set; }
            public ScheduleRewardState PersistedState { get; private set; }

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
