namespace Ams.Infrastructure.Web.Modules;

/// <summary>Endpoint metadata naming the owning module; used by logging and authorization.</summary>
public sealed record ModuleMetadata(string Name);
