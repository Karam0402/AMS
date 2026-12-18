using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Currencies;
using Ams.Platform.Application.Organization;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

/// <summary>
/// The currencies master (Platform › Currencies, SYSTEM organisation) and the signed-in user's own display currency.
/// Dropdowns read the active currencies through lookup list SYS_CURRENCIES.
/// </summary>
internal static class CurrencyEndpoints
{
    private const string Manage = "System.Currencies.Manage";

    public static void MapCurrencyEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapPut("/me/currency", async (MyCurrency request, ICurrencyService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SetMyCurrencyAsync(request.CurrencyCode, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithTags("My account")
            .WithName("Platform.Me.Currency")
            .WithSummary("Choose your own display currency. null goes back to the organisation's. Amounts are shown with its symbol, not converted.")
            .Produces<ApiResponse<MyCurrency>>();

        api.MapGet("/currencies", async (ICurrencyService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(false, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithTags("Currencies")
            .WithName("Platform.Currencies.Active")
            .WithSummary("The active currencies with their symbols and decimals, to show amounts.")
            .Produces<ApiResponse<IReadOnlyList<CurrencyItem>>>();

        var system = api.MapGroup("/system").WithTags("Currencies (platform operator)");
        system.MapGet("/currencies", async (ICurrencyService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(true, ct)).ToHttpResult(http, ctx))
            .RequirePermission(Manage)
            .WithName("System.Currencies.List")
            .WithSummary("Every currency, active or not, with its symbol and decimals.")
            .Produces<ApiResponse<IReadOnlyList<CurrencyItem>>>();

        system.MapPut("/currencies/{code}", async (string code, SaveCurrencyRequest request, ICurrencyService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveCurrencyRequest>()
            .RequirePermission(Manage)
            .WithName("System.Currencies.Save")
            .WithSummary("Add a currency or change one (name, symbol, decimals, order, active). SYSTEM organisation only.")
            .Produces<ApiResponse<Saved>>();
    }
}
