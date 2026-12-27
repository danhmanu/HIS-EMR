using His.SharedKernel;

namespace Emr.Domain;

public enum Gender { Male, Female, Other }

/// <summary>Thẻ BHYT 15 ký tự: 2 chữ đối tượng, 1 số mức hưởng, 2 số tỉnh, 10 số mã BHXH.</summary>
public sealed record InsuranceCard
{
    public string Number { get; private init; } = "";
    public DateOnly ValidFrom { get; private init; }
    public DateOnly ValidTo { get; private init; }

    private InsuranceCard() { }

    public static InsuranceCard Create(string? number, DateOnly validFrom, DateOnly validTo)
    {
        var n = Guard.Required(number, "Số thẻ BHYT").Replace(" ", "").ToUpperInvariant();
        var wellFormed = n.Length == 15 && char.IsAsciiLetterUpper(n[0]) && char.IsAsciiLetterUpper(n[1])
            && n[2] is >= '1' and <= '5' && n[3..].All(char.IsAsciiDigit);
        Guard.Against(!wellFormed, "Số thẻ BHYT phải gồm 15 ký tự: 2 chữ cái, mức hưởng 1-5 và 12 chữ số.");
        Guard.Against(validTo < validFrom, "Hạn thẻ BHYT không hợp lệ.");
        return new InsuranceCard { Number = n, ValidFrom = validFrom, ValidTo = validTo };
    }

    /// <summary>Tỷ lệ quỹ BHYT chi trả theo ký tự mức hưởng, khi khám đúng tuyến.</summary>
    public int CoveragePercent => Number[2] switch { '1' or '2' or '5' => 100, '3' => 95, _ => 80 };

    public bool IsValidOn(DateOnly date) => date >= ValidFrom && date <= ValidTo;
}

public sealed record PatientProfile(
    string? FullName, DateOnly DateOfBirth, Gender Gender, string? CitizenId, string? Phone, string? Address,
    IReadOnlyList<string>? Allergies);

public sealed class Patient : AggregateRoot
{
    public string Code { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public DateOnly DateOfBirth { get; private set; }
    public Gender Gender { get; private set; }
    public string? CitizenId { get; private set; }
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public List<string> Allergies { get; private set; } = [];
    public InsuranceCard? Insurance { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Patient() { }

    public static Patient Create(string code, PatientProfile profile, InsuranceCard? insurance)
    {
        var p = new Patient { Code = code, CreatedAt = DateTime.UtcNow };
        p.Update(profile, insurance);
        return p;
    }

    public void Update(PatientProfile profile, InsuranceCard? insurance)
    {
        Guard.Against(profile.DateOfBirth > DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)) || profile.DateOfBirth.Year < 1900,
            "Ngày sinh không hợp lệ.");
        var citizenId = Guard.Optional(profile.CitizenId, "Số CCCD", 12);
        Guard.Against(citizenId is not null && (citizenId.Length != 12 || !citizenId.All(char.IsAsciiDigit)), "Số CCCD phải gồm 12 chữ số.");

        FullName = Guard.Required(profile.FullName, "Họ tên", 150).ToUpper(new System.Globalization.CultureInfo("vi-VN"));
        DateOfBirth = profile.DateOfBirth;
        Gender = profile.Gender;
        CitizenId = citizenId;
        Phone = Guard.Optional(profile.Phone, "Số điện thoại", 20);
        Address = Guard.Optional(profile.Address, "Địa chỉ", 300);
        Allergies = (profile.Allergies ?? []).Select(a => a.Trim()).Where(a => a.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Insurance = insurance;
        Touch();
    }

    /// <summary>Dị ứng trùng với hoạt chất (hoặc nhóm nằm trong tên hoạt chất) của thuốc định kê.</summary>
    public string? FindAllergyTo(string activeIngredient) =>
        Allergies.FirstOrDefault(a => activeIngredient.Contains(a, StringComparison.OrdinalIgnoreCase)
                                      || a.Contains(activeIngredient, StringComparison.OrdinalIgnoreCase));
}
