using CommunityToolkit.Mvvm.ComponentModel;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade, mage tower restock on large maps (docs/large-map-tower-restock.md, phase 2): the map rules
// TOWER_RESTOCK_INTERVAL (a slider below the merchant one, rounds between new spells) and TOWER_RESTOCK_WEIGHTS (five
// boxes, spell levels 1-5, each with its resulting chance). The boxes show the defaults 35/25/20/12/8 while the map has
// no table; changing one box saves the whole table. Dragging the slider or typing into the same box keeps one undo step.
internal sealed partial class MapEditorScreenViewModel
{
    [ObservableProperty]
    public partial int TowerRestockInterval { get; set; } = 1;

    [ObservableProperty]
    public partial string TowerRestockIntervalText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<MapEditorShopWeightFieldViewModel> TowerWeightFields { get; private set; } = [];

    public int MaxTowerRestockInterval => CustomMap.MaxTowerRestockInterval;

    private int towerIntervalUndoCount = -1;
    private int towerWeightEditLevel = -1;
    private int towerWeightUndoCount = -1;

    private void ShowTowerRestock()
    {
        TowerRestockInterval = map.TowerRestockInterval;
        TowerRestockIntervalText = FormatTowerInterval(map.TowerRestockInterval);
        IReadOnlyList<int> weights = GetTowerWeights();
        TowerWeightFields = [.. weights.Select((weight, level) => new MapEditorShopWeightFieldViewModel(Tr("Level {0}", level + 1), weight, amount => SetTowerWeight(level, amount)))];
        UpdateTowerChances(weights);
    }

    private static string FormatTowerInterval(int rounds)
    {
        return rounds == 1 ? Tr("A new spell every turn") : Tr("A new spell every {0} turns", rounds);
    }

    private IReadOnlyList<int> GetTowerWeights()
    {
        return map.TowerRestockWeights.IsDefaultOrEmpty ? CustomMap.DefaultTowerRestockWeights : map.TowerRestockWeights;
    }

    private void UpdateTowerChances(IReadOnlyList<int> weights)
    {
        int total = weights.Sum();

        for (int level = 0; level < TowerWeightFields.Count; level++)
        {
            TowerWeightFields[level].ChanceText = total == 0 ? "0%" : Math.Round(weights[level] * 100.0 / total).ToString(System.Globalization.CultureInfo.CurrentCulture) + "%";
        }
    }

    partial void OnTowerRestockIntervalChanged(int value)
    {
        TowerRestockIntervalText = FormatTowerInterval(Math.Clamp(value, 1, CustomMap.MaxTowerRestockInterval));

        if (showingSpellMarkup)
        {
            return;
        }

        CustomMap before = map.Clone();

        if (!map.SetTowerRestockInterval(value))
        {
            return;
        }

        if (towerIntervalUndoCount != undoSteps.Count)
        {
            undoSteps.Push(before);
            TrimUndo();
        }

        towerIntervalUndoCount = undoSteps.Count;
        CanUndo = true;
        IsDirty = true;
    }

    private void SetTowerWeight(int level, int amount)
    {
        if (showingSpellMarkup)
        {
            return;
        }

        System.Collections.Immutable.ImmutableArray<int> table = [.. GetTowerWeights()];
        table = table.SetItem(level, amount);
        CustomMap before = map.Clone();

        if (!map.SetTowerRestockWeights(table))
        {
            return;
        }

        if (towerWeightEditLevel != level || towerWeightUndoCount != undoSteps.Count)
        {
            undoSteps.Push(before);
            TrimUndo();
        }

        towerWeightEditLevel = level;
        towerWeightUndoCount = undoSteps.Count;
        CanUndo = true;
        IsDirty = true;
        UpdateTowerChances(GetTowerWeights());
    }
}
