using Emr.Domain;
using Microsoft.EntityFrameworkCore;

namespace Emr.Infrastructure;

/// <summary>Danh mục mẫu cho môi trường phát triển. Triển khai thật phải nạp danh mục đầy đủ của Bộ Y tế.</summary>
public static class EmrSeed
{
    public static async Task RunAsync(EmrDbContext db)
    {
        if (await db.Departments.AnyAsync()) return;
        db.Departments.AddRange(
            new() { Code = "NOI", Name = "Phòng khám Nội tổng quát" }, new() { Code = "NGOAI", Name = "Phòng khám Ngoại" },
            new() { Code = "NHI", Name = "Phòng khám Nhi" }, new() { Code = "SAN", Name = "Phòng khám Sản phụ khoa" },
            new() { Code = "TMH", Name = "Phòng khám Tai Mũi Họng" }, new() { Code = "CC", Name = "Khoa Cấp cứu" });
        db.MedicalServices.AddRange(
            new() { Code = "KB01", Name = "Khám bệnh", Category = ServiceCategory.Exam },
            new() { Code = "KB02", Name = "Khám cấp cứu", Category = ServiceCategory.Exam },
            new() { Code = "XN01", Name = "Tổng phân tích tế bào máu", Category = ServiceCategory.Laboratory },
            new() { Code = "XN02", Name = "Định lượng Glucose máu", Category = ServiceCategory.Laboratory },
            new() { Code = "XN03", Name = "Định lượng HbA1c", Category = ServiceCategory.Laboratory },
            new() { Code = "XN04", Name = "Bộ mỡ máu (Cholesterol, Triglycerid, HDL, LDL)", Category = ServiceCategory.Laboratory },
            new() { Code = "XN05", Name = "Tổng phân tích nước tiểu", Category = ServiceCategory.Laboratory },
            new() { Code = "XN06", Name = "Đo hoạt độ AST, ALT", Category = ServiceCategory.Laboratory },
            new() { Code = "HA01", Name = "Chụp X-quang ngực thẳng", Category = ServiceCategory.Imaging },
            new() { Code = "HA02", Name = "Siêu âm ổ bụng", Category = ServiceCategory.Imaging },
            new() { Code = "HA03", Name = "Điện tâm đồ", Category = ServiceCategory.Imaging },
            new() { Code = "TT01", Name = "Khí dung", Category = ServiceCategory.Procedure },
            new() { Code = "TT02", Name = "Thay băng vết thương", Category = ServiceCategory.Procedure });
        db.IcdCodes.AddRange(new (string Code, string Name)[]
        {
            ("A09", "Tiêu chảy và viêm dạ dày - ruột do nhiễm trùng"), ("A90", "Sốt xuất huyết Dengue"), ("B34.9", "Nhiễm virus, không đặc hiệu"),
            ("D50.9", "Thiếu máu thiếu sắt, không đặc hiệu"), ("E11.9", "Đái tháo đường típ 2, không có biến chứng"),
            ("E78.5", "Tăng lipid máu, không đặc hiệu"), ("F41.1", "Rối loạn lo âu lan tỏa"), ("G43.9", "Đau nửa đầu (Migraine), không đặc hiệu"),
            ("G47.0", "Mất ngủ"), ("H10.9", "Viêm kết mạc, không đặc hiệu"), ("H66.9", "Viêm tai giữa, không đặc hiệu"),
            ("I10", "Tăng huyết áp vô căn (nguyên phát)"), ("I20.9", "Cơn đau thắt ngực, không đặc hiệu"), ("I25.9", "Bệnh tim thiếu máu cục bộ mạn, không đặc hiệu"),
            ("I50.9", "Suy tim, không đặc hiệu"), ("J00", "Viêm mũi họng cấp (cảm thường)"), ("J02.9", "Viêm họng cấp, không đặc hiệu"),
            ("J03.9", "Viêm amidan cấp, không đặc hiệu"), ("J06.9", "Nhiễm trùng hô hấp trên cấp, không đặc hiệu"), ("J18.9", "Viêm phổi, không đặc hiệu"),
            ("J20.9", "Viêm phế quản cấp, không đặc hiệu"), ("J30.4", "Viêm mũi dị ứng, không đặc hiệu"), ("J44.9", "Bệnh phổi tắc nghẽn mạn tính, không đặc hiệu"),
            ("J45.9", "Hen, không đặc hiệu"), ("K21.9", "Bệnh trào ngược dạ dày - thực quản, không kèm viêm thực quản"), ("K29.7", "Viêm dạ dày, không đặc hiệu"),
            ("K35.8", "Viêm ruột thừa cấp, khác và không đặc hiệu"), ("K58.9", "Hội chứng ruột kích thích, không kèm tiêu chảy"), ("L20.9", "Viêm da cơ địa, không đặc hiệu"),
            ("L50.9", "Mày đay, không đặc hiệu"), ("M10.9", "Gút, không đặc hiệu"), ("M17.9", "Thoái hóa khớp gối, không đặc hiệu"),
            ("M54.5", "Đau lưng dưới"), ("N20.0", "Sỏi thận"), ("N39.0", "Nhiễm khuẩn hệ tiết niệu, vị trí không xác định"),
            ("R05", "Ho"), ("R10.4", "Đau bụng, khác và không đặc hiệu"), ("R50.9", "Sốt, không đặc hiệu"), ("R51", "Đau đầu"), ("Z00.0", "Khám sức khỏe tổng quát"),
        }.Select(x => new IcdCode { Code = x.Code, Name = x.Name }));
        await db.SaveChangesAsync();
    }
}
