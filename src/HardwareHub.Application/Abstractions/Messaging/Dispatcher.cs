using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace HardwareHub.Application.Abstractions.Messaging;

/// <summary>Bộ điều phối nhẹ, tự viết (không phụ thuộc thư viện ngoài), tìm handler qua DI.</summary>
internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<(Type, Type), object> Wrappers = new();

    public Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default)
    {
        var wrapper = (HandlerWrapper<TResult>)Wrappers.GetOrAdd((command.GetType(), typeof(TResult)),
            key => Activator.CreateInstance(typeof(CommandWrapper<,>).MakeGenericType(key.Item1, key.Item2))!);

        Func<Task<TResult>> pipeline = () => wrapper.HandleAsync(command, services, ct);

        // Bọc ngược: behavior đăng ký đầu tiên nằm ngoài cùng.
        foreach (var behavior in services.GetServices<ICommandBehavior>().Reverse())
        {
            var next = pipeline;
            pipeline = () => behavior.HandleAsync(command, next, ct);
        }
        return pipeline();
    }

    public Task<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default)
    {
        var wrapper = (HandlerWrapper<TResult>)Wrappers.GetOrAdd((query.GetType(), typeof(TResult)),
            key => Activator.CreateInstance(typeof(QueryWrapper<,>).MakeGenericType(key.Item1, key.Item2))!);
        return wrapper.HandleAsync(query, services, ct);
    }

    private abstract class HandlerWrapper<TResult>
    {
        public abstract Task<TResult> HandleAsync(object request, IServiceProvider sp, CancellationToken ct);
    }

    private sealed class CommandWrapper<TCommand, TResult> : HandlerWrapper<TResult> where TCommand : ICommand<TResult>
    {
        public override Task<TResult> HandleAsync(object request, IServiceProvider sp, CancellationToken ct) =>
            sp.GetRequiredService<ICommandHandler<TCommand, TResult>>().HandleAsync((TCommand)request, ct);
    }

    private sealed class QueryWrapper<TQuery, TResult> : HandlerWrapper<TResult> where TQuery : IQuery<TResult>
    {
        public override Task<TResult> HandleAsync(object request, IServiceProvider sp, CancellationToken ct) =>
            sp.GetRequiredService<IQueryHandler<TQuery, TResult>>().HandleAsync((TQuery)request, ct);
    }
}
