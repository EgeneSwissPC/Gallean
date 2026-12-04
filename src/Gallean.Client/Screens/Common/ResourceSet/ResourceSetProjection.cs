using System.Collections.Immutable;

namespace Gallean.Client;

internal sealed record ResourceSetProjection(ImmutableArray<WorldResourceType> Types)
{
    public static ResourceSetProjection All { get; } = new(
    [
        WorldResourceType.Gold,
        WorldResourceType.LifeMana,
        WorldResourceType.DeathMana,
        WorldResourceType.RuneMana,
        WorldResourceType.InfernalMana,
        WorldResourceType.GroveMana
    ]);

    public static ResourceSetProjection Gold { get; } = new(
    [
        WorldResourceType.Gold
    ]);

    public static ResourceSetProjection Mana { get; } = new(
    [
        WorldResourceType.LifeMana,
        WorldResourceType.DeathMana,
        WorldResourceType.RuneMana,
        WorldResourceType.InfernalMana,
        WorldResourceType.GroveMana
    ]);

    private static readonly ImmutableDictionary<WorldResourceType, ResourceSetProjection> Singles =
        All.Types.ToImmutableDictionary(type => type, type => new ResourceSetProjection([type]));

    // Gallean Upgrade: just one resource type, so a zero amount (e.g. a mine producing nothing while it is upgraded)
    // shows that resource's icon instead of the first type's (gold). Cached, so equal projections are the same instance.
    public static ResourceSetProjection For(WorldResourceType type)
    {
        return Singles[type];
    }
}
