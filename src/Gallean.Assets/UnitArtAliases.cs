namespace Gallean.Assets;

/// <summary>
/// Gallean Upgrade: new units that borrow another unit's art until they get their own (docs/courier-leader.md).
/// Every asset whose ID has the borrowed unit as a path token (battle frames, shadows, auras, sounds, world-map
/// stack frames, face, portrait, event portrait) is also registered under the new unit's ID, unless a pack
/// already has that asset. Remove the entry once the unit ships its own pack.
/// </summary>
public static class UnitArtAliases
{
    public static IReadOnlyDictionary<string, string> NewToBorrowed { get; } = new Dictionary<string, string>
    {
        // Empty since the Mountain Clans Ram Rider (g000uu5991) ships its own pack (assets/packs/ram-rider.galleanpack).
        // The other races' Couriers (upgrade/courier-leader) add their entries here until their art ships.
    };

    internal static void Apply<TValue>(Dictionary<string, TValue> lookup) => Apply(lookup, NewToBorrowed);

    internal static void Apply<TValue>(Dictionary<string, TValue> lookup, IReadOnlyDictionary<string, string> newToBorrowed)
    {
        Dictionary<string, string> borrowedToNew = [];

        foreach ((string newId, string borrowedId) in newToBorrowed)
        {
            borrowedToNew[borrowedId] = newId;
        }

        foreach (KeyValuePair<string, TValue> entry in lookup.ToArray())
        {
            if (!borrowedToNew.Keys.Any(entry.Key.Contains))
            {
                continue;
            }

            string[] tokens = entry.Key.Split('/');

            for (int index = 0; index < tokens.Length; index++)
            {
                if (borrowedToNew.TryGetValue(tokens[index], out string? newId))
                {
                    string[] aliased = (string[])tokens.Clone();
                    aliased[index] = newId;
                    lookup.TryAdd(string.Join('/', aliased), entry.Value);
                }
            }
        }
    }
}
