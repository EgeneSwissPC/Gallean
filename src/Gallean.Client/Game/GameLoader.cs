using System.Collections.Immutable;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Entities;
using Gallean.Entities.GameData;

namespace Gallean.Client;

// customMapsDirectory holds the map editor's maps; null disables custom maps (tests).
internal sealed class GameLoader(IRandomProvider random, string? customMapsDirectory = null)
{
    public const string TutorialScenarioId = "S253SC0000";

    private readonly ScenarioLibrary library = new(random, CreateLibraryConfiguration());

    // Gallean Upgrade: our own tools (map editor maps, AI tournament, battle bench) read the game data directly.
    private delegate Scenario ScenarioLoadFunc(
        ScenarioDatabase scenarioDatabase,
        IGameDefinitionProvider definitions,
        GlobalVariables globals);

    private readonly Lazy<CampaignDatabase> campaignDatabase = new(() => CampaignDatabaseLoader.Load(RiseOfTheElves.CampaignDatabasePath));
    private readonly Lazy<GlobalDatabase> globalDatabase = new(() => GlobalDatabaseLoader.Load(RiseOfTheElves.GlobalDatabasePath));
    private readonly Lazy<GlobalDatabaseIndex> globalDatabaseIndex = new(() => GlobalDatabaseLoader.LoadIndex(RiseOfTheElves.GlobalDatabasePath));
    private readonly Lazy<ScenarioDatabaseIndex> scenarioDatabaseIndex = new(() => ScenarioDatabaseLoader.LoadIndex(RiseOfTheElves.ScenarioDatabasePath));

    public (IReadOnlyList<GameCampaign> Campaigns, IGameTextProvider Texts, IGameDefinitionProvider Definitions) LoadCampaigns(Language language)
    {
        (IReadOnlyList<ScenarioCampaign> campaigns, IGameTextProvider texts, IGameDefinitionProvider definitions) = CreateMapStore() is { } mapStore
            ? LoadCampaignsWithCustomMaps(mapStore, language)
            : library.LoadCampaigns(language);

        List<GameCampaign> result = [];

        foreach (ScenarioCampaign campaign in campaigns)
        {
            List<GameScenario> scenarios = [];

            foreach (ScenarioMetadata scenario in campaign.Scenarios)
            {
                scenarios.Add(CreateScenario(customScenarioId: null, campaign, scenario, texts));
            }

            result.Add(new GameCampaign(
                CustomScenarioId: null,
                campaign.Id.Value,
                texts.GetGlobalText(campaign.NameTextId).Text,
                campaign.PlayRace,
                campaign.IsSkirmish,
                scenarios));
        }

        return (result, texts, definitions);
    }

    public GameScenario LoadCustomScenario(CustomScenarioFile customScenario, Language language)
    {
        using MemoryStream stream = new(customScenario.Data, writable: false);

        ScenarioLibraryFile file = library.OpenScenarioFile(stream);
        (ScenarioCampaign campaign, IGameTextProvider texts) = library.LoadCampaign(file, language);
        ScenarioMetadata scenario = campaign.Scenarios.Single();

        return CreateScenario(customScenario.Id, campaign, scenario, texts);
    }

    public GameCampaign LoadCustomCampaign(CustomScenarioFile customScenario, Language language)
    {
        using MemoryStream stream = new(customScenario.Data, writable: false);

        ScenarioLibraryFile file = library.OpenCampaignFile(stream);
        (ScenarioCampaign campaign, IGameTextProvider texts) = library.LoadCampaign(file, language);

        List<GameScenario> scenarios = [];

        foreach (ScenarioMetadata scenario in campaign.Scenarios)
        {
            scenarios.Add(CreateScenario(customScenario.Id, campaign, scenario, texts));
        }

        return new GameCampaign(customScenario.Id, campaign.Id.Value, file.Name, campaign.PlayRace, campaign.IsSkirmish, scenarios);
    }

    private static ScenarioLibraryConfiguration CreateLibraryConfiguration()
    {
        Dictionary<Language, ScenarioLibraryLanguageConfiguration> languages = [];

        foreach (Language language in Enum.GetValues<Language>())
        {
            languages.Add(language, new ScenarioLibraryLanguageConfiguration(
                RiseOfTheElves.GetLanguageGlobalDatabasePath(language.Code),
                RiseOfTheElves.GetLanguageScenarioDatabasePath(language.Code)));
        }

        return new ScenarioLibraryConfiguration(
            RiseOfTheElves.GlobalDatabasePath,
            RiseOfTheElves.ScenarioDatabasePath,
            RiseOfTheElves.CampaignDatabasePath,
            languages.ToImmutableDictionary());
    }

