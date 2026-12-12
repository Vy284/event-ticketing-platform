namespace Checkout.Services;

public class BookingOptions
{
    public const string Section = "Booking";
    public int ReservationMinutes { get; set; } = 10;
    public int MaxTicketsPerType { get; set; } = 5;
    public int CancelBeforeHours { get; set; } = 24;
    public int CheckInOpenBeforeHours { get; set; } = 2;
    public int ReminderBeforeHours { get; set; } = 24;
}