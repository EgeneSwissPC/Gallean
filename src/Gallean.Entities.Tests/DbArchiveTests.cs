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

    private static string Read(DbArchive.File file)
    {
        using Stream stream = file.OpenRead();
        using StreamReader reader = new(stream);

        return reader.ReadToEnd();
    }
}
