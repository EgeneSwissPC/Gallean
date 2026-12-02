using SkiaSharp;

namespace Gallean.Client;

// A full-map tile mesh split into square chunks of tiles, each with its world bounds, so a frame draws only the chunks
// that touch the view. Skia re-sends every vertex of a mesh on each draw (it keeps no vertex buffer on the GPU), so a
// single mesh for a 1024 x 1024 map cost tens of milliseconds per frame even when a few hundred tiles were on screen.
// Corner positions are computed once for the whole mesh and shared by the chunks, so the result is the same as drawing
// the single mesh. 32 x 32 tiles keep each chunk well under the 16-bit index limit of TileMeshVertices.
internal sealed class TileMeshChunks(IReadOnlyList<TileMeshChunks.Chunk> chunks)
{
    public const int ChunkTiles = 32;

    public sealed record Chunk(SKVertices Mesh, SKRect Bounds);

    public IReadOnlyList<Chunk> Chunks => chunks;

    // tileCorners gives the four corner indexes (top, right, bottom, left) of each tile into positions.
    public static TileMeshChunks Create(
        IReadOnlyList<WorldPosition> tiles,
        IReadOnlyList<(int Top, int Right, int Bottom, int Left)> tileCorners,
        IReadOnlyList<SKPoint> positions)
    {
        Dictionary<(int X, int Y), List<int>> groups = [];

        for (int i = 0; i < tiles.Count; i++)
        {
            (int X, int Y) key = (tiles[i].X / ChunkTiles, tiles[i].Y / ChunkTiles);

            if (!groups.TryGetValue(key, out List<int>? members))
            {
                members = [];
                groups[key] = members;
            }

            members.Add(i);
        }

        List<Chunk> result = new(groups.Count);

        foreach ((_, List<int> members) in groups.OrderBy(group => group.Key.Y).ThenBy(group => group.Key.X))
        {
            Dictionary<int, int> remap = [];
            List<SKPoint> chunkPositions = [];
            List<int> indexes = new(members.Count * 6);
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;

            foreach (int tile in members)
            {
                (int t, int r, int b, int l) = tileCorners[tile];
                int ct = Map(t), cr = Map(r), cb = Map(b), cl = Map(l);

                indexes.AddRange([ct, cr, cb, ct, cb, cl]);
            }

            result.Add(new Chunk(TileMeshVertices.Create(chunkPositions, indexes), new SKRect(left, top, right, bottom)));

            int Map(int corner)
            {
                if (!remap.TryGetValue(corner, out int index))
                {
                    SKPoint point = positions[corner];
                    index = chunkPositions.Count;
                    chunkPositions.Add(point);
                    remap[corner] = index;
                    left = Math.Min(left, point.X);
                    top = Math.Min(top, point.Y);
                    right = Math.Max(right, point.X);
                    bottom = Math.Max(bottom, point.Y);
                }

                return index;
            }
        }

        return new TileMeshChunks(result);
    }

    // visible is in the canvas' local (world) coordinates; null draws every chunk.
    public void Draw(SKCanvas canvas, SKBlendMode mode, SKPaint paint, SKRect? visible)
    {
        foreach (Chunk chunk in chunks)
        {
            if (visible is not { } rect || rect.IntersectsWith(chunk.Bounds))
            {
                canvas.DrawVertices(chunk.Mesh, mode, paint);
            }
        }
    }
}
