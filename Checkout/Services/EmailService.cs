using System.Net;
using Checkout.Data;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using MailKit;

namespace Checkout.Services;

public class EmailService : IEmailService
{
    private readonly ApplicationDbContext _db;
    private readonly IQrService _qr;
    private readonly EmailOptions _opt;
    private readonly ILogger<EmailService> _log;

    public EmailService(ApplicationDbContext db, IQrService qr, IOptions<EmailOptions> opt, ILogger<EmailService> log)
    {
        _db = db; _qr = qr; _opt = opt.Value; _log = log;
    }

    // ===== 1. Xác nhận đơn (kèm ảnh QR của từng vé) =====
    public async Task SendOrderConfirmationAsync(int orderId)
    {
        var order = await LoadOrderAsync(orderId);
        if (order == null) return;

        var tickets = order.Tickets.Where(t => t.Status != TicketStatus.Cancelled).ToList();
        var files = tickets
            .Select(t => ($"ve-{Short(t.TicketCode)}.png", _qr.GeneratePng(t.TicketCode)))
            .ToList();

        var items = string.Join("", order.Items.Select(i =>
            $"<tr><td>{H(i.TicketType.Name)}</td><td align=\"center\">{i.Quantity}</td><td align=\"right\">{Money(i.UnitPrice)}</td></tr>"));
        var codes = string.Join("", tickets.Select(t =>
            $"<li>{H(t.TicketType.Name)}: <code>{H(t.TicketCode)}</code></li>"));

        var inner =
            $"<p>Xin chào <b>{H(order.Buyer.FullName)}</b>, đơn hàng <b>{H(order.OrderCode)}</b> đã được thanh toán thành công.</p>" +
            $"<p><b>{H(order.Event.Title)}</b><br/>{When(order.Event.StartTime)} · {H(order.Event.Location)}</p>" +
            "<table cellpadding=\"6\" style=\"border-collapse:collapse;width:100%\" border=\"1\">" +
            "<tr><th align=\"left\">Loại vé</th><th>SL</th><th align=\"right\">Đơn giá</th></tr>" + items + "</table>" +
            $"<p>Tổng tiền: <b>{Money(order.TotalAmount)}</b></p>" +
            "<p>Mã vé (ảnh QR đính kèm theo từng vé, đưa cho nhân viên soát vé quét khi vào cổng):</p>" +
            $"<ul>{codes}</ul>" +
            Link("/MyTickets/Orders", "Xem vé của tôi");

        await SendAsync(order.Buyer.Email, order.Buyer.FullName,
            $"[Ticketly] Vé của bạn: {order.Event.Title}", Wrap("Đặt vé thành công", inner), files);
    }

    // ===== 2. Báo sự kiện bị hủy: mỗi người mua nhận đúng một mail =====
    public async Task SendEventCancelledAsync(IEnumerable<int> orderIds)
    {
        var ids = orderIds.Distinct().ToList();
        if (ids.Count == 0) return;

        var orders = await _db.Orders.AsNoTracking()
            .Include(o => o.Buyer).Include(o => o.Event)
            .Where(o => ids.Contains(o.Id))
            .ToListAsync();

        foreach (var g in orders.GroupBy(o => o.BuyerId))
        {
            var first = g.First();
            var codes = string.Join("", g.Select(o => $"<li>{H(o.OrderCode)}</li>"));
            var inner =
                $"<p>Xin chào <b>{H(first.Buyer.FullName)}</b>,</p>" +
                $"<p>Rất tiếc, sự kiện <b>{H(first.Event.Title)}</b> ({When(first.Event.StartTime)}) đã bị đơn vị tổ chức hủy.</p>" +
                $"<p>Các đơn hàng sau đã được hủy cùng toàn bộ vé:</p><ul>{codes}</ul>" +
                "<p>Việc hoàn tiền (nếu có) sẽ do đơn vị tổ chức liên hệ với bạn.</p>";

            await SendAsync(first.Buyer.Email, first.Buyer.FullName,
                $"[Ticketly] Sự kiện bị hủy: {first.Event.Title}", Wrap("Sự kiện đã bị hủy", inner));
        }
    }

    // ===== 3. Nhắc lịch trước giờ bắt đầu =====
    public async Task<bool> SendEventReminderAsync(int orderId)
    {
        var order = await LoadOrderAsync(orderId);
        if (order == null) return false;

        var inner =
            $"<p>Xin chào <b>{H(order.Buyer.FullName)}</b>, sự kiện bạn đã đặt vé sắp diễn ra:</p>" +
            $"<p><b>{H(order.Event.Title)}</b><br/>Bắt đầu lúc <b>{When(order.Event.StartTime)}</b><br/>Địa điểm: {H(order.Event.Location)}</p>" +
            $"<p>Đơn hàng: {H(order.OrderCode)}. Hãy mang theo mã QR của vé khi đến cổng.</p>" +
            Link("/MyTickets/Orders", "Mở vé của tôi");

        return await SendAsync(order.Buyer.Email, order.Buyer.FullName,
            $"[Ticketly] Sắp diễn ra: {order.Event.Title}", Wrap("Nhắc lịch sự kiện", inner));
    }

