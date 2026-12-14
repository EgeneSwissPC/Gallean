using System.IO.Compression;
using Gallean.Entities.GameData;
using Gallean.Tests.Common;

namespace Gallean.Entities.Tests;

// Gallean Upgrade: DbArchive serves an unpacked folder through the same Directory/File API as the zip archive, so the
// generated loaders read loose data folders (the map editor's maps, unpacked data) unchanged.
public sealed class DbArchiveTests
{
    private const string MapId = "S600SC0000";

    [Test]
    public void DataFolderIsServedLikeTheArchiveTest()
    {
        using Sandbox sb = Sandbox.Create();

        sb.CreateDirectory("Data/Globals");
        sb.CreateDirectory("Data/Scens/S253SC0000");
        sb.CreateDirectory("Data/Scens/S095SC0000");
        sb.CreateDirectory("Data/Mods/nevendaar/Scens/S253SC0000");
        sb.WriteTextFile("Data/Globals/Gunits.json", "units");
        sb.WriteTextFile("Data/Scens/Sinfo.json", "infos");
        sb.WriteTextFile("Data/Scens/S253SC0000/Sstack.json", "stacks");
        sb.WriteTextFile("Data/Mods/nevendaar/Mod.json", "mod");
        sb.WriteTextFile("Data/Mods/nevendaar/Scens/S253SC0000/Sstack.json", "mod stacks");
        ZipFile.CreateFromDirectory(sb.GetPath("Data"), sb.GetPath("Data.galleandata"));

        using DbArchive folder = DbArchive.Open(sb.GetPath("Data"));
        using DbArchive archive = DbArchive.Open(sb.GetPath("Data.galleandata"));

        foreach (DbArchive data in (DbArchive[])[folder, archive])
        {
            DbArchive.Directory scenarios = data.Root.GetDirectory("Scens");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(scenarios.Exists, Is.True);
                Assert.That(scenarios.EnumerateDirectories().Select(directory => directory.Name).Order(StringComparer.Ordinal), Is.EqualTo(new[] { "S095SC0000", "S253SC0000" }));
                Assert.That(scenarios.GetDirectory("S253SC0000").GetFile("Sstack.json").Exists, Is.True);
                Assert.That(Read(scenarios.GetDirectory("S253SC0000").GetFile("Sstack.json")), Is.EqualTo("stacks"));
                Assert.That(Read(data.Root.GetDirectory("Globals").GetFile("Gunits.json")), Is.EqualTo("units"));
                Assert.That(scenarios.GetDirectory("S095SC0000").GetFile("Sstack.json").Exists, Is.False);
                Assert.That(scenarios.GetDirectory("S999SC0000").Exists, Is.False);
                Assert.That(scenarios.GetFile("Sinfo.json").Exists, Is.True);
                Assert.That(data.Root.GetFile("Globals").Exists, Is.False, "A directory is not a file.");
                Assert.That(scenarios.GetDirectory("Sinfo.json").Exists, Is.False, "A file is not a directory.");
                Assert.That(() => scenarios.GetDirectory("S999SC0000").EnumerateDirectories().ToList(), Throws.TypeOf<DirectoryNotFoundException>());
                Assert.That(() => scenarios.GetFile("Missing.json").OpenRead(), Throws.TypeOf<FileNotFoundException>());
                Assert.That(Read(data.GetDataDirectories(new Db.ModId("nevendaar"))[0].GetDirectory("Scens").GetDirectory("S253SC0000").GetFile("Sstack.json")), Is.EqualTo("mod stacks"));
                Assert.That(() => data.GetModDirectory(new Db.ModId("alliance")), Throws.TypeOf<DirectoryNotFoundException>());
            }
        }
    }

    [Test]
    public void ScenariosFolderIsServedAsScensTest()
    {
        using Sandbox sb = Sandbox.Create();

        // The map editor's layout: Sinfo.json and one folder per map, translations under Languages/<code>/<map>.
        sb.CreateDirectory($"maps/{MapId}");
        sb.CreateDirectory($"maps/Languages/ru/{MapId}");
        sb.CreateDirectory("maps/.preview/0123");
        sb.WriteTextFile("maps/Sinfo.json", "infos");
        sb.WriteTextFile($"maps/{MapId}/Sstack.json", "stacks");
        sb.WriteTextFile($"maps/Languages/ru/{MapId}/Tscen.json", "texts");

        using DbArchive folder = DbArchive.Open(sb.GetPath("maps"));
        DbArchive.Directory scenarios = folder.Root.GetDirectory("Scens");
        DbArchive.Directory russian = folder.Root.GetDirectory("Languages").GetDirectory("ru");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(folder.Root.EnumerateDirectories().Select(directory => directory.Name), Is.EqualTo(new[] { "Scens", "Languages" }));
            Assert.That(scenarios.Exists, Is.True);
            Assert.That(Read(scenarios.GetFile("Sinfo.json")), Is.EqualTo("infos"));
            Assert.That(scenarios.EnumerateDirectories().Select(directory => directory.Name), Is.EqualTo(new[] { MapId }), "The editor's own folders are not scenarios.");
            Assert.That(Read(scenarios.GetDirectory(MapId).GetFile("Sstack.json")), Is.EqualTo("stacks"));
            Assert.That(folder.Root.GetDirectory(MapId).Exists, Is.False, "Maps are only under Scens.");
            Assert.That(folder.Root.GetDirectory("Globals").Exists, Is.False);
            Assert.That(russian.Exists, Is.True);
            Assert.That(folder.Root.GetDirectory("Languages").GetDirectory("de").Exists, Is.False);
            Assert.That(russian.EnumerateDirectories().Select(directory => directory.Name), Is.EqualTo(new[] { "Scens" }));
            Assert.That(Read(russian.GetDirectory("Scens").GetDirectory(MapId).GetFile("Tscen.json")), Is.EqualTo("texts"));
        }
    }

    [Test]
    public void LoadersReadFoldersTest()
    {
        using Sandbox sb = Sandbox.Create();
        const string scenarioId = "S253SC0000";

        // One bundled scenario copied out of the game data, as a data folder and in the map editor's layout.
        using (ZipArchive game = ZipFile.OpenRead(GameDataCommon.Path))
        {
            foreach (ZipArchiveEntry entry in game.Entries.Where(entry => !entry.FullName.EndsWith('/') && (entry.FullName == "Scens/Sinfo.json" || entry.FullName.StartsWith($"Scens/{scenarioId}/", StringComparison.Ordinal) || entry.FullName == $"Languages/ru/Scens/{scenarioId}/Tscen.json")))
            {
                string editorPath = entry.FullName.StartsWith("Languages/", StringComparison.Ordinal)
                    ? $"maps/Languages/ru/{scenarioId}/Tscen.json"
                    : "maps/" + entry.FullName["Scens/".Length..];

                foreach (string path in (string[])["Data/" + entry.FullName, editorPath])
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(sb.GetPath(path))!);
                    entry.ExtractToFile(sb.GetPath(path));
                }
            }
        }

        Db.ScenarioId id = new(scenarioId);
        ScenarioDatabase bundled = ScenarioDatabaseLoader.Load(GameDataCommon.Path, id);
        LanguageDatabase bundledRussian = LanguageDatabaseLoader.Load(GameDataCommon.Path, modId: null, "ru", id);

        foreach (string folder in (string[])["Data", "maps"])
        {
            ScenarioDatabase database = ScenarioDatabaseLoader.Load(sb.GetPath(folder), id);
            ScenarioDatabaseIndex index = ScenarioDatabaseLoader.LoadIndex(sb.GetPath(folder));
            LanguageDatabase russian = LanguageDatabaseLoader.Load(sb.GetPath(folder), modId: null, "ru", id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(database.ScenarioInfos, Is.EqualTo(bundled.ScenarioInfos), folder);
                Assert.That(database.ScenarioStacks, Is.EqualTo(bundled.ScenarioStacks), folder);
                Assert.That(database.ScenarioUnits, Is.EqualTo(bundled.ScenarioUnits), folder);
                Assert.That(database.TextScenarios, Is.EqualTo(bundled.TextScenarios), folder);
                Assert.That(index.ScenarioInfos.Select(info => info.ScenarioId), Does.Contain(id), folder);
                Assert.That(russian.TextScenarios, Is.EqualTo(bundledRussian.TextScenarios).And.Not.Empty, folder);
            }
        }
    }

    // Gallean Upgrade (v0.21.0 merge Q2): CommonOverlay next to the packed game data is read between a mod and the
    // archive, with a mod's semantics: its files replace the archive's whole files, its scenario folders are added.
    [Test]
    public void OverlayFolderTest()
    {
        using Sandbox sb = Sandbox.Create();

        sb.CreateDirectory("Data/Scens/S253SC0000");
        sb.CreateDirectory("Data/Mods/nevendaar/Scens");
        sb.WriteTextFile("Data/Scens/Sinfo.json", "infos");
        sb.WriteTextFile("Data/Scens/S253SC0000/Sstack.json", "stacks");
        WriteFile(sb, "Data/Campaign/CScen.json", "campaigns");
        sb.WriteTextFile("Data/Mods/nevendaar/Mod.json", "mod");
        sb.WriteTextFile("Data/Mods/nevendaar/Scens/Sinfo.json", "mod infos");
        sb.CreateDirectory("bin");
        ZipFile.CreateFromDirectory(sb.GetPath("Data"), sb.GetPath("bin/Common.galleandata"));

        using (DbArchive plain = DbArchive.Open(sb.GetPath("bin/Common.galleandata")))
        {
            Assert.That(plain.GetDataDirectories(modId: null), Has.Count.EqualTo(1), "No overlay folder, no overlay.");
        }

        // An overlay with only a campaign file and a scenario still uses the data layout.
        WriteFile(sb, "bin/CommonOverlay/Campaign/CScen.json", "overlay campaigns");
        WriteFile(sb, "bin/CommonOverlay/Scens/Sinfo.json", "overlay infos");
        WriteFile(sb, "bin/CommonOverlay/Scens/S900SC0000/Sstack.json", "big stacks");

        using DbArchive archive = DbArchive.Open(sb.GetPath("bin/Common.galleandata"));
        IReadOnlyList<DbArchive.Directory> game = archive.GetDataDirectories(modId: null);
        IReadOnlyList<DbArchive.Directory> mod = archive.GetDataDirectories(new Db.ModId("nevendaar"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DbArchive.GetOverlayPath(sb.GetPath("bin/Common.galleandata")), Is.EqualTo(sb.GetPath("bin/CommonOverlay")));
            Assert.That(game, Has.Count.EqualTo(2));
            Assert.That(First(game, "Scens", "Sinfo.json"), Is.EqualTo("overlay infos"), "A file replaces the archive's.");
            Assert.That(First(game, "Campaign", "CScen.json"), Is.EqualTo("overlay campaigns"));
            Assert.That(game.SelectMany(directory => directory.GetDirectory("Scens").EnumerateDirectories()).Select(directory => directory.Name).Order(StringComparer.Ordinal), Is.EqualTo(new[] { "S253SC0000", "S900SC0000" }), "Scenario folders are added.");
            Assert.That(mod, Has.Count.EqualTo(3));
            Assert.That(First(mod, "Scens", "Sinfo.json"), Is.EqualTo("mod infos"), "A mod comes before the overlay.");
            Assert.That(First(mod, "Campaign", "CScen.json"), Is.EqualTo("overlay campaigns"), "The overlay comes before the archive.");
        }
    }

    // The generated loaders read a scenario added in the overlay (the way tools/LargeMapGenerator writes S900: the
    // scenario folder, a full Sinfo.json and translations) next to the bundled ones.
    [Test]
    public void LoadersReadOverlayScenarioTest()
    {
        using Sandbox sb = Sandbox.Create();
        const string sourceId = "S253SC0000";
        const string overlayId = "S900SC0000";

        sb.CreateDirectory("bin");
        System.IO.File.Copy(GameDataCommon.Path, sb.GetPath("bin/Common.galleandata"));

        using (ZipArchive game = ZipFile.OpenRead(GameDataCommon.Path))
        {
            foreach (ZipArchiveEntry entry in game.Entries.Where(entry => entry.FullName.StartsWith($"Scens/{sourceId}/", StringComparison.Ordinal) || entry.FullName == $"Languages/ru/Scens/{sourceId}/Tscen.json"))
            {
                using StreamReader reader = new(entry.Open());
                WriteFile(sb, "bin/CommonOverlay/" + entry.FullName.Replace(sourceId, overlayId, StringComparison.Ordinal), reader.ReadToEnd().Replace("S253", "S900", StringComparison.Ordinal));
            }

            using StreamReader infos = new(game.GetEntry("Scens/Sinfo.json")!.Open());
            System.Text.Json.Nodes.JsonNode infoFile = System.Text.Json.Nodes.JsonNode.Parse(infos.ReadToEnd())!;
            System.Text.Json.Nodes.JsonArray rows = infoFile["rows"]!.AsArray();
            System.Text.Json.Nodes.JsonNode row = rows.Single(candidate => (string?)candidate!["NO_SCEN"] == sourceId)!.DeepClone();
            row["NO_SCEN"] = overlayId;
            rows.Add(row);
            WriteFile(sb, "bin/CommonOverlay/Scens/Sinfo.json", infoFile.ToJsonString());
        }

        string archivePath = sb.GetPath("bin/Common.galleandata");
        ScenarioDatabase source = ScenarioDatabaseLoader.Load(GameDataCommon.Path, new Db.ScenarioId(sourceId));
        ScenarioDatabase overlay = ScenarioDatabaseLoader.Load(archivePath, new Db.ScenarioId(overlayId));
        ScenarioDatabaseIndex index = ScenarioDatabaseLoader.LoadIndex(archivePath);
        LanguageDatabase russian = LanguageDatabaseLoader.Load(archivePath, modId: null, "ru", new Db.ScenarioId(overlayId));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(index.ScenarioInfos.Select(info => info.ScenarioId.Value), Does.Contain(overlayId).And.Contain(sourceId));
            Assert.That(index.ScenarioInfos, Has.Count.EqualTo(ScenarioDatabaseLoader.LoadIndex(GameDataCommon.Path).ScenarioInfos.Count + 1));
            Assert.That(overlay.ScenarioStacks, Has.Count.EqualTo(source.ScenarioStacks.Count).And.Not.Empty);
            Assert.That(overlay.ScenarioStacks.Select(stack => stack.ScenarioId.Value).Distinct(), Is.EqualTo(new[] { overlayId }));
            Assert.That(ScenarioDatabaseLoader.Load(archivePath, new Db.ScenarioId(sourceId)).ScenarioStacks, Is.EqualTo(source.ScenarioStacks), "Bundled scenarios still load from the archive.");
            Assert.That(russian.TextScenarios, Is.Not.Empty);
        }
    }

    internal static void WriteFile(Sandbox sb, string fileName, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(sb.GetPath(fileName))!);
        sb.WriteTextFile(fileName, contents);
    }

    private static string First(IReadOnlyList<DbArchive.Directory> directories, string directoryName, string fileName)
    {
        return Read(directories.Select(directory => directory.GetDirectory(directoryName).GetFile(fileName)).First(file => file.Exists));
    }

    private static string Read(DbArchive.File file)
    {
        using Stream stream = file.OpenRead();
        using StreamReader reader = new(stream);

        return reader.ReadToEnd();
    }
}

