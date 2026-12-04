namespace HandyFix.Services.Data.Tests
{
    using System.Collections.Generic;

    using HandyFix.Services.Data.Availability;

    using Microsoft.Extensions.Configuration;

    using Xunit;

    public class OnlineBookingOptionsTests
    {
        // The hour tomorrow stops being sold online is a setting (PROJECT_STATE.md Section 3fp).
        // One that is missing, blank or not an hour of the day means 8pm: a typing mistake
        // there must not stop the booking page, and must not open every day either.
        [Theory]
        [InlineData(null, 20)]
        [InlineData("", 20)]
        [InlineData("   ", 20)]
        [InlineData("18", 18)]
        [InlineData(" 24 ", 24)]
        [InlineData("0", 0)]
        [InlineData("25", 20)]
        [InlineData("-1", 20)]
        [InlineData("8pm", 20)]
        [InlineData("20.5", 20)]
        public void ReadFromShouldTakeAnHourOfTheDayAndOtherwiseTheDefault(string value, int expected)
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string> { ["Booking:NextDayClosesAtHour"] = value })
                .Build();

            var options = new OnlineBookingOptions();
            options.ReadFrom(configuration);

            Assert.Equal(expected, options.NextDayClosesAtHour);
        }
    }
}
