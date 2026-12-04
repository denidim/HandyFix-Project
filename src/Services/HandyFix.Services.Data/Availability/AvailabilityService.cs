namespace HandyFix.Services.Data.Availability
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;

    using HandyFix.Common;
    using HandyFix.Data.Common.Repositories;
    using HandyFix.Data.Models;
    using HandyFix.Services.Mapping;

    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Options;

    public class AvailabilityService : IAvailabilityService
    {
        private readonly IDeletableEntityRepository<AvailabilitySlot> slotRepository;
        private readonly OnlineBookingOptions settings;
        private readonly TimeProvider clock;

        public AvailabilityService(
            IDeletableEntityRepository<AvailabilitySlot> slotRepository,
            IOptions<OnlineBookingOptions> settings,
            TimeProvider clock)
        {
            this.slotRepository = slotRepository;
            this.settings = settings.Value;
            this.clock = clock;
        }

        // Which days the website sells is decided here and nowhere else: the list of a day's
        // slots, the save of a booking and the booking page all ask this. A day is sold until
        // the closing hour of the day before and never on the day itself, so the answer is
        // tomorrow until that hour and the day after tomorrow from it on. The clock is the
        // UK's, whatever the server's own is set to: a slot's start is saved as the UK time it
        // was made for (PROJECT_STATE.md Section 3fp).
        public DateTime GetFirstDayOpenOnline()
        {
            DateTime nowInUk = UkTime.FromUtc(this.clock.GetUtcNow().UtcDateTime);
            bool tomorrowHasClosed = nowInUk.TimeOfDay >= TimeSpan.FromHours(this.settings.NextDayClosesAtHour);

            return nowInUk.Date.AddDays(tomorrowHasClosed ? 2 : 1);
        }

        public async Task<DateTime> GetFirstDayWithAFreeSlotOnlineAsync()
        {
            DateTime firstOpenDay = this.GetFirstDayOpenOnline();

            DateTime? start = await this.slotRepository.All()
                .Where(x => x.StartTime >= firstOpenDay && !x.IsBooked && !x.IsBlocked)
                .MinAsync(x => (DateTime?)x.StartTime);

            return start?.Date ?? firstOpenDay;
        }

        // The booking page's slots for a day. A day that is no longer sold online has none, and
        // that covers the hours already gone as well: the first open day is never before
        // tomorrow.
        public async Task<IEnumerable<T>> GetAllSlotsForDateAsync<T>(DateTime date)
        {
            DateTime targetDate = date.Date;
            DateTime nextDay = targetDate.AddDays(1);
            DateTime firstOpenDay = this.GetFirstDayOpenOnline();

            return await this.slotRepository.All()
                .Where(x => x.StartTime >= targetDate && x.StartTime < nextDay && x.StartTime >= firstOpenDay)
                .OrderBy(x => x.StartTime)
                .To<T>()
                .ToListAsync();
        }

        public async Task<IEnumerable<AvailabilitySlot>> GetAllSlotsForDayAsync(DateTime date)
        {
            // Unlike GetAllSlotsForDateAsync, deliberately no cutoff: the admin Calendar shows the
            // whole day, today's and the hours that have already passed included, so an admin
            // reviewing today's schedule mid-afternoon still sees this morning's slots.
            return await this.slotRepository.All()
                .Where(x => x.StartTime.Date == date.Date)
                .OrderBy(x => x.StartTime)
                .ToListAsync();
        }

        // Any slot counts, on sale or not, because the calendar's list of a day shows them all.
        public async Task<DateTime?> GetNextDayWithSlotsAsync(DateTime date)
        {
            DateTime from = date.Date.AddDays(1);

            DateTime? start = await this.slotRepository.All()
                .Where(x => x.StartTime >= from)
                .MinAsync(x => (DateTime?)x.StartTime);

            return start?.Date;
        }

        public async Task<DateTime?> GetPreviousDayWithSlotsAsync(DateTime date)
        {
            DateTime before = date.Date;

            DateTime? start = await this.slotRepository.All()
                .Where(x => x.StartTime < before)
                .MaxAsync(x => (DateTime?)x.StartTime);

            return start?.Date;
        }

        public async Task<DateTime?> GetSlotDateAsync(Guid slotId)
        {
            DateTime? startTime = await this.slotRepository.All()
                .Where(x => x.Id == slotId)
                .Select(x => (DateTime?)x.StartTime)
                .FirstOrDefaultAsync();

            return startTime?.Date;
        }

        public async Task<bool> BookSlotAsync(Guid slotId, Guid bookingId)
        {
            AvailabilitySlot slot = await this.slotRepository.All().FirstOrDefaultAsync(x => x.Id == slotId);
            if (slot == null || slot.IsBooked || slot.IsBlocked)
            {
                return false;
            }

            slot.IsBooked = true;
            slot.BookingId = bookingId;

            try
            {
                await this.slotRepository.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another request booked/blocked this slot between our read and write.
                return false;
            }
        }

        public async Task<bool> BlockSlotAsync(Guid slotId)
        {
            AvailabilitySlot slot = await this.slotRepository.All().FirstOrDefaultAsync(x => x.Id == slotId);
            if (slot == null)
            {
                return false;
            }

            slot.IsBlocked = true;

            await this.slotRepository.SaveChangesAsync();
            return true;
        }

        public async Task<bool> ReleaseSlotAsync(Guid slotId)
        {
            AvailabilitySlot slot = await this.slotRepository.All().FirstOrDefaultAsync(x => x.Id == slotId);
            if (slot == null)
            {
                return false;
            }

            slot.IsBooked = false;
            slot.BookingId = null;

            try
            {
                await this.slotRepository.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another request already changed this slot between our read and write.
                return false;
            }
        }

        // "Release" in the admin calendar. The admin was asked "Put this hour back on sale?" and
        // said yes, so the hour is freed from its job and opened as well, in one save. "Block
        // Entire Day" marks the hours that jobs hold too, and such an hour, only freed, stayed
        // blocked while the page said it was back on sale (PROJECT_STATE.md Section 3ee). A job
        // that is moved or cancelled still goes through ReleaseSlotAsync, which leaves a block
        // where it is: nobody asked for that day to be opened.
        public async Task<bool> PutSlotBackOnSaleAsync(Guid slotId)
        {
            AvailabilitySlot slot = await this.slotRepository.All().FirstOrDefaultAsync(x => x.Id == slotId);
            if (slot == null)
            {
                return false;
            }

            slot.IsBooked = false;
            slot.BookingId = null;
            slot.IsBlocked = false;

            try
            {
                await this.slotRepository.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another request already changed this slot between our read and write.
                return false;
            }
        }

        // "Unblock" in the admin calendar. It used to go through ReleaseSlotAsync, which frees a
        // slot from its booking and leaves the block where it was, so a blocked hour, or a day
        // blocked with "Block Entire Day", could never be opened again
        // (PROJECT_STATE.md Section 3ce).
        public async Task<bool> UnblockSlotAsync(Guid slotId)
        {
            AvailabilitySlot slot = await this.slotRepository.All().FirstOrDefaultAsync(x => x.Id == slotId);
            if (slot == null)
            {
                return false;
            }

            slot.IsBlocked = false;

            try
            {
                await this.slotRepository.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another request already changed this slot between our read and write.
                return false;
            }
        }

        public async Task BlockDateAsync(DateTime date)
        {
            DateTime targetDate = date.Date;
            List<AvailabilitySlot> slots = await this.slotRepository.All()
                .Where(x => x.StartTime.Date == targetDate)
                .ToListAsync();

            foreach (AvailabilitySlot slot in slots)
            {
                slot.IsBlocked = true;
            }

            await this.slotRepository.SaveChangesAsync();
        }

        /// <summary>
        /// Creates business capacity for a date range. Only ever called deliberately - by an admin
        /// through the Calendar, or by the non-production capacity seeder. Read paths never
        /// generate: browsing the public booking page or the admin calendar must not silently
        /// create capacity nobody decided to offer.
        /// </summary>
        public async Task GenerateSlotsForRangeAsync(DateTime startDate, DateTime endDate)
        {
            DateTime start = startDate.Date;
            DateTime end = endDate.Date;

            bool modificationsMade = false;

            for (DateTime date = start; date <= end; date = date.AddDays(1))
            {
                if (date.DayOfWeek == DayOfWeek.Sunday)
                {
                    continue;
                }

                // Index-friendly verification boundary
                DateTime nextDay = date.AddDays(1);
                var hasSlots = await this.slotRepository.All()
                    .AnyAsync(x => x.StartTime >= date && x.StartTime < nextDay);

                if (!hasSlots)
                {
                    modificationsMade = true;
                    for (int hour = 9; hour < 17; hour++)
                    {
                        DateTime slotStart = date.AddHours(hour);
                        DateTime slotEnd = slotStart.AddHours(1);

                        var newSlot = new AvailabilitySlot
                        {
                            StartTime = slotStart,
                            EndTime = slotEnd,
                            IsBooked = false,
                            IsBlocked = false,
                        };

                        await this.slotRepository.AddAsync(newSlot);
                    }
                }
            }

            // Only hit the database save if new records were actually staged
            if (modificationsMade)
            {
                await this.slotRepository.SaveChangesAsync();
            }
        }
    }
}
