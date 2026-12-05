using System.Diagnostics;
using Gallean.Engine;

namespace Gallean.Client;

internal sealed partial class WorldScreenSnapshotWorker(
    IAssetProvider assets,
    IGameDefinitionProvider definitions,
    IGameScenarioProvider scenario,
    DiagnosticsRecorder diagnostics) : IDisposable
{
    private readonly AssetLeases<IReadOnlyList<WorldRenderState.MapObject>> mapObjectLeases = new(new AssetPreloader(assets));
    private readonly AssetLeases<IReadOnlyList<WorldRenderState.MapObject>> stackLeases = new(new AssetPreloader(assets));
    private readonly AssetLeases<IReadOnlyList<WorldRenderState.Cloud>> cloudLeases = new(new AssetPreloader(assets));
    private readonly AssetLeases<WorldRenderState.WorldAnimation> animationLeases = new(new AssetPreloader(assets));
    private readonly WorldRenderComposer composer = new(definitions, scenario, assets);
    private readonly Lock locker = new();
    private readonly WorldRenderContentProvider worldContentProvider = new();
    private readonly Dictionary<WorldRenderContent, int> leasedContents = new(ReferenceEqualityComparer.Instance);
    private volatile WorldScreenSnapshot? current;
    private bool disposed;
    private volatile Exception? exception;
    private WorldRenderRequest? latestRequest;
    private bool running;
    private Task workerTask = Task.CompletedTask;

    public WorldScreenSnapshot? Current => current;
    public Exception? Exception => exception;

    public void Dispose()
    {
        Task activeTask;

        lock (locker)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            activeTask = workerTask;
        }

        activeTask.Wait();

        mapObjectLeases.Dispose();
        stackLeases.Dispose();
        cloudLeases.Dispose();
        animationLeases.Dispose();
        ReleaseUnusedTextures();
    }

    // Returns the current snapshot and keeps its atlas textures alive until the lease is disposed. Render
    // operations that draw the content must hold a lease: replaced and abandoned atlases are disposed as soon as
    // no lease references them.
    public WorldScreenSnapshot? AcquireCurrent(out IDisposable? lease)
    {
        lock (locker)
        {
            WorldScreenSnapshot? snapshot = current;

            if (snapshot is null)
            {
                lease = null;
                return null;
            }

            leasedContents[snapshot.WorldContent] = leasedContents.GetValueOrDefault(snapshot.WorldContent) + 1;
            lease = new ContentLease(this, snapshot.WorldContent);

            return snapshot;
        }
    }

    private void Release(WorldRenderContent content)
    {
        lock (locker)
        {
            int count = leasedContents[content] - 1;

            if (count > 0)
            {
                leasedContents[content] = count;
            }
            else
            {
                leasedContents.Remove(content);
            }
        }

        ReleaseUnusedTextures();
    }

    private void ReleaseUnusedTextures()
    {
        // When a build holds the provider, it releases the unused textures itself once it has published its snapshot.
        worldContentProvider.TryReleaseUnusedTextures(GetDrawableContents);
    }

    private (IReadOnlyList<WorldRenderContent> DrawableContents, bool KeepCached) GetDrawableContents()
    {
        lock (locker)
        {
            List<WorldRenderContent> drawableContents = [.. leasedContents.Keys];

            if (!disposed && current is { } snapshot)
            {
                drawableContents.Add(snapshot.WorldContent);
            }

            return (drawableContents, !disposed);
        }
    }

    public void Request(WorldRenderRequest request)
    {
        lock (locker)
        {
            if (disposed || exception is not null)
            {
                return;
            }

            if (ReferenceEquals(latestRequest, request))
            {
                return;
            }

            latestRequest = request;

            if (!running)
            {
                running = true;
                workerTask = Task.Run(RunAsync);
            }
        }
    }

    private async Task RunAsync()
    {
        WorldRenderRequest? built = null;

        while (true)
        {
            WorldRenderRequest? input;

            lock (locker)
            {
                input = ReferenceEquals(latestRequest, built) ? null : latestRequest;

                if (input is null || disposed)
                {
                    running = false;
                    return;
                }
            }

            WorldScreenSnapshot snapshot;
            // Gallean Upgrade: the world map overlay builds its image from the same caches and asset leases.
            await buildGate.WaitAsync();
            try
            {
                snapshot = await GetSnapshotAsync(input);
            }
            catch (Exception ex)
            {
                lock (locker)
                {
                    exception = ex;
                    running = false;
                }

                return;
            }
            finally
            {
                buildGate.Release();
            }

            lock (locker)
            {
                current = snapshot;
            }

            built = input;
            ReleaseUnusedTextures();
        }
    }

    private async Task<WorldScreenSnapshot> GetSnapshotAsync(WorldRenderRequest request)
    {
        long startTimestamp = Stopwatch.GetTimestamp();
        WorldRenderState state = composer.Compose(request);
        WorldScreenSnapshot? snapshot = current;
        WorldScreenSnapshot result;

        if (snapshot is null || !ReferenceEquals(snapshot.WorldState, state))
        {
            result = await BuildAsync(request, state, snapshot, startTimestamp);
        }
        else
        {
            result = snapshot with { RenderRequest = request };
        }

        return result;
    }

    private async Task<WorldScreenSnapshot> BuildAsync(
        WorldRenderRequest request,
        WorldRenderState state,
        WorldScreenSnapshot? previous,
        long startTimestamp)
    {
        bool measure = diagnostics.IsEnabled;

        if (measure && previous is not null && !state.Cursors.SequenceEqual(previous.WorldState.Cursors))
        {
            diagnostics.AddHoverChange();
        }

        await mapObjectLeases.UpdateAsync(state.MapObjects, WorldAssetPreloadPlan.BuildObjects);
        await stackLeases.UpdateAsync(state.Stacks, WorldAssetPreloadPlan.BuildObjects);
        await cloudLeases.UpdateAsync(state.Clouds, WorldAssetPreloadPlan.BuildClouds);
        await animationLeases.UpdateAsync(state.Animation, WorldAssetPreloadPlan.BuildAnimation);

        WorldRenderContent worldContent = worldContentProvider.Get(state, assets);

        if (measure)
        {
            diagnostics.AddBuild(Stopwatch.GetElapsedTime(startTimestamp));
        }

        return new WorldScreenSnapshot(request, worldContent, state);
    }

    private sealed class ContentLease(WorldScreenSnapshotWorker worker, WorldRenderContent content) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
            {
                worker.Release(content);
            }
        }
    }
}
