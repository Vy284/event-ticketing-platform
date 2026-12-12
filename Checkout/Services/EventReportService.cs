using Checkout.Data;
using Checkout.Models.Common;
using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Models.ViewModels.Reports;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public interface IEventReportService
{
    Task<EventOrdersReportViewModel?> GetOrdersReportAsync(int userId, int eventId, OrderStatus? status, int page);
    Task<EventAttendeesReportViewModel?> GetAttendeesReportAsync(int userId, int eventId, string? keyword, string? checkedInFilter, int page);
    Task<DashboardViewModel?> GetDashboardAsync(int userId, int eventId);
    Task<EventStatsDto?> GetStatsAsync(int userId, int eventId);
    Task<(byte[] Content, string FileName)?> ExportSalesExcelAsync(int userId, int eventId);
    Task<(byte[] Content, string FileName)?> ExportAttendeesExcelAsync(int userId, int eventId);
}

public class EventReportService : IEventReportService
{
    private readonly ApplicationDbContext _db;
    private readonly IEventOwnershipService _owner;

    public EventReportService(ApplicationDbContext db, IEventOwnershipService owner)
    {
        _db = db;
        _owner = owner;
    }

    private static EventReportHeaderViewModel ToHeader(Event ev) => new()
    {
        EventId = ev.Id,
        EventTitle = ev.Title,
        Status = ev.Status,
        StartTime = ev.StartTime,
        EndTime = ev.EndTime,
        Location = ev.Location
    };

    public async Task<EventOrdersReportViewModel?> GetOrdersReportAsync(int userId, int eventId, OrderStatus? status, int page)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        var q = _db.Orders.AsNoTracking().Where(o => o.EventId == eventId);
        if (status.HasValue)
        {
            var st = status.Value;
            q = q.Where(o => o.Status == st);
        }

        var paged = await q
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Select(o => new OrderReportRowViewModel
            {
                Id = o.Id,
                OrderCode = o.OrderCode,
                BuyerName = o.Buyer.FullName,
                BuyerEmail = o.Buyer.Email,
                TicketCount = o.Items.Sum(i => i.Quantity),
                TotalAmount = o.TotalAmount,
                Status = o.Status,
                PaymentMethod = o.PaymentMethod,
                CreatedAt = o.CreatedAt,
                PaidAt = o.PaidAt,
                ItemDetails = o.Items.Select(i => new OrderItemBrief
                {
                    Name = i.TicketType.Name,
                    Quantity = i.Quantity
                }).ToList()
            })
            .ToPagedResultAsync(page, 20);

