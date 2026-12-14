namespace Gallean.Engine;

internal sealed record WorldMovementCosts(
    int Plain,
    int PlainLeaderDead,
    int Road,
    int Forest,
    int ForestLeaderDead,
    int ForestWithAbility,
    int Water,
    int WaterLeaderDead,
    int WaterWithAbility,
    int WaterOnly)
{
    // Gallean Upgrade: the highest of these costs (every one is finite), the bound of our search limits.
    public int MaxFiniteCost => Math.Max(
        Math.Max(Math.Max(Math.Max(Plain, PlainLeaderDead), Math.Max(Road, Forest)), Math.Max(ForestLeaderDead, ForestWithAbility)),
        Math.Max(Math.Max(Water, WaterLeaderDead), Math.Max(WaterWithAbility, WaterOnly)));
}
