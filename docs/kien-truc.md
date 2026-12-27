# Kiến trúc HIS-EMR

## 1. Ranh giới nghiệp vụ

| Service | Sở hữu | Không sở hữu |
|---|---|---|
| **EMR** | Người bệnh, lượt khám/bệnh án, sinh hiệu, chẩn đoán ICD-10, chỉ định và kết quả, nội dung đơn thuốc, nhật ký truy cập | Giá, tồn kho |
| **PHA** | Danh mục và giá thuốc, lô, tồn kho, thẻ kho, phiếu cấp phát | Nội dung y khoa |
| **PAY** | Giá dịch vụ, hồ sơ viện phí, phần BHYT/người bệnh trả, biên lai thu và hoàn | Quyết định thực hiện hay hủy y lệnh |

Mỗi service có CSDL riêng, không service nào đọc bảng của service khác. Gateway giữ tài khoản và cấp JWT;
từng service tự kiểm tra lại token và vai trò.

## 2. Luồng khám

```mermaid
sequenceDiagram
  participant EMR
  participant PAY
  participant PHA
  EMR->>PAY: EncounterRegistered (mở hồ sơ, tính tiền khám)
  EMR->>PAY: ServiceOrdered (tính tiền dịch vụ)
  EMR->>PHA: Gọi đồng bộ: giữ tạm thuốc (FEFO)
  PHA-->>EMR: Đủ thuốc, hoặc danh sách thuốc thiếu
  Note over EMR: Đủ mới lưu đơn, thiếu thì báo bác sĩ ngay
  EMR->>PHA: PrescriptionIssued (xác nhận phiếu giữ)
  PHA->>PAY: DispenseOrderPriced (tính tiền thuốc)
  PAY->>EMR: ChargesSettled (cho phép làm dịch vụ)
  PAY->>PHA: ChargesSettled (cho phép cấp thuốc)
  PHA->>EMR: PrescriptionDispensed
```

Khi hủy, service có thẩm quyền phát event và PAY tự hủy khoản phí hoặc chuyển sang "chờ hoàn":

- Chỉ định: EMR quyết định (`ServiceOrderCancelled`).
- Đơn thuốc: PHA quyết định (`DispenseOrderCancelled`), vì chỉ PHA biết thuốc đã ra khỏi kho hay chưa.

## 3. Các lớp trong một service

```
Domain          aggregate, value object, domain event; chỉ phụ thuộc His.SharedKernel
Application     use case (command/query handler), port; phụ thuộc Domain
Infrastructure  EF Core, repository, truy vấn đọc, migration; cài đặt port
Api             minimal API, phân quyền, ghép nối phụ thuộc
```

`ArchitectureTests` làm hỏng build test nếu Domain hoặc Application phụ thuộc ngược ra ngoài.

**Aggregate:** `Patient`, `Encounter`, `ServiceOrder`, `Prescription` (EMR); `Drug`, `DispenseOrder` (PHA); `BillingAccount` (PAY).
`ServiceOrder` và `Prescription` tách khỏi `Encounter` vì trạng thái của chúng được PAY/PHA cập nhật bất đồng bộ;
gộp chung thì bác sĩ đang ghi bệnh án sẽ gặp lỗi xung đột.

**Unit of Work:** `IUnitOfWork.CommitAsync` xử lý domain event, rồi ghi aggregate và outbox trong một transaction.
Handler của event không tự commit; bộ nhận event commit cùng dấu inbox.

**Xung đột đồng thời:** cột `Version` của aggregate là khóa lạc quan, bên ghi sau nhận HTTP 409.

## 4. Trao đổi event

