namespace Gallean.Entities;

public static partial class Db
{
    public enum BuildingType
    {
        Guild = 0,
        Heal = 1,
        Magic = 2,
        Unit = 3,

        // Gallean Upgrade: the Courier's building (docs/courier-leader.md, phase 1b).
        Stable = 4
    }
}
