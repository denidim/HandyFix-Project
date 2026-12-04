# 📅 Jobs Workflow — Capacity, Booking, Writing In, Assignment, Money

How a job gets from "nothing exists yet" to "done, and paid in full".

This is the end-to-end reference for both sides of the system: the **admin user** who runs it day to
day, and the **developer** who has to change it. Every section states the business rule first, then
where it lives in the code.

**Every job the business does has a page**, at `/Administration/Bookings` (the admin reads "Jobs"
there; the address and the code keep the older word, "bookings"). A job starts one of two ways and
then goes the same way as any other:

```
  BOOKED ON THE WEBSITE                       WRITTEN IN BY THE ADMIN
  the customer picks an hour                  phone, WhatsApp, an enquiry, an agency
  and pays a £50 deposit                      a first name and a phone number are enough
  the hour comes off sale by itself           the admin blocks the hour by hand
  the site emails the customer                emailed once a technician is picked
  the time is promised                        the time is not promised
            │                                             │
            └──────────────────────┬──────────────────────┘
                                   ▼
        the admin picks a technician  →  the job is done, with its final price
        →  each payment is written on the job  →  done, and paid in full

        on the way: its details can be put right, it can be moved, it can be
        cancelled (with the reason), notes can be kept on it, and every change
        leaves a line in its history
```

**Two labels on every job**, kept apart because they move separately (`HandyFix.Common/JobLabels.cs`):

| The job (where the work stands) | The money (where the payment stands) |
| --- | --- |
| **Waiting for deposit**: a website booking whose £50 has not come yet; not a job yet | **Not paid**: nothing has come in |
| **Booked**: it has a day and an hour, and it is on | **Deposit paid**: the £50 from the website, and nothing else |
| **Done**: finished, with its final price | **Part paid**: money has come in and more is owed |
| **Cancelled**: called off, with the reason | **Paid in full**: the final price is covered |
| **Abandoned**: a website booking whose deposit never came | **Deposit refunded**: a cancelled job's deposit went back |

The database keeps its own, older names for where the work stands (`Pending`, `Approved`,
`Completed`); `JobLabels` is the one place that turns them into the words above.

**"Waiting for deposit" is not "Booked".** A website booking is saved, and holds its hour, from the
moment the form is sent, a quarter of an hour before it is dropped if the deposit does not come
(step 2). Until `PROJECT_STATE.md` Section 3ch it read "Booked" and "Not paid" for those minutes,
exactly as a job the admin had written in does, and the two could not be told apart in the list.
It is `Pending` in the database, which nothing else ever is: paying moves it to `Approved` in the
same save, and a written-in job starts there. What follows from the label of its own:

- It is amber where "Booked" is blue: in the job list, on the job's page, and in the calendar,
  where the hour it holds reads "Waiting for deposit" in place of "Booked".
- The job list's filter has it as its own choice, and "Booked" does not include it.
- It is in neither **Today's Jobs** nor **This Month's Jobs, in Pounds** until the deposit is in.
- The dashboard's *Total Jobs* card says how many there are, when there are any.

**There is no "approve" step.** A website booking is approved by its deposit being paid, and by
nothing else. Until `PROJECT_STATE.md` Section 3ce an admin's "Approve" button sent the email
naming the technician, but the button showed only on an unpaid booking, so for a paid one that
email could never be sent.

**What an admin may do to a job is decided in one place**, `HandyFix.Common/BookingRules.cs`. The
job's page asks it which buttons to show, and the service asks it again before it acts, so a page
left open while the job moved on cannot do what its buttons no longer offer.

---

## Step 1 — Capacity: an admin generates slots

**Nothing books until an admin has created capacity.** Go to
**`/Administration/Calendar`** → *Slot Generator* → pick a start and end date → **Generate Slots**.

> The admin area is routed as `Administration`, not `Admin`. `/Admin/...` will 404.

What generation produces, per day in the range:

| Rule | Value |
| --- | --- |
| Hours | 09:00–17:00, hourly — 8 slots per day |
| Sundays | Skipped entirely |
| Days that already have slots | Left alone (safe to re-run over a range) |
| Technician | **None.** Slots carry no technician — see step 3 |

Also on this page, each answering with a line that says what it did:

| Button | What it does |
| --- | --- |
| **Block** | Takes a free hour off sale. |
| **Unblock** | Opens a blocked hour again. |
| **Block Entire Day** | Blocks every hour of the day. Each is opened again with its own Unblock. The hours that jobs hold are marked as well: one that its job later leaves, moved or cancelled, stays blocked, because nobody asked for that day to be opened. |
| **Release** | Puts an hour a job holds back on sale. It asks first: the job keeps its day and time, so another customer could then book the same hour. On a day blocked with Block Entire Day it opens the hour as well, so the hour really is on sale afterwards (`PutSlotBackOnSaleAsync`, `PROJECT_STATE.md` Section 3ee). |

