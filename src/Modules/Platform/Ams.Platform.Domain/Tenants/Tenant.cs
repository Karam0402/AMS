namespace Ams.Platform.Domain.Tenants;

public enum TenantStatus : byte
{
    Active = 1,
    Suspended = 2,
    Closed = 3,
}

/// <summary>A customer of AMS. All business data belongs to exactly one tenant.</summary>
public sealed class Tenant
{
    public int TenantId { get; init; }

    public Guid PublicId { get; init; }

    public required string Code { get; init; }

    public required string Name { get; init; }

    public TenantStatus Status { get; init; }

    public bool CanSignIn => Status == TenantStatus.Active;
}
