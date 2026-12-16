namespace Checkout.Services;

public static class AppClock
{
    // TODO(nhóm): spec yêu cầu lưu UTC, nhưng seed/M1/M3 đang dùng DateTime.Now.
    // Khi cả nhóm đổi sang UTC thì chỉ sửa đúng dòng này thành DateTime.UtcNow
    // và thêm helper hiển thị giờ VN ở View. Code M2 đã dùng AppClock.Now hết.
    public static DateTime Now => DateTime.Now;
}