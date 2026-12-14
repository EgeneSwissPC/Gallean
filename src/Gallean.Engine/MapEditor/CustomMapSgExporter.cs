using Gallean.Engine.Scenarios;

namespace Gallean.Engine;

// Gallean Upgrade (map editor "Export as .sg"): writes a saved editor map as an original-format scenario file that the
// game's custom scenario importer (ScenarioLibrary.OpenScenarioFile) loads. The tables come from the map's folder, as
// the game reads them for the editor map; the .sg format has no place for the map rules (town income, neutral kinds,
// mine levels, ...), the editor's event extras or translations, so those stay with the editor map.
public static class CustomMapSgExporter
{
    public static void Export(string mapsDirectory, string mapId, Stream stream)
    {
        ScenarioFileWriter.Write(ReadTables(mapsDirectory, mapId), stream);
    }

    public static byte[] Export(string mapsDirectory, string mapId)
    {
        using MemoryStream stream = new();

        Export(mapsDirectory, mapId, stream);

        return stream.ToArray();
    }

    // Writes <exportsDirectory>/<map name>.sg (an existing file of that name is replaced) and returns its path. The file
    // is built in memory first, so a map that fails to export leaves no half-written file behind.
    public static string ExportToFile(string mapsDirectory, string mapId, string mapName, string exportsDirectory)
    {
        byte[] data = Export(mapsDirectory, mapId);
        string path = Path.Combine(exportsDirectory, GetFileName(mapName, mapId));

        Directory.CreateDirectory(exportsDirectory);
        File.WriteAllBytes(path, data);

        return path;
    }

    // The map name with characters no file system takes (Windows' set, so a file copied there keeps working) replaced
    // by '_'; a name with nothing left uses the map ID.
    public static string GetFileName(string mapName, string mapId)
    {
        const string invalid = "<>:\"/\\|?*";
        string name = new string([.. mapName.Select(character => invalid.Contains(character) || char.IsControl(character) ? '_' : character)]).Trim().Trim('.');

        return (name.Length == 0 ? mapId : name) + ".sg";
    }

    internal static ScenarioFileTables ReadTables(string mapsDirectory, string mapId)
    {
        string directory = Path.Combine(mapsDirectory, mapId);
        Db.ScenarioInfo info = CustomMapWriter.ReadIndex(mapsDirectory).SingleOrDefault(row => row.ScenarioId.Value == mapId)
            ?? throw new InvalidDataException($"The map '{mapId}' is not in the map index.");

        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"The map '{mapId}' has no folder.");
        }

        List<T> Read<T>(string fileName)
        {
            string path = Path.Combine(directory, fileName);

            return File.Exists(path) ? DbTableFile.Read<T>(path) : [];
        }

        // Maps saved before the v0.21.0 merge hold unit groups in the old POS order; the .sg format uses the new one.
        bool legacyGridOrder = CustomMapStore.IsCustomMapId(mapId) && CustomMapGridOrder.IsLegacy(Read<Db.ScenarioRules>("SRules.json").FirstOrDefault());

        return new ScenarioFileTables
        {
            ScenarioBags = Read<Db.ScenarioBag>("SBag.json"),
            ScenarioCrystals = Read<Db.ScenarioCrystal>("SCrys.json"),
            ScenarioEvents = Read<Db.ScenarioEvent>("SEvent.json"),
            ScenarioEventConditions = Read<Db.ScenarioEventCondition>("SEvCond.json"),
            ScenarioEventEffects = Read<Db.ScenarioEventEffect>("SEvEffec.json"),
            ScenarioEventUnfogs = Read<Db.ScenarioEventUnfog>("SEvUnfog.json"),
            ScenarioFogs = Read<Db.ScenarioFog>("Sfog.json"),
            ScenarioFortifications = Read<Db.ScenarioFortification>("SFort.json"),
            ScenarioInfos = [info],
            ScenarioInventories = Read<Db.ScenarioInventory>("SInventr.json"),
            ScenarioItems = Read<Db.ScenarioItem>("SItem.json"),
            ScenarioLandmarks = Read<Db.ScenarioLandmark>("SLmark.json"),
            ScenarioLocations = Read<Db.ScenarioLocation>("SLoc.json"),
            ScenarioMages = Read<Db.ScenarioMage>("SMage.json"),
            ScenarioMapBlocks = Read<Db.ScenarioMapBlock>("SMapBlck.json"),
            ScenarioMapElements = Read<Db.ScenarioMapElement>("SMapEl.json"),
            ScenarioMercenaries = Read<Db.ScenarioMercenary>("SMercs.json"),
            ScenarioMerchants = Read<Db.ScenarioMerchant>("SMerch.json"),
            ScenarioMountains = Read<Db.ScenarioMountain>("SMounts.json"),
            ScenarioPlayers = Read<Db.ScenarioPlayer>("Splayer.json"),
            ScenarioRelations = Read<Db.ScenarioRelation>("SRel.json"),
            ScenarioRoads = Read<Db.ScenarioRoad>("SRoad.json"),
            ScenarioRods = Read<Db.ScenarioRod>("SRod.json"),
            ScenarioRuins = Read<Db.ScenarioRuin>("SRuin.json"),
            ScenarioSites = Read<Db.ScenarioSite>("SSite.json"),
            ScenarioSpells = Read<Db.ScenarioSpell>("Sspell.json"),
            ScenarioStacks = Read<Db.ScenarioStack>("Sstack.json"),
            ScenarioStackTemplates = [.. Read<Db.ScenarioStackTemplate>("SStkTemp.json").Select(row => legacyGridOrder ? CustomMapGridOrder.Upgrade(row) : row)],
            ScenarioStackTemplateModifiers = [.. Read<Db.ScenarioStackTemplateModifier>("SStkTemM.json").Select(row => legacyGridOrder ? CustomMapGridOrder.Upgrade(row) : row)],
            ScenarioSubraces = Read<Db.ScenarioSubrace>("SSubRace.json"),
            ScenarioTalismanCharges = Read<Db.ScenarioTalismanCharges>("STalisCh.json"),
            ScenarioUnits = Read<Db.ScenarioUnit>("SUnit.json"),
            ScenarioUnitGroups = [.. Read<Db.ScenarioUnitGroup>("SUGroup.json").Select(row => legacyGridOrder ? CustomMapGridOrder.Upgrade(row) : row)],
            ScenarioUnitModifiers = Read<Db.ScenarioUnitModifier>("SUnitM.json"),
            ScenarioVariables = Read<Db.ScenarioVariable>("SVars.json"),
            TextScenarios = Read<Db.TextScenario>("Tscen.json")
        };
    }
}
