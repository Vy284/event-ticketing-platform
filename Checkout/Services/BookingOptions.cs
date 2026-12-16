namespace Checkout.Services;

public class BookingOptions
{
    public const string Section = "Booking";
    public int ReservationMinutes { get; set; } = 10;
    public int MaxTicketsPerBuyer { get; set; } = 5;     // đổi tên từ MaxTicketsPerType (đúng spec)
    public int CancelBeforeHours { get; set; } = 24;
    public int CheckInOpenBeforeHours { get; set; } = 2;
    public int ReminderBeforeHours { get; set; } = 24;
    public bool EnableFakeGateway { get; set; } = true;
}