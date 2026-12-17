namespace HardwareHub.Application.Abstractions.Messaging;

/// <summary>Yêu cầu thay đổi dữ liệu (một use case). Mỗi command chạy trong một transaction.</summary>
public interface ICommand<TResult>;

/// <summary>Yêu cầu chỉ đọc. Không đi qua transaction, không phát sinh domain event.</summary>
public interface IQuery<TResult>;

public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResult> where TQuery : IQuery<TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken ct);
}

/// <summary>Kết quả rỗng cho command không trả gì.</summary>
public readonly record struct Unit
{
    public static readonly Unit Value = new();
}

/// <summary>
/// Điểm vào duy nhất từ giao diện vào Application: ViewModel chỉ gửi command/query qua đây,
/// không biết handler, DbContext hay transaction.
/// </summary>
public interface IDispatcher
{
    Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default);
    Task<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default);
}

/// <summary>Bước xử lý chung bọc quanh mọi command (log, phân quyền, transaction...), chạy theo thứ tự đăng ký.</summary>
public interface ICommandBehavior
{
    Task<TResult> HandleAsync<TResult>(ICommand<TResult> command, Func<Task<TResult>> next, CancellationToken ct);
}