**The day lists every job on it**, above the slots, written-in ones too. A written-in job holds no
slot, so the slots alone would show its hour as free; the slot at that hour says *"Still on sale,
though #A7C30F12 is at this hour. Block it if nobody else should be booked then."* **Write a job
in** on this page opens the form with the day filled in.

**From one day to the next: the arrows.** Each of the two lists, *Jobs on …* and *Slots for …*, has
an arrow on either side of its heading, one looking back and one looking on. Any of the four moves
the whole page. An arrow is **lit** (filled, with a halo and a ring that beats) when some day that
way has something for its list, however far away, and it leads straight to the nearest such day.
With nothing that way it is a grey ring and moves one day, so the days can still be stepped
through. Pointing at one says which day it leads to: *"Next day with jobs: Mon 27 Oct"*, or
*"No jobs after this day. The day after: Sat 25 Oct"*.

| Arrows beside | Lit when a day that way has |
| --- | --- |
| *Jobs on …* | a job that is on or done: what that day's own list would show. A cancelled or abandoned job lights nothing, so a lit arrow never opens an empty list. |
| *Slots for …* | any slot at all, on sale, taken or blocked. A Saturday's arrow leads on to the Monday. |

The page asks for the nearest day each way (`BookingsService.GetNextDayWithJobsAsync` and
`GetPreviousDayWithJobsAsync`, `AvailabilityService.GetNextDayWithSlotsAsync` and
`GetPreviousDayWithSlotsAsync`), not for any day's lists. Until `PROJECT_STATE.md` Section 3cs an
arrow asked about the next day only, so a job three days away left it grey. The date box at the top
still jumps to any day.

> "Unblock" did nothing until `PROJECT_STATE.md` Section 3ce: it called the method that frees a
> slot from its booking, which leaves the block where it is. A blocked hour could not be opened
> again.

### Why capacity is a deliberate act

A slot is **business capacity — an hour you are willing to sell**. It is not a person's diary. This
matters because technicians here are fluid (largely self-employed contractors), and capacity should
not rise and fall with who happens to be on the roster this month.

Two consequences developers should not "helpfully" undo:

- **Read paths never generate.** Loading the public booking page, calling `/Booking/GetSlots`, or
  opening a day in the admin Calendar creates **nothing**. This used to be the opposite:
  `GetAvailableDatesAsync` (since removed) generated 30 days of slots as a side effect of being read, which meant
  merely browsing the site created capacity nobody had decided to offer. Any "get" that mutates is
  a bug here, not a convenience.
- **Generation does not depend on a technician existing.** `GenerateSlotsForRangeAsync` runs
  happily against a database with zero technicians.

### Empty calendar? That's the system working

If no capacity exists for a date, the customer sees *"No availability on this date. Please pick
another date."* and the admin Calendar shows *"No slots generated for this date."* Neither is an
error — generate some slots.

**Outside production, you get 14 days for free.** `DevelopmentCapacitySeeder` seeds two weeks of
standard capacity at startup so a fresh clone or a newly stood-up staging box has a working booking
flow with no admin action. It is gated on `IWebHostEnvironment.IsProduction()` and only fires when
there is **no future capacity at all**, so it stays silent the moment an admin manages capacity for
real. In production it never runs.

**Code:** `AvailabilityService.GenerateSlotsForRangeAsync` / `UnblockSlotAsync`,
`BookingsService.GetJobsForDayAsync`, `Areas/Administration/Controllers/CalendarController.cs`,
`Web/HandyFix.Web/Services/DevelopmentCapacitySeeder.cs`.

---

## Step 2, the website's way — The customer books and pays

At **`/Booking`** the customer picks a service, picks a date, picks a slot, fills in their details,
optionally uploads photos of the problem, and submits.

**Which days are sold online.** A day's hours are sold on the website until 8pm of the day
before, on a UK clock, and not at all on the day itself. For a day that has closed the page lists
no slots and says *"Online booking for this day has closed. Call or WhatsApp us on … and we'll
tell you if we can fit you in."*, which is not what it says for a day with nothing free. A link
that names no day opens the page on the nearest day with a free slot. The hour is the setting
`Booking:NextDayClosesAtHour` in `appsettings.json` (`OnlineBookingOptions`: 20 is 8pm, 24 keeps
tomorrow on sale until midnight). The rule is `AvailabilityService.GetFirstDayOpenOnline`, asked
by the list of slots, by the page, and again by `CreateBookingAsync`, which refuses a slot on a
closed day for a page that was left open past the hour. It limits the website only: the admin
writes a job in, and moves one, on any day (`PROJECT_STATE.md` Section 3fp).

