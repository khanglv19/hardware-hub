using NetArchTest.Rules;

namespace QLCH.Architecture.Tests;

/// <summary>
/// Kiến trúc phân lớp được kiểm bằng test: nếu ai đó cho Domain gọi EF Core,
/// hay Application gọi thẳng Infrastructure, build CI sẽ đỏ.
/// </summary>
public class LayerDependencyTests
{
    private const string Domain = "QLCH.Domain";
    private const string Application = "QLCH.Application";
    private const string Infrastructure = "QLCH.Infrastructure";
    private const string Presentation = "QLCH.App";

    private static readonly System.Reflection.Assembly DomainAssembly = typeof(QLCH.Domain.Common.Entity).Assembly;
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(QLCH.Application.DependencyInjection).Assembly;
    private static readonly System.Reflection.Assembly InfrastructureAssembly = typeof(QLCH.Infrastructure.DependencyInjection).Assembly;

    [Fact]
    public void Domain_depends_on_nothing()
    {
        var result = Types.InAssembly(DomainAssembly).ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Presentation, "Microsoft.EntityFrameworkCore", "Microsoft.Extensions")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_ui()
    {
        var result = Types.InAssembly(ApplicationAssembly).ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Presentation, "Microsoft.EntityFrameworkCore")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_ui()
    {
        var result = Types.InAssembly(InfrastructureAssembly).ShouldNot().HaveDependencyOn(Presentation).GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Modules_in_domain_do_not_reach_into_each_other_except_through_shared_kernel()
    {
        // Bán hàng không được biết Kho hay Công nợ: chúng giao tiếp qua domain event.
        var result = Types.InAssembly(DomainAssembly).That().ResideInNamespace($"{Domain}.Sales").ShouldNot()
            .HaveDependencyOnAny($"{Domain}.Inventory", $"{Domain}.Debts", $"{Domain}.Cash", $"{Domain}.Purchasing")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Domain_entities_have_no_public_setters()
    {
        var offenders = DomainAssembly.GetTypes()
            .Where(t => typeof(QLCH.Domain.Common.Entity).IsAssignableFrom(t))
            .SelectMany(t => t.GetProperties().Where(p => p.SetMethod?.IsPublic == true && p.DeclaringType == t)
                .Select(p => $"{t.Name}.{p.Name}"))
            .ToList();
        offenders.ShouldBeEmpty();
    }

    private static string Describe(TestResult result) =>
        "Vi phạm: " + string.Join(", ", result.FailingTypeNames ?? []);
}
