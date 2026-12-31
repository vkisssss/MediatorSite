using System.Net;
using MediatorSite.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediatorSite.Tests;

public sealed class BookingTests : IDisposable
{
    private readonly SiteFactory _site = new();

    public void Dispose() => _site.Dispose();

    [Fact]
    public async Task ValidRequest_IsSaved()
    {
        var response = await BookAsync();

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var booking = Assert.Single(SavedBookings());
        Assert.Equal("Test Visitor", booking.CustomerName);
        Assert.Equal(new DateTime(2030, 1, 15, 9, 0, 0), booking.BookingDate);
        Assert.Equal("Новая", booking.Status);
    }

    [Theory]
    [InlineData("Input")]
    [InlineData("Booking")]
    public async Task ExtraFields_CannotSetStatusOrId(string prefix)
    {
        await BookAsync(extra: new()
        {
            [$"{prefix}.Status"] = "Завершена",
            [$"{prefix}.BookingId"] = "777",
            [$"{prefix}.BookingDate"] = "2031-01-01 09:00"
        });

        var booking = Assert.Single(SavedBookings());
        Assert.Equal("Новая", booking.Status);
        Assert.NotEqual(777, booking.BookingId);
        Assert.Equal(new DateTime(2030, 1, 15, 9, 0, 0), booking.BookingDate);
    }

    [Fact]
    public async Task BookingIsOffByDefault_NothingIsSaved()
    {
        using var site = new SiteFactory { BookingEnabled = null };
        var browser = site.CreateBrowser();

        var response = await PostAsync(browser, await SiteFactory.GetTokenAsync(browser));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, site.Query(db => db.Bookings.Count()));
    }

    [Fact]
    public async Task TakenSlot_IsRejected()
    {
        await BookAsync();
        var second = await BookAsync();

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Single(SavedBookings());
    }

    [Fact]
    public async Task SimultaneousRequests_OnlyOneGetsTheSlot()
    {
        var browser = _site.CreateBrowser();
        var token = await SiteFactory.GetTokenAsync(browser);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostAsync(browser, token)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Redirect);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Single(SavedBookings());
    }

    [Theory]
    [InlineData("2030-01-15", "")]
    [InlineData("", "09:00")]
    [InlineData("not-a-date", "09:00")]
    public async Task MissingOrInvalidTime_IsRejected(string date, string time)
    {
        var response = await BookAsync(date, time);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(SavedBookings());
    }

    [Fact]
    public async Task WrongAdminPassword_ShowsReadableMessage()
    {
        var browser = _site.CreateBrowser();
        var token = await SiteFactory.GetTokenAsync(browser);

        var response = await browser.PostAsync("/Admin", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["password"] = "wrong"
        }));

        Assert.Contains("Неверный пароль!", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public void UniqueIndexMigration_KeepsOldDuplicates()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mediator-{Guid.NewGuid():N}.db");
        try
        {
            // Pooling is off so that the file can be deleted at the end.
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={path};Pooling=False").Options;
            using var db = new AppDbContext(options);
            db.GetService<IMigrator>().Migrate("AddStatusToBooking");
            for (var i = 0; i < 3; i++)
            {
                db.Database.ExecuteSqlRaw(
                    "INSERT INTO Bookings (CustomerName, BookingDate, Phone, Status) " +
                    "VALUES ('Old', '2030-01-15 09:00:00', '+420000000000', 'Новая')");
            }

            db.Database.Migrate();

            var dates = db.Bookings.OrderBy(b => b.BookingId).Select(b => b.BookingDate).ToList();
            Assert.Equal(3, dates.Count);
            Assert.Equal(new DateTime(2030, 1, 15, 9, 0, 0), dates[0]);
            Assert.All(dates, d => Assert.Equal("2030-01-15 09:00", d.ToString("yyyy-MM-dd HH:mm")));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private List<Booking> SavedBookings() => _site.Query(db => db.Bookings.AsNoTracking().ToList());

    private async Task<HttpResponseMessage> BookAsync(
        string date = "2030-01-15", string time = "09:00", Dictionary<string, string>? extra = null)
    {
        var browser = _site.CreateBrowser();
        return await PostAsync(browser, await SiteFactory.GetTokenAsync(browser), date, time, extra);
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient browser, string token, string date = "2030-01-15", string time = "09:00",
        Dictionary<string, string>? extra = null)
    {
        var form = new Dictionary<string, string>(extra ?? [])
        {
            ["__RequestVerificationToken"] = token,
            ["Input.CustomerName"] = "Test Visitor",
            ["Input.Phone"] = "+420 123 456 789",
            ["SelectedDate"] = date,
            ["SelectedTime"] = time
        };
        return browser.PostAsync("/", new FormUrlEncodedContent(form));
    }
}
