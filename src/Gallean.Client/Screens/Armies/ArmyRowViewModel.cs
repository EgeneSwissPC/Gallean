using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (docs/armies-overview.md): one row of the Armies list (an army of the player with its leader). The
// leader's portrait sits left of the columns; UnitLine holds the army's other units (shown under the columns).
internal sealed record ArmyRowViewModel(
    WorldStackId StackId,
    ArmyUnitViewModel Leader,
    string LeaderName,
    int Level,
    int LeaderTypeOrder,
    string LeaderTypeText,
    int MovementPoints,
    int MaxMovementPoints,
    int OccupiedLeadership,
    int Leadership,
    int AliveUnits,
    int Units,
    ResourceSetViewModel ItemValue,
    ArmyOrderStatus Order,
    string OrderText,
    int Experience,
    int NextLevelExperience,
    bool IsMaxLevel,
    IReadOnlyList<ArmyUnitViewModel> UnitLine)
{
    public string LevelText => Level.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public string MovementText => $"{MovementPoints} / {MaxMovementPoints}";

    public string LeadershipText => $"{OccupiedLeadership} / {Leadership}";

    public string UnitsText => $"{AliveUnits} / {Units}";

    public bool HasDeadUnits => AliveUnits < Units;

    public bool HasItems => ItemValue.Resources != WorldResourceSet.Empty;

    // Sort key of the item column: everything the items are worth, gold and mana together.
    public int ItemValueTotal =>
        ItemValue.Resources.Gold + ItemValue.Resources.DeathMana + ItemValue.Resources.RuneMana +
        ItemValue.Resources.LifeMana + ItemValue.Resources.InfernalMana + ItemValue.Resources.GroveMana;

    public bool HasOrder => Order.Kind != ArmyOrderKind.None;

    // Experience still needed for the next level (the experience column's sort key; max level sorts last).
    public int ExperienceLeft => IsMaxLevel ? int.MaxValue : Math.Max(0, NextLevelExperience - Experience);

    public string ExperienceText => IsMaxLevel ? Tr("Max level") : $"{Experience} / {NextLevelExperience}";

    public bool IsLevelUpReady => !IsMaxLevel && Experience >= NextLevelExperience;
}

// One small portrait of the unit line under an army's row: level, the lost-hitpoints fill and a red frame when
// wounded, greyed when dead (dead units stay in the army until resurrected).
internal sealed record ArmyUnitViewModel(
    WorldUnitId UnitId,
    AssetSpriteKey.UnitFace FaceKey,
    string Name,
    int Level,
    int Hitpoints,
    int MaxHitpoints,
    bool IsAlive,
    int HighLevelRank)
{
    public bool IsWounded => IsAlive && Hitpoints < MaxHitpoints;

    public string LevelText => Level.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public string ToolTip => Tr("{0}, level {1}: {2} / {3} hit points", Name, Level, Hitpoints, MaxHitpoints);
}
