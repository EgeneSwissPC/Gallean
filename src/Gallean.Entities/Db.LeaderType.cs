namespace Gallean.Entities;

public static partial class Db
{
    public enum LeaderType
    {
        Fighter = 1,
        Explorer = 2,
        Mage = 3,
        Rod = 4,
        Noble = 5,
        Courier = 6 // Gallean Upgrade: fast rider leader (docs/courier-leader.md)
    }
}
