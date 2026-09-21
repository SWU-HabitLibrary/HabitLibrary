using System.Collections;
using HabitLibrary.Rewards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HabitLibrary.Tests.PlayMode
{
    public sealed class ScheduleRewardLifecycleTests
    {
        [UnityTest]
        public IEnumerator DestroyingUiHostAndRecreatingSession_DoesNotApplyPersistedRewardTwice()
        {
            SnapshotStore firstStore = new SnapshotStore();
            ScheduleRewardRequest request = new ScheduleRewardRequest
            {
                scheduleId = 2001,
                statName = "magic",
                amount = 3,
                completionGold = 5,
                growthDayKey = "20260920"
            };
            GameObject uiHost = new GameObject("Reward test UI host");

            ScheduleRewardResult first = new ScheduleRewardProcessor(firstStore)
                .Process(new ScheduleRewardState(), request);
            Object.Destroy(uiHost);
            yield return null;

            ScheduleRewardState restartedState = firstStore.Persisted.DeepCopy();
            SnapshotStore restartedStore = new SnapshotStore();
            ScheduleRewardResult replayed = new ScheduleRewardProcessor(restartedStore)
                .Process(restartedState, request);

            Assert.That(first.succeeded, Is.True);
            Assert.That(uiHost == null, Is.True);
            Assert.That(replayed.alreadyProcessed, Is.True);
            Assert.That(restartedState.magic, Is.EqualTo(3));
            Assert.That(restartedState.gold, Is.EqualTo(5));
            Assert.That(restartedStore.SaveCalls, Is.Zero);
        }

        private sealed class SnapshotStore : IScheduleRewardStore
        {
            public int SaveCalls { get; private set; }
            public ScheduleRewardState Persisted { get; private set; }

            public bool Save(ScheduleRewardState state)
            {
                SaveCalls++;
                Persisted = state.DeepCopy();
                return true;
            }

            public void Restore(ScheduleRewardState state)
            {
            }
        }
    }
}
