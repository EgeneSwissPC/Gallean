using System.Buffers;
using Avalonia.Skia;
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

    // Builds one chunk from whole tiles inside one ChunkTiles x ChunkTiles square, with corners on the plain tile lattice
    // (no bleed). A corner's position then depends only on its lattice point, so the chunk is the same as these tiles in
    // a whole-map mesh and can be rebuilt on its own when only its tiles change (the map grid does this). A chunk has at
    // most (ChunkTiles + 1)^2 corners, so its indexes always fit 16 bits whatever the map size.
    public static Chunk CreateLattice(IReadOnlyList<WorldPosition> tiles)
    {
        (SKPoint[] positions, ushort[] indexes, SKRect bounds) = BuildLattice(tiles);

        return new Chunk(SkiaMemoryPressure.CreateVertices(positions, indexes: indexes), bounds);
    }

    // The geometry CreateLattice uploads: corners in first-use order (top, right, bottom, left of each tile, like the
    // whole-map meshes), two triangles per tile, and the corners' bounds. Written straight into exact-size arrays: a
    // 1024 x 1024 map builds about a thousand chunks per line colour.
    internal static (SKPoint[] Positions, ushort[] Indexes, SKRect Bounds) BuildLattice(IReadOnlyList<WorldPosition> tiles)
    {
        ArgumentOutOfRangeException.ThrowIfZero(tiles.Count);

        const int Side = ChunkTiles + 1;
        int originX = tiles[0].X / ChunkTiles * ChunkTiles;
        int originY = tiles[0].Y / ChunkTiles * ChunkTiles;
        int[] corners = new int[Side * Side];
        SKPoint[] buffer = ArrayPool<SKPoint>.Shared.Rent(Side * Side);
        ushort[] indexes = new ushort[tiles.Count * 6];
        int count = 0;
        int next = 0;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;

        try
        {
            Array.Fill(corners, -1);

            foreach (WorldPosition tile in tiles)
            {
                if (tile.X / ChunkTiles * ChunkTiles != originX || tile.Y / ChunkTiles * ChunkTiles != originY)
                {
                    throw new ArgumentException($"Tile {tile} is outside the chunk at ({originX}, {originY}).", nameof(tiles));
                }

                ushort t = Corner(tile.X, tile.Y);
                ushort r = Corner(tile.X + 1, tile.Y);
                ushort b = Corner(tile.X + 1, tile.Y + 1);
                ushort l = Corner(tile.X, tile.Y + 1);

                indexes[next++] = t;
                indexes[next++] = r;
                indexes[next++] = b;
                indexes[next++] = t;
                indexes[next++] = b;
                indexes[next++] = l;
            }

            return (buffer.AsSpan(0, count).ToArray(), indexes, new SKRect(left, top, right, bottom));
        }
        finally
        {
            ArrayPool<SKPoint>.Shared.Return(buffer);
        }

        ushort Corner(int x, int y)
        {
            int slot = (y - originY) * Side + (x - originX);
            int index = corners[slot];

            if (index < 0)
            {
                SKPoint point = WorldTransform.ToWorldPoint(x - 0.5, y - 0.5).ToSKPoint();
                index = count++;
                buffer[index] = point;
                corners[slot] = index;
                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }

            return (ushort)index;
        }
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
