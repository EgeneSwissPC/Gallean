using CommunityToolkit.Mvvm.ComponentModel;

namespace Gallean.Client;

internal sealed partial class SpellbookItemViewModel : ObservableObject, IDetailsSource
{
    public SpellbookItemViewModel(
        WorldSpellDefinitionId spellId,
        SpellbookItemType type,
        int level,
        bool isTargeted,
        OfferStatusViewModel status,
        SpellDetailsViewModel details)
    {
        SpellId = spellId;
        Type = type;
        Level = level;
        IsTargeted = isTargeted;
        Status = status;
        Details = details;
    }

    public WorldSpellDefinitionId SpellId { get; }
    public SpellbookItemType Type { get; }
    public int Level { get; }
    public bool IsTargeted { get; }
    public OfferStatusViewModel Status { get; }
    public SpellDetailsViewModel Details { get; }

    // Gallean Upgrade: price and status of an upgrade ceremony (summon spells on large maps), null when there is none.
    public OfferStatusViewModel? CeremonyStatus { get; init; }
    public bool HasCeremony => CeremonyStatus is not null;

    public string? ActionText => Type switch
    {
        SpellbookItemType.Known => Tr("Cast"),
        SpellbookItemType.Researchable => Tr("Research"),
        SpellbookItemType.Locked => null
    };

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    // Gallean Upgrade: position in the spell group being made (1, 2, 3...), null when not picked.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPicked))]
    public partial int? PickOrder { get; set; }

    public bool IsPicked => PickOrder is not null;

    object? IDetailsSource.DetailsContent => Details;
}
