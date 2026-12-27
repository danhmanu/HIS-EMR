# HIS-EMR

Hệ thống quản lý bệnh viện (HIS) kèm bệnh án điện tử, phạm vi hiện tại là **khám ngoại trú**:
tiếp đón, khám, chỉ định cận lâm sàng, kê đơn, viện phí có BHYT, cấp thuốc và ký bệnh án.

| Thành phần | Công nghệ | Cổng dev | CSDL |
|---|---|---|---|
| Gateway (đăng nhập, định tuyến) | .NET 10, YARP, JWT | 5100 | `his_auth` |
| EMR (người bệnh, bệnh án, y lệnh) | .NET 10, EF Core 10 | 5101 | `his_emr` |
| PHA (kho dược, cấp phát) | .NET 10, EF Core 10 | 5102 | `his_pha` |
| PAY (viện phí, BHYT, biên lai) | .NET 10, EF Core 10 | 5103 | `his_pay` |
| Giao diện | Angular 22 | 4200 | |

Thiết kế và lý do: [docs/kien-truc.md](docs/kien-truc.md).

## Chạy trên máy phát triển

Cần .NET SDK 10, Node.js 24 và MySQL 8.

1. Sao chép `backend/config/local.example.json` thành `backend/config/local.json` rồi điền kết nối MySQL và các khóa.
   File này không được đưa vào git.
2. Cài gói frontend một lần: `npm ci --prefix frontend`
3. Chạy tất cả: `powershell -ExecutionPolicy Bypass -File scripts/start-dev.ps1`
4. Mở http://localhost:4200

Ở môi trường Development, các service tự tạo CSDL, chạy migration và nạp danh mục mẫu.
Tài khoản demo: `admin`, `tiepdon`, `dieuduong`, `bacsi`, `ktv`, `duocsi`, `thungan`.
Mật khẩu chung là giá trị `Seed.DemoPassword` trong `local.json` lúc chạy lần đầu.

## Kiểm thử

```powershell
dotnet test backend/tests/His.UnitTests
npm test --prefix frontend -- --watch=false
node scripts/e2e.mjs   # cần backend đang chạy; có ghi dữ liệu thử vào CSDL dev
```

## Thêm migration

```powershell
cd backend
dotnet tool restore
dotnet ef migrations add <Ten> -p src/Services/Emr/Emr.Infrastructure -s src/Services/Emr/Emr.Api
```
