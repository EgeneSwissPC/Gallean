using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade, mine upgrades on large maps (docs/large-map-economy.md, phase 2): the mine panel. Opens when the
// player clicks a mine on own land (with no army selected, or on the selected army standing on it). Shows level,
// income, the upgrade in progress or paused, the next level's income, cost and turns, and the Upgrade / Resume button.
// Same frame as the game's prompts (ModalPanel + PriceButton, like the city upgrade confirmation).
internal sealed partial class MineScreenViewModel : AbstractGameScreenViewModel
{
    private readonly WorldPosition position;

    public MineScreenViewModel(GameModel gameModel, GameViewModel gameViewModel, WorldPosition position)
        : base(gameModel, gameViewModel)
    {
        this.position = position;

        RegisterSnapshotGatedCommands(UpgradeCommand);
        RefreshView();
    }

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IconMoniker Icon { get; private set; } = IconMoniker.Gold;

    [ObservableProperty]
    public partial IReadOnlyList<StatRowViewModel> Stats { get; private set; } = [];

    // The upgrade in progress / paused, or "fully upgraded"; empty when there is nothing to say.
    [ObservableProperty]
    public partial IReadOnlyList<TextSpans> StatusLines { get; private set; } = [];

    // "Upgrade to level 3" / "Resume upgrade"; empty when there is no button (top level or upgrade running).
    [ObservableProperty]
    public partial string ActionLabel { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial OfferStatusViewModel? ActionStatus { get; private set; }

    // Why the button is disabled (from the engine's UpgradeError); null when it can be pressed.
    [ObservableProperty]
    public partial string? UnavailableReason { get; private set; }

    public bool HasAction => ActionLabel.Length > 0;

    internal WorldGetResourceNodeInfoCommand.Result? Info { get; private set; }

    protected override bool TryClose()
    {
        CloseSelf();

        return true;
    }

    protected override void OnSnapshotChanged(GameSnapshot current)
    {
        RefreshView();
    }

    partial void OnActionLabelChanged(string value)
    {
        OnPropertyChanged(nameof(HasAction));
    }

    [RelayCommand(CanExecute = nameof(CanUpgrade))]
    private async Task UpgradeAsync()
    {
        WorldResourceNode? node = WorldPlan.For(WorldState).GetResourceNodeAt(position);

        if (node is null)
        {
            return;
        }

        if (await TryDispatchWorldActionAsync(new WorldUpgradeResourceNodeCommand(node.Id)))
        {
            Game.PlaySound(new AssetSoundKey.CityGrow() { ModId = GameModel.ModId });
        }

        RefreshView();
    }

    private bool CanUpgrade()
    {
        return !IsBusy && HasAction && Info is not null && Info.UpgradeError is null;
    }

    private void RefreshView()
    {
        WorldPlan plan = WorldPlan.For(WorldState);
        WorldResourceNode? node = plan.GetResourceNodeAt(position);
        WorldGetResourceNodeInfoCommand.Result? info = node is null ? null : ResolveInfo();

        Info = info;

        if (node is null || info is null)
        {
            CloseSelf();

            return;
        }

        Title = WorldTileInfoViewModel.FormatResourceNodeTitle(node.ResourceType);
        Icon = GetIcon(node.ResourceType);
        Stats = BuildStats(node.ResourceType, info);
        StatusLines = FormatStatus(info);

        WorldResourceSet available = WorldState.Players[ViewPlayerId].Resources;
        UnavailableReason = info.UpgradeError is { } error && error != WorldCommandError.InsufficientResources
            ? WorldCommandErrorFormatter.Format(error)
            : null;

        if (info.Upgrade is { Paused: true } && info.ResumeCost is { } resumeCost)
        {
            ActionLabel = Tr("Resume upgrade");
            ActionStatus = new OfferStatusViewModel(new OfferPriceViewModel(WorldResourceSet.Empty with { Gold = resumeCost }, available), UnavailableReason);
        }
        else if (info.Upgrade is null && info.NextUpgradeCost is { } cost && info.Level < info.MaxLevel)
        {
            ActionLabel = Tr("Upgrade to level {0}", info.Level + 1);
            ActionStatus = new OfferStatusViewModel(new OfferPriceViewModel(WorldResourceSet.Empty with { Gold = cost }, available), UnavailableReason);
        }
        else
        {
            ActionLabel = string.Empty;
            ActionStatus = null;
        }

        UpgradeCommand.NotifyCanExecuteChanged();
    }

    private WorldGetResourceNodeInfoCommand.Result? ResolveInfo()
    {
        ICommandResult<WorldCommandError, WorldEvent, WorldGetResourceNodeInfoCommand.Result> result =
            GameModel.World.DryRunCommand(new WorldGetResourceNodeInfoCommand(ViewPlayerId, position));

        return result.Failed ? null : result.Data;
    }

    private static IReadOnlyList<StatRowViewModel> BuildStats(WorldResourceType type, WorldGetResourceNodeInfoCommand.Result info)
    {
        IconMoniker icon = GetIcon(type);
        List<StatRowViewModel> rows =
        [
            new StatRowViewModel(IconMoniker.Fortification, Tr("Level"), Value(Tr("{0} of {1}", info.Level, info.MaxLevel)), null, null),
            new StatRowViewModel(icon, Tr("Income per turn"), Value($"+{ResourceAmountFormatter.Format(GetAmount(info.Income, type))}"), null, null)
        ];

        if (info.NextLevelIncome is { } next)
        {
            int nextLevel = info.Upgrade?.TargetLevel ?? info.Level + 1;
            rows.Add(new StatRowViewModel(icon, Tr("At level {0}", nextLevel), Value($"+{ResourceAmountFormatter.Format(GetAmount(next, type))}"), null, null));
        }

        if (info.Upgrade is null && info.NextUpgradeTurns is { } turns)
        {
            rows.Add(new StatRowViewModel(IconMoniker.Wait, Tr("Upgrade time"), Value(turns == 1 ? Tr("1 turn") : Tr("{0} turns", turns)), null, null));
        }

        return rows;
    }

    private static IReadOnlyList<TextSpans> FormatStatus(WorldGetResourceNodeInfoCommand.Result info)
    {
        if (info.Upgrade is { Paused: true } paused)
        {
            return [WorldTileInfoViewModel.FormatMineUpgradeLine(paused), TrSpans("The land changed hands. Whoever owns it now can pay the rest to finish the upgrade.")];
        }
        else if (info.Upgrade is { } upgrade)
        {
            return [WorldTileInfoViewModel.FormatMineUpgradeLine(upgrade), TrSpans("The mine brings nothing until the upgrade is done.")];
        }
        else if (info.Level >= info.MaxLevel)
        {
            return [TrSpans("The mine is fully upgraded.")];
        }
        else
        {
            return [TrSpans("While upgrading, the mine brings nothing.")];
        }
    }

    private static StatValueViewModel Value(string text)
    {
        return new StatValueViewModel(TextSpans.FromText(text), 0);
    }

    private static int GetAmount(WorldResourceSet resources, WorldResourceType type)
    {
        return type switch
        {
            WorldResourceType.Gold => resources.Gold,
            WorldResourceType.LifeMana => resources.LifeMana,
            WorldResourceType.DeathMana => resources.DeathMana,
            WorldResourceType.RuneMana => resources.RuneMana,
            WorldResourceType.InfernalMana => resources.InfernalMana,
            WorldResourceType.GroveMana => resources.GroveMana
        };
    }

    private static IconMoniker GetIcon(WorldResourceType type)
    {
        return type switch
        {
            WorldResourceType.Gold => IconMoniker.Gold,
            WorldResourceType.LifeMana => IconMoniker.ManaLife,
            WorldResourceType.DeathMana => IconMoniker.ManaDeath,
            WorldResourceType.RuneMana => IconMoniker.ManaRune,
            WorldResourceType.InfernalMana => IconMoniker.ManaInfernal,
            WorldResourceType.GroveMana => IconMoniker.ManaGrove
        };
    }
}
