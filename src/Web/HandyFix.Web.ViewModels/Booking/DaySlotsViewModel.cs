namespace HandyFix.Web.ViewModels.Booking
{
    using System.Collections.Generic;

    // What the booking page's script is sent for a day it asks about.
    public class DaySlotsViewModel
    {
        // The day is no longer sold on the website (today, or tomorrow after the closing hour),
        // which is not the same as a day with nothing free: the page says to call instead of
        // "pick another date".
        public bool ClosedOnline { get; set; }

        public IEnumerable<AvailabilitySlotViewModel> Slots { get; set; } = new List<AvailabilitySlotViewModel>();
    }
}
