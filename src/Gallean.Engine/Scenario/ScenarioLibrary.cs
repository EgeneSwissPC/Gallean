using Gallean.Common;
using Gallean.Engine.Scenarios;

namespace Gallean.Engine;

// Gallean Upgrade: partial for our editor-maps source and tools (ScenarioLibrary.CustomMaps.cs).
public sealed partial class ScenarioLibrary(IRandomProvider random, string gameDataPath, ModId? modId)
{
    private readonly Lazy<CampaignDatabase> campaignDatabase = new(() => CampaignDatabaseLoader.Load(gameDataPath, ConvertModId(modId)));
    private readonly Lazy<GlobalDatabase> globalDatabase = new(() => GlobalDatabaseLoader.Load(gameDataPath, ConvertModId(modId)));
    private readonly Lazy<GlobalDatabaseIndex> globalDatabaseIndex = new(() => GlobalDatabaseLoader.LoadIndex(gameDataPath, ConvertModId(modId)));
    private readonly Lazy<GlobalVariables> globalVariables = new(() => LoadGlobalVariables(gameDataPath, modId));
    private readonly Lazy<ScenarioDatabaseIndex> scenarioDatabaseIndex = new(() => ScenarioDatabaseLoader.LoadIndex(gameDataPath, ConvertModId(modId)));

    public static IReadOnlyList<ModInfo> LoadMods(string gameDataPath)
    {
        List<ModInfo> mods = [];

        foreach (Db.ModId modId in ModLoader.LoadModIds(gameDataPath))
        {
            Db.ModManifest manifest = ModLoader.LoadManifest(gameDataPath, modId);

            mods.Add(new ModInfo(new ModId(modId.Value), manifest.Name, manifest.Version));
        }

        return mods;
    }

    public (IReadOnlyList<ScenarioCampaign> Campaigns, IGameTextProvider Texts, IGameDefinitionProvider Definitions, IUnitStatsProvider Stats) LoadCampaigns(Language language)
    {
        // Gallean Upgrade (map editor): the editor's maps join the game's scenarios in the quest list.
        ScenarioDatabaseIndex scenarioIndex = AddCustomMaps(scenarioDatabaseIndex.Value);
        IReadOnlyList<ScenarioCampaign> campaigns = ScenarioLoader.EnumerateCampaigns(
            globalDatabaseIndex.Value,
            scenarioIndex,
            campaignDatabase.Value);
        // Gallean Upgrade (map editor): the catalog texts come from the index with the editor's maps.
        IGameTextProvider texts = CreateCatalogTextProvider(scenarioIndex, language);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDatabase.Value, modId);
        IUnitStatsProvider stats = new UnitStatsProvider(definitions, globalVariables.Value, ScenarioDefinition.Empty);

