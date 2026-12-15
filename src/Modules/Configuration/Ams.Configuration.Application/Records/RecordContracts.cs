using System.Text.Json;

namespace Ams.Configuration.Application.Records;

/// <summary>Record values keyed by field code. RowVersion is required when updating.</summary>
public sealed record SaveRecordRequest(JsonElement Data, string? RowVersion);
