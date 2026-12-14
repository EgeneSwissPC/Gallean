using System.Collections.Immutable;
using Avalonia;
using Avalonia.Media;
using Avalonia.Skia;
using SkiaSharp;
using static Gallean.Client.WorldRenderContent;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client.Tests;

// The map grid is built as TileMeshChunks (one mesh per line colour per chunk, only on-screen chunks drawn) instead of
// upstream's one whole-map mesh per colour. These tests check the chunks hold every tile once at any map size, that the
// picture is pixel-identical to upstream's single mesh, and that a map change rebuilds only the chunks it touched.
public sealed class MapGridChunksTests
{
    private static readonly Color Light = Theme.World.MapGrid.LightLineColor;
    private static readonly Color Dark = Theme.World.MapGrid.DarkLineColor;

    // Dark patches of irregular size, so chunks hold one colour, the other, or both.
    private static bool IsDark(int x, int y) => (x / 7 + y / 5) % 3 == 0;

    private static MapGridOverlay BuildOverlay(int side, Func<int, int, bool> isDark)
    {
        // Same shape as the composer's MapGrid.Build: areas in first-seen colour order, tiles row by row.
        Dictionary<Color, List<WorldPosition>> tilesByColor = [];
        List<MapGridArea> areas = [];

        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                Color color = isDark(x, y) ? Dark : Light;

                if (!tilesByColor.TryGetValue(color, out List<WorldPosition>? tiles))
                {
                    tiles = [];
                    tilesByColor[color] = tiles;
                    areas.Add(new MapGridArea(color, tiles));
                }

                tiles.Add(new WorldPosition(x, y));
            }
        }

        return new MapGridOverlay(areas);
    }

    private static MapTerrain BuildTerrain(int side)
    {
        List<MapTile> tiles = [];
        ImmutableArray<WorldMapCell>.Builder cells = ImmutableArray.CreateBuilder<WorldMapCell>(side * side);

        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                tiles.Add(new MapTile(new WorldPosition(x, y), new MapTileSurface.Ground(WorldMapTerrain.Human), RoadKey: null));
                cells.Add(new WorldMapCell(WorldMapTerrain.Human, WorldMapFeature.None, new WorldObjectVariant(0)));
            }
        }

        return new MapTerrain(ModId: null, new WorldMap(side, side, cells.MoveToImmutable()), tiles, [WorldMapTerrain.Human], []);
    }

    private static WorldRenderState BuildState(MapTerrain terrain, MapGridOverlay? grid)
    {
        int side = terrain.Map.Width;

        return new WorldRenderState(Terrain: terrain, FogTiles: [], ObjectiveMarkers: [], AmbientSounds: [], MapObjects: [], Stacks: [], Minimap: new MinimapState(side, side, [], []), Cursors: [], MapGrid: grid, Reach: null, Highlights: new HighlightOverlay([]), SelectedPath: null, Animation: null, TerrainExpansion: null, Clouds: []);
    }

    private static TestAssetProvider BuildAssets()
    {
        TestAssetProviderBuilder builder = new();
        Sprite groundSprite = builder.CreateSprite(new SKColor(64, 64, 64), 64, 32);

        return builder
            .ResolveSprite(_ => groundSprite, long.MaxValue)
            .ResolveAnimation(_ => throw new InvalidOperationException("No animations."), long.MaxValue)
            .ResolveSound(_ => null, long.MaxValue)
            .Build();
    }

    // Upstream's grid mesh (a85d93ea/8d260b6c, BuildTileMesh): one mesh for all the tiles, 16-bit indexes.
    private static SKVertices BuildUpstreamMesh(IReadOnlyList<WorldPosition> tiles)
    {
        Dictionary<(int X, int Y), ushort> corners = [];
        List<SKPoint> positions = [];
        List<ushort> indexes = [];

        foreach (WorldPosition tile in tiles)
        {
            ushort top = Corner(tile.X, tile.Y);
            ushort right = Corner(tile.X + 1, tile.Y);
            ushort bottom = Corner(tile.X + 1, tile.Y + 1);
            ushort left = Corner(tile.X, tile.Y + 1);

            indexes.AddRange([top, right, bottom, top, bottom, left]);
        }

        return SKVertices.CreateCopy(SKVertexMode.Triangles, [.. positions], null, null, [.. indexes]);

        ushort Corner(int x, int y)
        {
            if (!corners.TryGetValue((x, y), out ushort index))
            {
                Point point = WorldTransform.ToWorldPoint(x - 0.5, y - 0.5);
                index = checked((ushort)positions.Count);
                positions.Add(point.ToSKPoint());
                corners[(x, y)] = index;
            }

            return index;
        }
    }

    // Upstream's DrawMapGrid: every area's whole mesh, Modulate, the mask shader tinted per colour.
    private static void DrawUpstreamGrid(SKCanvas canvas, MapGridOverlay overlay, SKShader mask)
    {
        foreach (MapGridArea area in overlay.Areas)
        {
            using SKVertices mesh = BuildUpstreamMesh(area.Tiles);
            using SKColorFilter tint = SKColorFilter.CreateBlendMode(area.Color.ToSKColor(), SKBlendMode.SrcIn);
            using SKShader shader = mask.WithColorFilter(tint);
            using SKPaint paint = SkiaHelpers.MakeImagePaint();
            paint.Shader = shader;

            canvas.DrawVertices(mesh, SKBlendMode.Modulate, paint);
        }
    }

    private static byte[] Capture(int width, int height, float scale, Point centre, Action<SKCanvas> draw)
    {
        SKImageInfo info = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;

        canvas.Clear(SKColors.Transparent);
        canvas.Translate(width / 2.0f, height / 2.0f);
        canvas.Scale(scale);
        canvas.Translate((float)-centre.X, (float)-centre.Y);
        draw(canvas);

        using SKImage snapshot = surface.Snapshot();
        using SKPixmap pixels = snapshot.PeekPixels();

        return pixels.GetPixelSpan().ToArray();
    }

    private static int CountDifferentPixels(byte[] a, byte[] b)
    {
        Assert.That(a, Has.Length.EqualTo(b.Length));
        int count = 0;

        for (int i = 0; i < a.Length; i += 4)
        {
            if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2] || a[i + 3] != b[i + 3])
            {
                count++;
            }
        }

        return count;
    }

    private static byte[] RenderWorld(WorldRenderContentProvider provider, WorldRenderState state, TestAssetProvider assets, int width, int height, float scale, Point centre, Action<SKCanvas>? after = null)
    {
        WorldRenderer renderer = new();
        WorldRenderContent content = provider.Get(state, assets);

        return Capture(width, height, scale, centre, canvas =>
        {
            renderer.Render(canvas, content, state, assets, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, renderResolution: 1.0f, hitboxOverlay: false);
            after?.Invoke(canvas);
        });
    }

    private static List<WorldPosition> GetTiles(MapGridBuilderChunk chunk)
    {
        List<WorldPosition> tiles = [];

        for (int bit = 0; bit < TileMeshChunks.ChunkTiles * TileMeshChunks.ChunkTiles; bit++)
        {
            if ((chunk.Built.Tiles[bit >> 6] & (1UL << (bit & 63))) != 0)
            {
                tiles.Add(new WorldPosition(
                    chunk.X * TileMeshChunks.ChunkTiles + bit % TileMeshChunks.ChunkTiles,
                    chunk.Y * TileMeshChunks.ChunkTiles + bit / TileMeshChunks.ChunkTiles));
            }
        }

        return tiles;
    }

    private sealed record MapGridBuilderChunk(Color Color, int X, int Y, WorldRenderContentProvider.MapGrid.BuiltChunk Built);

    private static List<MapGridBuilderChunk> GetChunks(WorldRenderContentProvider.MapGrid builder)
    {
        return [.. builder.Chunks.Select(pair => new MapGridBuilderChunk(pair.Key.Color, pair.Key.X, pair.Key.Y, pair.Value))];
    }

    [Test]
    public void LatticeChunkTest()
    {
        List<WorldPosition> tiles = [];

        for (int y = 32; y < 64; y++)
        {
            for (int x = 64; x < 96; x++)
            {
                tiles.Add(new WorldPosition(x, y));
            }
        }

        (SKPoint[] positions, ushort[] indexes, SKRect bounds) = TileMeshChunks.BuildLattice(tiles);

        Assert.That(positions, Has.Length.EqualTo(33 * 33));
        Assert.That(indexes, Has.Length.EqualTo(32 * 32 * 6));
        Assert.That((int)indexes.Max(), Is.EqualTo(positions.Length - 1));
        Assert.That(positions, Is.Unique);

        // The chunk's corners are the tile lattice points (x - 0.5, y - 0.5) for x in 64..96 and y in 32..64.
        Point westmost = WorldTransform.ToWorldPoint(64 - 0.5, 64 - 0.5);
        Point eastmost = WorldTransform.ToWorldPoint(96 - 0.5, 32 - 0.5);
        Point northmost = WorldTransform.ToWorldPoint(64 - 0.5, 32 - 0.5);
        Point southmost = WorldTransform.ToWorldPoint(96 - 0.5, 64 - 0.5);
        Assert.That(bounds, Is.EqualTo(new SKRect((float)westmost.X, (float)northmost.Y, (float)eastmost.X, (float)southmost.Y)));

        Assert.Throws<ArgumentException>(() => TileMeshChunks.BuildLattice([new WorldPosition(31, 0), new WorldPosition(32, 0)]));
    }

    // Upstream's single 16-bit mesh wraps its indexes above 65,536 corners (about 255 x 255 tiles). The chunks must hold
    // every tile exactly once, in its own colour, and stay far below that limit whatever the map size.
    [TestCase(70)]
    [TestCase(144)]
    [TestCase(512)]
    [TestCase(1024)]
    public void ChunksHoldEveryTileOnceTest(int side)
    {
        MapGridOverlay overlay = BuildOverlay(side, IsDark);
        WorldRenderContentProvider.MapGrid builder = new();
        using SKShader mask = WorldRenderContentProvider.MapGrid.BuildMask();

        WorldRenderContentProvider.MapGridContent content = builder.Build(overlay, mask);

        int chunksPerSide = (side + TileMeshChunks.ChunkTiles - 1) / TileMeshChunks.ChunkTiles;
        int[] seen = new int[side * side];
        List<MapGridBuilderChunk> chunks = GetChunks(builder);
        int maxCorners = 0;
        int outside = 0;
        int wrongColor = 0;
        int wrongGeometry = 0;

        foreach (MapGridBuilderChunk chunk in chunks)
        {
            List<WorldPosition> tiles = GetTiles(chunk);

            Assert.That(tiles, Is.Not.Empty);

            foreach (WorldPosition tile in tiles)
            {
                if (tile.X >= side || tile.Y >= side)
                {
                    outside++;
                    continue;
                }

                if ((IsDark(tile.X, tile.Y) ? Dark : Light) != chunk.Color)
                {
                    wrongColor++;
                }

                seen[tile.Y * side + tile.X]++;
            }

            (SKPoint[] positions, ushort[] indexes, SKRect bounds) = TileMeshChunks.BuildLattice(tiles);
            maxCorners = Math.Max(maxCorners, positions.Length);

            if (indexes.Length != tiles.Count * 6 || chunk.Built.Chunk.Bounds != bounds)
            {
                wrongGeometry++;
            }
        }

        Assert.That(outside, Is.Zero);
        Assert.That(wrongColor, Is.Zero);
        Assert.That(wrongGeometry, Is.Zero);
        Assert.That(seen.Count(count => count != 1), Is.Zero, "tiles missing or held twice");
        Assert.That(maxCorners, Is.LessThanOrEqualTo((TileMeshChunks.ChunkTiles + 1) * (TileMeshChunks.ChunkTiles + 1)));
        Assert.That(maxCorners, Is.LessThan(TileMeshVertices.MaxIndexedVertices));
        Assert.That(builder.LastRebuiltChunks, Is.EqualTo(chunks.Count));

        // One layer per colour, in the overlay's order; each holds that colour's chunks in row-major chunk order.
        Assert.That(content.Layers, Has.Count.EqualTo(2));

        for (int i = 0; i < 2; i++)
        {
            Color color = overlay.Areas[i].Color;
            List<MapGridBuilderChunk> ofColor = [.. chunks.Where(chunk => chunk.Color == color).OrderBy(chunk => chunk.Y).ThenBy(chunk => chunk.X)];

            Assert.That(ofColor.Count, Is.LessThanOrEqualTo(chunksPerSide * chunksPerSide));
            Assert.That(content.Layers[i].Mesh.Chunks, Is.EqualTo(ofColor.Select(chunk => chunk.Built.Chunk)));
        }
    }

    // The grid near the far corner of a big map (where upstream's whole-map 16-bit mesh has long wrapped) matches the
    // same tiles drawn as one small upstream mesh.
    [TestCase(512)]
    [TestCase(1024)]
    public void BigMapFarCornerMatchesUpstreamMeshTest(int side)
    {
        MapGridOverlay overlay = BuildOverlay(side, IsDark);
        WorldRenderContentProvider.MapGrid builder = new();
        using SKShader mask = WorldRenderContentProvider.MapGrid.BuildMask();
        WorldRenderContentProvider.MapGridContent content = builder.Build(overlay, mask);

        // Only the last 40 x 40 tiles: plenty around the view, and small enough for upstream's 16-bit mesh.
        int from = side - 40;
        MapGridOverlay window = new([.. overlay.Areas.Select(area => new MapGridArea(area.Color, [.. area.Tiles.Where(tile => tile.X >= from && tile.Y >= from)]))]);
        Point centre = WorldTransform.ToWorldPoint(side - 12, side - 9);

        byte[] chunked = Capture(320, 200, 1.0f, centre, canvas =>
        {
            SKRect visible = canvas.LocalClipBounds;

            foreach (MapGridLayer layer in content.Layers)
            {
                using SKPaint paint = SkiaHelpers.MakeImagePaint();
                paint.Shader = layer.Shader;
                layer.Mesh.Draw(canvas, SKBlendMode.Modulate, paint, visible);
            }
        });
        byte[] upstream = Capture(320, 200, 1.0f, centre, canvas => DrawUpstreamGrid(canvas, window, mask));
        byte[] empty = Capture(320, 200, 1.0f, centre, _ => { });

        Assert.That(CountDifferentPixels(chunked, empty), Is.GreaterThan(1000), "the grid draws nothing");
        Assert.That(CountDifferentPixels(chunked, upstream), Is.Zero);
    }

    // The whole world frame with the chunked grid equals the frame with upstream's whole-map grid meshes, on a map that
    // crosses chunk seams, zoomed out and in (including a zoom that puts the lattice off the pixel grid).
    [TestCase(0.25f, 35, 35, 1120, 600)]
    [TestCase(1.0f, 32, 32, 640, 400)]
    [TestCase(2.0f, 32, 32, 640, 400)]
    [TestCase(1.37f, 64, 31, 640, 400)]
    public void FrameMatchesUpstreamGridTest(float scale, int centreX, int centreY, int width, int height)
    {
        const int side = 70;
        using TestAssetProvider assets = BuildAssets();
        using SKShader mask = WorldRenderContentProvider.MapGrid.BuildMask();
        MapTerrain terrain = BuildTerrain(side);
        MapGridOverlay overlay = BuildOverlay(side, IsDark);
        Point centre = WorldTransform.ToWorldPoint(centreX, centreY);

        byte[] chunked = RenderWorld(new WorldRenderContentProvider(), BuildState(terrain, overlay), assets, width, height, scale, centre);
        // Nothing is drawn after the grid in this state (no reach, objects, fog or path), so drawing upstream's grid
        // last gives upstream's frame.
        byte[] upstream = RenderWorld(new WorldRenderContentProvider(), BuildState(terrain, null), assets, width, height, scale, centre, canvas => DrawUpstreamGrid(canvas, overlay, mask));
        byte[] noGrid = RenderWorld(new WorldRenderContentProvider(), BuildState(terrain, null), assets, width, height, scale, centre);

        Assert.That(CountDifferentPixels(chunked, noGrid), Is.GreaterThan(width * height / 50), "the grid draws nothing");
        Assert.That(CountDifferentPixels(chunked, upstream), Is.Zero);
    }

    // An equal overlay (the composer rebuilds it whenever the map instance changes, e.g. land spreading between two
    // terrains with the same line colour) reuses every chunk.
    [Test]
    public void EqualOverlayReusesEveryChunkTest()
    {
        WorldRenderContentProvider.MapGrid builder = new();
        using SKShader mask = WorldRenderContentProvider.MapGrid.BuildMask();

        WorldRenderContentProvider.MapGridContent first = builder.Build(BuildOverlay(100, IsDark), mask);
        WorldRenderContentProvider.MapGridContent second = builder.Build(BuildOverlay(100, IsDark), mask);

        Assert.That(builder.LastRebuiltChunks, Is.Zero);
        Assert.That(second.Layers.SelectMany(layer => layer.Mesh.Chunks), Is.EqualTo(first.Layers.SelectMany(layer => layer.Mesh.Chunks)));

        // Turning the grid off drops the chunks.
        builder.Build(null, mask);
        Assert.That(builder.Chunks, Is.Empty);
    }

    // A map change rebuilds only the chunks whose tiles of a colour changed; the rest are reused, and the frame equals
    // a fresh build.
    [Test]
    public void MapChangeRebuildsOnlyTouchedChunksTest()
    {
        const int side = 96;
        using TestAssetProvider assets = BuildAssets();
        MapTerrain terrain = BuildTerrain(side);
        WorldRenderContentProvider provider = new();

        // Chunk (1, 1) holds both colours; (40, 40) turns from light to dark.
        Assert.That(IsDark(40, 40), Is.False);
        MapGridOverlay before = BuildOverlay(side, IsDark);
        MapGridOverlay after = BuildOverlay(side, (x, y) => (x, y) == (40, 40) || IsDark(x, y));

        WorldRenderContent first = provider.Get(BuildState(terrain, before), assets);
        Assert.That(provider.MapGridBuilder.LastRebuiltChunks, Is.EqualTo(provider.MapGridBuilder.Chunks.Count));

        WorldRenderContent second = provider.Get(BuildState(terrain, after), assets);
        Assert.That(provider.MapGridBuilder.LastRebuiltChunks, Is.EqualTo(2));

        HashSet<TileMeshChunks.Chunk> firstChunks = [.. first.MapGrid.SelectMany(layer => layer.Mesh.Chunks)];
        List<MapGridBuilderChunk> rebuilt = [.. GetChunks(provider.MapGridBuilder).Where(chunk => !firstChunks.Contains(chunk.Built.Chunk))];

        Assert.That(rebuilt.Select(chunk => (chunk.Color, chunk.X, chunk.Y)), Is.EquivalentTo(new[] { (Light, 1, 1), (Dark, 1, 1) }));
        Assert.That(second.MapGrid.Sum(layer => layer.Mesh.Chunks.Count), Is.EqualTo(first.MapGrid.Sum(layer => layer.Mesh.Chunks.Count)));

        Point centre = WorldTransform.ToWorldPoint(40, 40);
        byte[] incremental = RenderWorld(provider, BuildState(terrain, after), assets, 640, 400, 1.0f, centre);
        byte[] fresh = RenderWorld(new WorldRenderContentProvider(), BuildState(terrain, after), assets, 640, 400, 1.0f, centre);
        byte[] old = RenderWorld(new WorldRenderContentProvider(), BuildState(terrain, before), assets, 640, 400, 1.0f, centre);

        Assert.That(CountDifferentPixels(incremental, old), Is.GreaterThan(0), "the changed tile must change the frame");
        Assert.That(CountDifferentPixels(incremental, fresh), Is.Zero);
    }
}
