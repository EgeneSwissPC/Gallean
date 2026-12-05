using CommunityToolkit.Mvvm.ComponentModel;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade, shop restock on large maps (docs/large-map-shop-restock.md, phase 2): the map rules
// SHOP_RESTOCK_INTERVAL (a slider, rounds between new items) and SHOP_RESTOCK_WEIGHTS (five boxes, Common..Legendary,
// each with its resulting chance). The boxes show the defaults 50/25/15/7/3 while the map has no table; changing one
// box saves the whole table. Dragging the slider or typing into the same box keeps one undo step.
internal sealed partial class MapEditorScreenViewModel
{
    [ObservableProperty]
    public partial int ShopRestockInterval { get; set; } = 1;

    [ObservableProperty]
    public partial string ShopRestockIntervalText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<MapEditorShopWeightFieldViewModel> ShopWeightFields { get; private set; } = [];

    public int MaxShopRestockInterval => CustomMap.MaxShopRestockInterval;

    private int shopIntervalUndoCount = -1;
    private int shopWeightEditTier = -1;
    private int shopWeightUndoCount = -1;

    private void ShowShopRestock()
    {
        ShopRestockInterval = map.ShopRestockInterval;
        ShopRestockIntervalText = FormatShopInterval(map.ShopRestockInterval);
        IReadOnlyList<int> weights = GetShopWeights();
        string[] names = [Tr("Common"), Tr("Uncommon"), Tr("Rare"), Tr("Epic"), Tr("Legendary")];
        ShopWeightFields = [.. names.Select((name, tier) => new MapEditorShopWeightFieldViewModel(name, weights[tier], amount => SetShopWeight(tier, amount)))];
        UpdateShopChances(weights);
    }

    private static string FormatShopInterval(int rounds)
    {
        return rounds == 1 ? Tr("A new item every turn") : Tr("A new item every {0} turns", rounds);
    }

    private IReadOnlyList<int> GetShopWeights()
    {
        return map.ShopRestockWeights.IsDefaultOrEmpty ? CustomMap.DefaultShopRestockWeights : map.ShopRestockWeights;
    }

    private void UpdateShopChances(IReadOnlyList<int> weights)
    {
        int total = weights.Sum();

        for (int tier = 0; tier < ShopWeightFields.Count; tier++)
        {
            ShopWeightFields[tier].ChanceText = total == 0 ? "0%" : Math.Round(weights[tier] * 100.0 / total).ToString(System.Globalization.CultureInfo.CurrentCulture) + "%";
        }
    }

    partial void OnShopRestockIntervalChanged(int value)
    {
        ShopRestockIntervalText = FormatShopInterval(Math.Clamp(value, 1, CustomMap.MaxShopRestockInterval));

        if (showingSpellMarkup)
        {
            return;
        }

        CustomMap before = map.Clone();

        if (!map.SetShopRestockInterval(value))
        {
            return;
        }

        if (shopIntervalUndoCount != undoSteps.Count)
        {
            undoSteps.Push(before);
            TrimUndo();
        }

        shopIntervalUndoCount = undoSteps.Count;
        CanUndo = true;
        IsDirty = true;
    }

    private void SetShopWeight(int tier, int amount)
    {
        if (showingSpellMarkup)
        {
            return;
        }

        System.Collections.Immutable.ImmutableArray<int> table = [.. GetShopWeights()];
        table = table.SetItem(tier, amount);
        CustomMap before = map.Clone();

        if (!map.SetShopRestockWeights(table))
        {
            return;
        }

        if (shopWeightEditTier != tier || shopWeightUndoCount != undoSteps.Count)
        {
            undoSteps.Push(before);
            TrimUndo();
        }

        shopWeightEditTier = tier;
        shopWeightUndoCount = undoSteps.Count;
        CanUndo = true;
        IsDirty = true;
        UpdateShopChances(GetShopWeights());
    }
}

// One rarity weight box: the tier name, the weight and the chance of the tier in percent.
internal sealed partial class MapEditorShopWeightFieldViewModel : ObservableObject
{
    private readonly Action<int> commit;

    public MapEditorShopWeightFieldViewModel(string label, int value, Action<int> commit)
    {
        Label = label;
        Text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        this.commit = commit;
    }

    public string Label { get; }

    [ObservableProperty]
    public partial string ChanceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Text { get; set; }

    partial void OnTextChanged(string value)
    {
        if (commit is null)
        {
            return;
        }

        string trimmed = value.Trim();

        if (trimmed.Length == 0)
        {
            commit(0);
        }
        else if (int.TryParse(trimmed, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int amount))
        {
            commit(amount);
        }
    }
}
