using System.IO.Compression;

namespace Gallean.Entities;

// The game data: a zip archive (Common.galleandata) or, Gallean Upgrade, an unpacked folder served through the same
// Directory/File API (DbArchive.Folder.cs), so every generated loader also reads loose data folders such as the map
// editor's maps. Gallean Upgrade: a zip archive also gets an optional overlay data folder (DbArchive.Overlay.cs).
internal sealed partial class DbArchive : IDisposable
{
    private const int BufferSize = 64 * 1024;

    private readonly string path;
    private readonly ZipArchive? archive;
    private readonly Folder? folder;
    private readonly DbArchive? overlay;
    private readonly Dictionary<string, ZipArchiveEntry> files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> directories = new(StringComparer.Ordinal);

    private DbArchive(string path, ZipArchive archive, DbArchive? overlay = null)
    {
        this.path = path;
        this.archive = archive;
        this.overlay = overlay;

        directories.Add(string.Empty, []);

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string entryName = entry.FullName;
            string directory = string.Empty;
            int nameIndex = 0;
            int separatorIndex = entryName.IndexOf('/');

            while (separatorIndex >= 0)
            {
                string parent = directory;

                directory = entryName[..(separatorIndex + 1)];

                if (directories.TryAdd(directory, []))
                {
                    directories[parent].Add(entryName[nameIndex..separatorIndex]);
                }

                nameIndex = separatorIndex + 1;
                separatorIndex = entryName.IndexOf('/', nameIndex);
            }

            if (nameIndex < entryName.Length)
            {
                files.Add(entryName, entry);
            }
        }
    }

    private DbArchive(string path, Folder folder)
    {
        this.path = path;
        this.folder = folder;
    }

    public Directory Root => new(this, string.Empty, path);

    public Directory GetModDirectory(Db.ModId modId)
    {
        Directory modsDirectory = Root.GetDirectory("Mods");
        Directory modDirectory = modsDirectory.GetDirectory(modId.Value);

        if (!modDirectory.Exists)
        {
            throw new DirectoryNotFoundException($"The data directory '{modDirectory.FullName}' was not found.");
        }

        return modDirectory;
    }

    // Gallean Upgrade: the overlay folder sits between the mod and the game data, with a mod's semantics (a file
    // replaces the game's whole file, scenario folders are added).
    public IReadOnlyList<Directory> GetDataDirectories(Db.ModId? modId)
    {
        List<Directory> directories = [];

        if (modId is not null)
        {
            directories.Add(GetModDirectory(modId.Value));
        }

        if (overlay is not null)
        {
            directories.Add(overlay.Root);
        }

        directories.Add(Root);

        return directories;
    }

    // A file opens as a zip archive; Gallean Upgrade: a folder is served as an unpacked archive (see Folder).
    public static DbArchive Open(string path)
    {
        if (System.IO.Directory.Exists(path))
        {
            return new DbArchive(path, new Folder(path));
        }

        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize);

        try
        {
            return new DbArchive(path, new ZipArchive(stream, ZipArchiveMode.Read), OpenOverlay(path));
        }
        catch
        {
            stream.Dispose();

            throw;
        }
    }

    public void Dispose()
    {
        archive?.Dispose();
    }

    private bool DirectoryExists(string entryName)
    {
        return folder?.DirectoryExists(entryName) ?? directories.ContainsKey(entryName);
    }

    private bool FileExists(string entryName)
    {
        return folder?.FileExists(entryName) ?? files.ContainsKey(entryName);
    }

    private IReadOnlyList<string>? GetDirectoryNames(string entryName)
    {
        if (folder is not null)
        {
            return folder.GetDirectoryNames(entryName);
        }

        return directories.TryGetValue(entryName, out List<string>? names) ? names : null;
    }

    private Stream? OpenFile(string entryName)
    {
        if (folder is not null)
        {
            return folder.OpenFile(entryName);
        }

        return files.TryGetValue(entryName, out ZipArchiveEntry? entry) ? entry.Open() : null;
    }
}
