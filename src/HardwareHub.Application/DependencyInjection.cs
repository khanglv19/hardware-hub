using Microsoft.Extensions.DependencyInjection;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;

namespace HardwareHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<DataExchange.ImportPlanner>();
        services.AddScoped<Sales.OrderPricer>();
        services.AddScoped<Sales.CartSession>();
        services.AddScoped<Identity.CredentialVerifier>();
        services.AddScoped<Identity.SessionIssuer>();
        services.AddScoped<Reports.ReportCopyBuilder>();

        // Thứ tự = thứ tự bọc: log ngoài cùng, rồi phân quyền, kiểm tra dữ liệu, cuối cùng là transaction.
        services.AddScoped<ICommandBehavior, LoggingBehavior>();
        services.AddScoped<ICommandBehavior, AuthorizationBehavior>();
        services.AddScoped<ICommandBehavior, ValidationBehavior>();
        services.AddScoped<ICommandBehavior, TransactionBehavior>();
        services.AddScoped<ICommandBehavior, IdempotencyBehavior>(); // gửi trùng thì trả kết quả cũ
        services.AddScoped<ICommandBehavior, AuditBehavior>(); // trong transaction: ghi nhật ký cùng lúc với dữ liệu

        RegisterHandlers(services);
        return services;
    }

    private static void RegisterHandlers(IServiceCollection services)
    {
        var openTypes = new[] { typeof(ICommandHandler<,>), typeof(IQueryHandler<,>), typeof(IDomainEventHandler<>) };
        var types = typeof(DependencyInjection).Assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false });

        foreach (var type in types)
        foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType && openTypes.Contains(i.GetGenericTypeDefinition())))
            services.AddScoped(iface, type);
    }
}
