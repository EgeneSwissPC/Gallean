namespace Gallean.Entities;

internal sealed partial class DbArchive
{
    // Gallean Upgrade: a folder read like the archive (entry names use '/', directories end with '/').
    // - A data folder (it holds Scens or Globals, the layout inside Common.galleandata) is served as it is.
    // - Any other folder is one scenarios folder in the layout the map editor writes (and the game's Scens folder had
    //   before the data was packed): <folder>/Sinfo.json, <folder>/<scenario id>/ and the translations in
    //   <folder>/Languages/<code>/<scenario id>/. It is served as the archive's Scens folder (Languages/<code>/Scens for
    //   the translations), so the scenario and language loaders read editor maps unchanged.
    private sealed class Folder
    {
        private const string ScenariosDirectoryName = "Scens";
        private const string LanguagesDirectoryName = "Languages";

        private readonly string root;
        private readonly bool isScenariosFolder;

        // dataFolder: always the data layout (the overlay folder, which may hold only Campaign or Languages files).
        public Folder(string root, bool dataFolder = false)
        {
            this.root = root;

            isScenariosFolder = !dataFolder &&
                                !System.IO.Directory.Exists(Path.Combine(root, ScenariosDirectoryName)) &&
                                !System.IO.Directory.Exists(Path.Combine(root, "Globals"));
        }

        public bool DirectoryExists(string entryName)
        {
            if (entryName.Length == 0)
            {
                return true;
            }

            return GetPath(entryName) switch
            {
                { } path => System.IO.Directory.Exists(path),
                null => IsVirtualDirectory(entryName)
            };
        }

        public bool FileExists(string entryName)
        {
            return GetPath(entryName) is { } path && System.IO.File.Exists(path);
        }

        public IReadOnlyList<string>? GetDirectoryNames(string entryName)
        {
            if (!DirectoryExists(entryName))
            {
                return null;
            }

            if (isScenariosFolder)
            {
                string[] parts = Split(entryName);

                // The root holds Scens (and Languages when there are translations); a language folder holds Scens.
                if (parts.Length == 0)
                {
                    return System.IO.Directory.Exists(Path.Combine(root, LanguagesDirectoryName))
                        ? [ScenariosDirectoryName, LanguagesDirectoryName]
                        : [ScenariosDirectoryName];
                }

                if (parts is [LanguagesDirectoryName, _])
                {
                    return [ScenariosDirectoryName];
                }
            }

            string directory = GetPath(entryName)!;
            List<string> names = [];

            foreach (string path in System.IO.Directory.EnumerateDirectories(directory))
            {
                string name = Path.GetFileName(path);

                // The editor's own folders next to its maps are not scenarios.
                if (isScenariosFolder && entryName == $"{ScenariosDirectoryName}/" && (name == LanguagesDirectoryName || name.StartsWith('.')))
                {
                    continue;
                }

                names.Add(name);
            }

            names.Sort(StringComparer.Ordinal);

            return names;
        }

        public Stream? OpenFile(string entryName)
        {
            if (GetPath(entryName) is { } path && System.IO.File.Exists(path))
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize);
            }

            return null;
        }

        // The file system path of an entry; null for the folders that only exist in the served layout.
        private string? GetPath(string entryName)
        {
            string[] parts = Split(entryName);

            if (!isScenariosFolder)
            {
                return Path.Combine([root, .. parts]);
            }

            return parts switch
            {
                [ScenariosDirectoryName, .. var rest] => Path.Combine([root, .. rest]),
                [LanguagesDirectoryName] => Path.Combine(root, LanguagesDirectoryName),
                [LanguagesDirectoryName, _] => null,
                [LanguagesDirectoryName, string code, ScenariosDirectoryName, .. var rest] => Path.Combine([root, LanguagesDirectoryName, code, .. rest]),
                _ => null
            };
        }

        private bool IsVirtualDirectory(string entryName)
        {
            return isScenariosFolder &&
                   Split(entryName) is [LanguagesDirectoryName, string code] &&
                   System.IO.Directory.Exists(Path.Combine(root, LanguagesDirectoryName, code));
        }

        private static string[] Split(string entryName)
        {
            return entryName.Split('/', StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
