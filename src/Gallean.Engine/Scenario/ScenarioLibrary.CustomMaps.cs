namespace Gallean.Engine;

// Gallean Upgrade: the map editor's maps as a second scenario source (CustomMapsDirectory: S600-S899 maps with their
// per-map translations), and our tools built on the library's game data, so the game tables are loaded once and stay
// internal to the engine (map store, AI tournament, battle bench, editor preview).
public sealed partial class ScenarioLibrary
{
    // The map editor's maps folder (a second scenario source next to the game's); null = none. Only the base game's
    // library (no mod) takes it: editor maps use the base game's units and buildings.
    public string? CustomMapsDirectory
    {
        get;
        init
        {
            if (value is not null && modId is not null)
            {
                throw new ArgumentException($"Editor maps belong to the base game, not to mod '{modId.Value.Value}'.", nameof(value));
            }

            field = value;
        }
    }

    // The game rules of this library's data (a mod's Globals.json, else the defaults), for our tools.
    public GlobalVariables Globals => globalVariables.Value;

    // null when the library has no editor maps folder.
    public CustomMapStore? CreateMapStore()
    {
        return CustomMapsDirectory is { } customMapsDirectory
            ? new CustomMapStore(customMapsDirectory, globalDatabase.Value, campaignDatabase.Value, globalVariables.Value)
            : null;
    }

    public IGameDefinitionProvider CreateDefinitions()
    {
        return new GameDefinitionProvider(globalDatabase.Value, modId);
    }

    // AI-only games on a game scenario or an editor map.
    public AiTournamentRunner CreateAiTournament(ScenarioId scenarioId, int maxTurns, Action<string>? log = null)
    {
        (ScenarioDatabase scenarioDatabase, CampaignDatabase scenarioCampaignDatabase) = LoadDatabases(scenarioId, file: null);

        return new AiTournamentRunner(globalDatabase.Value, scenarioCampaignDatabase, scenarioDatabase, scenarioId.Value, maxTurns, log, globalVariables.Value, modId);
    }

    // hostScenarioId null = the generated host map with every race (AiBattleBench.CreateWithGeneratedHost).
    public AiBattleBench CreateBattleBench(ScenarioId? hostScenarioId = null, WorldDifficulty difficulty = WorldDifficulty.Average)
    {
        if (hostScenarioId is not { } hostId)
        {
            return AiBattleBench.CreateWithGeneratedHost(globalDatabase.Value, campaignDatabase.Value, difficulty, globalVariables.Value, modId);
        }

        (ScenarioDatabase scenarioDatabase, CampaignDatabase scenarioCampaignDatabase) = LoadDatabases(hostId, file: null);

        return new AiBattleBench(globalDatabase.Value, scenarioCampaignDatabase, scenarioDatabase, hostId.Value, difficulty, globalVariables.Value, modId);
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
        IGameTextProvider texts = CreateScenarioTextProvider(scenarioDatabase, new ScenarioId(map.Id), language);

        return (scenario, texts);
    }

    // The editor's folder when the scenario is one of its maps (S600-S899, saved there).
    private string? GetCustomMapsDirectory(ScenarioId scenarioId)
    {
        if (CustomMapsDirectory is { } customMapsDirectory &&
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
        if (CustomMapsDirectory is { } customMapsDirectory)
        {
            return CustomMapStore.MergeInto(customMapsDirectory, bundled);
        }
        else
        {
            return bundled;
        }
    }

    // Editor maps keep their translations (map editor events) under <maps>/Languages/<code>/<map id>; the game's
    // texts (units, leaders) come from the game data as for any scenario.
    private LanguageDatabase LoadCustomMapLanguageDatabase(string customMapsDirectory, ScenarioId scenarioId, Language language)
    {
        LanguageDatabase game = LanguageDatabaseLoader.LoadIndex(gameDataPath, ConvertModId(modId), language.Code);
        LanguageDatabase map = LanguageDatabaseLoader.Load(customMapsDirectory, modId: null, language.Code, scenarioId.Value);

        return game with { TextScenarios = map.TextScenarios };
    }
}