        return (campaigns, texts, definitions, stats);
    }

    public (ScenarioCampaign Campaign, IGameTextProvider Texts) LoadCampaign(ScenarioLibraryFile file, Language language)
    {
        IReadOnlyList<ScenarioCampaign> campaigns = ScenarioLoader.EnumerateCampaigns(
            globalDatabaseIndex.Value,
            file.ScenarioDatabase,
            file.CampaignDatabase);
        IGameTextProvider texts = CreateCatalogTextProvider(file.ScenarioDatabase, language);
        ScenarioCampaign campaign = campaigns.Single();

        return (campaign, texts);
    }

    public ScenarioLibraryFile OpenScenarioFile(Stream stream)
    {
        ScenarioTextEncoding encoding = ScenarioFileLoader.DetectEncoding(stream);
        (ScenarioDatabase scenarioDatabase, CampaignDatabase fileCampaignDatabase) = CustomScenarioDatabaseLoader.LoadScenario(
            stream,
            encoding,
            campaignDatabase.Value);
        Db.ScenarioInfo info = scenarioDatabase.ScenarioInfos.Single();

        return new ScenarioLibraryFile(info.Name, scenarioDatabase, fileCampaignDatabase);
    }

    public ScenarioLibraryFile OpenCampaignFile(Stream stream)
    {
        ScenarioTextEncoding encoding = CampaignFileLoader.DetectEncoding(stream);
        CampaignFileContent content = CampaignFileLoader.Read(stream, encoding);
        (ScenarioDatabase scenarioDatabase, CampaignDatabase fileCampaignDatabase) = CustomScenarioDatabaseLoader.LoadCampaign(
            content,
            encoding,
            globalDatabaseIndex.Value,
            campaignDatabase.Value);
        CampaignFileHeader header = content.Header;

        return new ScenarioLibraryFile(header.Name, scenarioDatabase, fileCampaignDatabase);
    }

    public (GameSession Session, IGameTextProvider Texts) LoadScenario(
        ScenarioId scenarioId,
        ScenarioLibraryFile? file,
        WorldState? worldState,
        Language language)
    {
        (ScenarioDatabase scenarioDatabase, CampaignDatabase scenarioCampaignDatabase) = LoadDatabases(scenarioId, file);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDatabase.Value, modId);
        GlobalVariables globals = globalVariables.Value;
        Scenario scenario = ScenarioLoader.Load(
            globalDatabase.Value,
            scenarioDatabase,
            scenarioCampaignDatabase,
            scenarioId,
            definitions,
            globals);
        GameSession session = CreateSession(scenario, worldState ?? scenario.State, definitions, globals);
        IGameTextProvider texts = CreateScenarioTextProvider(scenarioDatabase, scenarioId, language);

        return (session, texts);
    }

    public (GameSession Session, IGameTextProvider Texts) CreateScenario(
        ScenarioId scenarioId,
        ScenarioLibraryFile? file,
        ScenarioConfiguration scenarioConfiguration,
        Language language)
    {
        (ScenarioDatabase scenarioDatabase, CampaignDatabase scenarioCampaignDatabase) = LoadDatabases(scenarioId, file);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDatabase.Value, modId);
        GlobalVariables globals = globalVariables.Value;
        Scenario scenario = ScenarioLoader.Create(
            globalDatabase.Value,
            scenarioDatabase,
            scenarioCampaignDatabase,
            scenarioId,
            definitions,
            globals,
            scenarioConfiguration);
        GameSession session = CreateSession(scenario, scenario.State, definitions, globals);
        IGameTextProvider texts = CreateScenarioTextProvider(scenarioDatabase, scenarioId, language);

        return (session, texts);
    }

    public IGameTextProvider LoadTexts(ScenarioId scenarioId, ScenarioLibraryFile? file, Language language)
    {
        (ScenarioDatabase scenarioDatabase, _) = LoadDatabases(scenarioId, file);

        return CreateScenarioTextProvider(scenarioDatabase, scenarioId, language);
    }

    private static GlobalVariables LoadGlobalVariables(string gameDataPath, ModId? modId)
    {
        Db.Globals globals = GlobalsLoader.Load(gameDataPath, ConvertModId(modId));

        return GlobalVariablesLoader.Load(globals);
    }

    private static Db.ModId? ConvertModId(ModId? modId)
    {
        if (modId is not null)
        {
            return new Db.ModId(modId.Value.Value);
        }
        else
        {
            return null;
        }
    }

    private GameSession CreateSession(
        Scenario scenario,
        WorldState state,
        IGameDefinitionProvider definitions,
        GlobalVariables globals)
    {
        UnitStatsProvider unitStats = new(definitions, globals, scenario.Provider.Definition);
        EngineContext engineContext = new(random, definitions, unitStats, scenario.Provider, globals);

        return new GameSession(engineContext, state);
    }

    private (ScenarioDatabase ScenarioDatabase, CampaignDatabase CampaignDatabase) LoadDatabases(
        ScenarioId scenarioId,
        ScenarioLibraryFile? file)
    {
        if (file is not null)
        {
            return (file.ScenarioDatabase, file.CampaignDatabase);
        }
        else if (GetCustomMapsDirectory(scenarioId) is { } customMapsDirectory)
        {
            // Gallean Upgrade (map editor): an editor map, read from the editor's folder.
            ScenarioDatabase scenarioDatabase = ScenarioDatabaseLoader.Load(customMapsDirectory, scenarioId.Value);

            return (scenarioDatabase, campaignDatabase.Value);
        }
        else
        {
            ScenarioDatabase scenarioDatabase = ScenarioDatabaseLoader.Load(gameDataPath, ConvertModId(modId), scenarioId.Value);

            return (scenarioDatabase, campaignDatabase.Value);
        }
    }

    private IGameTextProvider CreateCatalogTextProvider(IScenarioDatabaseIndex scenarioDatabase, Language language)
    {
        LanguageDatabase languageDatabase = LanguageDatabaseLoader.LoadIndex(gameDataPath, ConvertModId(modId), language.Code);

        return GameTextProvider.CreateCatalog(globalDatabaseIndex.Value, scenarioDatabase, languageDatabase);
    }

    private IGameTextProvider CreateScenarioTextProvider(ScenarioDatabase scenarioDatabase, ScenarioId scenarioId, Language language)
    {
        // Gallean Upgrade (map editor): an editor map keeps its translations in the editor's folder.
        LanguageDatabase languageDatabase = GetCustomMapsDirectory(scenarioId) is { } customMapsDirectory
            ? LoadCustomMapLanguageDatabase(customMapsDirectory, scenarioId, language)
            : LanguageDatabaseLoader.Load(gameDataPath, ConvertModId(modId), language.Code, scenarioId.Value);

        return GameTextProvider.CreateScenario(globalDatabase.Value, scenarioDatabase, languageDatabase);
    }
}