    private static GameScenario CreateScenario(
        CustomScenarioId? customScenarioId,
        ScenarioCampaign campaign,
        ScenarioMetadata scenario,
        IGameTextProvider texts)
    {
        return new GameScenario(
            customScenarioId,
            scenario.Id.Value,
            texts.GetScenarioText(scenario.InfoTexts.Name),
            GetOptionalText(texts, scenario.InfoTexts.Description),
            texts.GetScenarioText(scenario.InfoTexts.Objective),
            scenario.SuggestedLevel,
            scenario.MapSize,
            scenario.CityCount,
            GetOptionalText(texts, scenario.InfoTexts.Creator),
            campaign.IsSkirmish,
            campaign.CanImportLeader,
            scenario.PlayableRaces);
    }

    private static string? GetOptionalText(IGameTextProvider texts, ScenarioTextId? id)
    {
        if (id is not null)
        {
            return texts.GetScenarioText(id.Value);
        }
        else
        {
            return null;
        }
    }

    // Gallean Upgrade (AI designer, Test panel): maps with at least two playable races, skirmishes and custom maps.
    public IReadOnlyList<(string Id, string Name, int Size)> ListAiTestMaps(Language language)
    {
        (IReadOnlyList<GameCampaign> campaigns, _, _) = LoadCampaigns(language);

        return [.. campaigns
            .Where(campaign => campaign.IsSkirmish)
            .SelectMany(campaign => campaign.Scenarios)
            .Where(scenario => scenario.PlayableRaces.Count >= 2)
            .GroupBy(scenario => scenario.Id)
            .Select(group => group.First())
            .Select(scenario => (scenario.Id, scenario.Name, scenario.MapSize))];
    }

    public AiTournamentRunner CreateAiTournament(string scenarioId, int maxTurns)
    {
        ScenarioDatabase scenarioDatabase = ScenarioDatabaseLoader.Load(GetScenarioDirectory(scenarioId), scenarioId);

        return new AiTournamentRunner(globalDatabase.Value, campaignDatabase.Value, scenarioDatabase, scenarioId, maxTurns);
    }

    // Gallean Upgrade (battle sandbox): the headless battle bench on its generated host map with every race.
    public AiBattleBench CreateBattleBench()
    {
        return AiBattleBench.CreateWithGeneratedHost(globalDatabase.Value, campaignDatabase.Value);
    }

    public CustomMapStore? CreateMapStore()
    {
        return customMapsDirectory is null ? null : new CustomMapStore(customMapsDirectory, globalDatabase.Value, campaignDatabase.Value);
    }

    public IGameTextProvider CreateTexts(ScenarioDatabase scenarioDatabase, string scenarioId, Language language)
    {
        return CreateTextProvider(scenarioDatabase, scenarioId, language);
    }

    public IGameTextProvider LoadGlobalTexts(Language language)
    {
        LanguageDatabase languageDatabase = LanguageDatabaseLoader.LoadIndex(
            RiseOfTheElves.GetLanguageGlobalDatabasePath(language.Code),
            RiseOfTheElves.GetLanguageScenarioDatabasePath(language.Code));

        return new GameTextProvider(globalDatabaseIndex.Value, scenarioDatabaseIndex.Value, [], languageDatabase);
    }

    public IGameDefinitionProvider CreateDefinitions()
    {
        return new GameDefinitionProvider(globalDatabase.Value);
    }

    // Custom maps (S600-S899) are read from the map editor's folder, everything else from the game data.
    private string GetScenarioDirectory(string scenarioId)
    {
        if (customMapsDirectory is not null &&
            CustomMapStore.IsCustomMapId(scenarioId) &&
            Directory.Exists(Path.Combine(customMapsDirectory, scenarioId)))
        {
            return customMapsDirectory;
        }

        return RiseOfTheElves.ScenarioDatabasePath;
    }

    private bool IsEditorMap(string scenarioId)
    {
        return GetScenarioDirectory(scenarioId) != RiseOfTheElves.ScenarioDatabasePath;
    }

    private (IReadOnlyList<ScenarioCampaign> Campaigns, IGameTextProvider Texts, IGameDefinitionProvider Definitions) LoadCampaignsWithCustomMaps(
        CustomMapStore mapStore,
        Language language)
    {
        ScenarioDatabaseIndex scenarioIndex = mapStore.MergeInto(scenarioDatabaseIndex.Value);
        IReadOnlyList<ScenarioCampaign> campaigns = ScenarioLoader.EnumerateCampaigns(
            globalDatabaseIndex.Value,
            scenarioIndex,
            campaignDatabase.Value);
        LanguageDatabase languageDatabase = LanguageDatabaseLoader.LoadIndex(
            RiseOfTheElves.GetLanguageGlobalDatabasePath(language.Code),
            RiseOfTheElves.GetLanguageScenarioDatabasePath(language.Code));
        IGameTextProvider texts = new GameTextProvider(globalDatabaseIndex.Value, scenarioIndex, [], languageDatabase);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDatabase.Value);

