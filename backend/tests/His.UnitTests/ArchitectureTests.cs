using System.Reflection;
using Xunit;

namespace His.UnitTests;

/// <summary>Giữ đúng chiều phụ thuộc của Clean Architecture và ranh giới giữa các service.</summary>
public class ArchitectureTests
{
    public static TheoryData<string, Assembly, Assembly> Services => new()
    {
        { "Emr", typeof(Emr.Domain.Patient).Assembly, typeof(Emr.Application.IEmrQueries).Assembly },
        { "Pha", typeof(Pha.Domain.Drug).Assembly, typeof(Pha.Application.IPhaQueries).Assembly },
        { "Pay", typeof(Pay.Domain.BillingAccount).Assembly, typeof(Pay.Application.IPayQueries).Assembly },
    };

    private static List<string> References(Assembly a) =>
        a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => !n.StartsWith("System")).ToList();

    [Theory]
    [MemberData(nameof(Services))]
    public void Inner_layers_do_not_depend_on_outer_ones(string service, Assembly domain, Assembly application)
    {
        Assert.All(References(domain), r => Assert.Equal("His.SharedKernel", r));
        string[] allowed = [$"{service}.Domain", "His.SharedKernel", "His.Application", "His.Contracts"];
        Assert.All(References(application), r => Assert.Contains(r, allowed));
    }
}
