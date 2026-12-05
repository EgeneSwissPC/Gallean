using SkiaSharp;

namespace Gallean.Client;

// Gallean Upgrade: the world map overlay's image (docs/world-map-overlay.md), built off the UI thread from the same
// caches as the snapshot. The gate keeps a snapshot build (which moves the asset leases) from running meanwhile.
internal sealed partial class WorldScreenSnapshotWorker
{
    private readonly SemaphoreSlim buildGate = new(1, 1);

    // Null when the snapshot of this state isn't the provider's latest any more; ask again with the current one.
    public Task<SKImage?> BuildWorldMapImageAsync(WorldRenderState state)
    {
        return Task.Run(async () =>
        {
            await buildGate.WaitAsync();

            try
            {
                return disposed ? null : worldContentProvider.GetWorldMapImage(state, assets);
            }
            finally
            {
                buildGate.Release();
            }
        });
    }

    public Task<SKImage?> BuildWorldMapDetailImageAsync(WorldRenderState state, MinimapLayout layout, int width, int height)
    {
        return Task.Run(async () =>
        {
            await buildGate.WaitAsync();

            try
            {
                return disposed ? null : worldContentProvider.GetWorldMapDetailImage(state, assets, layout, width, height);
            }
            finally
            {
                buildGate.Release();
            }
        });
    }

    public void ReleaseWorldMap()
    {
        worldContentProvider.ReleaseWorldMap();
    }
}
