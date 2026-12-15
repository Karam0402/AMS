namespace Ams.SharedKernel.Logging;

/// <summary>Identifies the API operation being executed, so database logs can be linked to it.</summary>
public interface IApiCallInfo
{
    string? ApiIdentifier { get; }

    string? Module { get; }
}
