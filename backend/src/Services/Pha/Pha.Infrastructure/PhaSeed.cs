using Microsoft.EntityFrameworkCore;
using Pha.Application;
using Pha.Domain;

namespace Pha.Infrastructure;

/// <summary>Thuốc và tồn kho mẫu cho môi trường phát triển; giá chỉ để minh họa.</summary>
public static class PhaSeed
{
    public static async Task RunAsync(PhaDbContext db)
    {
        if (await db.Drugs.AnyAsync()) return;
        var today = Clock.Today;
        foreach (var (code, name, ingredient, unit, price, covered, stock) in new (string, string, string, string, decimal, bool, int)[]
        {
            ("PARA500", "Paracetamol 500mg", "Paracetamol", "Viên", 500, true, 2000),
            ("AMOX500", "Amoxicillin 500mg", "Amoxicillin (nhóm Penicillin)", "Viên", 1200, true, 1000),
            ("AUGM625", "Augmentin 625mg", "Amoxicillin + Acid clavulanic (nhóm Penicillin)", "Viên", 11500, true, 400),
            ("CEFU500", "Cefuroxim 500mg", "Cefuroxim", "Viên", 6500, true, 500),
            ("AZIT500", "Azithromycin 500mg", "Azithromycin", "Viên", 9000, true, 300),
            ("IBUP400", "Ibuprofen 400mg", "Ibuprofen", "Viên", 900, true, 800),
            ("OMEP20", "Omeprazol 20mg", "Omeprazol", "Viên", 1000, true, 1000),
            ("AMLO5", "Amlodipin 5mg", "Amlodipin", "Viên", 700, true, 1500),
            ("LOSA50", "Losartan 50mg", "Losartan", "Viên", 1500, true, 1200),
            ("METF850", "Metformin 850mg", "Metformin", "Viên", 800, true, 1500),
            ("ATOR20", "Atorvastatin 20mg", "Atorvastatin", "Viên", 1800, true, 900),
            ("LORA10", "Loratadin 10mg", "Loratadin", "Viên", 600, true, 700),
            ("SALB2", "Salbutamol 2mg", "Salbutamol", "Viên", 300, true, 600),
            ("ORES", "Oresol 245 (gói 4,1g)", "Glucose khan + Natri clorid + Kali clorid", "Gói", 1500, true, 500),
            ("VITC500", "Vitamin C 500mg", "Acid ascorbic", "Viên", 400, false, 1000),
            ("NACL09", "Natri clorid 0,9% 500ml", "Natri clorid", "Chai", 9500, true, 40),
        })
        {
            var drug = Drug.Create(code, name, ingredient, unit, price, covered, 50);
            // Hai lô khác hạn dùng để thấy được thứ tự xuất FEFO.
            drug.Receive($"{code}-A", today.AddMonths(5), stock / 4, today, "Tồn đầu kỳ");
            drug.Receive($"{code}-B", today.AddMonths(20), stock - stock / 4, today, "Tồn đầu kỳ");
            db.Drugs.Add(drug);
        }
        await db.CommitAsync();
    }
}
