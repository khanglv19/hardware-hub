using System.Diagnostics;
using Microsoft.Extensions.Logging;
using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Behaviors;

/// <summary>Command nào cần quyền thì khai báo bằng interface này; pipeline sẽ chặn trước khi chạy handler.</summary>
public interface IRequirePermission
{
    Permission RequiredPermission { get; }
}

/// <summary>Command có kiểm tra dữ liệu đầu vào trước khi xử lý.</summary>
public interface IValidatable
{
    IEnumerable<string> Validate();
}

/// <summary>Ghi nhật ký mọi thao tác: ai, làm gì, mất bao lâu, lỗi gì (Serilog nhận qua ILogger).</summary>
internal sealed class LoggingBehavior(ILogger<LoggingBehavior> logger, ICurrentUser user) : ICommandBehavior
{
    public async Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct)
    {
        var name = command.GetType().Name;
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await next();
            logger.LogInformation("{Command} bởi {User} xong trong {Elapsed} ms", name, user.DisplayName, sw.ElapsedMilliseconds);
            return result;
        }
        catch (DomainException ex)
        {
            logger.LogWarning("{Command} bởi {User} bị từ chối: {Reason}", name, user.DisplayName, ex.Message);
            throw;
        }
        catch (Exception ex) when (ex is not (ValidationException or ForbiddenException))
        {
            logger.LogError(ex, "{Command} bởi {User} lỗi", name, user.DisplayName);
            throw;
        }
    }
}

internal sealed class AuthorizationBehavior(ICurrentUser user) : ICommandBehavior
{
    public Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct)
    {
        if (command is IRequirePermission secured && !user.Can(secured.RequiredPermission))
            throw new ForbiddenException($"Bạn không có quyền thực hiện thao tác này ({secured.RequiredPermission}).");
        return next();
    }
}

internal sealed class ValidationBehavior : ICommandBehavior
{
    public Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct)
    {
        if (command is IValidatable validatable)
        {
            var errors = validatable.Validate().ToList();
            if (errors.Count > 0) throw new ValidationException(errors);
        }
        return next();
    }
}

/// <summary>Mỗi command là một transaction; domain event được xử lý bên trong transaction đó.</summary>
internal sealed class TransactionBehavior(IUnitOfWork unitOfWork) : ICommandBehavior
{
    public Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(next, ct);
}
