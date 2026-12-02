namespace Gallean.Engine;

internal static class ResourceSetCalculator
{
    // Gallean Upgrade: sums are computed in long and clamped to the int range, so amounts near int.MaxValue (large
    // maps have no 9999 cap) stop at the limit instead of wrapping negative.
    public static WorldResourceSet Add(WorldResourceSet a, WorldResourceSet b)
    {
        return new WorldResourceSet(
            SaturatingAdd(a.Gold, b.Gold),
            SaturatingAdd(a.DeathMana, b.DeathMana),
            SaturatingAdd(a.RuneMana, b.RuneMana),
            SaturatingAdd(a.LifeMana, b.LifeMana),
            SaturatingAdd(a.InfernalMana, b.InfernalMana),
            SaturatingAdd(a.GroveMana, b.GroveMana)
        );
    }

    private static int SaturatingAdd(int a, int b)
    {
        return ToInt((long)a + b);
    }

    private static int ToInt(long value)
    {
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }

    public static WorldResourceSet Subtract(WorldResourceSet a, WorldResourceSet b)
    {
        if (!CanAfford(a, b))
        {
            throw new OverflowException();
        }

        return new WorldResourceSet(
            a.Gold - b.Gold,
            a.DeathMana - b.DeathMana,
            a.RuneMana - b.RuneMana,
            a.LifeMana - b.LifeMana,
            a.InfernalMana - b.InfernalMana,
            a.GroveMana - b.GroveMana
        );
    }

    public static WorldResourceSet Multiply(WorldResourceSet set, int factor)
    {
        return new WorldResourceSet(
            set.Gold * factor,
            set.DeathMana * factor,
            set.RuneMana * factor,
            set.LifeMana * factor,
            set.InfernalMana * factor,
            set.GroveMana * factor
        );
    }

    public static WorldResourceSet ScalePercent(WorldResourceSet set, int percent)
    {
        return new WorldResourceSet(
            ToInt((long)set.Gold * percent / 100),
            ToInt((long)set.DeathMana * percent / 100),
            ToInt((long)set.RuneMana * percent / 100),
            ToInt((long)set.LifeMana * percent / 100),
            ToInt((long)set.InfernalMana * percent / 100),
            ToInt((long)set.GroveMana * percent / 100)
        );
    }

    public static WorldResourceSet Clamp(WorldResourceSet set, int max)
    {
        return new WorldResourceSet(
            Math.Min(set.Gold, max),
            Math.Min(set.DeathMana, max),
            Math.Min(set.RuneMana, max),
            Math.Min(set.LifeMana, max),
            Math.Min(set.InfernalMana, max),
            Math.Min(set.GroveMana, max)
        );
    }

    public static bool CanAfford(WorldResourceSet available, WorldResourceSet cost)
    {
        return available.Gold >= cost.Gold &&
               available.DeathMana >= cost.DeathMana &&
               available.RuneMana >= cost.RuneMana &&
               available.LifeMana >= cost.LifeMana &&
               available.InfernalMana >= cost.InfernalMana &&
               available.GroveMana >= cost.GroveMana;
    }
}
