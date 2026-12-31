# MediatorSite

A website for a private mediation practice, built with **C#** and **ASP.NET Core** Razor Pages. It includes appointment booking with double-booking protection, Telegram notifications and an admin page.

**Live site:** <https://yulia-mediator.ru/> (in Russian)

![Home page of the site: the headline, a sign-up button and the navigation menu](docs/home.png)

> **Online booking is currently switched off.** The public site collects no personal data because of Russian personal data law, so visitors get in touch through messengers instead. The booking code is complete and covered by tests. See [Switching booking on](#switching-booking-on).

## Features

* **Booking:** a form with a date picker and time slots. Slots that are already taken cannot be selected.
* **Telegram notifications:** each new request is sent to the site owner through the Telegram Bot API, with a button for replying in WhatsApp.
* **Admin page:** password-protected, for viewing requests, changing their status and deleting them.

## Tech stack

* .NET 9, ASP.NET Core Razor Pages
* Entity Framework Core with SQLite; migrations run at startup
* xUnit and `WebApplicationFactory` for tests
* GitHub Actions, Docker, Render

## Design decisions

* **No double bookings:** the code checks whether a slot is free, and a unique index in the database has the last word. If two visitors take the same slot at the same moment, one gets it and the other sees a clear message.
* **No mass assignment:** the form binds to `BookingInput`, which holds only the fields a visitor may fill in. A crafted request cannot set the status or ID of a booking.
* **Off means off:** while booking is disabled, the server answers booking requests with 404. Hiding the form alone would still let direct requests through.
* **Safe migration:** the migration that adds the unique index keeps older duplicate bookings instead of deleting them or failing.
* **Secrets:** the bot token and the admin password come from configuration and are not stored in the repository.

## Running locally

You need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

1. Copy `appsettings.Example.json` to `appsettings.json`. Git ignores the copy.
2. Set `AdminSettings:Password` to open the admin page at `/Admin`.
3. Start the site:

```bash
dotnet run
```

It opens at <http://localhost:5216>. The SQLite database is created on the first start.

| Setting | Purpose |
|---|---|
| `AdminSettings:Password` | Password for `/Admin` |
| `Booking:Enabled` | Accepts booking requests when `true`; off by default |
| `TelegramSettings:BotToken`, `TelegramSettings:ChatId` | Where notifications are sent |
| `ConnectionStrings:DefaultConnection` | SQLite connection string; `Data Source=mediator.db` by default |

On a server, set them as environment variables with a double underscore, for example `Booking__Enabled`.

### Switching booking on

1. Uncomment the `booking-form` section in `Pages/Index.cshtml`.
2. Set `Booking:Enabled` to `true`.

## Tests

```bash
dotnet test
```

The integration tests run the whole site on a temporary SQLite database, with Telegram replaced by a stub. They cover:

* saving a valid booking and rejecting a taken slot or a missing time
* ten simultaneous requests for one slot, of which only one succeeds
* attempts to set the status, ID or date of a booking through extra form fields
* booking being off by default
* the message shown for a wrong admin password
* the unique index migration on a database that already has duplicates

Unit tests check that user input is escaped before it goes into a Telegram message.

## CI and deployment

* **GitHub Actions** builds the solution and runs the tests on every push to `main`.
* **Render** builds the multi-stage `Dockerfile`, which runs the tests again before publishing. A failing test stops the deployment.

## Project structure

* `Pages/`: the public page, the admin page and the layout
* `Models/`: the EF Core context, the `Booking` entity and the `BookingInput` form model
* `Migrations/`: database migrations
* `Utilities/`: `MarkdownSanitizer` for Telegram messages
* `MediatorSite.Tests/`: unit and integration tests
