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
        ["g000uu5991"] = "g000uu0045", // Mountain Clans Courier (Ram Rider) -> Clans Engineer, until phase 3 art
        // Phase 4: each race's Courier borrows its Explorer leader's art until its own art ships.
        ["g000uu5992"] = "g000uu0020", // Empire Herald -> Ranger
        ["g000uu5993"] = "g000uu0071", // Legions Hell Rider -> Counselor
        ["g000uu5994"] = "g000uu0097", // Undead Wraith Courier -> Nosferat
        ["g000uu5995"] = "g000uu8011" // Elves Stag Rider -> Guardian
    };

    internal static void Apply<TValue>(Dictionary<string, TValue> lookup)
    {
        Dictionary<string, string> borrowedToNew = [];

        foreach ((string newId, string borrowedId) in NewToBorrowed)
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
