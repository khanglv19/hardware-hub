using Microsoft.Extensions.DependencyInjection;
using QLCH.Application.Abstractions.Messaging;
using QLCH.Application.Abstractions.Services;
using QLCH.Application.Behaviors;

namespace QLCH.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddScoped<IApprovalService, ApprovalService>();

        // Thứ tự = thứ tự bọc: log ngoài cùng, rồi phân quyền, kiểm tra dữ liệu, cuối cùng là transaction.
        services.AddScoped<ICommandBehavior, LoggingBehavior>();
        services.AddScoped<ICommandBehavior, AuthorizationBehavior>();
        services.AddScoped<ICommandBehavior, ValidationBehavior>();
        services.AddScoped<ICommandBehavior, TransactionBehavior>();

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
