namespace Checkout.Services;

public class EmailOptions
{
    public const string Section = "Email";

    public string Host { get; set; } = string.Empty;          // ví dụ smtp.gmail.com; để trống = chưa cấu hình, không gửi mail
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;              // false cho SMTP giả lập cục bộ không mã hóa
    public string User { get; set; } = string.Empty;           // đặt trong user-secrets, không đưa lên Git
    public string Password { get; set; } = string.Empty;       // đặt trong user-secrets, không đưa lên Git
    public string FromAddress { get; set; } = string.Empty;    // trống thì dùng User
    public string FromName { get; set; } = "Ticketly";
    public string BaseUrl { get; set; } = string.Empty;        // ví dụ https://localhost:7123, dùng làm link trong mail; trống thì bỏ link
}
