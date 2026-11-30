using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Checkout.Services;

namespace Checkout.Data;

public static class SeedData
{
    public static void Initialize(ApplicationDbContext db)
    {
        if (db.Users.Any()) return;
        var now = DateTime.Now;

        // ===== Tài khoản mẫu =====
        var admin = new User
        {
            FullName = "Quản trị viên",
            Email = "admin@test.com",
            Role = UserRole.Admin,
            PasswordHash = PasswordHelper.Hash("Admin@123")
        };
        var c1 = new User
        {
            FullName = "Nguyễn Minh An",
            Email = "client1@test.com",
            Role = UserRole.Client,
            PasswordHash = PasswordHelper.Hash("Client@123"),
            Bio = "Đơn vị tổ chức sự kiện âm nhạc và workshop."
        };
        var c2 = new User
        {
            FullName = "Trần Bảo Châu",
            Email = "client2@test.com",
            Role = UserRole.Client,
            PasswordHash = PasswordHelper.Hash("Client@123"),
            Bio = "Tổ chức triển lãm và hoạt động cộng đồng."
        };
        var staff = new User
        {
            FullName = "Lê Soát Vé",
            Email = "staff@test.com",
            Role = UserRole.Staff,
            PasswordHash = PasswordHelper.Hash("Staff@123"),
            OwnerClient = c1
        };

        var music = new Category { Name = "Âm nhạc", Slug = "am-nhac" };
        var workshop = new Category { Name = "Workshop", Slug = "workshop" };
        var sport = new Category { Name = "Thể thao", Slug = "the-thao" };
        var art = new Category { Name = "Nghệ thuật", Slug = "nghe-thuat" };
        var community = new Category { Name = "Cộng đồng", Slug = "cong-dong" };
        db.AddRange(admin, c1, c2, staff, music, workshop, sport, art, community);

        // ===== Sự kiện Published (hiện trên trang chủ) =====
        var e1 = Make(c1, music, "Đêm nhạc Acoustic – Sài Gòn về đêm", "acoustic", now.AddDays(2), EventStatus.Published,
            T("Thường", 150000, 100), T("VIP", 300000, 20), T("Miễn phí", 0, 50));
        var e2 = Make(c1, workshop, "Workshop ASP.NET Core thực chiến (chỉ còn 1 vé)", "aspnet", now.AddDays(3), EventStatus.Published,
            T("Vé cuối", 100000, 1));
        var e3 = Make(c1, music, "Show bắt đầu sau 20 giờ", "show20h", now.AddHours(20), EventStatus.Published,
            T("Thường", 50000, 30));
        var e4 = Make(c1, music, "Live Concert – sắp diễn ra (test soát vé)", "liveconcert", now.AddHours(1), EventStatus.Published,
            T("Thường", 120000, 80), T("VIP", 250000, 20));
        var e5 = Make(c2, music, "Hòa nhạc ngoài trời – Mùa hè", "outdoor", now.AddDays(6), EventStatus.Published,
            T("Thường", 200000, 200), T("VIP", 500000, 30));
        var e6 = Make(c2, workshop, "Workshop thiết kế UI/UX cho người mới", "uiux", now.AddDays(8), EventStatus.Published,
            T("Vé tham dự", 120000, 40));
        var e7 = Make(c1, community, "Ngày hội việc làm IT 2026", "jobfair", now.AddDays(10), EventStatus.Published,
            T("Miễn phí", 0, 300));
        var e8 = Make(c2, music, "Đêm nhạc Indie – Những người trẻ", "indie", now.AddDays(12), EventStatus.Published,
            T("Đứng", 90000, 150), T("Ghế ngồi", 180000, 60));
        var e9 = Make(c2, sport, "Giải chạy bộ Sài Gòn Marathon mini", "run", now.AddDays(15), EventStatus.Published,
            T("5km", 150000, 300), T("10km", 250000, 200));
        var e10 = Make(c1, art, "Triển lãm ảnh đường phố", "photo", now.AddDays(18), EventStatus.Published,
            T("Vé vào cửa", 60000, 120));

        // ===== Các trạng thái khác =====
        var pending = Make(c2, art, "Triển lãm tranh đương đại (chờ duyệt)", "gallery", now.AddDays(20), EventStatus.Pending,
            T("Vé vào cửa", 80000, 100));
        var rejected = Make(c2, community, "Hội chợ sách (bị từ chối)", "bookfair", now.AddDays(22), EventStatus.Rejected,
            T("Miễn phí", 0, 200));
        rejected.RejectionReason = "Thiếu thông tin địa điểm cụ thể và giấy phép tổ chức. Vui lòng bổ sung rồi gửi lại.";
        var draft = Make(c2, workshop, "Workshop nhiếp ảnh (bản nháp)", "draftphoto", now.AddDays(25), EventStatus.Draft,
            T("Thường", 100000, 30));
        var cancelled = Make(c1, music, "Đêm nhạc Jazz (đã hủy)", "jazz", now.AddDays(5), EventStatus.Cancelled,
            T("Thường", 150000, 50));
        cancelled.CancelledAt = now.AddDays(-1);

        db.Events.AddRange(e1, e2, e3, e4, e5, e6, e7, e8, e9, e10, pending, rejected, draft, cancelled);

        // Staff được gán cho sự kiện sắp diễn ra (test soát vé)
        db.EventStaff.Add(new EventStaff { Event = e4, Staff = staff });

        db.SaveChanges();
    }

    private static TicketType T(string name, decimal price, int qty) => new()
    {
        Name = name,
        Price = price,
        TotalQuantity = qty,
        AvailableQuantity = qty
    };

    private static Event Make(User organizer, Category cat, string title, string imgSeed,
        DateTime start, EventStatus status, params TicketType[] types)
    {
        foreach (var t in types)
        {
            t.SaleStartTime = DateTime.Now.AddDays(-1);
            t.SaleEndTime = start;
        }
        return new Event
        {
            Organizer = organizer,
            Category = cat,
            Title = title,
            Description = "Đây là mô tả mẫu cho \"" + title + "\".\n\nSự kiện diễn ra trong không gian thoải mái, có khu vực check-in, " +
                          "gửi xe và dịch vụ ăn uống. Vui lòng mang theo vé QR (trên điện thoại hoặc bản in) khi vào cổng.",
            Location = "Nhà hát Thành phố, Quận 1, TP. Hồ Chí Minh",
            BannerUrl = $"https://picsum.photos/seed/{imgSeed}/1280/720",
            StartTime = start,
            EndTime = start.AddHours(3),
            Status = status,
            TicketTypes = types.ToList()
        };
    }
}