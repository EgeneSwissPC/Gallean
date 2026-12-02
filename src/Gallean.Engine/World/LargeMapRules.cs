namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade: rules that apply only to large maps (256x256 and bigger), so the original
/// campaigns and scenarios (144x144 at most) play exactly as before.
/// Used by own-land vision (<see cref="OwnLandVisionCalculator"/>), summon upkeep, the resource cap and mine
/// upgrades (docs/large-map-economy.md).
/// </summary>
internal static class LargeMapRules
{
    public const int MinMapSize = 256;

    public static bool AppliesTo(WorldMap map)
    {
        return map.Width >= MinMapSize && map.Height >= MinMapSize;
    }

    public static bool AppliesTo(int mapSize)
    {
        return mapSize >= MinMapSize;
    }

    // The most gold or mana of one kind a player can hold: int.MaxValue on large maps, the game's 9999
    // (GlobalVariables.MaxResourceAmount) elsewhere. AI spending lines keep using MaxResourceAmount on every map.
    public static int GetResourceCap(WorldMap map, GlobalVariables globals)
    {
        return AppliesTo(map) ? int.MaxValue : globals.MaxResourceAmount;
    }

    public static int GetResourceCap(int mapSize, GlobalVariables globals)
    {
        return AppliesTo(mapSize) ? int.MaxValue : globals.MaxResourceAmount;
    }
}
