using Gallean.Common;

namespace Gallean.Client;

internal sealed partial record WorldRenderState(
    WorldRenderState.MapTerrain Terrain,
    IReadOnlyList<WorldRenderState.MapObject> MapObjects,
    IReadOnlyList<WorldRenderState.MapObject> Stacks,
    WorldRenderState.WorldAnimation? Animation,
    WorldRenderState.TerrainExpansionAnimation? TerrainExpansion,
    IReadOnlyList<WorldRenderState.Cloud> Clouds,
    IReadOnlyList<WorldRenderState.FogTile> FogTiles,
    IReadOnlyList<WorldRenderState.ObjectiveMarker> ObjectiveMarkers,
    IReadOnlyList<WorldRenderState.AmbientSound> AmbientSounds,
    IReadOnlyList<WorldRenderState.Cursor> Cursors,
    WorldRenderState.MapGridOverlay? MapGrid,
    WorldRenderState.ReachOverlay? Reach,
    WorldRenderState.HighlightOverlay Highlights,
    WorldRenderState.PathOverlay? SelectedPath,
    MinimapState Minimap)
{
    // Which of MapObjects the view player sees: the object lists ignore the fog, the renderer and the minimap test each
    // object they draw against this. Not part of Equals: it comes from the same fog as FogTiles, which is.
    public WorldObjectFog ObjectFog { get; init; } = WorldObjectFog.AllVisible;

    public bool Equals(WorldRenderState? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Terrain == other.Terrain &&
               MapObjects.SequenceEqual(other.MapObjects) &&
               Stacks.SequenceEqual(other.Stacks) &&
               Animation == other.Animation &&
               TerrainExpansion == other.TerrainExpansion &&
               Clouds.SequenceEqual(other.Clouds) &&
               FogTiles.SequenceEqual(other.FogTiles) &&
               ObjectiveMarkers.SequenceEqual(other.ObjectiveMarkers) &&
               AmbientSounds.SequenceEqual(other.AmbientSounds) &&
               Cursors.SequenceEqual(other.Cursors) &&
               MapGrid == other.MapGrid &&
               Reach == other.Reach &&
               Highlights == other.Highlights &&
               SelectedPath == other.SelectedPath &&
               Minimap == other.Minimap;
    }

    public override int GetHashCode()
    {
        HashCode hash = new();

        hash.Add(Terrain);
        hash.AddSequence(MapObjects);
        hash.AddSequence(Stacks);
        hash.Add(Animation);
        hash.Add(TerrainExpansion);
        hash.AddSequence(Clouds);
        hash.AddSequence(FogTiles);
        hash.AddSequence(ObjectiveMarkers);
        hash.AddSequence(AmbientSounds);
        hash.AddSequence(Cursors);
        hash.Add(MapGrid);
        hash.Add(Reach);
        hash.Add(Highlights);
        hash.Add(SelectedPath);
        hash.Add(Minimap);

        return hash.ToHashCode();
    }
}
