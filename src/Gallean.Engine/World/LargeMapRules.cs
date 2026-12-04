namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade: rules that apply only to large maps (bigger than 192x192), so the original
/// campaigns (144x144 at most) and maps up to 192x192, the largest upstream's editor makes, play exactly as before.
/// Used by own-land vision (<see cref="OwnLandVisionCalculator"/>), summon upkeep, the resource cap and mine
/// upgrades (docs/large-map-economy.md).
/// </summary>
internal static class LargeMapRules
{
    // The largest map size that plays by the classic rules; the rules apply to maps bigger than this.
    public const int MaxClassicMapSize = 192;

    public static bool AppliesTo(WorldMap map)
    {
        return map.Width > MaxClassicMapSize && map.Height > MaxClassicMapSize;
    }

    public static bool AppliesTo(int mapSize)
    {
        return mapSize > MaxClassicMapSize;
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
