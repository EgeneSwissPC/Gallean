using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

// Sets up one site: name, greeting, look and what it sells (items with stock at a merchant, spells at a mage tower,
// units with their level at a mercenary camp; a trainer sells experience and has nothing to set up).
internal sealed partial class MapEditorSiteScreenViewModel : AbstractScreenViewModel
{
    public const int MaxNameLength = 40;
    public const int MaxGreetingLength = 200;
    public const int MaxStock = 99;
    public const int MaxUnitLevel = CustomMapUnit.MaxLevel;

    private readonly GameModel editorGame;
    private readonly MapEditorLibrary library;
    private readonly Func<int, string, string, CustomMapMerchantItem[], WorldSpellDefinitionId[], CustomMapMercenary[], WorldRace[], string?> onConfirm;
    private readonly Action onDelete;

    public MapEditorSiteScreenViewModel(
        GameViewModel game,
        GameModel editorGame,
        MapEditorLibrary library,
        CustomMapSite site,
        Func<int, string, string, CustomMapMerchantItem[], WorldSpellDefinitionId[], CustomMapMercenary[], WorldRace[], string?> onConfirm,
        Action onDelete)
    {
        Game = game;
        this.editorGame = editorGame;
        this.library = library;
        this.onConfirm = onConfirm;
        this.onDelete = onDelete;
        Type = site.Type;
        Title = Tr("{0} at {1}, {2}", MapEditorLabels.SiteType(site.Type), site.TopLeft.X, site.TopLeft.Y);
        Looks = MapEditorLabels.Looks(CustomMapSite.GetVariantCount(site.Type));
        Name = site.Name;
        Greeting = site.Greeting;
        SelectedLook = Looks.FirstOrDefault(option => option.Value == site.Variant) ?? Looks[0];

        foreach (CustomMapMerchantItem item in site.Items)
        {
            AddItemRow(item.Item, item.Count);
        }

        foreach (WorldSpellDefinitionId spell in site.Spells)
        {
            AddSpellRow(spell);
        }

        foreach (CustomMapMercenary unit in site.Units)
        {
            AddUnitRow(unit.Unit, unit.Level);
        }

        // Tower type (docs/large-map-tower-restock.md, phase 2): the races whose spells the tower gains on large maps;
        // none ticked = all five.
        if (Type == CustomMapSiteType.MageTower)
        {
            TowerRaces = [.. TowerRaceOrder.Select(race => new MapEditorTowerRaceViewModel(MapEditorLabels.Race(race), race, site.TowerRaces.Contains(race), UpdateTowerHint))];
        }

        UpdateTowerHint();
        UpdateCount();
    }

    // The game's race order (race select screen): Empire, Clans, Legions, Undead, Elves.
    public static readonly WorldRace[] TowerRaceOrder = [WorldRace.Human, WorldRace.Dwarf, WorldRace.Heretic, WorldRace.Undead, WorldRace.Elf];

    public GameViewModel Game { get; }
    public IReadOnlyList<MapEditorTowerRaceViewModel> TowerRaces { get; } = [];
    public bool IsMageTower => Type == CustomMapSiteType.MageTower;
    public double GoodsListHeight => IsMageTower ? 196 : 330;
    public CustomMapSiteType Type { get; }
    public string Title { get; }
    public IReadOnlyList<MapEditorOption<int>> Looks { get; }
    public ObservableCollection<MapEditorStockRowViewModel> Goods { get; } = [];
    public int NameLength => MaxNameLength;
    public int GreetingLength => MaxGreetingLength;
    public bool HasGoods => Type != CustomMapSiteType.Trainer;
    public bool IsTrainer => Type == CustomMapSiteType.Trainer;
    public AssetAnimationKey PreviewKey => new AssetAnimationKey.Site(ToAssetType(Type), SelectedLook.Value) { ModId = null };

    public string GoodsTitle => Type switch
    {
        CustomMapSiteType.Merchant => Tr("Items for sale"),
        CustomMapSiteType.MageTower => Tr("Spells for sale"),
        _ => Tr("Units for hire")
    };

    public string AddLabel => Type switch
    {
        CustomMapSiteType.Merchant => Tr("Add item"),
        CustomMapSiteType.MageTower => Tr("Add spell"),
        _ => Tr("Add unit")
    };

