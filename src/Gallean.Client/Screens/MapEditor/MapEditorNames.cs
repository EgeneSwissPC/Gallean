using System.IO.Compression;
using System.Text.Json;
using Gallean.Entities.GameData;

namespace Gallean.Client;

internal sealed record MapEditorName(string Name, string Greeting);

// The game's lists of names for new map objects (ScenData in the game data archive): cities, ruins, and the sites with
// the greeting their owners say.
internal sealed record MapEditorNames(
    IReadOnlyList<MapEditorName> Villages,
    IReadOnlyList<MapEditorName> Ruins,
    IReadOnlyList<MapEditorName> Merchants,
    IReadOnlyList<MapEditorName> MageTowers,
    IReadOnlyList<MapEditorName> MercenaryCamps,
    IReadOnlyList<MapEditorName> Trainers)
{
    public static MapEditorNames Empty { get; } = new([], [], [], [], [], []);

    public static MapEditorNames Load()
    {
        return LoadArchive(GameDataCommon.Path);
    }

    // The base game's lists (the editor makes base-game maps), read from the packed game data.
    public static MapEditorNames LoadArchive(string archivePath)
    {
        if (!File.Exists(archivePath))
        {
            return Empty;
        }

        try
        {
            using ZipArchive archive = ZipFile.OpenRead(archivePath);

            return new MapEditorNames(
                LoadFile(archive, "Cityname.json"),
                LoadFile(archive, "Ruinname.json"),
                LoadFile(archive, "Mercname.json"),
                LoadFile(archive, "Magename.json"),
                LoadFile(archive, "Campname.json"),
                LoadFile(archive, "Trainame.json"));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return Empty;
        }
    }

    // Reads NAME/DESC rows with JsonDocument (AOT-safe; these tables have no Db record).
    private static IReadOnlyList<MapEditorName> LoadFile(ZipArchive archive, string fileName)
    {
        if (archive.GetEntry($"ScenData/{fileName}") is not { } entry)
        {
            return [];
        }

        try
        {
            using Stream stream = entry.Open();
            using JsonDocument document = JsonDocument.Parse(stream);
            List<MapEditorName> names = [];

            foreach (JsonElement row in document.RootElement.GetProperty("rows").EnumerateArray())
            {
                if (GetText(row, "NAME") is { Length: > 0 } name && !names.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(new MapEditorName(name, GetText(row, "DESC") ?? string.Empty));
                }
            }

            return names;
        }
        catch (Exception ex) when (ex is JsonException or IOException or KeyNotFoundException or InvalidOperationException)
        {
            return [];
        }
    }

    private static string? GetText(JsonElement row, string property)
    {
        return row.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;
    }
}
