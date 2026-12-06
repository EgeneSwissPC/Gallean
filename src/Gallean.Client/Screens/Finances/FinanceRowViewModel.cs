using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (docs/finances-overview.md): one row of the finances list (a gold mine or a mana source).
internal sealed record FinanceRowViewModel(
    WorldResourceNodeId Id,
    WorldResourceType ResourceType,
    string Name,
    IconMoniker Icon,
    int Level,
    string LevelText,
    string StatusText,
    int StatusOrder,
    bool IsStatusWarning,
    int Income,
    string OwnerText,
    int OwnerOrder,
    bool IsOwn,
    WorldPosition Position)
{
    public string IncomeText => $"+{ResourceAmountFormatter.Format(Income)}";

    // Phase 2: the row's Upgrade / Resume button (own mines on large maps that can start or resume an upgrade); null =
    // no button (other players' mines, max level, upgrade running, classic maps).
    public FinanceUpgradeViewModel? Upgrade { get; init; }

    public bool HasUpgrade => Upgrade is not null;
}

// The row's upgrade offer: label (Upgrade / Resume), gold price (red when unaffordable, like the mine popup's button),
// why it can't be pressed (tooltip; null = it can), and what the confirmation says.
internal sealed record FinanceUpgradeViewModel(
    string Label,
    int Cost,
    OfferStatusViewModel Status,
    string? Reason,
    int TargetLevel,
    int Turns,
    bool IsResume)
{
    public bool CanUpgrade => Reason is null;
}
