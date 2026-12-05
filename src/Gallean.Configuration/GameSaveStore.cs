using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Gallean.Common;
using Gallean.Engine.Contracts;

namespace Gallean.Configuration;

public sealed class GameSaveStore(string saveDirectory, int autoSaveLimit)
{
    private const int BufferSize = 16 * 1024;
    private const string SaveFilePrefix = "save-";
    private const string SaveFileExtension = ".json.gz";
    private const string SaveFilePattern = $"{SaveFilePrefix}*{SaveFileExtension}";

    // Gallean Upgrade: planned moves sidecar (docs/move-orders-save.md).
    private const string MoveOrdersFileExtension = ".moves.json";
    private const string MoveOrdersFilePattern = $"{SaveFilePrefix}*{MoveOrdersFileExtension}";

    private readonly SemaphoreSlim operationLock = new(1, 1);

    public int AutoSaveLimit { get; set; } = autoSaveLimit;

    public async Task<IReadOnlyList<GameSaveEntry>> EnumerateAsync(CancellationToken cancellationToken = default)
    {
        using IDisposable operation = await BeginOperationAsync(cancellationToken);

        return await ReadEntriesAsync(cancellationToken);
    }

    public async Task<GameSaveEntry> SaveAsync(
        GameSaveId? id,
        GameSaveMetadata metadata,
        WorldState worldState,
        CancellationToken cancellationToken = default)
    {
        return await SaveAsync(id, metadata, worldState, moveOrders: [], cancellationToken);
    }

    // Gallean Upgrade: saves with the planned moves written to the save's sidecar file. No moves = no
    // sidecar (an old one with the same number is removed).
    public async Task<GameSaveEntry> SaveAsync(
        GameSaveId? id,
        GameSaveMetadata metadata,
        WorldState worldState,
        IReadOnlyList<GameSaveMoveOrder> moveOrders,
        CancellationToken cancellationToken = default)
    {
        using IDisposable operation = await BeginOperationAsync(cancellationToken);

        GameSaveId saveId = id ?? GetNewId();
        GameSaveEntry entry = await WriteAsync(saveId, metadata, worldState, cancellationToken);

        await WriteMoveOrdersAsync(saveId, metadata.TurnNumber, moveOrders, cancellationToken);

        await PruneAsync(cancellationToken);

        return entry;
    }

