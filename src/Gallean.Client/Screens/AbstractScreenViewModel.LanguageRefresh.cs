namespace Gallean.Client;

// Gallean Upgrade (live language refresh): after a language switch in the settings, GameViewModel refreshes every
// open screen. {local:Text} texts follow TextKey on their own and GameView re-reads bindings with a converter or a
// path, but Avalonia 12 compiles a plain {Binding Property} into a typed binding whose UpdateTarget does nothing:
// texts computed with Tr() in a view-model property (tooltips, titles) only refresh when the view model raises
// PropertyChanged. An empty property name refreshes all of the screen's bindings at once.
internal abstract partial class AbstractScreenViewModel
{
    public void RefreshTexts()
    {
        OnLanguageChanged();
        OnPropertyChanged(string.Empty);
    }

    // Rebuilds texts a screen stores (labels of picker items built once); computed properties need nothing.
    protected virtual void OnLanguageChanged()
    {
    }
}