        return new EventOrdersReportViewModel
        {
            Event = ToHeader(ev),
            StatusFilter = status,
            Orders = paged
        };
    }

    public async Task<EventAttendeesReportViewModel?> GetAttendeesReportAsync(
        int userId, int eventId, string? keyword, string? checkedInFilter, int page)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        var baseQuery = _db.Tickets.AsNoTracking()
            .Where(t => t.Order.EventId == eventId
                        && t.Order.Status == OrderStatus.Paid
                        && t.Status != TicketStatus.Cancelled);

        var totalValid = await baseQuery.CountAsync();
        var checkedInCount = await baseQuery.CountAsync(t => t.Status == TicketStatus.Used);

        var q = baseQuery;
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            q = q.Where(t => t.TicketCode.Contains(kw)
                             || t.Order.Buyer.FullName.Contains(kw)
                             || t.Order.Buyer.Email.Contains(kw));
        }

        var filter = (checkedInFilter ?? "all").ToLowerInvariant();
        if (filter == "used")
            q = q.Where(t => t.Status == TicketStatus.Used);
        else if (filter == "active")
            q = q.Where(t => t.Status == TicketStatus.Active);
        else
            filter = "all";

        var paged = await q
            .OrderByDescending(t => t.Status == TicketStatus.Used)
            .ThenByDescending(t => t.CheckedInAt)
            .ThenBy(t => t.Id)
            .Select(t => new AttendeeListItemViewModel
            {
                TicketId = t.Id,
                TicketCode = t.TicketCode,
                TicketTypeName = t.TicketType.Name,
                BuyerName = t.Order.Buyer.FullName,
                BuyerEmail = t.Order.Buyer.Email,
                OrderCode = t.Order.OrderCode,
                Status = t.Status,
                CheckedInAt = t.CheckedInAt,
                CheckedInBy = t.CheckedInBy
            })
            .ToPagedResultAsync(page, 20);

        var staffIds = paged.Items
            .Where(x => x.CheckedInBy.HasValue)
            .Select(x => x.CheckedInBy!.Value)
            .Distinct()
            .ToList();

        if (staffIds.Count > 0)
        {
            var staffMap = await _db.Users.AsNoTracking()
                .Where(u => staffIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName);

            foreach (var item in paged.Items)
            {
                if (item.CheckedInBy.HasValue && staffMap.TryGetValue(item.CheckedInBy.Value, out var sName))
                    item.CheckedInByName = sName;
            }
        }

        return new EventAttendeesReportViewModel
        {
            Event = ToHeader(ev),
            Keyword = keyword,
            CheckedInFilter = filter,
            TotalValidTickets = totalValid,
            CheckedInCount = checkedInCount,
            Attendees = paged
        };
    }

    public async Task<DashboardViewModel?> GetDashboardAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        var stats = await BuildStatsAsync(userId, ev);
        return new DashboardViewModel
        {
            Event = ToHeader(ev),
            Stats = stats
        };
    }

    public async Task<EventStatsDto?> GetStatsAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        return await BuildStatsAsync(userId, ev);
    }

    private async Task<EventStatsDto> BuildStatsAsync(int userId, Event ev)
    {
        var paidOrders = await _db.Orders.AsNoTracking()
            .Where(o => o.EventId == ev.Id && o.Status == OrderStatus.Paid)
            .Select(o => new
            {
                o.BuyerId,
                o.TotalAmount,
                o.PaidAt,
                o.CreatedAt,
                TicketCount = o.Items.Sum(i => i.Quantity)
            })
            .ToListAsync();

        var totalRevenue = paidOrders.Sum(o => o.TotalAmount);
        var totalOrdersPaid = paidOrders.Count;
        var totalTicketsSold = paidOrders.Sum(o => o.TicketCount);
        var totalTicketsIssued = ev.TicketTypes.Sum(t => t.TotalQuantity);

        var ticketStatusCounts = await _db.Tickets.AsNoTracking()
            .Where(t => t.Order.EventId == ev.Id
                        && t.Order.Status == OrderStatus.Paid
                        && t.Status != TicketStatus.Cancelled)
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var checkedInCount = ticketStatusCounts.FirstOrDefault(x => x.Status == TicketStatus.Used)?.Count ?? 0;
        var validTicketsCount = ticketStatusCounts.Sum(x => x.Count);
        var checkInRate = validTicketsCount == 0
            ? 0
            : Math.Round(checkedInCount * 100.0 / validTicketsCount, 1);

        // Doanh thu & vé bán theo ngày (gom nhóm trong C# để an toàn với EF Core)
        var dailyStats = paidOrders
            .GroupBy(o => (o.PaidAt ?? o.CreatedAt).Date)
            .OrderBy(g => g.Key)
            .Select(g => new DailyStatDto
            {
                DateLabel = g.Key.ToString("dd/MM"),
                TicketsSold = g.Sum(x => x.TicketCount),
                Revenue = g.Sum(x => x.TotalAmount)
            })
            .ToList();

        // Phân bổ theo từng loại vé
        var soldByType = await _db.OrderItems.AsNoTracking()
            .Where(i => i.Order.EventId == ev.Id && i.Order.Status == OrderStatus.Paid)
            .GroupBy(i => i.TicketTypeId)
            .Select(g => new
            {
                TicketTypeId = g.Key,
                Sold = g.Sum(x => x.Quantity),
                Revenue = g.Sum(x => x.Quantity * x.UnitPrice)
            })
            .ToDictionaryAsync(x => x.TicketTypeId);

        var breakdown = ev.TicketTypes
            .OrderBy(t => t.Id)
            .Select(t =>
            {
                soldByType.TryGetValue(t.Id, out var s);
                return new TicketTypeBreakdownDto
                {
                    Name = t.Name,
                    Price = t.Price,
                    TotalQuantity = t.TotalQuantity,
                    SoldQuantity = s?.Sold ?? 0,
                    AvailableQuantity = t.AvailableQuantity,
                    Revenue = s?.Revenue ?? 0
                };
            })
            .ToList();

        // Thống kê khán giả
        var buyerIds = paidOrders.Select(o => o.BuyerId).Distinct().ToList();
        var distinctBuyers = buyerIds.Count;
        var returningBuyers = 0;

        if (distinctBuyers > 0)
        {
            var priorBuyers = await _db.Orders.AsNoTracking()
                .Where(o => o.EventId != ev.Id
                            && o.Event.OrganizerId == userId
                            && o.Status == OrderStatus.Paid
                            && buyerIds.Contains(o.BuyerId))
                .Select(o => o.BuyerId)
                .Distinct()
                .ToListAsync();
            returningBuyers = priorBuyers.Count;
        }

        var newBuyers = distinctBuyers - returningBuyers;
        var followers = await _db.OrganizerFollows.CountAsync(f => f.OrganizerId == userId);
        var likes = await _db.EventLikes.CountAsync(l => l.EventId == ev.Id);

        return new EventStatsDto
        {
            TotalRevenue = totalRevenue,
            TotalTicketsSold = totalTicketsSold,
            TotalTicketsIssued = totalTicketsIssued,
            TotalOrdersPaid = totalOrdersPaid,
            CheckedInCount = checkedInCount,
            ValidTicketsCount = validTicketsCount,
            CheckInRate = checkInRate,
            DistinctBuyers = distinctBuyers,
            NewBuyers = newBuyers,
            ReturningBuyers = returningBuyers,
            OrganizerFollowers = followers,
            EventLikes = likes,
            DailyStats = dailyStats,
            TicketTypeBreakdown = breakdown
        };
    }

    // ============ XUẤT EXCEL DOANH THU & ĐƠN HÀNG ============
    public async Task<(byte[] Content, string FileName)?> ExportSalesExcelAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        var stats = await BuildStatsAsync(userId, ev);
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.EventId == eventId)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new
            {
                o.OrderCode,
                BuyerName = o.Buyer.FullName,
                BuyerEmail = o.Buyer.Email,
                TicketCount = o.Items.Sum(i => i.Quantity),
                o.TotalAmount,
                o.Status,
                o.PaymentMethod,
                o.CreatedAt,
                o.PaidAt,
                Items = o.Items.Select(i => new { i.TicketType.Name, i.Quantity }).ToList()
            })
            .ToListAsync();

        using var wb = new XLWorkbook();

        // Sheet 1: Tổng quan & Loại vé
        var ws1 = wb.Worksheets.Add("TongQuan_LoaiVe");
        ws1.Cell(1, 1).Value = "BÁO CÁO DOANH THU SỰ KIỆN";
        ws1.Cell(1, 1).Style.Font.Bold = true;
        ws1.Cell(1, 1).Style.Font.FontSize = 14;

        ws1.Cell(2, 1).Value = "Sự kiện:";
        ws1.Cell(2, 2).Value = ev.Title;
        ws1.Cell(3, 1).Value = "Thời gian:";
        ws1.Cell(3, 2).Value = $"{ev.StartTime:HH:mm dd/MM/yyyy} - {ev.EndTime:HH:mm dd/MM/yyyy}";
        ws1.Cell(4, 1).Value = "Địa điểm:";
        ws1.Cell(4, 2).Value = ev.Location;
        ws1.Cell(5, 1).Value = "Tổng doanh thu (đã thanh toán):";
        ws1.Cell(5, 2).Value = stats.TotalRevenue;
        ws1.Cell(5, 2).Style.NumberFormat.Format = "#,##0";
        ws1.Cell(5, 2).Style.Font.Bold = true;

        var headerRow1 = 7;
        string[] h1 = { "STT", "Loại vé", "Giá vé (VNĐ)", "Tổng phát hành", "Đã bán", "Còn lại", "Doanh thu (VNĐ)" };
        for (var c = 0; c < h1.Length; c++)
        {
            var cell = ws1.Cell(headerRow1, c + 1);
            cell.Value = h1[c];
            StyleHeader(cell);
        }

        for (var i = 0; i < stats.TicketTypeBreakdown.Count; i++)
        {
            var t = stats.TicketTypeBreakdown[i];
            var r = headerRow1 + 1 + i;
            ws1.Cell(r, 1).Value = i + 1;
            ws1.Cell(r, 2).Value = t.Name;
            ws1.Cell(r, 3).Value = t.Price;
            ws1.Cell(r, 3).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r, 4).Value = t.TotalQuantity;
            ws1.Cell(r, 5).Value = t.SoldQuantity;
            ws1.Cell(r, 6).Value = t.AvailableQuantity;
            ws1.Cell(r, 7).Value = t.Revenue;
            ws1.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
        }
        ws1.Columns().AdjustToContents();

        // Sheet 2: Danh sách đơn hàng
        var ws2 = wb.Worksheets.Add("DanhSachDonHang");
        string[] h2 = { "STT", "Mã đơn", "Người mua", "Email", "Chi tiết vé", "Số lượng vé", "Tổng tiền (VNĐ)", "Trạng thái", "Ngày tạo", "Ngày thanh toán" };
        for (var c = 0; c < h2.Length; c++)
        {
            var cell = ws2.Cell(1, c + 1);
            cell.Value = h2[c];
            StyleHeader(cell);
        }

        for (var i = 0; i < orders.Count; i++)
        {
            var o = orders[i];
            var r = i + 2;
            ws2.Cell(r, 1).Value = i + 1;
            ws2.Cell(r, 2).Value = o.OrderCode;
            ws2.Cell(r, 3).Value = o.BuyerName;
            ws2.Cell(r, 4).Value = o.BuyerEmail;
            ws2.Cell(r, 5).Value = string.Join(", ", o.Items.Select(x => $"{x.Quantity}x {x.Name}"));
            ws2.Cell(r, 6).Value = o.TicketCount;
            ws2.Cell(r, 7).Value = o.TotalAmount;
            ws2.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(r, 8).Value = o.Status switch
            {
                OrderStatus.Paid => "Đã thanh toán",
                OrderStatus.PendingPayment => "Chờ thanh toán",
                OrderStatus.Expired => "Hết hạn",
                _ => "Đã hủy"
            };
            ws2.Cell(r, 9).Value = o.CreatedAt.ToString("dd/MM/yyyy HH:mm");
            ws2.Cell(r, 10).Value = o.PaidAt?.ToString("dd/MM/yyyy HH:mm") ?? "";
        }
        ws2.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return (ms.ToArray(), $"DoanhThu_SuKien_{eventId}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    // ============ XUẤT EXCEL NGƯỜI THAM DỰ ============
    public async Task<(byte[] Content, string FileName)?> ExportAttendeesExcelAsync(int userId, int eventId)
    {
        var ev = await _owner.GetOwnedEventAsync(eventId, userId);
        if (ev == null) return null;

        var tickets = await _db.Tickets.AsNoTracking()
            .Where(t => t.Order.EventId == eventId
                        && t.Order.Status == OrderStatus.Paid
                        && t.Status != TicketStatus.Cancelled)
            .OrderBy(t => t.TicketType.Name)
            .ThenBy(t => t.Order.Buyer.FullName)
            .ThenBy(t => t.Id)
            .Select(t => new
            {
                t.TicketCode,
                TicketTypeName = t.TicketType.Name,
                BuyerName = t.Order.Buyer.FullName,
                BuyerEmail = t.Order.Buyer.Email,
                t.Order.OrderCode,
                t.Status,
                t.CheckedInAt
            })
            .ToListAsync();

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("NguoiThamDu");

        ws.Cell(1, 1).Value = $"DANH SÁCH NGƯỜI THAM DỰ - {ev.Title.ToUpper()}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;

        string[] headers = { "STT", "Mã vé", "Loại vé", "Họ tên người mua", "Email", "Mã đơn hàng", "Trạng thái check-in", "Thời gian check-in" };
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(3, c + 1);
            cell.Value = headers[c];
            StyleHeader(cell);
        }

        for (var i = 0; i < tickets.Count; i++)
        {
            var t = tickets[i];
            var r = i + 4;
            ws.Cell(r, 1).Value = i + 1;
            ws.Cell(r, 2).Value = t.TicketCode;
            ws.Cell(r, 3).Value = t.TicketTypeName;
            ws.Cell(r, 4).Value = t.BuyerName;
            ws.Cell(r, 5).Value = t.BuyerEmail;
            ws.Cell(r, 6).Value = t.OrderCode;
            ws.Cell(r, 7).Value = t.Status == TicketStatus.Used ? "Đã check-in" : "Chưa check-in";
            ws.Cell(r, 8).Value = t.CheckedInAt?.ToString("dd/MM/yyyy HH:mm:ss") ?? "";
        }

        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return (ms.ToArray(), $"NguoiThamDu_SuKien_{eventId}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    private static void StyleHeader(IXLCell cell)
    {
        cell.Style.Font.Bold = true;
        cell.Style.Font.FontColor = XLColor.White;
        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#7C3AED");
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
    }
}