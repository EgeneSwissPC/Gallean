namespace Gallean.Engine;

// Gallean Upgrade: the map editor's maps as a second scenario source (ScenarioLibraryConfiguration.CustomMapsDirectory:
// S600-S899 maps with their per-map translations), and our tools built on the library's game data, so the game
// tables are loaded once and stay internal to the engine (map store, AI tournament, battle bench, editor preview).
public sealed partial class ScenarioLibrary
{
    // null when the library has no editor maps folder.
    public CustomMapStore? CreateMapStore()
    {
        return configuration.CustomMapsDirectory is { } customMapsDirectory
            ? new CustomMapStore(customMapsDirectory, globalDatabase.Value, campaignDatabase.Value)
            : null;
    }

    public IGameDefinitionProvider CreateDefinitions()
    {
        return new GameDefinitionProvider(globalDatabase.Value);
    }

    // AI-only games on a game scenario or an editor map.
    public AiTournamentRunner CreateAiTournament(ScenarioId scenarioId, int maxTurns, Action<string>? log = null)
    {
        (ScenarioDatabase scenarioDatabase, CampaignDatabase scenarioCampaignDatabase) = LoadDatabases(scenarioId, file: null);

        return new AiTournamentRunner(globalDatabase.Value, scenarioCampaignDatabase, scenarioDatabase, scenarioId.Value, maxTurns, log);
    }

    // hostScenarioId null = the generated host map with every race (AiBattleBench.CreateWithGeneratedHost).
    public AiBattleBench CreateBattleBench(ScenarioId? hostScenarioId = null, WorldDifficulty difficulty = WorldDifficulty.Average)
    {
        if (hostScenarioId is not { } hostId)
        {
            return AiBattleBench.CreateWithGeneratedHost(globalDatabase.Value, campaignDatabase.Value, difficulty);
        }

        (ScenarioDatabase scenarioDatabase, CampaignDatabase scenarioCampaignDatabase) = LoadDatabases(hostId, file: null);

        return new AiBattleBench(globalDatabase.Value, scenarioCampaignDatabase, scenarioDatabase, hostId.Value, difficulty);
    }

    // The map editor's view of an unsaved map: the scenario the game would load and its texts (player and capital
    // names; a saved map's translations from the editor's folder).
    public (Scenario Scenario, IGameTextProvider Texts) BuildEditorPreview(
        CustomMapStore store,
        CustomMap map,
        IGameDefinitionProvider definitions,
        Language language)
    {
        (Scenario scenario, ScenarioDatabase scenarioDatabase) = store.BuildPreviewWithDatabase(map, definitions);
        IGameTextProvider texts = CreateTextProvider(scenarioDatabase, new ScenarioId(map.Id), language);

        return (scenario, texts);
    }

    // The editor's folder when the scenario is one of its maps (S600-S899, saved there).
    private string? GetCustomMapsDirectory(ScenarioId scenarioId)
    {
        if (configuration.CustomMapsDirectory is { } customMapsDirectory &&
            CustomMapStore.IsCustomMapId(scenarioId.Value) &&
            Directory.Exists(Path.Combine(customMapsDirectory, scenarioId.Value)))
        {
            return customMapsDirectory;
        }
        else
        {
            return null;
        }
    }

    private ScenarioDatabaseIndex AddCustomMaps(ScenarioDatabaseIndex bundled)
    {
        if (configuration.CustomMapsDirectory is { } customMapsDirectory)
        {
            return CustomMapStore.MergeInto(customMapsDirectory, bundled);
        }
        else
        {
            return bundled;
        }
    }

    // Editor maps keep their translations (map editor events) under <maps>/Languages/<code>/<map id>.
    private string GetLanguageScenarioDatabasePath(
        ScenarioLibraryLanguageConfiguration languageConfiguration,
        ScenarioId scenarioId,
        Language language)
    {
        if (GetCustomMapsDirectory(scenarioId) is { } customMapsDirectory)
        {
            return CustomMapWriter.GetLanguageDirectory(customMapsDirectory, language.Code);
        }
        else
        {
            return languageConfiguration.ScenarioDatabasePath;
        }
    }
}
