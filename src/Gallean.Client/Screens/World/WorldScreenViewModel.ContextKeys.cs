using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (v0.21.0 merge, decision Q3): our world keys X / L / R and upstream's army action buttons share
// letters. A key runs the first command of its chain in WorldVisual.GetHotkeyCommands that can run, so:
// - X = cancel the selected army's order (or exploring) when it has one, else upstream's Exchange;
// - L = upstream's Learn ability while its button is lit, else auto explore;
// - R = upstream's Plant rod while it is possible on this tile (its button lit), else auto rod; Shift+R = Destroy rod;
// - I stays Cities; upstream's Scrolls and staffs moves to Shift+I.
// The Alt hints follow: a button only shows a letter while that letter does what the button does.
internal sealed partial class WorldScreenViewModel
{
    // The Alt hint of our Explore button: L belongs to Learn ability while its button is shown.
    public string ExploreHotkey => HasStackAction<WorldStackAction.LearnAbility>() ? string.Empty : Tr("L");

    // The Alt hint of our Auto rod button: R belongs to Plant rod while it is lit.
    public string AutoRodHotkey => HasStackAction<WorldStackAction.CreateRod>() ? string.Empty : Tr("R");

    [RelayCommand(CanExecute = nameof(CanExchangeByKey))]
    private Task ExchangeByKeyAsync()
    {
        return ActivateStackActionByKeyAsync<WorldStackAction.Exchange>();
    }

    private bool CanExchangeByKey()
    {
        return CanActivateStackActionByKey<WorldStackAction.Exchange>();
    }

    [RelayCommand(CanExecute = nameof(CanLearnAbilityByKey))]
    private Task LearnAbilityByKeyAsync()
    {
        return ActivateStackActionByKeyAsync<WorldStackAction.LearnAbility>();
    }

    private bool CanLearnAbilityByKey()
    {
        return CanActivateStackActionByKey<WorldStackAction.LearnAbility>();
    }

    [RelayCommand(CanExecute = nameof(CanSpellItemsByKey))]
    private Task SpellItemsByKeyAsync()
    {
        return ActivateStackActionByKeyAsync<WorldStackAction.SpellItems>();
    }

    private bool CanSpellItemsByKey()
    {
        return CanActivateStackActionByKey<WorldStackAction.SpellItems>();
    }

    [RelayCommand(CanExecute = nameof(CanCreateRodByKey))]
    private Task CreateRodByKeyAsync()
    {
        return ActivateStackActionByKeyAsync<WorldStackAction.CreateRod>();
    }

    private bool CanCreateRodByKey()
    {
        return CanActivateStackActionByKey<WorldStackAction.CreateRod>();
    }

    [RelayCommand(CanExecute = nameof(CanDestroyRodByKey))]
    private Task DestroyRodByKeyAsync()
    {
        return ActivateStackActionByKeyAsync<WorldStackAction.DestroyRod>();
    }

    private bool CanDestroyRodByKey()
    {
        return CanActivateStackActionByKey<WorldStackAction.DestroyRod>();
    }

    // Whether the selected army's action button of that kind is shown and lit (available).
    private bool HasStackAction<T>() where T : WorldStackAction
    {
        return FindStackAction<T>() is not null;
    }

    private WorldStackAction? FindStackAction<T>() where T : WorldStackAction
    {
        return StackActions?.Items.FirstOrDefault(item => item.Action is T && item.IsAvailable)?.Action;
    }

    private bool CanActivateStackActionByKey<T>() where T : WorldStackAction
    {
        return FindStackAction<T>() is { } action && ActivateStackActionCommand.CanExecute(action);
    }

    private Task ActivateStackActionByKeyAsync<T>() where T : WorldStackAction
    {
        return FindStackAction<T>() is { } action ? ActivateStackActionCommand.ExecuteAsync(action) : Task.CompletedTask;
    }

    partial void OnStackActionsChanged(WorldStackActionsViewModel? value)
    {
        OnPropertyChanged(nameof(ExploreHotkey));
        OnPropertyChanged(nameof(AutoRodHotkey));
    }
}
