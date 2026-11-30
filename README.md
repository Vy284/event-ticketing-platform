# Event Ticketing & Community Platform

Đồ án nhóm: nền tảng bán vé sự kiện và cộng đồng. ASP.NET Core 10 MVC + Web API, SQL Server, Entity Framework Core (Code-First).

## 1. Yêu cầu cài đặt

| Công cụ | Ghi chú |
|---|---|
| Visual Studio 2022/2026 | Cài workload **ASP.NET and web development** |
| .NET 10 SDK | Đi kèm Visual Studio mới. Kiểm tra bằng `dotnet --version` |
| SQL Server LocalDB | Đi kèm workload ở trên. Không cần cài SQL Server riêng |
| Git | Để clone và đẩy code |

## 2. Chạy project lần đầu

1. Clone repo:
   ```
   git clone https://github.com/stkm106/event-ticketing-platform_schoolwork.git
   ```
2. Mở file `.sln` bằng Visual Studio. Thư viện NuGet tự tải về khi mở (Restore).
3. Kiểm tra `Checkout/appsettings.json` có đoạn sau (thêm nếu thiếu):
   ```json
   {
     "ConnectionStrings": {
       "Default": "Server=(localdb)\\MSSQLLocalDB;Database=CheckoutDb;Trusted_Connection=True;TrustServerCertificate=True"
     },
     "Booking": {
       "ReservationMinutes": 10,
       "MaxTicketsPerType": 5,
       "CancelBeforeHours": 24
     }
   }
   ```
4. Nhấn **F5** (profile `https`). Trình duyệt mở trang chủ.

**Không cần chạy lệnh migration thủ công.** Khi khởi động, `Program.cs` tự động:
- tạo database `CheckoutDb` và áp dụng toàn bộ migration trong thư mục `Migrations/` (`db.Database.Migrate()`),
- nạp dữ liệu mẫu (`SeedData.Initialize`) nếu database còn trống.

## 3. Tài khoản test

| Vai trò | Email | Mật khẩu |
|---|---|---|
| Admin | admin@test.com | Admin@123 |
| Client (Organizer + người mua) | client1@test.com | Client@123 |
| Client | client2@test.com | Client@123 |
| Staff (soát vé) | staff@test.com | Staff@123 |

Dữ liệu mẫu: 5 danh mục, 10 sự kiện đang mở bán (thuộc client1), thêm sự kiện ở các trạng thái Chờ duyệt, Bị từ chối, Nháp, Đã hủy. Staff được phân công sẵn cho sự kiện 4 (bắt đầu sau khoảng 1 giờ).

## 4. Thay đổi cấu trúc database (Migration)

Làm khi sửa file trong `Models/Entities/` hoặc `Data/ApplicationDbContext.cs`.

Mở **Tools → NuGet Package Manager → Package Manager Console**, ô *Default project* chọn `Checkout`:

```powershell
$ErrorActionPreference = 'Continue'
Add-Migration TenThayDoi
Update-Database
```

Mỗi người đặt tên migration khác nhau. **Báo cả nhóm trước khi thêm migration** để tránh xung đột.

### Xóa database làm lại từ đầu
```powershell
$ErrorActionPreference = 'Continue'
Drop-Database        # gõ Y khi được hỏi
```
Sau đó chạy lại app, database tự tạo mới kèm dữ liệu mẫu. Nếu chỉ thay đổi bảng và muốn làm lại sạch: xóa thư mục `Migrations/`, chạy `Add-Migration InitialCreate` rồi `Update-Database` (chỉ làm khi cả nhóm đồng ý, vì mọi người phải reset DB theo).
