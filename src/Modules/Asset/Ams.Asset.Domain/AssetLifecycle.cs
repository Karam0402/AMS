namespace Ams.Asset.Domain;

public static class AssetStatus
{
    public const string InStore = "InStore";
    public const string Allocated = "Allocated";
    public const string InRepair = "InRepair";
    public const string Retired = "Retired";
    public const string Lost = "Lost";
    public const string Disposed = "Disposed";

    public static readonly IReadOnlyList<string> All = [InStore, Allocated, InRepair, Retired, Lost, Disposed];
}

public static class AssetAction
{
    public const string Allocate = "Allocate";
    public const string Return = "Return";
    public const string Transfer = "Transfer";
    public const string StatusChange = "StatusChange";
    public const string Dispose = "Dispose";
}

/// <summary>
/// The asset lifecycle. The database procedure Asset.usp_Asset_Move enforces the same rules; this copy gives the UI
/// the list of actions it may offer and lets the API refuse an impossible step with a clear message before calling SQL.
/// </summary>
public static class AssetLifecycle
{
    private static readonly Dictionary<string, string[]> StatusTargets = new(StringComparer.Ordinal)
    {
        [AssetStatus.InStore] = [AssetStatus.InRepair, AssetStatus.Retired, AssetStatus.Lost],
        [AssetStatus.Allocated] = [AssetStatus.InRepair, AssetStatus.Lost],
        [AssetStatus.InRepair] = [AssetStatus.InStore, AssetStatus.Allocated],
        [AssetStatus.Retired] = [AssetStatus.InStore],
        [AssetStatus.Lost] = [AssetStatus.InStore],
        [AssetStatus.Disposed] = [],
    };

    /// <summary>The actions possible from a status.</summary>
    public static IReadOnlyList<string> AllowedActions(string status) => status switch
    {
        AssetStatus.InStore => [AssetAction.Allocate, AssetAction.Transfer, AssetAction.StatusChange, AssetAction.Dispose],
        AssetStatus.Allocated => [AssetAction.Return, AssetAction.Transfer, AssetAction.StatusChange],
        AssetStatus.InRepair or AssetStatus.Retired or AssetStatus.Lost => [AssetAction.StatusChange, AssetAction.Dispose],
        _ => [],
    };

    public static IReadOnlyList<string> StatusChangeTargets(string status, bool isAssigned) =>
        StatusTargets.TryGetValue(status, out var targets)
            ? targets.Where(t => !(status == AssetStatus.InRepair && t == AssetStatus.Allocated && !isAssigned)).ToList()
            : [];

    /// <summary>Null when the step is allowed; otherwise the reason it is not.</summary>
    public static string? Check(string status, string action, string? toStatus, bool isAssigned)
    {
        if (status == AssetStatus.Disposed)
        {
            return "A disposed asset cannot be changed.";
        }

        if (!AllowedActions(status).Contains(action))
        {
            return action switch
            {
                AssetAction.Allocate => "Only an asset in store can be allocated. Use Transfer to move an allocated asset.",
                AssetAction.Return => "Only an allocated asset can be returned.",
                AssetAction.Transfer => "Only an asset in store or allocated can be transferred.",
                AssetAction.Dispose => "Return the asset before disposing of it.",
                _ => "This step is not allowed from the current status.",
            };
        }

        if (action == AssetAction.StatusChange && (toStatus is null || !StatusChangeTargets(status, isAssigned).Contains(toStatus)))
        {
            return "This status change is not allowed from the current status.";
        }

        return null;
    }
}
