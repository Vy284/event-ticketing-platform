# Event Ticketing & Community Platform

Đồ án nhóm: **Nền tảng bán vé sự kiện và cộng đồng**.

**Công nghệ sử dụng:** ASP.NET Core 10 MVC + Web API, SQL Server và Entity Framework Core (Code-First).

## 1. Yêu cầu cài đặt

| Công cụ | Ghi chú |
|---|---|
| Visual Studio 2026 | Cài workload **ASP.NET and web development** |
| .NET 10 SDK | Kiểm tra phiên bản bằng `dotnet --version` |
| SQL Server LocalDB | Đi kèm workload tương ứng, không cần cài SQL Server riêng |
| Git | Dùng để clone repository và quản lý mã nguồn |

## 2. Hướng dẫn chạy project lần đầu

### Bước 1. Clone repository

```bash
git clone https://github.com/stkm106/event-ticketing-platform_schoolwork.git
```

### Bước 2. Mở project

- Mở file `.sln` bằng Visual Studio.
- Visual Studio sẽ tự động khôi phục các thư viện NuGet (Restore).

### Bước 3. Kiểm tra cấu hình

Mở file `Checkout/appsettings.json`, kiểm tra cấu hình sau. Nếu thiếu, hãy bổ sung:

```json
{
  "ConnectionStrings": {
    "Default": "Server=(localdb)\\MSSQLLocalDB;Database=CheckoutDb;Trusted_Connection=True;TrustServerCertificate=True",
    "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=CheckoutDb;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "Booking": {
    "ReservationMinutes": 10,
    "MaxTicketsPerType": 5,
    "CancelBeforeHours": 24,
    "CheckInOpenBeforeHours": 2,
    "ReminderBeforeHours": 24
  }
}
```

### Bước 4. Chạy ứng dụng

- Chọn launch profile `https`.
- Nhấn **F5** để chạy ứng dụng.
- Trình duyệt sẽ tự động mở trang chủ.

**Lưu ý:** Không cần chạy Migration thủ công khi khởi động lần đầu. Ứng dụng tự động thực hiện các công việc sau trong `Program.cs`:

1. Tạo database `CheckoutDb` nếu chưa tồn tại.
2. Áp dụng các Migration có trong thư mục `Migrations/` thông qua `db.Database.Migrate()`.
3. Khởi tạo dữ liệu mẫu thông qua `SeedData.Initialize` nếu database chưa có dữ liệu.

## 3. Tài khoản kiểm thử

| Vai trò | Email | Mật khẩu |
|---|---|---|
| Admin | `admin@test.com` | `Admin@123` |
| Client (Organizer + người mua) | `client1@test.com` | `Client@123` |
| Client | `client2@test.com` | `Client@123` |
| Staff (soát vé) | `staff@test.com` | `Staff@123` |

### Dữ liệu mẫu

Database được khởi tạo với:

- 5 danh mục sự kiện.
- 10 sự kiện đang mở bán thuộc `client1`.
- Các sự kiện ở trạng thái Chờ duyệt, Bị từ chối, Nháp và Đã hủy.
- Staff được phân công sẵn cho sự kiện 4, dự kiến bắt đầu sau khoảng 1 giờ kể từ thời điểm seed dữ liệu.

## 4. Thay đổi cấu trúc Database (Migration)

Khi chỉnh sửa các file trong `Models/Entities/` hoặc `Data/ApplicationDbContext.cs`, cần tạo Migration để cập nhật cấu trúc database.

### Bước 1. Mở Package Manager Console

Trong Visual Studio, chọn:

**Tools → NuGet Package Manager → Package Manager Console**

Tại ô **Default project**, chọn `Checkout`.

### Bước 2. Tạo và áp dụng Migration

Chạy lần lượt:

```powershell
$ErrorActionPreference = 'Continue'
Add-Migration TenThayDoi
Update-Database
```

Thay `TenThayDoi` bằng tên Migration phù hợp với nội dung thay đổi.

**Lưu ý khi làm việc nhóm:**
- Thông báo cho các thành viên trước khi tạo Migration.
- Mỗi Migration cần có tên riêng, phù hợp với nội dung thay đổi.
- Đồng bộ mã nguồn và Migration với các thành viên để tránh xung đột.

### 4.1. Xóa Database và tạo lại từ đầu

Chỉ thực hiện khi cần reset dữ liệu và đã thống nhất với cả nhóm.

Mở Package Manager Console, chọn Default project là `Checkout`, sau đó chạy:

```powershell
$ErrorActionPreference = 'Continue'
Drop-Database
```

Khi được hỏi xác nhận, nhập `Y`.

Sau đó chạy lại ứng dụng bằng **F5**. Database sẽ được tạo lại, áp dụng Migration và nạp dữ liệu mẫu tự động.

### 4.2. Khởi tạo lại toàn bộ Migration

Nếu cần xóa toàn bộ Migration hiện tại và tạo lại từ đầu:

1. Thống nhất với toàn bộ thành viên trong nhóm.
2. Xóa thư mục `Migrations/`.
3. Chạy các lệnh:

```powershell
Add-Migration InitialCreate
Update-Database
```

**Cảnh báo:** Thao tác này ảnh hưởng đến lịch sử Migration của dự án. Tất cả thành viên cần đồng bộ lại Migration và database để tránh xung đột.
