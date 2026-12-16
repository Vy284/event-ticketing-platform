using Checkout.Models.Entities;
using Checkout.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Services;

public enum PayConfirmResult { Paid, AlreadyProcessed, Failed, NeedsRefund, AmountMismatch, NotFound }

public record StartPaymentResult(bool Ok, string? Error = null, string? TxnRef = null, decimal Amount = 0);

public record PaymentTxnInfo(string TxnRef, int OrderId, string OrderCode, decimal Amount,
                             PaymentStatus Status, string EventTitle);

public interface IPaymentService
{
    Task<StartPaymentResult> StartPaymentAsync(int orderId, int buyerId, string provider);
    Task<PayConfirmResult> ConfirmPaymentAsync(string provider, string txnRef, decimal paidAmount,
                                               bool success, string? raw);
    Task<PaymentTxnInfo?> GetTxnForBuyerAsync(string provider, string txnRef, int buyerId);
}

public partial class OrderService : IPaymentService
{
    // Tạo dòng Pending khi chuyển người mua sang cổng (mục 1.5)
    public async Task<StartPaymentResult> StartPaymentAsync(int orderId, int buyerId, string provider)
    {
        var now = AppClock.Now;
        var o = await _db.Orders.AsNoTracking()
            .Where(x => x.Id == orderId && x.BuyerId == buyerId)
            .Select(x => new { x.Status, x.TotalAmount, x.ExpiresAt }).FirstOrDefaultAsync();
        if (o == null) return new(false, "Không tìm thấy đơn.");
        if (o.Status != OrderStatus.PendingPayment || o.ExpiresAt <= now)
            return new(false, "Đơn đã hết hạn hoặc không còn chờ thanh toán.");

        var txn = new PaymentTransaction
        {
            OrderId = orderId,
            Provider = provider,
            TxnRef = "T" + Guid.NewGuid().ToString("N")[..19].ToUpper(),
            Type = PaymentType.Payment,
            Amount = o.TotalAmount,
            Status = PaymentStatus.Pending,
            CreatedAt = now
        };
        _db.PaymentTransactions.Add(txn);
        await _db.SaveChangesAsync();
        return new(true, null, txn.TxnRef, txn.Amount);
    }

    public Task<PaymentTxnInfo?> GetTxnForBuyerAsync(string provider, string txnRef, int buyerId) =>
        _db.PaymentTransactions.AsNoTracking()
            .Where(p => p.Provider == provider && p.TxnRef == txnRef
                        && p.Type == PaymentType.Payment && p.Order.BuyerId == buyerId)
            .Select(p => new PaymentTxnInfo(p.TxnRef, p.OrderId, p.Order.OrderCode, p.Amount,
                                            p.Status, p.Order.Event.Title))
            .FirstOrDefaultAsync();