    // ===== 4. Báo có vé trở lại cho người đang chờ =====
    public async Task<bool> SendTicketsAvailableAsync(int waitingListId)
    {
        var w = await _db.WaitingLists.AsNoTracking()
            .Include(x => x.User).Include(x => x.Event).Include(x => x.TicketType)
            .FirstOrDefaultAsync(x => x.Id == waitingListId);
        if (w == null) return false;

        var inner =
            $"<p>Xin chào <b>{H(w.User.FullName)}</b>,</p>" +
            $"<p>Loại vé <b>{H(w.TicketType.Name)}</b> của sự kiện <b>{H(w.Event.Title)}</b> vừa có vé trở lại. " +
            "Vé có hạn, hãy đặt sớm để không bị lỡ.</p>" +
            Link($"/Events/Details/{w.EventId}", "Xem sự kiện và đặt vé");

        return await SendAsync(w.User.Email, w.User.FullName,
            $"[Ticketly] Có vé trở lại: {w.Event.Title}", Wrap("Có vé trở lại", inner));
    }

    // ===== Phần dùng chung =====
    private Task<Order?> LoadOrderAsync(int orderId) =>
        _db.Orders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Buyer).Include(o => o.Event)
            .Include(o => o.Items).ThenInclude(i => i.TicketType)
            .Include(o => o.Tickets).ThenInclude(t => t.TicketType)
            .FirstOrDefaultAsync(o => o.Id == orderId);

    // Trả về true nếu mail đã gửi đi. Không bao giờ ném lỗi ra ngoài để không làm hỏng luồng thanh toán.
    private async Task<bool> SendAsync(string toEmail, string toName, string subject, string html,
        IEnumerable<(string Name, byte[] Data)>? files = null)
    {
        if (string.IsNullOrWhiteSpace(_opt.Host))
        {
            _log.LogWarning("[EMAIL CHƯA CẤU HÌNH] Bỏ qua mail \"{Subject}\" gửi tới {To}", subject, toEmail);
            return false;
        }

        try
        {
            var from = string.IsNullOrWhiteSpace(_opt.FromAddress) ? _opt.User : _opt.FromAddress;
            var msg = new MimeMessage();
            msg.From.Add(new MailboxAddress(_opt.FromName, from));
            msg.To.Add(new MailboxAddress(toName, toEmail));
            msg.Subject = subject;

            var body = new BodyBuilder { HtmlBody = html };
            if (files != null)
                foreach (var f in files)
                    body.Attachments.Add(f.Name, f.Data, new ContentType("image", "png"));
            msg.Body = body.ToMessageBody();

            var security = _opt.Port == 465 ? SecureSocketOptions.SslOnConnect
                         : _opt.UseStartTls ? SecureSocketOptions.StartTls
                         : SecureSocketOptions.None;

            using var smtp = new SmtpClient { Timeout = 15000 };
            await smtp.ConnectAsync(_opt.Host, _opt.Port, security);
            if (!string.IsNullOrEmpty(_opt.User))
                await smtp.AuthenticateAsync(_opt.User, _opt.Password);
            await smtp.SendAsync(msg);
            await smtp.DisconnectAsync(true);

            _log.LogInformation("Đã gửi mail \"{Subject}\" tới {To}", subject, toEmail);
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Gửi mail \"{Subject}\" tới {To} thất bại", subject, toEmail);
            return false;
        }
    }

    private string Link(string path, string text) =>
        string.IsNullOrWhiteSpace(_opt.BaseUrl)
            ? ""
            : $"<p><a href=\"{H(_opt.BaseUrl.TrimEnd('/'))}{path}\">{text}</a></p>";

    private static string Wrap(string heading, string inner) =>
        "<div style=\"font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:auto;color:#1b1b2f\">" +
        $"<h2 style=\"color:#7c3aed\">{heading}</h2>{inner}" +
        "<hr/><small style=\"color:#888\">Ticketly · Đồ án Lập trình web nâng cao</small></div>";

    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
    private static string Money(decimal v) => v == 0 ? "Miễn phí" : $"{v:N0}đ";
    private static string When(DateTime d) => d.ToString("HH:mm dd/MM/yyyy");
    private static string Short(string code) => code.Length <= 8 ? code : code.Substring(0, 8);
}
