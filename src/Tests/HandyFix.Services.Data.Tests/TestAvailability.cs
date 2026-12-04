namespace HandyFix.Services.Data.Tests
{
    using System;

    using HandyFix.Common;
    using HandyFix.Data.Common.Repositories;
    using HandyFix.Data.Models;
    using HandyFix.Services.Data.Availability;

    using Microsoft.Extensions.Options;

    // The availability service on a clock the test sets. Which days the website sells goes by
    // the hour of the day (PROJECT_STATE.md Section 3fp), so a test left on the machine's own
    // clock would pass in the morning and fail in the evening.
    internal static class TestAvailability
    {
        // Noon, two days ago: a slot a test puts on today or tomorrow is on a day the website
        // still sells. For the tests that are about something else.
        public static AvailabilityService Service(IDeletableEntityRepository<AvailabilitySlot> slotRepository)
        {
            return At(slotRepository, DateTime.Today.AddDays(-2).AddHours(12));
        }

        // "nowInUk" is what a clock in the UK shows at that moment.
        public static AvailabilityService At(
            IDeletableEntityRepository<AvailabilitySlot> slotRepository,
            DateTime nowInUk,
            int nextDayClosesAtHour = OnlineBookingOptions.DefaultNextDayClosesAtHour)
        {
            return new AvailabilityService(
                slotRepository,
                Options.Create(new OnlineBookingOptions { NextDayClosesAtHour = nextDayClosesAtHour }),
                new FixedClock(UkTime.ToUtc(nowInUk)));
        }

        private sealed class FixedClock : TimeProvider
        {
            private readonly DateTimeOffset now;

            public FixedClock(DateTime utcNow)
            {
                this.now = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
            }

            public override DateTimeOffset GetUtcNow() => this.now;
        }
    }
}