// GALLEAN_DATA_OVERLAY names the overlay folder instead of CommonOverlay next to the archive. Not parallel: the variable
// is process-wide and every loader in other fixtures would see it.
[NonParallelizable]
public sealed class DbArchiveOverlayEnvironmentTests
{
    [Test]
    public void EnvironmentVariableOverlayTest()
    {
        using Sandbox sb = Sandbox.Create();
        string? previous = Environment.GetEnvironmentVariable(DbArchive.OverlayEnvironmentVariable);

        DbArchiveTests.WriteFile(sb, "Data/Scens/Sinfo.json", "infos");
        sb.CreateDirectory("bin");
        ZipFile.CreateFromDirectory(sb.GetPath("Data"), sb.GetPath("bin/Common.galleandata"));
        DbArchiveTests.WriteFile(sb, "bin/CommonOverlay/Scens/Sinfo.json", "next to the archive");
        DbArchiveTests.WriteFile(sb, "elsewhere/Scens/Sinfo.json", "from the variable");

        try
        {
            Environment.SetEnvironmentVariable(DbArchive.OverlayEnvironmentVariable, sb.GetPath("elsewhere"));

            using DbArchive archive = DbArchive.Open(sb.GetPath("bin/Common.galleandata"));
            DbArchive.Directory overlay = archive.GetDataDirectories(modId: null)[0];

            using Stream stream = overlay.GetDirectory("Scens").GetFile("Sinfo.json").OpenRead();
            Assert.That(new StreamReader(stream).ReadToEnd(), Is.EqualTo("from the variable"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(DbArchive.OverlayEnvironmentVariable, previous);
        }
    }
}
