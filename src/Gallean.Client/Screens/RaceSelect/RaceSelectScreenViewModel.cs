using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Common;
using Gallean.Engine;

namespace Gallean.Client;

internal sealed partial class RaceSelectScreenViewModel : AbstractScreenViewModel
{
    private readonly GameViewModel gameViewModel;
    private readonly IAssetPreloader assetPreloader;
    private readonly IGameTextProvider texts;
    private readonly IGameDefinitionProvider definitions;
    private readonly IUnitStatsProvider stats;
    private readonly GameScenario scenario;
    private readonly CleanupList assetLeases = new();

    // Gallean Upgrade: own AIs for computer-played races (docs/ai-switching.md).
    private ImmutableDictionary<WorldRace, WorldAiOverride> aiOverrides = ImmutableDictionary<WorldRace, WorldAiOverride>.Empty;

    public RaceSelectScreenViewModel(
        GameViewModel gameViewModel,
        IAssetPreloader assetPreloader,
        IGameTextProvider texts,
        IGameDefinitionProvider definitions,
        IUnitStatsProvider stats,
        GameScenario scenario)
    {
        this.gameViewModel = gameViewModel;
        this.assetPreloader = assetPreloader;
        this.texts = texts;
        this.definitions = definitions;
        this.stats = stats;
        this.scenario = scenario;

        List<RaceSelectItemViewModel> races = [];

        foreach (ScenarioRace race in scenario.PlayableRaces)
        {
            GlobalText name = texts.GetGlobalText(race.NameTextId);
            PlayerType playerType = races.Count > 0 ? PlayerType.Computer : PlayerType.Human;

            races.Add(new RaceSelectItemViewModel(this, race, name.Text, playerType));
        }

        Races = races;
        SelectedRace = Races.Count > 0 ? Races[0] : null;
    }

    [ObservableProperty]
    public partial RaceSelectItemViewModel? SelectedRace { get; set; }

    [ObservableProperty]
    public partial MenuBackgroundViewModel? Background { get; private set; }

    public IReadOnlyList<RaceSelectItemViewModel> Races { get; }

    public void OnPlayerTypeChanged()
    {
        NextCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void OpenAiPlayers()
    {
        List<AiPlayerRowViewModel> rows = [];

        foreach (RaceSelectItemViewModel race in Races)
        {
            if (!race.IsHuman)
            {
                WorldAiOverride? current = aiOverrides.GetValueOrDefault(race.Race);
                rows.Add(new AiPlayerRowViewModel(race.Race, race.Name, current?.WorldAi, current?.BattleAi));
            }
        }

        // One row for all neutral players: the choice applies to every neutral player of the map.
        WorldAiOverride? neutral = aiOverrides.GetValueOrDefault(WorldRace.Neutral);
        rows.Add(new AiPlayerRowViewModel(WorldRace.Neutral, Tr("Neutrals"), neutral?.WorldAi, neutral?.BattleAi));

        gameViewModel.OpenScreen(new AiPlayersScreenViewModel(rows, ApplyAiPlayersAsync));
    }

    private Task ApplyAiPlayersAsync(IReadOnlyList<AiPlayerRowViewModel> rows)
    {
        foreach (AiPlayerRowViewModel row in rows)
        {
            WorldRace race = (WorldRace)row.Key;
            WorldAiOverride? value = row.ToOverride();

            aiOverrides = value is null ? aiOverrides.Remove(race) : aiOverrides.SetItem(race, value);
        }

        return Task.CompletedTask;
    }

    public override void Dispose()
    {
        assetLeases.Dispose();
    }

    protected override void OnOpened()
    {
        PreloadBackgroundsAsync().FileAndForget();
    }

    private async Task PreloadBackgroundsAsync()
    {
        List<AssetPreloadItem> items = [];

        foreach (RaceSelectItemViewModel race in Races)
        {
            MenuBackgroundViewModel? viewModel = MenuBackgroundViewModel.TryCreateRaceSelection(race.Race, definitions.ModId);

            if (viewModel is not null)
            {
                items.AddRange(viewModel.GetPreloadItems());
            }
        }

        assetLeases.Add(await assetPreloader.PreloadAsync(items));
    }

    partial void OnSelectedRaceChanged(RaceSelectItemViewModel? value)
    {
        if (value is null)
        {
            Background = null;
        }
        else
        {
            MenuBackgroundViewModel? viewModel = MenuBackgroundViewModel.TryCreateRaceSelection(value.Race, definitions.ModId);

            if (Background?.SpriteKey != viewModel?.SpriteKey)
            {
                Background = viewModel;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void Next()
    {
        ImmutableArray<ScenarioRace>.Builder humanRaces = ImmutableArray.CreateBuilder<ScenarioRace>();

        foreach (RaceSelectItemViewModel race in Races)
        {
            if (race.IsHuman)
            {
                humanRaces.Add(race.ScenarioRace);
            }
        }

        // Races switched back to human after getting an own AI drop it.
        ImmutableDictionary<WorldRace, WorldAiOverride> overrides = aiOverrides.RemoveRange(
            Races.Where(race => race.IsHuman).Select(race => race.Race));

        ScenarioConfigurationScreenViewModel configurationScreen = new(gameViewModel, texts, definitions, stats, scenario, humanRaces.ToImmutable(), overrides);
        gameViewModel.OpenScreen(configurationScreen);
    }

    private bool CanNext()
    {
        foreach (RaceSelectItemViewModel race in Races)
        {
            if (race.IsHuman)
            {
                return true;
            }
        }

        return false;
    }

    protected override bool TryClose()
    {
        CloseSelf();

        return true;
    }
}
