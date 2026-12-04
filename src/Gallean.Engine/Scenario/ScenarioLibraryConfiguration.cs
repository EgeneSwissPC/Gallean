using System.Collections.Immutable;

namespace Gallean.Engine;

public sealed record ScenarioLibraryConfiguration(
    string GlobalDatabasePath,
    string ScenarioDatabasePath,
    string CampaignDatabasePath,
    ImmutableDictionary<Language, ScenarioLibraryLanguageConfiguration> Languages,
    // Gallean Upgrade (map editor): the editor's maps folder (S600-S899, per-map translations), a second scenario
    // source next to the game's; null = none.
    string? CustomMapsDirectory = null);
