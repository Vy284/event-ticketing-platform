using Checkout.Data;
using Checkout.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public class WaitingListService : IWaitingListService
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _email;
    private readonly ILogger<WaitingListService> _log;

    public WaitingListService(ApplicationDbContext db, IEmailService email, ILogger<WaitingListService> log)
    {
        _db = db; _email = email; _log = log;
    }

    // Có vé trả lại: chỉ báo cho MỘT người chờ lâu nhất (chưa được báo)
    public async Task NotifyAsync(int ticketTypeId, int returnedQuantity)
    {
        if (returnedQuantity <= 0) return;

        try
        {
            var now = DateTime.Now;
            var stillSelling = await _db.TicketTypes.AsNoTracking().AnyAsync(t =>
                t.Id == ticketTypeId
                && t.AvailableQuantity > 0
                && t.SaleEndTime > now
                && t.Event.Status == EventStatus.Published
                && t.Event.StartTime > now);
            if (!stillSelling) return;

            var nextId = await _db.WaitingLists.AsNoTracking()
                .Where(w => w.TicketTypeId == ticketTypeId && !w.IsNotified)
                .OrderBy(w => w.CreatedAt).ThenBy(w => w.Id)
                .Select(w => (int?)w.Id)
                .FirstOrDefaultAsync();
            if (nextId == null) return;

            if (await _email.SendTicketsAvailableAsync(nextId.Value))
            {
                // Dùng ExecuteUpdate để không lưu nhầm các thay đổi khác đang được theo dõi trong DbContext
                await _db.WaitingLists
                    .Where(w => w.Id == nextId.Value && !w.IsNotified)
                    .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsNotified, true));
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Báo waiting list cho loại vé {TicketTypeId} lỗi", ticketTypeId);
        }
    }
}
