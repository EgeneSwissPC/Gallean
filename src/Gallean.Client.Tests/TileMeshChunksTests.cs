using Gallean.Common;
using SkiaSharp;

namespace Gallean.Client.Tests;

public sealed class TileMeshChunksTests
{
    // A grid of square tiles one pixel each, corners shared like the world meshes build them.
    private static (List<WorldPosition> Tiles, List<(int Top, int Right, int Bottom, int Left)> Corners, List<SKPoint> Positions) BuildGrid(int size)
    {
        Dictionary<(int X, int Y), int> lookup = [];
        List<SKPoint> positions = [];
        List<WorldPosition> tiles = [];
        List<(int, int, int, int)> corners = [];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                tiles.Add(new WorldPosition(x, y));
                corners.Add((Corner(x, y), Corner(x + 1, y), Corner(x + 1, y + 1), Corner(x, y + 1)));
            }
        }

        return (tiles, corners, positions);

        int Corner(int x, int y)
        {
            if (!lookup.TryGetValue((x, y), out int index))
            {
                index = positions.Count;
                positions.Add(new SKPoint(x, y));
                lookup[(x, y)] = index;
            }

            return index;
        }
    }

    private static int CountCovered(TileMeshChunks mesh, int size, SKRect? visible)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(size, size));
        using SKPaint paint = new() { Color = SKColors.Black };

        surface.Canvas.Clear(SKColors.White);
        mesh.Draw(surface.Canvas, SKBlendMode.Dst, paint, visible);

        using SKPixmap pixmap = surface.PeekPixels();
        int covered = 0;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (pixmap.GetPixelColor(x, y) == SKColors.Black)
                {
                    covered++;
                }
            }
        }

        return covered;
    }

    [Test]
    public void ChunksCoverEveryTileTest()
    {
        // 300 x 300 tiles: 10 x 10 chunks, each small enough for 16-bit indexes.
        (List<WorldPosition> tiles, List<(int, int, int, int)> corners, List<SKPoint> positions) = BuildGrid(300);
        TileMeshChunks mesh = TileMeshChunks.Create(tiles, corners, positions);

        Assert.That(mesh.Chunks, Has.Count.EqualTo(100));
        Assert.That(mesh.Chunks[0].Bounds, Is.EqualTo(new SKRect(0, 0, 32, 32)));
        Assert.That(mesh.Chunks[^1].Bounds, Is.EqualTo(new SKRect(288, 288, 300, 300)));
        Assert.That(CountCovered(mesh, 300, visible: null), Is.EqualTo(300 * 300));
    }

    [Test]
    public void DrawSkipsChunksOutsideVisibleTest()
    {
        (List<WorldPosition> tiles, List<(int, int, int, int)> corners, List<SKPoint> positions) = BuildGrid(128);
        TileMeshChunks mesh = TileMeshChunks.Create(tiles, corners, positions);

        // Only the top-left chunk touches this rectangle, so only its 32 x 32 tiles are drawn.
        Assert.That(CountCovered(mesh, 128, new SKRect(1, 1, 10, 10)), Is.EqualTo(32 * 32));
        // A rectangle on a chunk corner draws the four chunks around it.
        Assert.That(CountCovered(mesh, 128, new SKRect(60, 60, 70, 70)), Is.EqualTo(4 * 32 * 32));
    }
}