    // ===== Xác nhận thanh toán – mục 1.4 bước 2. Fake gateway và IPN VNPay đều gọi hàm này =====
    public async Task<PayConfirmResult> ConfirmPaymentAsync(
        string provider, string txnRef, decimal paidAmount, bool success, string? raw)
    {
        var returned = new List<(int TicketTypeId, int Quantity)>();
        int? paidOrderId = null;
        PayConfirmResult result;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            // 1) Khóa + đọc giao dịch theo TxnRef
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT Id FROM PaymentTransactions WITH (UPDLOCK, ROWLOCK) WHERE Provider = {provider} AND TxnRef = {txnRef}");
            var txn = await _db.PaymentTransactions.FirstOrDefaultAsync(p =>
                p.Provider == provider && p.TxnRef == txnRef && p.Type == PaymentType.Payment);
            if (txn == null) return PayConfirmResult.NotFound;

            // IPN lặp: trả OK và dừng
            if (txn.Status is PaymentStatus.Success or PaymentStatus.NeedsRefund or PaymentStatus.Refunded)
                return PayConfirmResult.AlreadyProcessed;

            txn.RawResponse = raw;

            if (txn.Status == PaymentStatus.Failed)
            {
                if (!success) return PayConfirmResult.AlreadyProcessed;
                txn.Status = PaymentStatus.NeedsRefund;       // Failed mà nay báo thành công
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return PayConfirmResult.NeedsRefund;
            }

            // Status == Pending
            if (success && paidAmount != txn.Amount)
            {
                await _db.SaveChangesAsync();                 // chỉ lưu RawResponse, không xác nhận đơn
                await tx.CommitAsync();
                return PayConfirmResult.AmountMismatch;
            }

            if (!success)
            {
                txn.Status = PaymentStatus.Failed;
                returned = await ReleaseCoreAsync(txn.OrderId, OrderStatus.Cancelled) ?? new();
                result = PayConfirmResult.Failed;
            }
            else
            {
                var order = await _db.Orders.AsNoTracking().Where(o => o.Id == txn.OrderId)
                    .Select(o => new { o.Id, o.EventId, o.Status }).FirstAsync();

                if (order.Status == OrderStatus.PendingPayment)
                {
                    // Khóa sự kiện, kiểm tra còn bán được không
                    await _db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT Id FROM Events WITH (UPDLOCK, ROWLOCK) WHERE Id = {order.EventId}");

                    // SỬA: đọc cả sự kiện để kiểm tra Published + chưa kết thúc bằng CheckSellable
                    var ev = await _db.Events.AsNoTracking().FirstAsync(e => e.Id == order.EventId);

                    // TODO(M1): thêm điều kiện sự kiện Suspended và OrganizerProfiles.Status != Approved
                    if (CheckSellable(ev, AppClock.Now) != null)   // SỬA
                    {
                        returned = await ReleaseCoreAsync(order.Id, OrderStatus.Cancelled) ?? new();
                        txn.Status = PaymentStatus.NeedsRefund;
                        result = PayConfirmResult.NeedsRefund;
                    }
                    else
                    {
                        var now = AppClock.Now;
                        var affected = await _db.Orders
                            .Where(o => o.Id == order.Id && o.Status == OrderStatus.PendingPayment && o.ExpiresAt > now)
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(o => o.Status, OrderStatus.Paid)
                                .SetProperty(o => o.PaidAt, now)
                                .SetProperty(o => o.PaymentMethod, provider));

                        if (affected == 1)
                        {
                            var items = await _db.OrderItems.AsNoTracking()
                                .Where(i => i.OrderId == order.Id).OrderBy(i => i.TicketTypeId)
                                .Select(i => new { i.TicketTypeId, i.Quantity }).ToListAsync();
                            foreach (var it in items)
                                for (var n = 0; n < it.Quantity; n++)
                                {
                                    var t = NewTicket(it.TicketTypeId);
                                    t.OrderId = order.Id;
                                    _db.Tickets.Add(t);
                                }
                            txn.Status = PaymentStatus.Success;
                            paidOrderId = order.Id;
                            result = PayConfirmResult.Paid;
                        }
                        else
                        {
                            // 0 dòng: đọc lại đơn
                            var cur = await _db.Orders.AsNoTracking().Where(o => o.Id == order.Id)
                                .Select(o => o.Status).FirstAsync();
                            if (cur == OrderStatus.PendingPayment)   // quá hạn nhưng job chưa chạy
                                returned = await ReleaseCoreAsync(order.Id, OrderStatus.Expired) ?? new();
                            txn.Status = PaymentStatus.NeedsRefund;
                            result = PayConfirmResult.NeedsRefund;
                        }
                    }
                }
                else
                {
                    // Expired / Cancelled / đã Paid bằng TxnRef khác (trả tiền hai lần)
                    txn.Status = PaymentStatus.NeedsRefund;
                    result = PayConfirmResult.NeedsRefund;
                }
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        // Sau commit
        if (paidOrderId != null) await SafeSendConfirmationAsync(paidOrderId.Value);
        foreach (var (typeId, qty) in returned) await _waiting.NotifyAsync(typeId, qty);
        return result;
    }
}