- **Outbox:** event được lưu cùng transaction nghiệp vụ rồi gửi sau. Gửi lỗi thì thử lại, giãn dần tới 5 phút, không bỏ event.
- **Inbox:** khóa chính là `EventId`, nên event gửi lại không bị xử lý hai lần.
- **Sai thứ tự:** bên nhận thiếu dữ liệu thì báo lỗi để bên gửi gửi lại.
- **Kênh truyền:** `EventBus:Transport` là `Http` (mặc định, không cần broker) hoặc `RabbitMq` (kèm `EventBus:RabbitMq` là chuỗi AMQP).
  **Nhánh RabbitMQ mới chỉ biên dịch, chưa chạy với broker thật.**

Theo dõi event bị kẹt:

```sql
SELECT Type, Attempts, LastError, CreatedAt FROM outbox_messages WHERE ProcessedAt IS NULL AND Attempts > 5;
```

### Ngoại lệ: kê đơn gọi PHA đồng bộ

Bác sĩ phải biết ngay thuốc còn hay hết, nên `Prescribe` gọi `POST /internal/stock-holds` trước khi lưu:

| Tình huống | Kết quả |
|---|---|
| Đủ mọi thuốc | PHA giữ tạm (`Held`), EMR lưu đơn, event `PrescriptionIssued` chuyển phiếu thành thật |
| Thiếu một thuốc bất kỳ | HTTP 422 nêu từng thuốc thiếu; không lưu đơn, không giữ thuốc nào |
| PHA không trả lời | HTTP 503; không lưu đơn |
| EMR lưu lỗi sau khi giữ | EMR gọi trả thuốc; nếu cũng không gọi được, PHA tự trả khi quá `StockHold:Seconds` (mặc định 120) |
| Event tới sau khi phiếu giữ đã hết hạn | PHA giữ lại từ đầu; nếu lúc đó thiếu thì phiếu ở trạng thái `OutOfStock` cho dược sĩ xử lý |

Đánh đổi: khi PHA ngừng thì không kê được đơn mới; các việc khám khác vẫn làm bình thường.

## 5. Quy tắc nghiệp vụ chính

| Quy tắc | Nơi cài đặt |
|---|---|
| Mức hưởng BHYT theo ký tự thứ 3 của thẻ: 1, 2, 5 là 100%; 3 là 95%; 4 là 80% | `InsuranceCard` |
| Chặn kê thuốc trùng dị ứng, trừ khi ghi lý do | `Prescription.Issue` |
| Phải thu tiền trước khi làm dịch vụ, trừ cấp cứu | `ServiceOrder.Complete` |
| Không ký khi còn chỉ định chưa có kết quả; ký xong chỉ được bổ sung | `Encounter.Sign`, `AddAddendum` |
| Xuất lô hết hạn trước, không xuất lô hết hạn, giữ hàng đủ cả đơn hoặc không giữ | `Drug.Reserve`, `DispenseOrder.Hold`, `TryAllocate` |
| Từ chối thu nếu số tiền đã đổi so với lúc thu ngân nhìn thấy | `BillingAccount.Pay` |

## 6. Chưa có, cần làm trước khi dùng thật

- **Chữ ký số.** "Ký bệnh án" hiện chỉ khóa nội dung và lưu mã băm SHA-256 để phát hiện sửa đổi. Đây không phải chữ ký số có giá trị pháp lý.
- **Quy tắc BHYT đầy đủ:** trái tuyến, ngưỡng 15% lương cơ sở, trần thanh toán, giá BHYT khác giá dịch vụ, tra cứu thẻ và xuất XML giám định.
- **Danh mục chính thức:** ICD-10, dịch vụ kỹ thuật, thuốc và giá trong mã nguồn chỉ là dữ liệu mẫu.
- **Nội trú,** giường bệnh, phẫu thuật, hóa đơn điện tử, kết nối LIS/PACS.
- **Vận hành:** HTTPS, tài khoản MySQL riêng cho từng service với quyền tối thiểu, sao lưu, giám sát, chạy migration ở bước triển khai.
- **Đăng xuất phía máy chủ:** JWT có hạn 8 giờ và chưa thu hồi được sớm.
