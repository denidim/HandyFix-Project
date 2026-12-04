namespace HandyFix.Services.Data.Availability
{
    using System.Globalization;

    using Microsoft.Extensions.Configuration;

    // The "Booking" section of appsettings.json: until when a day's hours are sold on the website.
    // A day is sold until this hour of the day before, on a UK clock, and not at all on the day
    // itself. 20 closes tomorrow at 8pm; 24 keeps it on sale until midnight. A different hour is
    // an edit there, not a code change (PROJECT_STATE.md Section 3fp).
    public class OnlineBookingOptions
    {
        public const int DefaultNextDayClosesAtHour = 20;

        public int NextDayClosesAtHour { get; set; } = DefaultNextDayClosesAtHour;

        // A blank value, or one that is not an hour of the day, means the default: a typing
        // mistake in a setting must not take the booking page down or open every day.
        public void ReadFrom(IConfiguration configuration)
        {
            var value = configuration["Booking:NextDayClosesAtHour"];

            this.NextDayClosesAtHour =
                int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int hour) && hour <= 24
                    ? hour
                    : DefaultNextDayClosesAtHour;
        }
    }
}
