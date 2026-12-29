using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Settings;
using HardwareHub.Contracts;

namespace HardwareHub.Api.Endpoints;

internal static class StoreEndpoints
{
    /// <summary>Thông tin để in chứng từ. Không trả các mức đánh dấu ca: thu ngân không cần biết.</summary>
    public static void MapStore(this IEndpointRouteBuilder api) =>
        api.MapGet("/store", async (IDispatcher app, CancellationToken ct) =>
        {
            var s = (await app.QueryAsync(new GetStoreSettingsQuery(), ct)).Store;
            return new StoreProfile(s.Name, s.Address, s.Phone, s.BankInfo, s.InvoiceFooter, s.CashFloat, s.RoundingUnit);
        });
}