        return (campaigns, texts, definitions);
    }

    private (GameSession Session, IGameTextProvider Texts) LoadInternal(
        string scenarioId,
        ScenarioLoadFunc loadFunc,
        WorldState? worldState,
        Language language)
    {
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDatabase.Value);
        ScenarioDatabase scenarioDatabase = ScenarioDatabaseLoader.Load(GetScenarioDirectory(scenarioId), scenarioId);
        IGameTextProvider texts = CreateTextProvider(scenarioDatabase, scenarioId, language);
        GlobalVariables globals = new();
        Scenario scenario = loadFunc(scenarioDatabase, definitions, globals);
        UnitStatsProvider unitStats = new(definitions, globals, scenario.Provider.Definition);
        EngineContext engineContext = new(random, definitions, unitStats, scenario.Provider, globals);
        GameSession session = new(engineContext, worldState ?? scenario.State);

        return (session, texts);
    }

    private IGameTextProvider CreateTextProvider(ScenarioDatabase scenarioDatabase, string scenarioId, Language language)
    {
        // Custom maps keep their translations (map editor events) under <maps>/Languages/<code>/<map id>.
        string languageScenarios = IsEditorMap(scenarioId) && customMapsDirectory is not null
            ? CustomMapWriter.GetLanguageDirectory(customMapsDirectory, language.Code)
            : RiseOfTheElves.GetLanguageScenarioDatabasePath(language.Code);
        LanguageDatabase languageDatabase = LanguageDatabaseLoader.Load(
            RiseOfTheElves.GetLanguageGlobalDatabasePath(language.Code),
            languageScenarios,
            scenarioId);

        return new GameTextProvider(globalDatabase.Value, scenarioDatabase, scenarioDatabase.TextScenarios, languageDatabase);
    }

    public (GameSession Session, IGameTextProvider Texts) LoadScenario(
        string scenarioId,
        CustomScenarioFile? customScenario,
        WorldState? worldState,
        Language language)
    {
        // Gallean Upgrade (map editor): custom maps (S600-S899) come from the map editor's folder, a second source next
        // to the scenario library; they load exactly as before the library existed.
        if (customScenario is null && IsEditorMap(scenarioId))
        {
            return LoadInternal(
                scenarioId,
                (scenarioDatabase, definitions, globals) => ScenarioLoader.Load(
                    globalDatabase.Value,
                    scenarioDatabase,
                    campaignDatabase.Value,
                    new ScenarioId(scenarioId),
                    definitions,
                    globals),
                worldState,
                language);
        }

        ScenarioLibraryFile? file = OpenFile(customScenario);

        return library.LoadScenario(new ScenarioId(scenarioId), file, worldState, language);
    }

    public (GameSession Session, IGameTextProvider Texts) CreateScenario(
        string scenarioId,
        CustomScenarioFile? customScenario,
        ScenarioConfiguration configuration,
        Language language)
    {
        if (customScenario is null && IsEditorMap(scenarioId))
        {
            return LoadInternal(
                scenarioId,
                (scenarioDatabase, definitions, globals) => ScenarioLoader.Create(
                    globalDatabase.Value,
                    scenarioDatabase,
                    campaignDatabase.Value,
                    new ScenarioId(scenarioId),
                    definitions,
                    globals,
                    configuration),
                worldState: null,
                language);
        }

        ScenarioLibraryFile? file = OpenFile(customScenario);

        return library.CreateScenario(new ScenarioId(scenarioId), file, configuration, language);
    }

    public IGameTextProvider LoadTexts(string scenarioId, CustomScenarioFile? customScenario, Language language)
    {
        ScenarioLibraryFile? file = OpenFile(customScenario);

        return library.LoadTexts(new ScenarioId(scenarioId), file, language);
    }

    private ScenarioLibraryFile? OpenFile(CustomScenarioFile? customScenario)
    {
        if (customScenario is not null)
        {
            using MemoryStream stream = new(customScenario.Data, writable: false);

            return customScenario.Type switch
            {
                CustomScenarioType.Scenario => library.OpenScenarioFile(stream),
                CustomScenarioType.Campaign => library.OpenCampaignFile(stream)
            };
        }
        else
        {
            return null;
        }
    }
}