**How a customer gets here.** A service's own page leads with **Book a Slot**, which opens
`/Booking` with that service already chosen on its category's tab; on a phone the floating
**Book Now** on that page does the same. Everywhere else Book Now opens plain `/Booking`. The
service list holds only the chosen category's services (`booking.js` puts that category's options
in the list; hiding the others did not work in a phone's own picker, `PROJECT_STATE.md` Section 3du).

**Not every service is booked this way.** Small Building & Refurbishments and any service with the
Quote only tick (Boiler Installation & Servicing) are left out of the list. Their pages ask for a
quote instead and open the Contact form with the service named, so that job starts as an enquiry
and becomes a job with "Make this a job" (`WORKFLOW_ENQUIRIES.md`). A booking link naming one is
sent to the same form (`BookingController.Index`). See `WORKFLOW_SERVICES.md`, "The Quote only
tick".

**Nor is an emergency.** A service with the Emergency tick (Emergency Plumbing) is taken by phone
and WhatsApp at any hour, at the emergency rate. It is left out of the list too, a booking link
naming it opens its own page with the Call and WhatsApp buttons, and on that page the phone's
floating button reads **Call Now**. A form sent by hand for any service that is not booked online
(emergency, quote-only or building) is refused before anything is saved, with a line giving the
phone number. See `WORKFLOW_SERVICES.md`, "The Emergency tick" (`PROJECT_STATE.md` Section 3eg).

1. `BookingsService.CreateBookingAsync` creates the `Booking` with status **`Pending`** and claims
   the slot — **both inside one transaction**. If the slot was taken in the meantime the whole
   thing rolls back and the customer is returned to the form with *"This slot was just taken by
   someone else, please pick another"*, keeping every other field and uploaded photo they entered.
2. The customer is redirected to Stripe's own payment page for a **flat £50 deposit**
   (`Payment/Pay`). The page has their email filled in and ends by itself after about half an
   hour. Only a booking still waiting for its deposit gets one (`BookingRules.CanPayDeposit`).
3. The site hears that the page was paid in two ways: the customer comes back from it
   (`Payment/Success`), and Stripe calls the site itself (the webhook, `api/payment/webhook`).
   Both go through `PaymentsService.ConfirmCheckoutAsync`, which **asks Stripe whether the page
   was paid** and believes nothing else. If it was, the payment becomes `DepositPaid`, the booking
   moves to **`Approved`**, and the customer and the company are emailed. Whichever of the two
   arrives second finds it done and changes nothing.

**The site believes Stripe, never the browser.** The address a customer comes back to has the
payment page's id in it, and so does the address of Stripe's page, so anyone who has opened that
page could type the first. Until `PROJECT_STATE.md` Section 3cg that confirmed the booking unpaid.
`IStripeGateway` is the one place the site talks to Stripe (open a page, ask about a page, close a
page, read a message); the tests put a stand-in there.

**What a customer without a paid booking sees** is decided in one place, `PaymentController.Cancel`,
which Stripe's "back" link, `Payment/Pay` and `Booking/Confirmed` all send them to:

| Where the booking stands | The page says |
| --- | --- |
| Waiting for its deposit | "Payment Cancelled", with **Retry Payment** |
| Dropped for want of its deposit | "Booking No Longer Held", with **Book Again** |
| Dropped, and its deposit arrived afterwards | "We Received Your Deposit": we will contact you to confirm your visit, or call us |
| Cancelled | "This Booking Was Cancelled": the 24-hour rule for the deposit, with **Book Again** |
| Deposit paid and the booking on | sent on to "Booking Confirmed" |

The wording of the two middle pages is the business owner's own.

`Booking/Confirmed/{id}` shows "Booking Confirmed" only for a website booking whose deposit is in
(`BookingRules.IsConfirmed`).

**That email is the first one the customer gets.** Nothing is sent when the form is submitted: a
booking that is never paid is abandoned fifteen minutes later (below), and "we have received your
booking" promised a visit that could be gone before it was read.

**The booking has no technician at this point, deliberately.** The deposit confirmation email says
*"We'll email you your technician's name and phone number as soon as one is assigned"* rather than
naming anyone — assignment is step 3. The page the customer lands on after paying says the same.

### What the form checks before any of that

The rules live as attributes on `BookingInputModel`, in `HandyFix.Web.ViewModels/Validation/`. Each
is a `RegularExpressionAttribute`, so ASP.NET Core writes the pattern into the page and the browser
shows the message as the customer types; the server checks the same pattern again on submit. The
Contact and Join Our Team forms use the same attributes.

