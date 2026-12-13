using System;
using System.Globalization;
using NUnit.Framework;

namespace HabitLibrary.Tests.EditMode
{
    public sealed class GameDayTests
    {
        private static readonly Type DayType = Type.GetType("GameDay, Assembly-CSharp", true);

        [TestCase("2026-10-02 05:59:59", "20261001", "2026-10-02 06:00:00")]
        [TestCase("2026-10-02 06:00:00", "20261002", "2026-10-03 06:00:00")]
        [TestCase("2026-10-02 23:59:59", "20261002", "2026-10-03 06:00:00")]
        [TestCase("2027-01-01 00:00:00", "20261231", "2027-01-01 06:00:00")]
        public void SharedDayBoundary_PreservesTodoAndEnergyDates(string now, string key, string boundary)
        {
            DateTime localNow = DateTime.SpecifyKind(DateTime.ParseExact(now, "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture), DateTimeKind.Local);
            DateTime expectedBoundary = DateTime.SpecifyKind(DateTime.ParseExact(boundary,
                "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), DateTimeKind.Local);
            Assert.That(DayType.GetMethod("GetKey").Invoke(null, new object[] { localNow }), Is.EqualTo(key));
            Assert.That(DayType.GetMethod("GetNextBoundaryUtc").Invoke(null, new object[] { localNow }),
                Is.EqualTo(expectedBoundary.ToUniversalTime()));
        }

        [Test]
        public void Keys_ParseOnlyActualCalendarDates()
        {
            object[] args = { "20261002", null };
            Assert.That(DayType.GetMethod("TryParseKey").Invoke(null, args), Is.True);
            Assert.That(args[1], Is.EqualTo(new DateTime(2026, 10, 2)));
            args[0] = "20260230";
            Assert.That(DayType.GetMethod("TryParseKey").Invoke(null, args), Is.False);
            args[0] = "2026-10-02";
            Assert.That(DayType.GetMethod("TryParseKey").Invoke(null, args), Is.False);
        }
    }
}
