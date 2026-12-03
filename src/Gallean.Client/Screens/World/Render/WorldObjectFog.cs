using Gallean.Common;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

// Which map objects (forests, mountains, landmarks, cities, ...) the view player sees. The composer builds the object
// lists and the content provider the object atlas without the fog, so a step that reveals tiles keeps both (on a well
// explored 1024x1024 map, re-sorting and re-packing ~120k objects cost ~70 ms per such step); the renderer and the minimap
// ask this for the sprites they draw instead. An object shows when any tile from FogWindowMask.Padding tiles up and left
// of its footprint to its bottom-right corner is explored, or, on the map edge, when a tile of the footprint itself is.
internal sealed class WorldObjectFog : IEquatable<WorldObjectFog>
{
    public static readonly WorldObjectFog AllVisible = new(new WorldVisibility(0, 0, null));

    private readonly WorldVisibility visibility;
    private readonly FogWindowMask? mask;

    private WorldObjectFog(WorldVisibility visibility)
    {
        this.visibility = visibility;
        mask = visibility.Fog is null ? null : FogWindowMask.For(visibility.Fog);
    }

    public bool IsAllVisible => visibility.Fog is null;

    // The explored tiles; null when the fog is off.
    public ImmutableBitmap? Fog => visibility.Fog;

    public static WorldObjectFog Create(WorldVisibility visibility)
    {
        return visibility.Fog is null ? AllVisible : new WorldObjectFog(visibility);
    }

    public static bool IsVisible(WorldVisibility visibility, WorldFootprint footprint)
    {
        return IsVisible(visibility, visibility.Fog is null ? null : FogWindowMask.For(visibility.Fog), footprint);
    }

    // The footprint the fog test uses for an object: buildings, sites and their banners and shadows use the whole
    // footprint of their location, single-tile objects their tile.
    public static WorldFootprint GetFootprint(MapObject item)
    {
        return item switch
        {
            Fortification fortification => fortification.Footprint,
            Site site => site.Footprint,
            Landmark landmark => landmark.Footprint,
            ObjectShadow shadow => shadow.Footprint,
            Mountain mountain => mountain.Footprint,
            MountainCloud cloud => cloud.Footprint,
            LocationBanner banner => banner.Footprint,
            RuinBanner banner => banner.Footprint,
            CityShield shield => shield.Footprint,
            _ => new WorldFootprint(item.Position, 1, 1)
        };
    }

    public bool Equals(WorldObjectFog? other)
    {
        return other is not null && (ReferenceEquals(this, other) || visibility.Equals(other.visibility));
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as WorldObjectFog);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(visibility.Width, visibility.Height, visibility.Fog is null);
    }

    public bool IsVisible(MapObject item)
    {
        return IsAllVisible || IsVisible(GetFootprint(item));
    }

    public bool IsVisible(WorldFootprint footprint)
    {
        return IsAllVisible || IsVisible(visibility, mask, footprint);
    }

    private static bool IsVisible(WorldVisibility visibility, FogWindowMask? mask, WorldFootprint footprint)
    {
        WorldPosition topLeft = footprint.TopLeft;
        WorldPosition bottomRight = new(topLeft.X + footprint.Width - 1, topLeft.Y + footprint.Height - 1);
        int edgePadding = Math.Max(footprint.Width, footprint.Height) + 1;

        bool onEdge = topLeft.X < edgePadding ||
                      topLeft.Y < edgePadding ||
                      bottomRight.X >= visibility.Width - edgePadding ||
                      bottomRight.Y >= visibility.Height - edgePadding;

        if (onEdge && !visibility.IsAnyRevealed(footprint))
        {
            return false;
        }

        if (mask is not null && mask.Contains(footprint))
        {
            return mask.IsAnyExploredAround(footprint);
        }

        const int isometricPadding = FogWindowMask.Padding;

        for (int y = topLeft.Y - isometricPadding; y < topLeft.Y + footprint.Height; y++)
        {
            for (int x = topLeft.X - isometricPadding; x < topLeft.X + footprint.Width; x++)
            {
                if (visibility.IsRevealed(new WorldPosition(x, y)))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
