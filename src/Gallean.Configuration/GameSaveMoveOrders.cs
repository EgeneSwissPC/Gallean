using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Gallean.Configuration;

// Gallean Upgrade: planned moves kept next to a save (docs/move-orders-save.md). Written to
// save-N.moves.json beside save-N.json.gz; the save itself is unchanged. TurnNumber and SaveHash
// (SHA-256 of the save file) tie the sidecar to the exact save it was written with.
public sealed record GameSaveMoveOrders(
    [property: JsonPropertyOrder(-1)] int FormatVersion,
    int TurnNumber,
    string SaveHash,
    ImmutableArray<GameSaveMoveOrder> Orders)
{
    public const int CurrentFormatVersion = 1;

    public bool Equals(GameSaveMoveOrders? other)
    {
        return other is not null &&
               FormatVersion == other.FormatVersion &&
               TurnNumber == other.TurnNumber &&
               SaveHash == other.SaveHash &&
               Orders.SequenceEqual(other.Orders);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(FormatVersion, TurnNumber, SaveHash, Orders.Length);
    }
}

// One army's planned move: a move order destination (X/Y, null when exploring or rodding: those
// re-pick their target after loading) and the auto explore / auto rod flags.
public sealed record GameSaveMoveOrder(
    string StackId,
    int? X,
    int? Y,
    bool AvoidBattles,
    bool AutoExplore,
    bool AutoRod);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true,
    WriteIndented = true)]
[JsonSerializable(typeof(GameSaveMoveOrders))]
public sealed partial class GameSaveMoveOrdersJsonSerializerContext : JsonSerializerContext;
