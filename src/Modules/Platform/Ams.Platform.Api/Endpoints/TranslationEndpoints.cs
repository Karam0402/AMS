using Ams.Infrastructure.Web;
using Ams.Infrastructure.Web.Security;
using Ams.Infrastructure.Web.Validation;
using Ams.Platform.Application.Organization;
using Ams.Platform.Application.Translations;
using Ams.SharedKernel.Api;
using Ams.SharedKernel.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Ams.Platform.Api.Endpoints;

/// <summary>
/// Screen text in several languages. /i18n is open (the sign-in page is translated too): signed in, the bundle has the
/// organisation's own wording; signed out, the global text only. The Translation Manager is under /system (global
/// text, SYSTEM organisation) and /platform (the organisation's wording).
/// </summary>
internal static class TranslationEndpoints
{
    private const string ManageGlobal = "System.Translations.Manage";
    private const string ManageTenant = "Platform.Translations.Manage";

    public static void MapTranslationEndpoints(this IEndpointRouteBuilder api)
    {
        var i18n = api.MapGroup("/i18n").WithTags("Translations").AllowAnonymous().AllowWhilePasswordChangeRequired();

        i18n.MapGet("/languages", async (ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListLanguagesAsync(false, ct)).ToHttpResult(http, ctx))
            .WithName("I18n.Languages")
            .WithSummary("The languages on offer.")
            .Produces<ApiResponse<IReadOnlyList<LanguageItem>>>();

        i18n.MapGet("/bundle/{language}", async (string language, bool? versionOnly, ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-cache";
                return (await service.BundleAsync(language, versionOnly ?? false, ct)).ToHttpResult(http, ctx);
            })
            .WithName("I18n.Bundle")
            .WithSummary("The screen text of a language as key/text pairs, with a version. versionOnly=true returns the version alone, so a cached copy can be checked cheaply.")
            .Produces<ApiResponse<TranslationBundle>>();

        api.MapPut("/me/language", async (MyLanguage request, ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SetMyLanguageAsync(request.LanguageCode, ct)).ToHttpResult(http, ctx))
            .RequireAuthorization()
            .WithTags("My account")
            .WithName("Platform.Me.Language")
            .WithSummary("Choose your own screen language. null goes back to the organisation's language.")
            .Produces<ApiResponse<MyLanguage>>();

        var system = api.MapGroup("/system").WithTags("Translations (platform operator)");
        system.MapGet("/languages", async (ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListLanguagesAsync(true, ct)).ToHttpResult(http, ctx))
            .RequirePermission(ManageGlobal)
            .WithName("System.Languages.List")
            .WithSummary("Every language, active or not, with how many keys it has text for.")
            .Produces<ApiResponse<IReadOnlyList<LanguageItem>>>();

        system.MapPut("/languages/{code}", async (string code, SaveLanguageRequest request, ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveLanguageAsync(code, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveLanguageRequest>()
            .RequirePermission(ManageGlobal)
            .WithName("System.Languages.Save")
            .WithSummary("Add a language or change one (name, native name, right-to-left, order, active). SYSTEM organisation only.")
            .Produces<ApiResponse<Saved>>();

        MapManager(system, TranslationScope.Global, ManageGlobal, "System");
        MapManager(api.MapGroup("/platform").WithTags("Translations (organisation)"), TranslationScope.Tenant, ManageTenant, "Platform");
    }

    private static void MapManager(RouteGroupBuilder group, TranslationScope scope, string permission, string name)
    {
        var what = scope == TranslationScope.Global ? "global text" : "organisation's own wording";

        group.MapGet("/translations/{language}", async (string language, string? search, string? prefix, bool? missing, int? offset, int? limit,
                ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.ListAsync(scope, new TranslationQuery(language, search, prefix, missing ?? false, offset ?? 0, limit ?? 100), ct)).ToHttpResult(http, ctx))
            .RequirePermission(permission)
            .WithName($"{name}.Translations.List")
            .WithSummary($"Keys with English and the {what} in a language. missing=true lists keys with no text yet.")
            .Produces<ApiResponse<TranslationPage>>();

        group.MapPut("/translations/{language}", async (string language, SaveTranslationsRequest request, ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
                (await service.SaveAsync(scope, language, request, ct)).ToHttpResult(http, ctx))
            .Validate<SaveTranslationsRequest>()
            .RequirePermission(permission)
            .WithName($"{name}.Translations.Save")
            .WithSummary($"Save the {what} for some keys. An empty text removes it, so the key falls back.")
            .Produces<ApiResponse<TranslationSaveResult>>();

        group.MapGet("/translations/{language}/export", async (string language, bool? missing, ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                var file = await service.ExportAsync(scope, language, missing ?? false, ct);
                if (!file.IsSuccess)
                {
                    return file.ToHttpResult(http, ctx);
                }

                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return Results.File(file.Value.Content, file.Value.ContentType, file.Value.FileName);
            })
            .RequirePermission(permission)
            .WithName($"{name}.Translations.Export")
            .WithSummary($"Download the {what} of a language as an Excel file to translate offline.");

        group.MapPost("/translations/{language}/import", async (string language, IFormFile file, ITranslationService service, HttpContext http, IRequestContext ctx, CancellationToken ct) =>
            {
                if (file.Length > 10 * 1024 * 1024)
                {
                    return Ams.SharedKernel.Results.Result<TranslationSaveResult>.Failure(
                        Ams.SharedKernel.Results.Error.Validation("FILE_TOO_LARGE", "The file can be up to 10 MB.")).ToHttpResult(http, ctx);
                }

                await using var stream = new MemoryStream();
                await file.CopyToAsync(stream, ct);
                stream.Position = 0;
                return (await service.ImportAsync(scope, language, stream, ct)).ToHttpResult(http, ctx);
            })
            .RequirePermission(permission)
            .DisableAntiforgery()
            .WithName($"{name}.Translations.Import")
            .WithSummary($"Upload a filled-in Excel file (multipart field 'file'): the Translation column is saved as the {what}. Blank cells are skipped.")
            .Produces<ApiResponse<TranslationSaveResult>>();
    }
}