| Field | Rule |
| --- | --- |
| First and last name | letters, with spaces, hyphens and apostrophes (`[PersonName]`) |
| Email | a full address with a domain ending, `name@example.com` (`[StrictEmail]`) |
| Phone | a UK mobile or landline, the UK way or with `+44` (`[UkPhone]`) |
| Address | the street and town, 5 to 280 characters |
| Postcode | a whole UK postcode, in a box of its own (`[UkPostcode]`) |
| Description | at least 20 characters, and not mostly web links (`[NotMostlyLinks]`, server only) |
| How did you hear about us? | optional, a menu under the postcode; left alone it is "Not said". Optional on purpose: a required question just before the deposit could lose the booking (`PROJECT_STATE.md` Section 3ej) |

A pattern has to mean the same in .NET and in JavaScript: no named groups, no look-behind, and
`[0-9]` instead of `\d`. `FormsWebTests` checks that each field's pattern reaches the page.

**The postcode decides whether the booking is taken at all.** Its district (the `KT9` of
`KT9 2QN`) must be within 15 miles of the Chessington base (the fixed list in `BookingRadius.cs`,
the company's decision of 11 November 2026) or one that some service area lists in its Postcode
Districts field (`/Administration/ServiceAreas`, see `WORKFLOW_SERVICE_AREAS.md`). Otherwise
nothing is saved and no deposit is asked for: the customer sees a notice with an enquiry link, the
phone number and WhatsApp. The page checks as the postcode is typed, so most people find out
before filling in the rest; `BookingController` checks again on submit, which is the one that
counts.

The booking keeps one address: `BookingsService.JoinAddressAndPostcode` adds the postcode to the
street, written the standard way (`1 Ash Road, Chessington, KT9 2QN`).

### Things worth knowing

- **Double-booking is prevented at the database, not in the UI.** `AvailabilitySlot.RowVersion` is a
  real SQL Server `rowversion` concurrency token, and a unique filtered index enforces one booking
  per slot. A losing request is answered "slot taken" (`BookingCreateResult`), never a silent
  overwrite; the customer is asked to pick another time, with the rest of the form kept.
- **Abandoned checkouts free their slot automatically.** `StaleBookingCleanupService` runs every
  **5 minutes**, finds `Pending` bookings older than **15 minutes** with no completed payment, flips
  them to **`Abandoned`** and releases their slots. Without this, a customer who opened Stripe and
  walked away would lock an hour forever.
- **A payment page is closed at Stripe before its hour goes back on sale**
  (`PaymentsService.CloseCheckoutsAsync`). The sweep does it before it drops a booking, an admin's
  "Cancel" does it for a booking still waiting for its deposit, and "Retry Payment" does it to the
  earlier page before opening a new one. Three answers are possible: closed, and the booking is
  dropped; **paid in the moment before**, and the booking is confirmed and keeps its hour; Stripe
  not reached, and the sweep leaves the booking alone until its next run. An admin's "Cancel" that
  finds the page paid changes nothing and says the customer has just paid; one that cannot reach
  Stripe cancels all the same. Stripe will not let a page end sooner than 30 minutes by itself,
  which is why the site closes it.
- **Money never switches a booking back on.** If a deposit still arrives for a booking that was
  dropped or cancelled, it is written on the job, the booking stays as it was, and the company
  gets an email headed "Action needed": ring the customer, then write the job in again or send
  the deposit back in Stripe. The customer is emailed nothing; their page says the company will
  be in touch. The site closes payment pages itself (above), so this should all but never happen.
- **A refused call to the webhook is logged** (`A call to the Stripe webhook was refused`) and
  answered with a bare 400. If that line appears for Stripe's own calls, the webhook secret on the
  server does not match the one on the webhook's page in Stripe, and paid deposits are being heard
  of only when the customer comes back.
- **An email that cannot be sent never undoes what it was about.** Each of the three booking
  emails (deposit paid to the customer, deposit paid to the company, technician picked) goes out
  after its save and through `TrySendEmailAsync`, which logs a failure (`Email not sent: deposit
  paid, to the customer`) and carries on. Before `PROJECT_STATE.md` Section 3cb a failed send
  showed the customer an error page on the way back from paying. The paid-deposit notice to the
  company has the customer as its Reply-To. When the technician email fails, the admin's page
  says so (step 3). Since `PROJECT_STATE.md` Section 3cq every one of them that fails, the notice
  of money for a booking not held too, leaves a line in the job's history and is listed on the
  admin dashboard for a week, with a link to the job (`WORKFLOW_EMAIL.md`).
- **One reference, eight characters.** A booking's id is 36 characters; wherever a person reads
  it (both emails' "Booking Reference", the customer's confirmation page, the admin list and
  page, the Stripe payment line) it is the first eight in capitals, `#A7C30F12`, from
  `BookingReference.Short`. The search box on the admin list finds a booking by it.
- **Times an admin reads are UK times.** When a booking came in is saved in UTC and shown through
  `UkTime.FromUtc`. A slot's own start and end are saved as the UK clock time they were made for
  and are shown as they are.
- **A form that comes back opens where the customer left it.** Whatever sent it back (a field the
  rules refuse, a postcode we do not cover, a photo too large, the person check), the page opens on
  the day of the slot they had chosen and its script picks that slot again if it is still free
  (`IAvailabilityService.GetSlotDateAsync`, the form's `data-kept-slot-id`, read by `wwwroot/js/booking.js`). The one exception is a slot
  somebody else took meanwhile: it is cleared, and the customer picks another.
- **Photos never cost a booking.** A photo the site does not take (more than 5, over 15 MB, not
  JPEG/PNG/WEBP) brings the form back with the reason. If storage itself cannot be reached, the
  booking is taken without its photos and the failure is logged.
- **What the customer typed reaches an email as text.** The emails are HTML built as strings;
  names, the address and the rest go through `EmailText.Encode` first.

**Code:** `BookingsService.CreateBookingAsync`, `Controllers/BookingController.cs`,
`Controllers/PaymentController.cs`, `PaymentsService`,
`BackgroundServices/StaleBookingCleanupService.cs`.

---

## Step 2, the other way — The admin writes the job in

For a job that did not come through the website: by phone, WhatsApp, an enquiry or an agency.
**`/Administration/Bookings`** → **Write a job in** (the same button is on a day in the calendar).

| Field | Rule |
| --- | --- |
| First name, phone number | required |
| Day, time | required: a job has a day and an hour |
| Came from | Phone, WhatsApp, Enquiry, Agency or Other. Never "Website": the site makes those itself |
| Last name, email, address, service, what the job is | optional |
| How they heard about us | optional, the same answers as the website's menu, or "Not said". Ask on the phone |

What makes it different from a website booking, each on purpose:

- **It is a job from the start**: "Booked", with no deposit to wait for. It is saved as
  `Approved`, never `Pending`, so the sweep that abandons unpaid website bookings after fifteen
  minutes cannot pick it up.
- **It takes no slot.** The hour stays on sale until the admin blocks it in the calendar. An hour
  is a start time; how long the job really takes, and so which further hours to block, is the
  admin's call.
- **Nobody is emailed until a technician is picked.** Writing the job in sends nothing: the day,
  the hour and what the job is are often still being agreed. From the technician on it goes the
  way a website booking does: the customer is emailed the technician's name and number, and later
  the invoice. A job with no email address gets neither, and the admin tells the customer
  (`PROJECT_STATE.md` Section 3dt).
- **The time is not promised.** Only a deposit promises the time, and a deposit is only paid on
  the website. A customer who wants a promised time is guided through the booking page.
- **A service is optional.** Picked, its price becomes the job's estimate; left out, the job has
  no price until the final one is typed in.

**From an enquiry**: the enquiry's page has **Make this a job**, which opens the form with the
name, phone number, email, message and the visitor's answer to "How did you hear about us?" filled
in and "Enquiry" picked. An enquiry has one name box;
its first word is taken as the first name. The enquiry itself stays where it is.

A box typed wrongly is put right afterwards with **Edit the Details** on the job's page (see
"Editing the details" below); the day and time, with **Move**.

**How customers heard about us.** Every job keeps its answer (`Booking.HeardAbout`), shown on the
job's page under "Came From". *Not the same thing:* "Came from" is the way the job reached us (the
website, the phone), "Heard about us from" is what made the customer look for us. The dashboard's
table "How Customers Heard About Us" counts the answers of the enquiries and of the jobs (cancelled
ones too) in two columns, each answer with its line, a nought included; its menu picks the last
30 days (the default) or all time (`?heardAbout=all`). The two columns are counted apart: an
enquiry that is made a job is in both, so they are never added up. Whatever came in before the
question was first asked, on 12 Nov 2026, is "Not said".

