using MediatorSite.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;
using MediatorSite.Utilities;

namespace MediatorSite.Pages;

public class IndexModel : PageModel
{
    private const string SlotTakenMessage = "Выбранное время уже занято. Пожалуйста, выберите другой слот.";

    private readonly AppDbContext _context;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<IndexModel> _logger;

    public IndexModel(
        AppDbContext context,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<IndexModel> logger)
    {
        _context = context;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    [BindProperty]
    public BookingInput Input { get; set; } = new();

    [BindProperty]
    public string SelectedDate { get; set; } = string.Empty;

    [BindProperty]
    public string SelectedTime { get; set; } = string.Empty;

    public async Task OnGetAsync()
    {
        var takenBookings = await _context.Bookings
            .Where(b => b.BookingDate >= DateTime.Today)
            .Select(b => b.BookingDate.ToString("yyyy-MM-dd HH:mm"))
            .ToListAsync();

        ViewData["TakenSlots"] = JsonSerializer.Serialize(takenBookings);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        // The form is commented out in Index.cshtml so that the site collects no personal data.
        // Hiding it is not enough: without this check a direct request would still be saved.
        if (!_configuration.GetValue<bool>("Booking:Enabled"))
        {
            return NotFound();
        }

        if (!DateTime.TryParseExact($"{SelectedDate} {SelectedTime}", "yyyy-MM-dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime bookingDate))
        {
            ModelState.AddModelError(string.Empty, "Выберите дату и время встречи.");
        }
        else if (await _context.Bookings.AnyAsync(b => b.BookingDate == bookingDate))
        {
            ModelState.AddModelError(string.Empty, SlotTakenMessage);
        }

        if (!ModelState.IsValid)
        {
            _logger.LogWarning("Форма записи не прошла валидацию.");
            await OnGetAsync();
            return Page();
        }

        var booking = new Booking
        {
            CustomerName = Input.CustomerName,
            Phone = Input.Phone,
            SpecialRequests = Input.SpecialRequests,
            BookingDate = bookingDate
        };

        _context.Bookings.Add(booking);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException
        {
            SqliteExtendedErrorCode: SQLitePCL.raw.SQLITE_CONSTRAINT_UNIQUE
        })
        {
            // Another visitor took the slot between the check above and the save.
            _logger.LogWarning("Слот {BookingDate} заняли одновременно с этой заявкой.", bookingDate);
            ModelState.AddModelError(string.Empty, SlotTakenMessage);
            await OnGetAsync();
            return Page();
        }

        _logger.LogInformation("Новая заявка #{BookingId} успешно сохранена в БД.", booking.BookingId);

        await SendTelegramNotificationAsync(booking);

        TempData["SuccessMessage"] = "Ваша заявка успешно отправлена! Мы свяжемся с вами в ближайшее время.";

        return RedirectToPage("./Index");
    }

    private async Task SendTelegramNotificationAsync(Booking booking)
    {
        string botToken = _configuration["TelegramSettings:BotToken"]!;
        string chatId = _configuration["TelegramSettings:ChatId"]!;

       
        string cleanPhone = new string((booking.Phone ?? "").Where(char.IsDigit).ToArray());
        if (cleanPhone.Length == 11 && cleanPhone.StartsWith("8"))
        {
            cleanPhone = "7" + cleanPhone.Substring(1);
        }

        string name = MarkdownSanitizer.Sanitize(booking.CustomerName);
        string phone = MarkdownSanitizer.Sanitize(booking.Phone);
        string comments = MarkdownSanitizer.Sanitize(booking.SpecialRequests ?? "Не указан");


        string message = $" *Новая запись на консультацию!*\n\n" +
                         $" *Имя:* {name}\n" +
                         $" *Телефон:* {phone}\n" +
                         $" *Дата и время:* {booking.BookingDate:dd.MM.yyyy HH:mm}\n" +
                         $" *Комментарий:* {comments}";

        string url = $"https://api.telegram.org/bot{botToken}/sendMessage";

        
        var buttons = new List<object>();
        if (cleanPhone.Length >= 7)
        {
            buttons.Add(new { text = " Написать в WhatsApp", url = $"https://wa.me/{cleanPhone}" });
        }

        var payload = new
        {
            chat_id = chatId,
            text = message,
            parse_mode = "Markdown",
            reply_markup = buttons.Any() ? new { inline_keyboard = new[] { buttons.ToArray() } } : null
        };

        try
        {
            var client = _httpClientFactory.CreateClient();
            var response = await client.PostAsJsonAsync(url, payload);

            if (!response.IsSuccessStatusCode)
            {
                string errorText = await response.Content.ReadAsStringAsync();
                _logger.LogError("Telegram API вернул ошибку: {StatusCode} - {ErrorText}", response.StatusCode, errorText);
            }
            else
            {
                _logger.LogInformation("Уведомление о заявке успешно отправлено в Telegram.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка при отправке запроса к Telegram API.");
        }
    }
}
