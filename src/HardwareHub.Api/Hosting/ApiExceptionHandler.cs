using HardwareHub.Application.Abstractions;
using HardwareHub.Contracts;
using HardwareHub.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Api.Hosting;

internal static class Problems
{
    public static IResult Create(int status, string code, string message) =>
        Results.Problem(detail: message, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
}

/// <summary>Đổi lỗi nghiệp vụ thành ProblemDetails có <c>code</c> và thông báo tiếng Việt; lỗi ngoài dự kiến không lộ chi tiết.</summary>
internal sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, code, message) = exception switch
        {
            ValidationException e => (StatusCodes.Status400BadRequest, ApiErrorCodes.Validation, e.Message),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, ApiErrorCodes.Validation, "Dữ liệu gửi lên không đúng định dạng."),
            ApprovalRequiredException e => (StatusCodes.Status422UnprocessableEntity, ApiErrorCodes.ApprovalRequired, e.Message),
            DomainException e => (StatusCodes.Status422UnprocessableEntity, ApiErrorCodes.Rule, e.Message),
            ForbiddenException e => (StatusCodes.Status403Forbidden, ApiErrorCodes.Forbidden, e.Message),
            NotFoundException e => (StatusCodes.Status404NotFound, ApiErrorCodes.NotFound, e.Message),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, ApiErrorCodes.Conflict, "Dữ liệu vừa được sửa ở nơi khác. Hãy tải lại rồi thử lại."),
            Microsoft.Data.SqlClient.SqlException { Number: 50001 } => (StatusCodes.Status409Conflict, ApiErrorCodes.Conflict, "Máy chủ đang xử lý một thao tác khác. Hãy thử lại."),
            _ => (StatusCodes.Status500InternalServerError, ApiErrorCodes.Unexpected, "Máy chủ gặp lỗi, đã ghi vào nhật ký."),
        };
        if (status == StatusCodes.Status500InternalServerError && !context.RequestAborted.IsCancellationRequested)
            logger.LogError(exception, "Lỗi ngoài dự kiến ở {Method} {Path}", context.Request.Method, context.Request.Path);
        await Problems.Create(status, code, message).ExecuteAsync(context);
        return true;
    }
}