**Code:** `JobsService.CreateWrittenInJobAsync`, `JobInputModel`,
`BookingsController.Create`, `Areas/Administration/Views/Bookings/Create.cshtml`.

---

## Step 3 — The admin picks a technician

**This is the only place a technician is ever assigned.** Open the job at
**`/Administration/Bookings`** → **Open** → *Technician* → pick from the dropdown →
**Update Assignment**. The job's own details then show the technician and the number to reach
them on.

**Saving a new technician emails the customer**, on a website booking and on a written-in job
alike: "Your technician for your Plumbing Handyman Surrey booking", with the name, a tappable
`tel:` link, the day and time, the service and the address (each of the last two left out when
the job has none). The name is the first name alone when the roster entry has no last name
(`WORKFLOW_TECHNICIANS.md`). The page then says what happened, in a line at the top:

| What the admin did | What the page answers | Email to the customer |
| --- | --- | --- |
| Picked a technician | *"{name} is now the technician for this job. The customer has been emailed the name and phone number."* | sent |
| Picked one, and the email failed | *"{name} is now the technician for this job, but the email to the customer could not be sent. Please give them the name and phone number yourself."* | not sent; the technician is saved |
| Picked one on a job with no email address (only a written-in job can have none) | *"{name} is now the technician for this job. This job has no email address: please tell the customer yourself who is coming."* | none |
| Picked a different technician | the first line again, with the new name | sent again, with the new name |
| Saved the form as it stood | *"Nothing was changed: {name} was already the technician. No email was sent."* | none |
| Chose **`-- Unassigned --`** | *"This job has no technician now. The customer has not been emailed about it."* | none |

