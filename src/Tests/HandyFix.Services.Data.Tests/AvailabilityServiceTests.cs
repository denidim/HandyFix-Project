namespace HandyFix.Services.Data.Tests
{
    using System;
    using System.Globalization;
    using System.Linq;
    using System.Threading.Tasks;

    using HandyFix.Data;
    using HandyFix.Data.Models;
    using HandyFix.Data.Repositories;
    using HandyFix.Services.Data.Availability;

    using Microsoft.EntityFrameworkCore;

    using Xunit;

    public class AvailabilityServiceTests
    {
        [Fact]
        public async Task BookSlotAsyncShouldMarkSlotAsBookedAndLinkBooking()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var slot = new AvailabilitySlot { StartTime = DateTime.Today.AddHours(9), EndTime = DateTime.Today.AddHours(10), IsBooked = false };
            dbContext.AvailabilitySlots.Add(slot);
            await dbContext.SaveChangesAsync();

            var service = TestAvailability.Service(slotRepository);
            var bookingId = Guid.NewGuid();
            var result = await service.BookSlotAsync(slot.Id, bookingId);

            Assert.True(result);
            var updatedSlot = dbContext.AvailabilitySlots.First(x => x.Id == slot.Id);
            Assert.True(updatedSlot.IsBooked);
            Assert.Equal(bookingId, updatedSlot.BookingId);
        }

        // The booking page opens again on the day of the slot a customer had chosen when their
        // form comes back to them (PROJECT_STATE.md Section 3cb).
        [Fact]
        public async Task GetSlotDateAsyncShouldGiveTheDayASlotIsOn()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            DateTime day = DateTime.Today.AddDays(5);
            var slot = new AvailabilitySlot { StartTime = day.AddHours(14), EndTime = day.AddHours(15) };
            dbContext.AvailabilitySlots.Add(slot);
            await dbContext.SaveChangesAsync();

            var service = TestAvailability.Service(slotRepository);

            Assert.Equal(day, await service.GetSlotDateAsync(slot.Id));
            Assert.Null(await service.GetSlotDateAsync(Guid.NewGuid()));
            Assert.Null(await service.GetSlotDateAsync(Guid.Empty));
        }

        [Fact]
        public async Task BookSlotAsyncShouldReturnFalseWhenSlotAlreadyBooked()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var existingBookingId = Guid.NewGuid();
            var slot = new AvailabilitySlot
            {
                StartTime = DateTime.Today.AddHours(9),
                EndTime = DateTime.Today.AddHours(10),
                IsBooked = true,
                BookingId = existingBookingId,
            };
            dbContext.AvailabilitySlots.Add(slot);
            await dbContext.SaveChangesAsync();

            var service = TestAvailability.Service(slotRepository);
            var result = await service.BookSlotAsync(slot.Id, Guid.NewGuid());

            Assert.False(result);
            var slotInDb = dbContext.AvailabilitySlots.First(x => x.Id == slot.Id);
            Assert.Equal(existingBookingId, slotInDb.BookingId);
        }

        [Fact]
        public async Task BookSlotAsyncShouldReturnFalseWhenSlotIsBlocked()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var slot = new AvailabilitySlot
            {
                StartTime = DateTime.Today.AddHours(9),
                EndTime = DateTime.Today.AddHours(10),
                IsBooked = false,
                IsBlocked = true,
            };
            dbContext.AvailabilitySlots.Add(slot);
            await dbContext.SaveChangesAsync();

            var service = TestAvailability.Service(slotRepository);
            var result = await service.BookSlotAsync(slot.Id, Guid.NewGuid());

            Assert.False(result);
        }

        [Fact]
        public async Task BookSlotAsyncShouldReturnFalseWhenAnotherRequestWonTheConcurrencyRace()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var slot = new AvailabilitySlot { StartTime = DateTime.Today.AddHours(9), EndTime = DateTime.Today.AddHours(10), IsBooked = false };
            dbContext.AvailabilitySlots.Add(slot);
            await dbContext.SaveChangesAsync();

            // Simulate another request having already updated this row (and thereby
            // bumped its RowVersion) between our read and our write, exactly as SQL
            // Server's auto-incrementing rowversion column would in production.
            dbContext.Entry(slot).Property(x => x.RowVersion).OriginalValue = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };

            var service = TestAvailability.Service(slotRepository);
            var result = await service.BookSlotAsync(slot.Id, Guid.NewGuid());

            Assert.False(result);
        }

        [Fact]
        public async Task ReleaseSlotAsyncShouldReturnFalseWhenAnotherRequestWonTheConcurrencyRace()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var slot = new AvailabilitySlot
            {
                StartTime = DateTime.Today.AddHours(9),
                EndTime = DateTime.Today.AddHours(10),
                IsBooked = true,
                BookingId = Guid.NewGuid(),
            };
            dbContext.AvailabilitySlots.Add(slot);
            await dbContext.SaveChangesAsync();

            // Simulate another request having already updated this row between our
            // read and our write, exactly as SQL Server's rowversion column would.
            dbContext.Entry(slot).Property(x => x.RowVersion).OriginalValue = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };

            var service = TestAvailability.Service(slotRepository);
            var result = await service.ReleaseSlotAsync(slot.Id);

            Assert.False(result);
        }

        [Fact]
        public async Task GetAllSlotsForDateAsyncShouldNotGenerateCapacityWhenNoneExists()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var service = TestAvailability.Service(slotRepository);
            var slots = (await service.GetAllSlotsForDateAsync<AvailabilitySlot>(DateTime.Today.AddDays(1))).ToList();

            Assert.Empty(slots);
            Assert.Empty(dbContext.AvailabilitySlots);
        }

        // A day is sold on the website until the closing hour of the day before, and never on
        // the day itself (PROJECT_STATE.md Section 3fp). The hour is a setting: 20 is 8pm, 24
        // keeps tomorrow on sale until midnight, 0 asks for a whole day's notice. The clock is
        // the UK's: at half past eight on a July evening it is still 19:30 in UTC, which is what
        // the servers' own clocks would say.
        [Theory]
        [InlineData("2026-12-04 00:00", 20, "2026-12-05")]
        [InlineData("2026-12-04 19:59", 20, "2026-12-05")]
        [InlineData("2026-12-04 20:00", 20, "2026-12-06")]
        [InlineData("2026-12-04 23:59", 20, "2026-12-06")]
        [InlineData("2026-12-04 23:59", 24, "2026-12-05")]
        [InlineData("2026-12-04 00:00", 0, "2026-12-06")]
        [InlineData("2026-07-01 20:30", 20, "2026-07-03")]
        public void GetFirstDayOpenOnlineShouldBeTomorrowUntilTheClosingHourAndTheDayAfterFromIt(string nowInUk, int closesAtHour, string expected)
        {
            var service = TestAvailability.At(null, DateTime.Parse(nowInUk, CultureInfo.InvariantCulture), closesAtHour);

            Assert.Equal(DateTime.Parse(expected, CultureInfo.InvariantCulture), service.GetFirstDayOpenOnline());
        }

        // The booking page's slots for a day. This used to leave out only the hours already
        // gone, so an hour could be booked up to the minute it started. Friday 4 December 2026:
        // in the morning today's 3pm is not listed though it is still ahead, and tomorrow's 9am
        // is; from 8pm tomorrow's is not listed either.
        [Fact]
        public async Task GetAllSlotsForDateAsyncShouldListNothingForADayNoLongerSoldOnline()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var today = new DateTime(2026, 12, 4);
            var tomorrow = today.AddDays(1);
            var monday = today.AddDays(3);
            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = today.AddHours(15), EndTime = today.AddHours(16) });
            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = tomorrow.AddHours(9), EndTime = tomorrow.AddHours(10) });
            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = monday.AddHours(9), EndTime = monday.AddHours(10) });
            await dbContext.SaveChangesAsync();

            var inTheMorning = TestAvailability.At(slotRepository, today.AddHours(10));

            Assert.Empty(await inTheMorning.GetAllSlotsForDateAsync<AvailabilitySlot>(today));
            Assert.Single(await inTheMorning.GetAllSlotsForDateAsync<AvailabilitySlot>(tomorrow));
            Assert.Single(await inTheMorning.GetAllSlotsForDateAsync<AvailabilitySlot>(monday));

            var atEight = TestAvailability.At(slotRepository, today.AddHours(20));

            Assert.Empty(await atEight.GetAllSlotsForDateAsync<AvailabilitySlot>(today));
            Assert.Empty(await atEight.GetAllSlotsForDateAsync<AvailabilitySlot>(tomorrow));
            Assert.Single(await atEight.GetAllSlotsForDateAsync<AvailabilitySlot>(monday));
        }

        // Where the booking page opens: the nearest day with an hour that can be had. Not
        // today, which is never sold online; not a day whose hours are all taken or blocked;
        // and with nothing free anywhere, the first day the website sells.
        [Fact]
        public async Task GetFirstDayWithAFreeSlotOnlineAsyncShouldPassOverDaysWithNothingToSell()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var today = new DateTime(2026, 12, 4);
            var tomorrow = today.AddDays(1);
            var monday = today.AddDays(3);
            var service = TestAvailability.At(slotRepository, today.AddHours(10));

            Assert.Equal(tomorrow, await service.GetFirstDayWithAFreeSlotOnlineAsync());

            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = today.AddHours(15), EndTime = today.AddHours(16) });
            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = tomorrow.AddHours(9), EndTime = tomorrow.AddHours(10), IsBooked = true });
            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = tomorrow.AddHours(10), EndTime = tomorrow.AddHours(11), IsBlocked = true });
            dbContext.AvailabilitySlots.Add(new AvailabilitySlot { StartTime = monday.AddHours(11), EndTime = monday.AddHours(12) });
            await dbContext.SaveChangesAsync();

            Assert.Equal(monday, await service.GetFirstDayWithAFreeSlotOnlineAsync());
        }

        [Fact]
        public async Task GenerateSlotsForRangeAsyncShouldCreateBusinessHoursWithNoTechniciansInTheDatabase()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            // Deliberately no Technician rows: capacity no longer depends on anyone existing.
            // This used to return early and silently generate nothing at all.
            var monday = NextWeekday(DayOfWeek.Monday);
            var service = TestAvailability.Service(slotRepository);
            await service.GenerateSlotsForRangeAsync(monday, monday);

            var slots = dbContext.AvailabilitySlots.OrderBy(x => x.StartTime).ToList();

            Assert.Equal(8, slots.Count);
            Assert.Equal(monday.AddHours(9), slots.First().StartTime);
            Assert.Equal(monday.AddHours(17), slots.Last().EndTime);
        }

        [Fact]
        public async Task GenerateSlotsForRangeAsyncShouldSkipSundaysAndNotDuplicateExistingDays()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;

            using var dbContext = new ApplicationDbContext(options);
            using var slotRepository = new EfDeletableEntityRepository<AvailabilitySlot>(dbContext);

            var sunday = NextWeekday(DayOfWeek.Sunday);
            var monday = sunday.AddDays(1);

            var service = TestAvailability.Service(slotRepository);
            await service.GenerateSlotsForRangeAsync(sunday, monday);
            await service.GenerateSlotsForRangeAsync(sunday, monday);

            var slots = dbContext.AvailabilitySlots.ToList();

            Assert.Equal(8, slots.Count);
            Assert.All(slots, slot => Assert.Equal(monday.Date, slot.StartTime.Date));
        }

        private static DateTime NextWeekday(DayOfWeek dayOfWeek)
        {
            var date = DateTime.Today.AddDays(1);
            while (date.DayOfWeek != dayOfWeek)
            {
                date = date.AddDays(1);
            }

            return date;
        }
    }
}
