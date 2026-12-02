namespace Gallean.Client;

internal sealed record WorldIncomeRowViewModel(WorldResourceType Type, int CapitalIncome, int ResourceNodesIncome, int Income)
{
    public string Name => Type switch
    {
        WorldResourceType.Gold => Tr("Gold"),
        WorldResourceType.LifeMana => Tr("Life mana"),
        WorldResourceType.DeathMana => Tr("Death mana"),
        WorldResourceType.RuneMana => Tr("Rune mana"),
        WorldResourceType.InfernalMana => Tr("Infernal mana"),
        WorldResourceType.GroveMana => Tr("Grove mana")
    };

    public IconMoniker Icon => Type switch
    {
        WorldResourceType.Gold => IconMoniker.Gold,
        WorldResourceType.LifeMana => IconMoniker.ManaLife,
        WorldResourceType.DeathMana => IconMoniker.ManaDeath,
        WorldResourceType.RuneMana => IconMoniker.ManaRune,
        WorldResourceType.InfernalMana => IconMoniker.ManaInfernal,
        WorldResourceType.GroveMana => IconMoniker.ManaGrove
    };

    public string CapitalIncomeText => ResourceAmountFormatter.Format(CapitalIncome);

    public string ResourceNodesIncomeText => ResourceAmountFormatter.Format(ResourceNodesIncome);

    // Gallean Upgrade, map rule "town income": the towns column (gold only), shown when the map has the rule.
    public int TownsIncome { get; init; }

    public bool ShowTowns { get; init; }

    public string TownsIncomeText => ResourceAmountFormatter.Format(TownsIncome);

    public string IncomeText => $"+{ResourceAmountFormatter.Format(Income)}";

    // Gallean Upgrade (docs/large-map-economy.md): the exact amount the player has, shown in the income tooltip while
    // the resource plate shortens an amount (1.2M).
    public long Treasury { get; init; }

    public bool ShowTreasury { get; init; }

    public string TreasuryText => Treasury.ToString(System.Globalization.CultureInfo.CurrentCulture);
}