**The dropdown is there only while the job is on.** For a website booking that means once the
deposit is paid: an unpaid one is dropped after fifteen minutes, so there is no job to send anyone
to, and the page shows *"A technician can be picked once the deposit is paid."* in its place. A
written-in job has the dropdown from the start. A job that is done, cancelled or abandoned has
none.

The list at `/Administration/Bookings` counts the jobs this step is waiting on: the middle card,
**Waiting for a Technician**, is every job that is on with nobody on it, and those rows read
"Needs one" in the Technician column. The dashboard has a card with the same figure, worked out
from the same list, so the two cannot disagree.

The roster behind that dropdown is managed at **`/Administration/Technicians`** — add, edit,
activate/deactivate, delete. You can add a technician on the fly and assign them immediately.

### Roster rules

| Action | Behaviour |
| --- | --- |
| **Deactivate** (`IsActive` off) | The normal way to retire someone. They disappear from pickers for new assignments, but existing jobs keep them and their history is intact. |
| **Delete** | Allowed **only** for a technician with zero jobs — for a row created in error. The button is hidden and the action refused otherwise. |
| Assigned, then deactivated | Still shown in that job's dropdown, labelled **"(inactive)"**, and stays selected. Without this the form would quietly unassign them on the next save. |
| **`-- Unassigned --`** | Clears the assignment. The customer is not emailed. |

Phone number is required on the form even though the column is nullable — it is what the customer
is emailed when the technician is picked, so a roster entry without one is not useful.

### For developers: where the assignment lives

`Booking.TechnicianId` is the **single** home of "who does this job". `AvailabilitySlot` carries no
technician and must not be given one again. That duplication previously existed and caused two real
bugs: a stale second copy that drifted out of sync, and a reschedule path that silently wiped the
admin's assignment by copying from the destination slot. Moving a job explicitly preserves its
technician — a different hour does not change who is doing it.

**Code:** `Areas/Administration/Controllers/TechniciansController.cs`, `TechniciansService`,
`JobsService.AssignTechnicianAsync`, `HandyFix.Common/BookingRules.cs`,
`Areas/Administration/Views/Bookings/Details.cshtml`.

---

## Step 4 — Done, the invoice, and the money

