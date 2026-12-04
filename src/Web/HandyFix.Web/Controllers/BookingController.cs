namespace HandyFix.Web.Controllers
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;

    using HandyFix.Common;
    using HandyFix.Services;
    using HandyFix.Services.Data.Availability;
    using HandyFix.Services.Data.Bookings;
    using HandyFix.Services.Data.ServiceAreas;
    using HandyFix.Services.Data.Services;
    using HandyFix.Web.Services.Forms;
    using HandyFix.Web.ViewModels;
    using HandyFix.Web.ViewModels.Booking;
    using HandyFix.Web.ViewModels.Services;
    using HandyFix.Web.ViewModels.Validation;

    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.RateLimiting;
    using Microsoft.Extensions.Logging;

    [AllowAnonymous]
    public class BookingController : BaseController
    {
        // Quote-only: the wizard has no tab for it and leaves its services out of the list.
        private const string QuoteOnlyCategorySlug = CategorySlugs.SmallBuildingWorks;

        private readonly IServicesService servicesService;
        private readonly IAvailabilityService availabilityService;
        private readonly IBookingsService bookingsService;
        private readonly IImageService imageService;
        private readonly IServiceAreasService serviceAreasService;
        private readonly IFormGuard formGuard;
        private readonly ILogger<BookingController> logger;

        public BookingController(
            IServicesService servicesService,
            IAvailabilityService availabilityService,
            IBookingsService bookingsService,
            IImageService imageService,
            IServiceAreasService serviceAreasService,
            IFormGuard formGuard,
            ILogger<BookingController> logger)
        {
            this.servicesService = servicesService;
            this.availabilityService = availabilityService;
            this.bookingsService = bookingsService;
            this.imageService = imageService;
            this.serviceAreasService = serviceAreasService;
            this.formGuard = formGuard;
            this.logger = logger;
        }

        [HttpGet]
        [Route("Booking")]
        public async Task<IActionResult> Index(string categorySlug = null, DateTime? date = null, Guid? selectedServiceId = null)
        {
            // A link asking to book the quote-only category goes to the Contact form with that
            // category chosen, which is where building work is quoted. The wizard has no tab for
            // it, and with no tab ticked its script stops (PROJECT_STATE Section 3bz).
            if (string.Equals(categorySlug, QuoteOnlyCategorySlug, StringComparison.OrdinalIgnoreCase))
            {
                return this.RedirectToAction("Contact", "Home", new { categorySlug = QuoteOnlyCategorySlug });
            }

            // The date and the service id are typed, so the model binder reads them, as it does for
            // the admin calendar. Whatever in the link is not a date or not an id arrives here as
            // null, and the page opens with no service chosen (PROJECT_STATE Section 3bw), on the
            // nearest day with a free slot the website still sells. It used to open on today,
            // which is never sold online now (PROJECT_STATE Section 3fp).
            try
            {
                IEnumerable<ServiceViewModel> services = await this.servicesService.GetAllAsync<ServiceViewModel>();

                // A quote-only service (such as boiler installation & servicing) cannot be booked
                // as an hourly slot, so a link naming it goes to the Contact form on that service.
                // For a bookable service, a link that names the service but no category opens on
                // the service's own category tab (PROJECT_STATE Section 3br).
                if (selectedServiceId.HasValue)
                {
                    ServiceViewModel selected = services.FirstOrDefault(s => s.Id == selectedServiceId.Value);
                    if (selected != null)
                    {
                        // An emergency is taken by phone and WhatsApp at any hour, so a link to
                        // book it goes to its own page, where the call and WhatsApp buttons are.
                        if (selected.IsEmergency)
                        {
                            return this.RedirectToRoute("ServiceDetails", new { categorySlug = selected.CategorySlug, serviceSlug = selected.Slug });
                        }

                        if (selected.IsQuoteOnly)
                        {
                            return this.RedirectToAction("Contact", "Home", new { service = selected.Name });
                        }

                        if (string.IsNullOrEmpty(categorySlug) && selected.CategorySlug != QuoteOnlyCategorySlug)
                        {
                            categorySlug = selected.CategorySlug;
                        }
                    }
                }

                var model = new BookingInputModel
                {
                    Services = services,
                    SelectedCategorySlug = categorySlug,
                    SelectedDate = date ?? await this.availabilityService.GetFirstDayWithAFreeSlotOnlineAsync(),
                    SelectedServiceId = selectedServiceId,
                    ServedPostcodeDistricts = await this.serviceAreasService.GetServedPostcodeDistrictsAsync(),
                };

                this.SetBookingPageMeta();
                return this.View(model);
            }
            catch (Exception ex)
            {
                return this.SomethingWentWrong(ex);
            }
        }

        [HttpGet]
        [Route("Booking/GetSlots")]
        [EnableRateLimiting(RateLimits.SlotLookupsPolicy)]
        public async Task<IActionResult> GetSlots(string date)
        {
            if (string.IsNullOrWhiteSpace(date) || !DateTime.TryParse(date, out DateTime parsedDate))
            {
                return this.BadRequest("Invalid date format.");
            }

            try
            {
                // A day that is no longer sold online is told apart from a day with nothing
                // free, so the page can say "call us" for it and not "pick another date".
                if (parsedDate.Date < this.availabilityService.GetFirstDayOpenOnline())
                {
                    return this.Json(new DaySlotsViewModel { ClosedOnline = true });
                }

                IEnumerable<AvailabilitySlotViewModel> slots = await this.availabilityService.GetAllSlotsForDateAsync<AvailabilitySlotViewModel>(parsedDate);
                return this.Json(new DaySlotsViewModel { Slots = slots });
            }
            catch (Exception ex)
            {
                this.logger.LogError(ex, "The time slots for a date could not be loaded");
                return this.StatusCode(500, new { message = "An error occurred while loading time slots." });
            }
        }

        [HttpPost]
        [Route("Booking")]
        [EnableRateLimiting(RateLimits.FormsPolicy)]
        public async Task<IActionResult> Index(BookingInputModel model)
        {
            if (!this.ModelState.IsValid)
            {
                return await this.RedisplayBookingForm(model);
            }

            // A submission that carries a program's mark. The other forms answer one with their
            // usual thank-you; a booking's success is the payment page, which cannot be faked, so
            // this comes back with a message that says nothing about why and still gives a
            // person a way to book.
            FormGuardResult guard = await this.formGuard.CheckAsync(this.HttpContext, FormNames.Booking);
            if (guard == FormGuardResult.Automated)
            {
                return await this.RedisplayBookingForm(
                    model,
                    $"We could not take this booking online. Please call us or message us on WhatsApp on {GlobalConstants.BusinessPhone}.");
            }

            // The "are you a person" check did not pass. A person can land here, so the form
            // comes back as filled in, slot included, with a message and a fresh check.
            if (guard == FormGuardResult.ChallengeFailed)
            {
                return await this.RedisplayBookingForm(model, FormNames.ChallengeFailedMessage);
            }

            // The booking menu offers only services booked as an hourly slot. A form sent by hand
            // can still name an emergency, a quote-only or a building service, which must not be
            // sold as a 9 to 5 slot with a deposit (PROJECT_STATE Section 3eg).
            ServiceViewModel chosen = await this.servicesService.GetByIdAsync<ServiceViewModel>(model.ServiceId);
            if (chosen != null && (chosen.IsEmergency || chosen.IsQuoteOnly || chosen.CategorySlug == QuoteOnlyCategorySlug))
            {
                return await this.RedisplayBookingForm(
                    model,
                    $"{chosen.Name} is not booked online. Please call us or message us on WhatsApp on {GlobalConstants.BusinessPhone}.");
            }

            // Before anything is saved or a deposit asked for: a postcode past the 15 miles that no
            // service area lists is a job we may not be able to reach. The page says so as the
            // postcode is typed; this is the check a visitor cannot skip.
            if (!await this.serviceAreasService.IsPostcodeServedAsync(model.Postcode))
            {
                model.PostcodeNotServed = true;
                return await this.RedisplayBookingForm(
                    model,
                    $"Sorry, we don't take online bookings for {UkPostcode.GetOutwardCode(model.Postcode)} yet. Send us an enquiry or call {GlobalConstants.BusinessPhone}, and we'll tell you whether we can come out to you.");
            }

            IReadOnlyList<string> imageUrls;
            try
            {
                imageUrls = await this.imageService.UploadImagesAsync(model.Images, "bookings");
            }
            catch (ImageUploadValidationException ex)
            {
                // The customer's to put right: too many photos, one too large, not a picture.
                return await this.RedisplayBookingForm(model, ex.Message);
            }
            catch (Exception ex)
            {
                // Storage is out of reach, which is not the customer's to fix and not a reason to
                // lose a booking: it is taken without its photos. This used to stop the booking,
                // and a storage that was not set up showed its own error text to the customer
                // (PROJECT_STATE Section 3cb).
                this.logger.LogError(ex, "Booking photos could not be stored; taking the booking without them");
                imageUrls = Array.Empty<string>();
            }

            BookingCreateResult result;
            try
            {
                result = await this.bookingsService.CreateBookingAsync(model, imageUrls);
            }
            catch (Exception ex)
            {
                // Nothing the customer can put right, and nothing of it is theirs to read: a
                // status missing from the database, or the database out of reach. Its own text
                // used to be shown to the customer, and nothing was logged.
                this.logger.LogError(ex, "A booking could not be saved");
                return await this.RedisplayBookingForm(model, "An error occurred while saving your booking. Please try again.");
            }

            switch (result.Outcome)
            {
                case BookingCreateOutcome.Created:
                    // Redirect to Stripe checkout
                    return this.RedirectToAction("Pay", "Payment", new { bookingId = result.BookingId });

                // Someone else claimed this slot between the customer picking it and
                // submitting the form. Clear it so they have to pick a fresh one, but
                // keep every other field they already filled in.
                case BookingCreateOutcome.SlotTaken:
                    model.SlotId = Guid.Empty;
                    return await this.RedisplayBookingForm(model, "This slot was just taken by someone else, please pick another.");

                // The slot's day stopped being sold online while the form was open: it is
                // today, or tomorrow and the closing hour has passed. Cleared too, and the page
                // opens again on a day that can still be booked.
                case BookingCreateOutcome.ClosedOnline:
                    model.SlotId = Guid.Empty;
                    return await this.RedisplayBookingForm(
                        model,
                        $"Online booking for that day has closed. Please pick another day, or call us or message us on WhatsApp on {GlobalConstants.BusinessPhone}.");

                // The slot is not in the calendar at all. Cleared too, for the same reason.
                default:
                    model.SlotId = Guid.Empty;
                    return await this.RedisplayBookingForm(model, "The selected time slot does not exist. Please choose a different time.");
            }
        }

        [HttpGet]
        [Route("Booking/Confirmed/{id}")]
        public async Task<IActionResult> Confirmed(Guid id)
        {
            try
            {
                BookingDetailsViewModel booking = await this.bookingsService.GetByIdAsync<BookingDetailsViewModel>(id);
                if (booking == null || !booking.CameFromWebsite)
                {
                    return this.NotFound();
                }

                if (!booking.IsConfirmed)
                {
                    // This page used to say "Booking Confirmed" and "Deposit Paid" for any
                    // booking's id, paid or not. One that is not paid goes to the page that
                    // says where it stands and, while its time is held, lets it be paid
                    // (PROJECT_STATE.md Section 3cg).
                    return this.RedirectToAction("Cancel", "Payment", new { bookingId = id });
                }

                return this.View(booking);
            }
            catch (Exception ex)
            {
                return this.SomethingWentWrong(ex);
            }
        }

        // The site's own "something went wrong" page, with the status that says so. These spots
        // used to show a leftover developer page and write nothing to the log, so a booking page
        // that failed left no trace of why (PROJECT_STATE Section 3cb).
        private IActionResult SomethingWentWrong(Exception ex)
        {
            this.logger.LogError(ex, "A booking page could not be shown");

            ViewResult page = this.View("StatusPage", StatusPageViewModel.For(StatusCodes.Status500InternalServerError));
            page.StatusCode = StatusCodes.Status500InternalServerError;
            return page;
        }

        // The address is without the link's category, date and service: every one of those links
        // shows the same page, and this is the address the sitemap gives for it. The title says
        // "Book ... Online" itself, so nothing follows it.
        private void SetBookingPageMeta()
        {
            this.SetPageMeta(
                "Book a Plumber or Handyman Online in Surrey",
                $"Pick the job, a day and a free time, Monday to Saturday, 9am to 5pm. A £{Deposit.Pounds} deposit paid online secures your slot and comes off the final bill.",
                this.Url.Action("Index", "Booking", null, this.Request.Scheme),
                PageTitle.NoEnding);
        }

        private async Task<IActionResult> RedisplayBookingForm(BookingInputModel model, string errorMessage = null)
        {
            if (errorMessage != null)
            {
                this.ModelState.AddModelError(string.Empty, errorMessage);
            }

            // The form shown again keeps the page's description and address, which it used to
            // lose (PROJECT_STATE.md Section 3dj).
            this.SetBookingPageMeta();

            model.Services = await this.servicesService.GetAllAsync<ServiceViewModel>();
            model.ServedPostcodeDistricts = await this.serviceAreasService.GetServedPostcodeDistrictsAsync();
            model.SelectedServiceId = model.ServiceId;

            // The page opens again on the day the customer had chosen, and its script picks their
            // slot again if it is still free. It used to open on today with no slot, so a form
            // that came back for any reason (a postcode we do not cover, a photo too large, the
            // person check not finished) meant choosing the day and the time a second time. A
            // slot lost to someone else arrives here already cleared, and stays cleared; with no
            // slot the page opens where it does for a new visitor.
            if (model.SlotId != Guid.Empty)
            {
                model.SelectedDate = await this.availabilityService.GetSlotDateAsync(model.SlotId);
            }

            model.SelectedDate ??= await this.availabilityService.GetFirstDayWithAFreeSlotOnlineAsync();

            // The tabs are not part of what the form posts, so the category comes back from the
            // service. Without it the page reopened on Plumbing and swapped a handyman service
            // for the plumbing default, at the plumbing rate (PROJECT_STATE Section 3ca).
            model.SelectedCategorySlug = model.Services.FirstOrDefault(s => s.Id == model.ServiceId)?.CategorySlug;

            return this.View(model);
        }
    }
}
