using System.Reflection;
using HardwareHub.Application.Abstractions;
using HardwareHub.Contracts;

namespace HardwareHub.Api.Endpoints;

/// <summary>Khóa chống ghi trùng, bắt buộc với mọi yêu cầu ghi tiền: thiếu thì từ chối ngay thay vì có nguy cơ ghi hai lần.</summary>
internal sealed record IdempotencyKey(string Value)
{
    public static ValueTask<IdempotencyKey?> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        var value = context.Request.Headers[ApiProtocol.IdempotencyHeader].ToString();
        if (value.Length is 0 or > 64) throw new ValidationException([$"Thiếu hoặc sai đầu mục {ApiProtocol.IdempotencyHeader}."]);
        return ValueTask.FromResult<IdempotencyKey?>(new IdempotencyKey(value));
    }
}
