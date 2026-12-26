using NetArchTest.Rules;

namespace HardwareHub.Architecture.Tests;

/// <summary>
/// Kiến trúc phân lớp được kiểm bằng test: nếu ai đó cho Domain gọi EF Core,
/// hay Application gọi thẳng Infrastructure, build CI sẽ đỏ.
/// </summary>
public class LayerDependencyTests
{
    private const string Domain = "HardwareHub.Domain";
    private const string Application = "HardwareHub.Application";
    private const string Infrastructure = "HardwareHub.Infrastructure";
    private const string Presentation = "HardwareHub.App";

    private static readonly System.Reflection.Assembly DomainAssembly = typeof(HardwareHub.Domain.Common.Entity).Assembly;
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(HardwareHub.Application.DependencyInjection).Assembly;
    private static readonly System.Reflection.Assembly InfrastructureAssembly = typeof(HardwareHub.Infrastructure.DependencyInjection).Assembly;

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
    public void Contracts_know_only_the_application()
    {
        // Gói này nằm trong app ở quầy: không được kéo theo EF Core hay chuỗi kết nối
        var result = Types.InAssembly(typeof(HardwareHub.Contracts.HardwareHubClient).Assembly).ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Presentation, "HardwareHub.Api", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Printing_knows_only_the_application()
    {
        // App ở quầy dùng gói này để in, nên nó cũng không được kéo theo EF Core
        var result = Types.InAssembly(typeof(HardwareHub.Printing.DocumentRenderer).Assembly).ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Presentation, "HardwareHub.Api", "Microsoft.EntityFrameworkCore")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Counter_app_reaches_the_shop_data_only_through_the_api()
    {
        // App chỉ build được trên Windows nên kiểm qua tệp project: chỉ biết hợp đồng API và phần in
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "HardwareHub.slnx"))) folder = folder.Parent;
        var app = Path.Combine(folder.ShouldNotBeNull().FullName, "src", "HardwareHub.App");
        var project = System.Xml.Linq.XDocument.Load(Path.Combine(app, "HardwareHub.App.csproj"));
        project.Descendants("ProjectReference").Select(r => r.Attribute("Include")!.Value.Split('\\')[^1]).Order()
            .ShouldBe(["HardwareHub.Contracts.csproj", "HardwareHub.Printing.csproj"]);
        project.Descendants("PackageReference").Select(r => r.Attribute("Include")!.Value).ShouldNotContain(p => p.Contains("EntityFrameworkCore") || p.Contains("SqlClient"));
        File.ReadAllText(Path.Combine(app, "appsettings.json")).ShouldNotContain("ConnectionStrings");
    }

    [Fact]
    public void Api_endpoints_only_talk_to_the_application()
    {
        var result = Types.InAssembly(typeof(Program).Assembly).That().ResideInNamespace("HardwareHub.Api.Endpoints").ShouldNot()
            .HaveDependencyOnAny(Infrastructure, "Microsoft.EntityFrameworkCore")
            .GetResult();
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
            .Where(t => typeof(HardwareHub.Domain.Common.Entity).IsAssignableFrom(t))
            .SelectMany(t => t.GetProperties().Where(p => p.SetMethod?.IsPublic == true && p.DeclaringType == t)
                .Select(p => $"{t.Name}.{p.Name}"))
            .ToList();
        offenders.ShouldBeEmpty();
    }

    private static string Describe(TestResult result) =>
        "Vi phạm: " + string.Join(", ", result.FailingTypeNames ?? []);
}
