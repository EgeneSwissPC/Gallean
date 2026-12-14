using Avalonia.Media;
using Avalonia.Skia;
using SkiaSharp;
using static Gallean.Client.WorldRenderContent;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

internal sealed partial class WorldRenderContentProvider
{
    internal sealed record MapGridContent(IReadOnlyList<MapGridLayer> Layers);

    // Upstream builds one mesh of the whole map per line colour and draws all of it every frame; with 16-bit indexes
    // it also breaks above about 255 x 255 tiles. Here each colour's tiles are split into TileMeshChunks squares (one
    // mesh per colour per chunk, so the indexes always fit 16 bits) and the renderer draws only the chunks on screen.
    // The chunks are kept between builds: when the map changes, only the chunks whose tiles of that colour changed are
    // rebuilt (a chunk's corners sit on the plain tile lattice, so a rebuilt chunk equals a fresh whole build).
    internal sealed class MapGrid
    {
        private const int TextureScale = 4;
        private const float LineWidth = 1.0f;
        private const int ChunkWords = TileMeshChunks.ChunkTiles * TileMeshChunks.ChunkTiles / 64;

        private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

        private Dictionary<(Color Color, int X, int Y), BuiltChunk> built = [];

        // The tiles of one colour in one chunk, one bit per tile (row-major inside the chunk), and their mesh.
        internal sealed record BuiltChunk(ulong[] Tiles, TileMeshChunks.Chunk Chunk);

        // How many chunk meshes the last Build created (the rest were reused); for tests.
        internal int LastRebuiltChunks { get; private set; }

        // The chunks of the last Build by line colour and chunk coordinates; for tests.
        internal IReadOnlyDictionary<(Color Color, int X, int Y), BuiltChunk> Chunks => built;

        public MapGridContent Build(MapGridOverlay? overlay, SKShader mask)
        {
            List<MapGridLayer> layers = [];
            Dictionary<(Color Color, int X, int Y), BuiltChunk> next = [];
            int rebuilt = 0;

            if (overlay is not null)
            {
                foreach (MapGridArea area in overlay.Areas)
                {
                    List<TileMeshChunks.Chunk> chunks = [];

                    foreach (((int X, int Y) key, List<WorldPosition> tiles) in GroupByChunk(area.Tiles))
                    {
                        ulong[] bits = GetTileBits(tiles);
                        (Color Color, int X, int Y) id = (area.Color, key.X, key.Y);

                        if (!built.TryGetValue(id, out BuiltChunk? chunk) || !chunk.Tiles.AsSpan().SequenceEqual(bits))
                        {
                            chunk = new BuiltChunk(bits, TileMeshChunks.CreateLattice(tiles));
                            rebuilt++;
                        }

                        next[id] = chunk;
                        chunks.Add(chunk.Chunk);
                    }

                    using SKColorFilter tint = SKColorFilter.CreateBlendMode(area.Color.ToSKColor(), SKBlendMode.SrcIn);

                    layers.Add(new MapGridLayer(new TileMeshChunks(chunks), mask.WithColorFilter(tint)));
                }
            }

            built = next;
            LastRebuiltChunks = rebuilt;

            return new MapGridContent(layers);
        }

        // Chunks in row-major chunk order, tiles in their area order (like TileMeshChunks.Create).
        private static IEnumerable<((int X, int Y) Key, List<WorldPosition> Tiles)> GroupByChunk(IReadOnlyList<WorldPosition> tiles)
        {
            Dictionary<(int X, int Y), List<WorldPosition>> groups = [];
            (int X, int Y) lastKey = (-1, -1);
            List<WorldPosition>? members = null;

            foreach (WorldPosition tile in tiles)
            {
                (int X, int Y) key = (tile.X / TileMeshChunks.ChunkTiles, tile.Y / TileMeshChunks.ChunkTiles);

                // Area tiles come row by row, so runs of up to ChunkTiles tiles share a chunk.
                if (members is null || key != lastKey)
                {
                    if (!groups.TryGetValue(key, out members))
                    {
                        members = [];
                        groups[key] = members;
                    }

                    lastKey = key;
                }

                members.Add(tile);
            }

            return groups
                .OrderBy(group => group.Key.Y)
                .ThenBy(group => group.Key.X)
                .Select(group => (group.Key, group.Value));
        }

        private static ulong[] GetTileBits(List<WorldPosition> tiles)
        {
            ulong[] bits = new ulong[ChunkWords];

            foreach (WorldPosition tile in tiles)
            {
                int bit = tile.Y % TileMeshChunks.ChunkTiles * TileMeshChunks.ChunkTiles + tile.X % TileMeshChunks.ChunkTiles;
                bits[bit >> 6] |= 1UL << (bit & 63);
            }

            return bits;
        }

        public static SKShader BuildMask()
        {
            SKImageInfo info = new(WorldTransform.TileWidth * TextureScale, WorldTransform.TileHeight * TextureScale, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKSurface surface = SKSurface.Create(info);
            SKCanvas canvas = surface.Canvas;
            using SKPath outline = BuildOutline();
            using SKPaint linePaint = SkiaHelpers.MakeAntialiasStrokePaint(Colors.White, LineWidth);

            canvas.Clear(SKColors.Transparent);
            canvas.Scale(TextureScale);

            canvas.DrawPath(outline, linePaint);

            using SKImage image = surface.CreateRasterImage();
            SKMatrix transform = SKMatrix.CreateScale(1.0f / TextureScale, 1.0f / TextureScale);

            return image.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, Sampling, transform);
        }

        private static SKPath BuildOutline()
        {
            using SKPathBuilder builder = new();

            for (int y = -1; y <= 1; y++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    float left = x * WorldTransform.TileWidth;
                    float top = y * WorldTransform.TileHeight;
                    SKPoint west = new(left, top + WorldTransform.TileHalfHeight);
                    SKPoint north = new(left + WorldTransform.TileHalfWidth, top);
                    SKPoint east = new(left + WorldTransform.TileWidth, top + WorldTransform.TileHalfHeight);
                    SKPoint south = new(left + WorldTransform.TileHalfWidth, top + WorldTransform.TileHeight);

                    AddEdge(builder, west, north);
                    AddEdge(builder, north, east);
                    AddEdge(builder, east, south);
                    AddEdge(builder, south, west);
                }
            }

            return builder.Detach();
        }

        private static void AddEdge(SKPathBuilder builder, SKPoint start, SKPoint end)
        {
            builder.MoveTo(start);
            builder.LineTo(end);
        }
    }
}
