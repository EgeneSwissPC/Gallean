using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): one row of the world map's army list. Portrait, name and
// level come from the army bar's card; leadership used / leader's leadership, units alive / units in the army and the
// value of every item the army carries come from WorldGetArmyListCommand.
internal sealed record WorldMapArmyRowViewModel(
    WorldStackId StackId,
    AssetSpriteKey.UnitEventPortrait? PortraitKey,
    string LeaderName,
    int Level,
    int OccupiedLeadership,
    int Leadership,
    int AliveUnits,
    int Units,
    ResourceSetViewModel ItemValue,
    bool IsFocused)
{
    public string LeadershipText => $"{OccupiedLeadership}/{Leadership}";

    public string UnitsText => $"{AliveUnits}/{Units}";

    public string LevelText => Tr("Level {0}", Level);

    public bool HasDeadUnits => AliveUnits < Units;

    public bool HasItems => ItemValue.Resources != WorldResourceSet.Empty;

    public static WorldMapArmyRowViewModel Create(WorldStackItemViewModel item, WorldGetArmyListCommand.Army army, bool isFocused)
    {
        return new WorldMapArmyRowViewModel(
            item.StackId,
            item.PortraitKey,
            item.LeaderName,
            item.Level,
            army.OccupiedLeadership,
            army.Leadership,
            army.AliveUnits,
            army.Units,
            new ResourceSetViewModel(army.ItemValue, ResourceSetProjection.All),
            isFocused);
    }
}
