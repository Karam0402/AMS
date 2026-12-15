using Ams.Configuration.Application.Abstractions;
using Ams.Configuration.Domain.Endpoints;
using Microsoft.Extensions.Caching.Memory;

namespace Ams.Configuration.Application.Endpoints;

/// <summary>
/// The approved procedure registry, re-checked against the database's real procedure signatures every five minutes.
/// Publishing always reads it fresh.
/// </summary>
public interface IApprovedProcedureCatalog
{
    Task<IReadOnlyDictionary<string, ApprovedProcedure>> GetAsync(bool fresh, CancellationToken cancellationToken);
}

public sealed class ApprovedProcedureCatalog(IEndpointRepository endpoints, IMemoryCache cache) : IApprovedProcedureCatalog
{
    private const string Key = "dyn:registry";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyDictionary<string, ApprovedProcedure>> GetAsync(bool fresh, CancellationToken cancellationToken)
    {
        if (!fresh && cache.TryGetValue(Key, out IReadOnlyDictionary<string, ApprovedProcedure>? cached) && cached is not null)
        {
            return cached;
        }

        var list = await endpoints.ListApprovedProceduresAsync(cancellationToken).ConfigureAwait(false);
        var registry = list.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        cache.Set(Key, (IReadOnlyDictionary<string, ApprovedProcedure>)registry, Lifetime);
        return registry;
    }
}