    public async Task<GameSave?> TryLoadAsync(GameSaveId id, CancellationToken cancellationToken = default)
    {
        using IDisposable operation = await BeginOperationAsync(cancellationToken);

        string savePath = GetSavePath(id);

        try
        {
            int format = await ReadAsync(savePath, JsonFormatVersionReader.ReadAsync, cancellationToken);

            if (format != GameSave.CurrentFormatVersion)
            {
                throw new GameSaveUnsupportedFormatException(
                    $"Unable to load the saved game from '{savePath}': Unsupported save format '{format}'.",
                    metadata: null);
            }

            return await ReadAsync(savePath, GameSaveJsonSerializerContext.Default.GameSave.DeserializeRequiredAsync, cancellationToken);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public async Task DeleteAsync(GameSaveId id, CancellationToken cancellationToken = default)
    {
        using IDisposable operation = await BeginOperationAsync(cancellationToken);

        File.Delete(GetSavePath(id));
        File.Delete(GetMoveOrdersPath(id));
    }

    // Gallean Upgrade: the planned moves stored with a save, or null when there is no sidecar, it
    // can't be read, or it doesn't belong to the save on disk (turn number or save hash differ:
    // the save was overwritten by a build without sidecar support).
    public async Task<IReadOnlyList<GameSaveMoveOrder>?> TryLoadMoveOrdersAsync(
        GameSaveId id,
        int turnNumber,
        CancellationToken cancellationToken = default)
    {
        using IDisposable operation = await BeginOperationAsync(cancellationToken);

        string path = GetMoveOrdersPath(id);

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            GameSaveMoveOrders? orders;

            await using (FileStream stream = OpenRead(path))
            {
                orders = await JsonSerializer.DeserializeAsync(
                    stream,
                    GameSaveMoveOrdersJsonSerializerContext.Default.GameSaveMoveOrders,
                    cancellationToken);
            }

            if (orders is null ||
                orders.FormatVersion != GameSaveMoveOrders.CurrentFormatVersion ||
                orders.TurnNumber != turnNumber ||
                orders.Orders.IsDefault ||
                orders.SaveHash != await HashFileAsync(GetSavePath(id), cancellationToken))
            {
                return null;
            }

            return orders.Orders;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static string GetSaveFileName(GameSaveId id)
    {
        return $"{SaveFilePrefix}{id.Number}{SaveFileExtension}";
    }

    private static GameSaveId? TryParseId(string fileName)
    {
        if (!fileName.StartsWith(SaveFilePrefix, StringComparison.OrdinalIgnoreCase) ||
            !fileName.EndsWith(SaveFileExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        ReadOnlySpan<char> number = fileName.AsSpan(SaveFilePrefix.Length..^SaveFileExtension.Length);

        if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed))
        {
            return null;
        }

        if (parsed <= 0)
        {
            return null;
        }

        string canonical = parsed.ToString(CultureInfo.InvariantCulture);

        if (!number.SequenceEqual(canonical))
        {
            return null;
        }

        return new GameSaveId(parsed);
    }

    private static int CompareEntries(GameSaveEntry left, GameSaveEntry right)
    {
        return left.Id.Number.CompareTo(right.Id.Number);
    }

    private static int CompareNewestFirst(GameSaveEntry left, GameSaveEntry right)
    {
        int rv;

        rv = right.Metadata.Value.SavedAt.CompareTo(left.Metadata.Value.SavedAt);
        if (rv != 0)
        {
            return rv;
        }

        rv = right.Id.Number.CompareTo(left.Id.Number);
        if (rv != 0)
        {
            return rv;
        }

        return 0;
    }

    private static FileStream OpenRead(string savePath)
    {
        return new FileStream(
            savePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    private static async Task<T> ReadAsync<T>(
        string savePath,
        Func<Stream, CancellationToken, Task<T>> readFunc,
        CancellationToken cancellationToken)
    {
        try
        {
            await using FileStream stream = OpenRead(savePath);
            await using GZipStream decompressStream = new(stream, CompressionMode.Decompress);

            return await readFunc(decompressStream, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new GameSaveInvalidException(
                $"Unable to load the saved game from '{savePath}': {ex.Message}",
                ex);
        }
    }

    private static async Task<GameSaveMetadata> ReadMetadataAsync(string savePath, CancellationToken cancellationToken)
    {
        int format = await ReadAsync(savePath, JsonFormatVersionReader.ReadAsync, cancellationToken);

        if (format == GameSave.CurrentFormatVersion)
        {
            return await ReadAsync(savePath, GameSaveMetadataReader.ReadAsync, cancellationToken);
        }
        else
        {
            GameSaveMetadata? metadata = await TryReadMetadataAsync(savePath, cancellationToken);

            throw new GameSaveUnsupportedFormatException(
                $"Unable to load the saved game from '{savePath}': Unsupported save format '{format}'.",
                metadata);
        }
    }

    private static async Task<GameSaveMetadata?> TryReadMetadataAsync(string savePath, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAsync(savePath, GameSaveMetadataReader.ReadAsync, cancellationToken);
        }
        catch (GameSaveInvalidException)
        {
            return null;
        }
    }

    private async Task<IDisposable> BeginOperationAsync(CancellationToken cancellationToken)
    {
        await operationLock.WaitAsync(cancellationToken);

        return new ActionDisposable(() => operationLock.Release());
    }

    private async Task<IReadOnlyList<GameSaveEntry>> ReadEntriesAsync(CancellationToken cancellationToken)
    {
        List<GameSaveEntry> entries = [];

        foreach (GameSaveId id in EnumerateIds())
        {
            string savePath = GetSavePath(id);

            try
            {
                GameSaveMetadata metadata = await ReadMetadataAsync(savePath, cancellationToken);

                entries.Add(new GameSaveEntry(id, Result<GameSaveMetadata>.FromValue(metadata)));
            }
            catch (GameSaveUnsupportedFormatException ex)
            {
                entries.Add(new GameSaveEntry(id, Result<GameSaveMetadata>.FromException(ex)));
            }
            catch (GameSaveInvalidException ex)
            {
                entries.Add(new GameSaveEntry(id, Result<GameSaveMetadata>.FromException(ex)));
            }
        }

        entries.Sort(CompareEntries);

        return entries;
    }

    private async Task PruneAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<GameSaveEntry> entries = await ReadEntriesAsync(cancellationToken);

        List<GameSaveEntry> readableEntries = [];

        foreach (GameSaveEntry entry in entries)
        {
            if (entry.Metadata.IsSuccessful)
            {
                readableEntries.Add(entry);
            }
        }

        readableEntries.Sort(CompareNewestFirst);

        Dictionary<(GameSaveType Type, string? CustomScenarioId, string? ScenarioId), int> keptCounts = [];

        foreach (GameSaveEntry entry in readableEntries)
        {
            GameSaveMetadata metadata = entry.Metadata.Value;
            (GameSaveType Type, string? CustomScenarioId, string? ScenarioId) group = GetGroup(metadata);
            int toKeep = keptCounts.GetValueOrDefault(group);

            if (toKeep < GetKeepCount(metadata.Type))
            {
                keptCounts[group] = toKeep + 1;
            }
            else
            {
                File.Delete(GetSavePath(entry.Id));
            }
        }

        // Gallean Upgrade: sidecars of pruned saves (and orphans) go with them.
        DeleteOrphanMoveOrders();

        static (GameSaveType Type, string? CustomScenarioId, string? ScenarioId) GetGroup(GameSaveMetadata metadata)
        {
            return metadata.Type switch
            {
                GameSaveType.Turn => (metadata.Type, null, null),
                GameSaveType.Victory => (metadata.Type, metadata.CustomScenarioId, metadata.ScenarioId),
                GameSaveType.Exit => (metadata.Type, metadata.CustomScenarioId, metadata.ScenarioId),
                GameSaveType.Manual => (metadata.Type, metadata.CustomScenarioId, metadata.ScenarioId),
                GameSaveType.Quick => (metadata.Type, null, null)
            };
        }
    }

    private int GetKeepCount(GameSaveType type)
    {
        return type switch
        {
            GameSaveType.Turn => AutoSaveLimit,
            GameSaveType.Victory => int.MaxValue,
            GameSaveType.Exit => 1,
            GameSaveType.Manual => int.MaxValue,
            GameSaveType.Quick => 1
        };
    }

    private async Task<GameSaveEntry> WriteAsync(
        GameSaveId id,
        GameSaveMetadata metadata,
        WorldState worldState,
        CancellationToken cancellationToken)
    {
        if (metadata.Name.Length > GameSaveMetadata.MaxNameLength)
        {
            throw new ArgumentOutOfRangeException(nameof(metadata), metadata, null);
        }

        Directory.CreateDirectory(saveDirectory);

        using AtomicFileWriter writer = new(
            GetSavePath(id),
            FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize,
            flushToDisk: true);

        await using (GZipStream compressStream = new(writer.Stream, CompressionLevel.Optimal, leaveOpen: true))
        {
            await JsonSerializer.SerializeAsync(
                compressStream,
                GameSave.Create(metadata, worldState),
                GameSaveJsonSerializerContext.Default.GameSave,
                cancellationToken);
        }

        await writer.CommitAsync();

        return new GameSaveEntry(id, Result<GameSaveMetadata>.FromValue(metadata));
    }

    private async Task WriteMoveOrdersAsync(
        GameSaveId id,
        int turnNumber,
        IReadOnlyList<GameSaveMoveOrder> moveOrders,
        CancellationToken cancellationToken)
    {
        string path = GetMoveOrdersPath(id);

        if (moveOrders.Count == 0)
        {
            File.Delete(path);

            return;
        }

        GameSaveMoveOrders file = new(
            GameSaveMoveOrders.CurrentFormatVersion,
            turnNumber,
            await HashFileAsync(GetSavePath(id), cancellationToken),
            [.. moveOrders]);

        using AtomicFileWriter writer = new(path, FileOptions.Asynchronous, BufferSize, flushToDisk: true);

        await JsonSerializer.SerializeAsync(
            writer.Stream,
            file,
            GameSaveMoveOrdersJsonSerializerContext.Default.GameSaveMoveOrders,
            cancellationToken);

        await writer.CommitAsync();
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken cancellationToken)
    {
        await using FileStream stream = OpenRead(path);

        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);

        return Convert.ToHexString(hash);
    }

    // A sidecar whose save is gone (deleted by an older build) is removed when saves are pruned.
    private void DeleteOrphanMoveOrders()
    {
        if (!Directory.Exists(saveDirectory))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(saveDirectory, MoveOrdersFilePattern))
        {
            string fileName = Path.GetFileName(path);
            string saveFileName = string.Concat(fileName.AsSpan(0, fileName.Length - MoveOrdersFileExtension.Length), SaveFileExtension);

            if (TryParseId(saveFileName) is { } id && !File.Exists(GetSavePath(id)))
            {
                File.Delete(path);
            }
        }
    }

    private string GetMoveOrdersPath(GameSaveId id)
    {
        return Path.Combine(saveDirectory, $"{SaveFilePrefix}{id.Number}{MoveOrdersFileExtension}");
    }

    private IEnumerable<GameSaveId> EnumerateIds()
    {
        if (!Directory.Exists(saveDirectory))
        {
            yield break;
        }

        foreach (string path in Directory.EnumerateFiles(saveDirectory, SaveFilePattern))
        {
            if (TryParseId(Path.GetFileName(path)) is { } id)
            {
                yield return id;
            }
        }
    }

    private GameSaveId GetNewId()
    {
        int highest = 0;

        foreach (GameSaveId id in EnumerateIds())
        {
            highest = Math.Max(highest, id.Number);
        }

        return new GameSaveId(highest + 1);
    }

    private string GetSavePath(GameSaveId id)
    {
        return Path.Combine(saveDirectory, GetSaveFileName(id));
    }
}