    public override bool BlurBackdrop => true;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Greeting { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewKey))]
    public partial MapEditorOption<int> SelectedLook { get; set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string TowerHint { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial bool CanAdd { get; private set; }

    protected override bool TryClose()
    {
        CloseSelf();

        return true;
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        switch (Type)
        {
            case CustomMapSiteType.Merchant:
                Game.OpenScreen(new MapEditorListPickerViewModel(Game, Tr("Choose item"), library.CreateItemOptions(editorGame), value =>
                {
                    ItemDefinitionId item = (ItemDefinitionId)value;

                    if (Goods.FirstOrDefault(row => row.Value.Equals(item)) is { } existing)
                    {
                        existing.Amount = Math.Min(MaxStock, (existing.Amount ?? 0) + 1);
                    }
                    else
                    {
                        AddItemRow(item, 1);
                    }

                    UpdateCount();
                }));
                break;

            case CustomMapSiteType.MageTower:
                Game.OpenScreen(new MapEditorListPickerViewModel(Game, Tr("Choose spell"), library.CreateSpellOptions(editorGame), value =>
                {
                    WorldSpellDefinitionId spell = (WorldSpellDefinitionId)value;

                    if (!Goods.Any(row => row.Value.Equals(spell)))
                    {
                        AddSpellRow(spell);
                    }

                    UpdateCount();
                }));
                break;

            case CustomMapSiteType.Mercenaries:
                Game.OpenScreen(new MapEditorUnitPickerViewModel(
                    Game,
                    editorGame,
                    library.Units,
                    pickLeader: false,
                    WorldRace.Neutral,
                    definition => definition.IsWaterOnly ? Tr("Sea creatures cannot be hired") : null,
                    definition =>
                    {
                        AddUnitRow(definition.Id, definition.Level);
                        UpdateCount();
                    }));
                break;
        }
    }

    [RelayCommand]
    private void Confirm()
    {
        CustomMapMerchantItem[] items = Type == CustomMapSiteType.Merchant
            ? [.. Goods.Select(row => new CustomMapMerchantItem((ItemDefinitionId)row.Value, row.Amount ?? 1))]
            : [];
        WorldSpellDefinitionId[] spells = Type == CustomMapSiteType.MageTower ? [.. Goods.Select(row => (WorldSpellDefinitionId)row.Value)] : [];
        CustomMapMercenary[] units = Type == CustomMapSiteType.Mercenaries
            ? [.. Goods.Select(row => new CustomMapMercenary((UnitDefinitionId)row.Value, row.Amount ?? 1))]
            : [];

        WorldRace[] races = [.. TowerRaces.Where(race => race.IsChecked).Select(race => race.Race)];

        if (onConfirm(SelectedLook.Value, Name.Trim(), Greeting.Trim(), items, spells, units, races) is { } error)
        {
            Game.ShowError(error);
            return;
        }

        CloseSelf();
    }

    [RelayCommand]
    private void Delete()
    {
        CloseSelf();
        onDelete();
    }

    private void AddItemRow(ItemDefinitionId item, int count)
    {
        Goods.Add(new MapEditorStockRowViewModel(
            item,
            MapEditorLibrary.GetItemIcon(editorGame, item),
            MapEditorLibrary.GetItemName(editorGame, item),
            count,
            minAmount: 1,
            MaxStock,
            amount => Tr("× {0}", amount),
            () => ItemDetailsViewModel.Create(item, null, WorldResourceSet.Empty, editorGame.Definitions, editorGame.Texts),
            RemoveRow,
            UpdateCount));
    }

    private void AddSpellRow(WorldSpellDefinitionId spell)
    {
        Goods.Add(new MapEditorStockRowViewModel(
            spell,
            MapEditorLibrary.GetSpellIcon(editorGame, spell),
            MapEditorLibrary.GetSpellName(editorGame, spell),
            amount: null,
            minAmount: 0,
            maxAmount: 0,
            _ => string.Empty,
            () => SpellDetailsViewModel.Create(spell, editorGame.Definitions, editorGame.Texts),
            RemoveRow,
            UpdateCount));
    }

    private void AddUnitRow(UnitDefinitionId unit, int level)
    {
        int baseLevel = editorGame.Definitions.TryGetUnit(unit)?.Level ?? 1;

        Goods.Add(new MapEditorStockRowViewModel(
            unit,
            new IconViewModel.Unit(new AssetSpriteKey.UnitPortrait(unit) { ModId = null }),
            MapEditorLibrary.GetUnitName(editorGame, unit),
            Math.Max(level, baseLevel),
            baseLevel,
            MaxUnitLevel,
            amount => Tr("Level {0}", amount),
            () => CreateUnitDetails(unit, level),
            RemoveRow,
            UpdateCount));
    }

    private object? CreateUnitDetails(UnitDefinitionId unit, int level)
    {
        if (editorGame.Definitions.TryGetUnit(unit) is not { } definition)
        {
            return null;
        }

        WorldUnit preview = new(UnitDetailsViewModel.PreviewUnitId, unit, definition.MaxHitpoints, Experience: 0, Math.Max(level, definition.Level), [], null, false);

        return UnitDetailsViewModel.CreateFromWorld(preview, null, editorGame.Definitions, editorGame.Texts, editorGame.Stats);
    }

    private void RemoveRow(MapEditorStockRowViewModel row)
    {
        Goods.Remove(row);
        UpdateCount();
    }

    private void UpdateCount()
    {
        CountText = Tr("{0} / {1}", Goods.Count, CustomMapSite.MaxGoods);
        CanAdd = HasGoods && Goods.Count < CustomMapSite.MaxGoods;
    }

    private void UpdateTowerHint()
    {
        int count = TowerRaces.Count(race => race.IsChecked);
        TowerHint = count is 0 or 5
            ? Tr("Gains spells of every race on maps bigger than 192x192.")
            : Tr("Gains spells of the ticked races on maps bigger than 192x192.");
    }

    private static AssetAnimationKey.SiteType ToAssetType(CustomMapSiteType type)
    {
        return type switch
        {
            CustomMapSiteType.Merchant => AssetAnimationKey.SiteType.Merchant,
            CustomMapSiteType.MageTower => AssetAnimationKey.SiteType.Mage,
            CustomMapSiteType.Mercenaries => AssetAnimationKey.SiteType.Mercenary,
            _ => AssetAnimationKey.SiteType.Trainer
        };
    }
}

// One race tick box of a mage tower's type.
internal sealed partial class MapEditorTowerRaceViewModel : ObservableObject
{
    private readonly Action changed;

    public MapEditorTowerRaceViewModel(string label, WorldRace race, bool isChecked, Action changed)
    {
        Label = label;
        Race = race;
        IsChecked = isChecked;
        this.changed = changed;
    }

    public string Label { get; }
    public WorldRace Race { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value)
    {
        changed?.Invoke();
    }
}