**Mark as Done** asks for the **final price**. The line under the button reads *"Enter the final
total for the job + materials cost if any (minimum 1 hour, then billed in 30-minute blocks). This
is the final price that will be invoiced to the customer!"* Until it is typed in the
page shows an estimate (the service's price) and no job can be "Paid in full".

Under the money list, a done job's page reads in the order the work goes: **1. Invoice**, then
**2. Payment**.

**1. Invoice (`#job-invoice`)** appears once the job is marked as done. Its *Work done* box opens
with the job's service already in it; the admin adds the hours and any materials and presses
**Email to Customer** (or **Download PDF**). The unpaid invoice is due on completion (same day as
the invoice date) and includes a direct online payment link (`/Payment/Invoice/{bookingId}`) with
an optional technician tip, plus the company's bank transfer details (`Invoice:PaymentDetails`).

**2. Payment (`#job-payment`)** stays closed on a done job until its invoice is made, by the email
or the download, and says *"Send the invoice first."* The rule is on the server too
(`BookingRules.CanTakePayment`), so a page left open in another tab cannot write a payment first.
A job that is booked and not done yet has no invoice, and takes a payment as before.

**Paid through the link**, the site writes the payment in the money list by itself: a card line
reading *"Card, invoice paid online"*, with any tip beside it and not counted towards the job. The
job shows *Paid in full*, the invoice marked **PAID IN FULL** is emailed to the customer, and the
company gets an "Invoice Paid Online" notice saying how much tip to pass on. As with the deposit,
the site writes it only once Stripe itself says the page was paid, whether Stripe's message or the
customer's return gets there first. A second payment page closes the first, so the balance cannot
be paid twice.

**Paid by bank transfer or in cash**, the admin records it with **Add Payment** once the money is
confirmed: pressing it is the admin's word that the money came. When that payment makes the job
*Paid in full*, the invoice marked **PAID IN FULL** is emailed to the customer by itself, as after
an online payment, and the message at the top says so. A job with no email address says to
download the invoice instead. A part payment sends nothing by itself; **Email to Customer** sends
the invoice with what is left.

**The money list** has one line per payment, and under it the final price, what has been paid and
what is still owed:

| Line | Where it comes from |
| --- | --- |
| *Deposit, card on the website* | Written by the site when the deposit is paid. It cannot be taken off. |
| *Card*, *Cash*, *Bank transfer* | Written by the admin: **Add Payment**, with the amount and how it was paid. The box starts at what is still owed. A line typed by mistake has a **Take off** button. |

A payment can be written on a job that is on, or done once its invoice is made; not on one that is
cancelled or abandoned, and not on a website booking before its deposit, which is paid on the
website and nowhere else.
The final price of a done job can be put right afterwards (**Change the Final Price**).

**Code:** `JobsService.CompleteBookingAsync` / `ChangeFinalPriceAsync`,
`PaymentsService.AddPaymentAsync` / `RemovePaymentAsync` / `GetMoneyListAsync`,
`HandyFix.Common/PaymentMethods.cs`.

---

## On the way — editing the details, cancelling, moving, notes, history

### Editing the details

**Edit the Details**, in the job's own details card, opens a form filled in with what the job
holds now: the first and last name, the phone number, the email, the address, the service and
what the job is. The admin changes the box that is wrong and saves.

| Rule | Why |
| --- | --- |
| **The day and time are not on the form.** | "Move" changes them and looks after the calendar. A second way to change the time would let the job and the calendar disagree. |
| **A job that is booked or done can be edited; a cancelled or abandoned one cannot.** | A wrong phone number matters until the job is paid for, and a wrong address after that. A job that fell away is a record of what happened. |
| **A website booking keeps an email, and stays a website booking.** | The site emails that customer, so the email cannot be left empty. Its form has no "Came from" box, and one sent anyway is ignored. A written-in job's email stays optional, and where it came from can be changed to anything but "Website". |
| **Saving sends no email**, whatever changed. | When it is a website booking's email that changed, the line the admin is left with says the earlier emails went to the old address. If a technician is already picked it says how to send their name again: set the technician to "Unassigned", save, then pick them again. Picking the same technician a second time sends nothing. |
| **A new service changes the estimate** to that service's price. Taking the service off takes the estimate off. | The service's price is what the estimate is. The final price and the payments were typed in or paid for the job itself, and are left alone. |
| **A service no longer on the list stays on the job** when other boxes are saved. | A job booked with a service that was deleted or switched off since shows it as *"The service it has now (no longer offered)"*, already picked. Without that the list would open on "Not picked" and correcting a phone number would take the service off the job. |
| **Saved as it stands, nothing changes** and no history line is written. | The page says *"Nothing was changed: the details are as they were."* A box counts as changed only when its words do: spaces at its end, or line breaks written another way, are not a change, and a description that was not changed stays exactly as the customer typed it. |

**The history line keeps what each box held before**, because the page shows what it holds now:
*"Details changed. Phone number was 07700 900456. Address was not written down."* A correction
that was itself wrong can be undone from it. A name, a number or an address is kept up to 80
characters; a rewritten description gets what is left of the line, which holds 700.

**The boxes and their rules are shared with "Write a job in"**: `JobDetailsInputModel` holds them
for both forms, and the two partial views `_JobCustomerFields` and `_JobWorkFields` draw them for
both pages, so the two cannot come to disagree about what a name or a phone number may be.

**Code:** `JobsService.EditDetailsAsync`, `BookingRules.CanEditDetails`,
`JobEditInputModel`, `BookingsController.Edit`,
`Areas/Administration/Views/Bookings/Edit.cshtml`, `JobHistory.Was`.

### Cancelling

**Cancel the Job** opens a box for the reason, which is required. The job is then "Cancelled" and:

- **keeps its day and hour and the reason.** A cancelled booking used to lose its date, because
  the time lived on the slot it gave back; the list showed "Jan 01, 0001" for it. A job now keeps
  its own copy (`Booking.ScheduledStart`). A booking cancelled or abandoned before
  `PROJECT_STATE.md` Section 3ce reads "No date kept": its date is gone.
- **gives its hour back**, if it held one.
- **sends no email and refunds nothing.** The line the admin is left with says so. The 24-hour
  rule (Terms) decides whether the deposit goes back; the refund is made by hand in Stripe.
- **gets a "Deposit refunded" tick**, where a deposit was paid. Ticked once the money has gone
  back, it turns the money label to "Deposit refunded" and takes the deposit out of the money in.

A job that is done, cancelled or abandoned cannot be cancelled; a "Cancel" sent from a page opened
before then changes nothing and says so.

### Moving

**Move to Another Day or Time** takes a new day and a new time. What happens in the calendar
depends on where the job came from, and the line the page answers with says which:

| The job | Its old hour | Its new hour |
| --- | --- | --- |
| A website booking | goes back on sale | comes off sale, if the calendar has it free |
| A website booking, to an hour that is blocked, taken, or not in the calendar | goes back on sale | nothing is taken off sale; the page says to check that day |
| A written-in job | it held none | nothing changes; the admin blocks by hand |

The two steps happen together or not at all. The technician stays. The customer is not emailed.
Only a job that is on can be moved.

### Notes

A box on every job for anything worth knowing next time. **Only the admin sees it**: it is on no
page a customer can open and in no email.

### History

Every change adds a line at the foot of the job's page, oldest first: booked or written in, the
deposit, the technician, details changed, moved, done, each payment, cancelled, the refund tick. A line is written
by the same code that makes the change (`JobHistory`), and nothing ever edits or deletes one. A
job made before this has no lines for what happened before.

**Code:** `JobsService.CancelBookingAsync` / `MoveBookingAsync` / `SaveNotesAsync` /
`GetHistoryAsync`, `PaymentsService.SetDepositRefundedAsync`,
`Services/Data/Common/JobHistory.cs`, `BookingHistoryEntry`.

---

## Quick troubleshooting

| Symptom | Cause |
| --- | --- |
| Customers see no available dates at all | No capacity generated. Go to the Calendar and generate a range. |
| A date shows nothing but neighbouring dates work | It's a Sunday (never generated), or every slot is booked/blocked. |
| Today, or tomorrow in the evening, shows "Online booking for this day has closed" | Expected: a day is sold online until 8pm of the day before (step 2, "Which days are sold online"). A job for that day is taken by phone and written in. |
| The technician dropdown is empty | No active technicians. Add one at `/Administration/Technicians`. |
| A technician can't be deleted | They have bookings. Deactivate instead — that's the intended retire path. |
| A job's page has no technician dropdown | It is a website booking whose deposit is not paid yet, or the job is done, cancelled or abandoned. The line under "Technician" says which. |
| An hour is still on sale though a job is written in at it | Expected: a written-in job takes no slot. Block the hour in the calendar; the slot's own line says which job is at it. |
| A phone number, a name or an address on a job is wrong | **Edit the Details** on the job's page. The history keeps what it was before. |
| A job's page has no "Edit the Details" button | The job is cancelled or abandoned, and keeps the details it ended with. |
| The edit form's service list shows "The service it has now (no longer offered)" | The job was booked with a service that was deleted or switched off since. Leave it picked to keep it; pick another to change it. |
| A cancelled job reads "No date kept" | It was cancelled or abandoned before jobs kept their own date. Nothing can bring it back. |
| A job says "Part paid" | Money has come in and more is owed, or the final price has not been typed in yet. "Paid in full" needs a final price. |
| The customer of a written-in job got no email | None is sent when the job is written in. The first goes when a technician is picked, and only to a job with an email address: add it with Edit the Details, then set the technician to "Unassigned", save, and pick them again. |
| A moved website booking's new hour is still on sale | The calendar had no free slot at that time (none exists there, or it was blocked or taken). The page said so when it was moved. Block it by hand if it should be. |
| The customer says no email named their technician | None is sent until a technician is picked on the booking's page. If one was picked and the page answered "the email to the customer could not be sent", tell the customer yourself and see the next row. |
| A customer says no email arrived | The job's history says if it could not be sent, and so does the dashboard for a week. The booking itself is unaffected. For why, look in the application log for `Email not sent`; the usual causes are a sender address Brevo has not verified, or a wrong API key. |
| A slot is stuck as booked with no real customer | Wait up to 5 minutes for the cleanup sweep, or Release it manually on the Calendar. |
| A customer in our area is told "we don't take online bookings for RG1 yet" | The district is past the 15 miles and no service area lists it. To take it, add it to the nearest area's Postcode Districts at `/Administration/ServiceAreas`. |
| The Proceed to Payment button stays grey | A field is empty, the description is under 20 characters, or the postcode is outside the districts we cover (its notice says so). |

---

## Related

- Architectural history and the reasoning behind these decisions: `PROJECT_STATE.md` Section 3r, plus Section 5
  ("Capacity and assignment are separate concerns", "Read paths must not write").
- Adding a service area: `docs/WORKFLOW_SERVICE_AREAS.md`.
