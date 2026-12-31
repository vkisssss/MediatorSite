using System.Net;
using System.Text.RegularExpressions;
using MediatorSite.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace MediatorSite.Tests;

/// <summary>
/// Runs the real site on its own temporary SQLite file. Nothing is sent to Telegram.
/// </summary>
public sealed class SiteFactory : WebApplicationFactory<Program>
{
    public const string AdminPassword = "test-password";

    /// <summary>Null leaves the setting out, as on the public site.</summary>
    public bool? BookingEnabled { get; init; } = true;

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mediator-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_databasePath}");
        builder.UseSetting("AdminSettings:Password", AdminPassword);
        if (BookingEnabled is { } enabled)
        {
            builder.UseSetting("Booking:Enabled", enabled.ToString());
        }

        builder.ConfigureTestServices(services =>
            services.AddSingleton<IHttpClientFactory, OfflineHttpClientFactory>());
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    public T Query<T>(Func<AppDbContext, T> query)
    {
        using var scope = Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    // The token comes from the admin page: the booking form is commented out on the main page,
    // but its handler still answers, and a token is valid for every page.
    public static async Task<string> GetTokenAsync(HttpClient browser)
    {
        var html = await browser.GetStringAsync("/Admin");
        return Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }

    private sealed class OfflineHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new OkHandler());
    }

    private sealed class OkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }
}
