using Ams.SharedKernel.Results;

namespace Ams.SharedKernel.Api;

/// <summary>Standard JSON envelope returned by every AMS endpoint.</summary>
public sealed class ApiResponse<T>
{
    public bool Success { get; init; }

    public T? Data { get; init; }

    public IReadOnlyList<ApiError> Errors { get; init; } = [];

    public ApiMeta Meta { get; init; } = new();
}

public sealed record ApiError(string Code, string Message, string? Field = null)
{
    public static ApiError From(Error error) => new(error.Code, error.Message, error.Field);
}

public sealed class ApiMeta
{
    public string? CorrelationId { get; init; }

    public string ApiVersion { get; init; } = "1.0";

    public int? Page { get; init; }

    public int? PageSize { get; init; }

    public long? Total { get; init; }
}

public static class ApiResponse
{
    public static ApiResponse<T> Ok<T>(T data, string? correlationId, PageInfo? page = null) => new()
    {
        Success = true,
        Data = data,
        Meta = new ApiMeta
        {
            CorrelationId = correlationId,
            Page = page?.Page,
            PageSize = page?.PageSize,
            Total = page?.Total,
        },
    };

    public static ApiResponse<object> Fail(IEnumerable<Error> errors, string? correlationId) => new()
    {
        Success = false,
        Errors = errors.Select(ApiError.From).ToList(),
        Meta = new ApiMeta { CorrelationId = correlationId },
    };
}

public sealed record PageInfo(int Page, int PageSize, long Total);

/// <summary>A page of items plus the total count, as returned by paged stored procedures.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, long Total)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public PageInfo PageInfo => new(Page, PageSize, Total);
}
