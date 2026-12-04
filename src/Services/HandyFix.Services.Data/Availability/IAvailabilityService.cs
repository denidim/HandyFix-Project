namespace HandyFix.Services.Data.Availability
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

    using HandyFix.Data.Models;

    public interface IAvailabilityService
    {
        /// <summary>
        /// The first day whose hours the website still sells: tomorrow until the closing hour
        /// (<see cref="OnlineBookingOptions"/>), the day after tomorrow from it on. A slot that
        /// starts before it is not booked online, whoever asks and however.
        /// </summary>
        DateTime GetFirstDayOpenOnline();

        /// <summary>
        /// The day of the nearest free slot the website still sells, which is where the booking
        /// page opens; the first day open online when there is no such slot.
        /// </summary>
        Task<DateTime> GetFirstDayWithAFreeSlotOnlineAsync();

        /// <summary>
        /// The slots the booking page lists for a day, taken ones included. None for a day that
        /// is no longer sold online.
        /// </summary>
        Task<IEnumerable<T>> GetAllSlotsForDateAsync<T>(DateTime date);

        Task<IEnumerable<AvailabilitySlot>> GetAllSlotsForDayAsync(DateTime date);

        /// <summary>
        /// The nearest day after this one with any slot at all, free, booked or blocked, or null
        /// when there is none. The calendar's arrow leads there.
        /// </summary>
        Task<DateTime?> GetNextDayWithSlotsAsync(DateTime date);

        /// <summary>
        /// The nearest day before this one with any slot at all, or null when there is none.
        /// </summary>
        Task<DateTime?> GetPreviousDayWithSlotsAsync(DateTime date);

        /// <summary>
        /// The day a slot is on, or null if there is no such slot. The booking page opens again
        /// on that day when a customer's form comes back to them.
        /// </summary>
        Task<DateTime?> GetSlotDateAsync(Guid slotId);

        Task<bool> BookSlotAsync(Guid slotId, Guid bookingId);

        Task<bool> BlockSlotAsync(Guid slotId);

        Task<bool> ReleaseSlotAsync(Guid slotId);

        /// <summary>
        /// Frees a slot from its job and opens it if it was blocked as well, so it really is on
        /// sale afterwards: the calendar's "Release". False when there is no such slot, or when
        /// the calendar changed in the same moment.
        /// </summary>
        Task<bool> PutSlotBackOnSaleAsync(Guid slotId);

        /// <summary>
        /// Opens a blocked slot again. False when there is no such slot.
        /// </summary>
        Task<bool> UnblockSlotAsync(Guid slotId);

        Task BlockDateAsync(DateTime date);

        Task GenerateSlotsForRangeAsync(DateTime startDate, DateTime endDate);
    }
}
