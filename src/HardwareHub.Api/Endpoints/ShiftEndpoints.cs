using HardwareHub.Api.Hosting;
using HardwareHub.Api.Security;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Cash;
using HardwareHub.Contracts;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Api.Endpoints;

/// <summary>Ca của người đang đăng nhập. Trước khi kết toán, API không trả doanh thu hay tiền lý thuyết (đếm mù).</summary>
internal static class ShiftEndpoints
{
    public static void MapShifts(this IEndpointRouteBuilder api)
    {
        var shift = api.MapGroup("/shifts/current").Require(Permission.ManageShift).AtShopOnly();
        // Đăng nhập là có ca: đang mở thì trả ca đó, chưa có thì mở với tiền dự phòng
        shift.MapPut("/", async (IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new EnsureShiftOpenCommand(), ct);
            return await app.QueryAsync(new GetOpenShiftQuery(), ct);
        });
        shift.MapPost("/expenses", async (RecordExpenseRequest r, IdempotencyKey key, IDispatcher app, CancellationToken ct) =>
        {
            await app.SendAsync(new RecordExpenseCommand(r.Amount, r.Note, IdempotencyKey: key.Value), ct);
            return Results.NoContent();
        });
        shift.MapPost("/close", async (CloseShiftRequest r, IdempotencyKey key, IDispatcher app, ReportCopyMonitor copy, CancellationToken ct) =>
        {
            var result = await app.SendAsync(new CloseOutShiftCommand(r.Count, IdempotencyKey: key.Value), ct);
            copy.SendSoon(); // cuối ngày máy có thể tắt ngay sau khi kết toán
            return result;
        });
    }
}
