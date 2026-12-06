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
}
