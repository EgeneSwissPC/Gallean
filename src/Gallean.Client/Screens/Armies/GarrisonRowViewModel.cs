using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (docs/armies-overview.md): one row of the Garrisons tab (a city or the capital of the player with
// its garrison). The unit portraits use the Armies tab's small portrait (level, wounded frame, dead greyed).
internal sealed record GarrisonRowViewModel(
    WorldFortificationId Id,
    string Name,
    bool IsCapital,
    int Level,
    IReadOnlyList<ArmyUnitViewModel> Units,
    int AliveUnits,
    int WoundedUnits,
    int OccupiedSlots,
    int TotalSlots)
{
    public int UnitCount => Units.Count;

    public bool IsEmpty => Units.Count == 0;

    public string LevelText => IsCapital ? Tr("Capital") : Level.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public string UnitsText => $"{AliveUnits} / {UnitCount}";

    public bool HasDeadUnits => AliveUnits < UnitCount;

    public bool HasWounded => WoundedUnits > 0;

    public string WoundedText => WoundedUnits.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public string SlotsText => $"{OccupiedSlots} / {TotalSlots}";

    public bool Equals(GarrisonRowViewModel? other)
    {
        return other is not null &&
               Id == other.Id &&
               Name == other.Name &&
               IsCapital == other.IsCapital &&
               Level == other.Level &&
               Units.SequenceEqual(other.Units) &&
               AliveUnits == other.AliveUnits &&
               WoundedUnits == other.WoundedUnits &&
               OccupiedSlots == other.OccupiedSlots &&
               TotalSlots == other.TotalSlots;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Id, Name, Level, AliveUnits, WoundedUnits, OccupiedSlots, TotalSlots, Units.Count);
    }
}
