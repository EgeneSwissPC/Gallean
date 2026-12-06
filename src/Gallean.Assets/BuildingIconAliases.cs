namespace Gallean.Assets;

/// <summary>
/// Gallean Upgrade: new player buildings that borrow another building's icon until they get their own
/// (docs/courier-leader.md, phase 1b). Only the building icon is aliased (no capital picture). A pack's own icon
/// wins over the alias. Remove the entry once the building ships its own art.
/// </summary>
public static class BuildingIconAliases
{
    public static IReadOnlyDictionary<string, string> NewToBorrowed { get; } = new Dictionary<string, string>
    {
        ["g000bb5991"] = "g000bb0049" // Mountain Clans Ram Pens -> Clans Guild, until the Courier art phase
    };

    internal static void Apply<TValue>(Dictionary<string, TValue> spriteLookup)
    {
        foreach ((string newId, string borrowedId) in NewToBorrowed)
        {
            if (spriteLookup.TryGetValue($"building-icon/{borrowedId}", out TValue? value))
            {
                spriteLookup.TryAdd($"building-icon/{newId}", value);
            }
        }
    }
}
