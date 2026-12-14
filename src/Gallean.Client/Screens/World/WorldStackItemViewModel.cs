using CommunityToolkit.Mvvm.ComponentModel;
using Gallean.Engine;

namespace Gallean.Client;

internal sealed partial class WorldStackItemViewModel(WorldStackId stackId) : ObservableObject
{
    public WorldStackId StackId => stackId;

    [ObservableProperty]
    public partial WorldPosition Position { get; private set; }

    [ObservableProperty]
    public partial AssetSpriteKey.UnitEventPortrait? PortraitKey { get; private set; }

    [ObservableProperty]
    public partial string LeaderName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial int Level { get; private set; }

    // Gallean Upgrade: the army bar sorts by leader type, then level, then experience.
    public int LeaderTypeOrder { get; private set; }

    public int Experience { get; private set; }

    [ObservableProperty]
    public partial int MovementPoints { get; private set; }

    [ObservableProperty]
    public partial int MaxMovementPoints { get; private set; }

    [ObservableProperty]
    public partial bool IsSelected { get; private set; }

    [ObservableProperty]
    public partial bool IsFinished { get; private set; }

    [ObservableProperty]
    public partial bool IsInFortification { get; private set; }

    // Gallean Upgrade: move orders (docs/move-orders.md).
    [ObservableProperty]
    public partial bool HasMoveOrder { get; private set; }

    [ObservableProperty]
    public partial int? OrderTurns { get; private set; }

    // Gallean Upgrade: auto explore (docs/auto-explore.md).
    [ObservableProperty]
    public partial bool IsExploring { get; private set; }

    // Gallean Upgrade: auto rod (docs/auto-rod.md).
    [ObservableProperty]
    public partial bool IsAutoRodding { get; private set; }

    [ObservableProperty]
    public partial bool IsRodPlanter { get; private set; }

    [ObservableProperty]
    public partial string Hotkey { get; set; } = string.Empty;

    public void Update(
        WorldStack stack,
        WorldPlan plan,
        bool isSelected,
        bool isFinished,
        bool hasMoveOrder,
        int? orderTurns,
        IGameDefinitionProvider definitions,
        IGameTextProvider texts,
        IUnitStatsProvider stats,
        bool isExploring = false,
        bool isAutoRodding = false)
    {
        (WorldUnit leader, GridPosition _, UnitDefinition leaderDefinition) = stack.GetLeader(definitions);
        StackStats stackStats = stats.GetWorldStackStats(stack);
        WorldFortification? fortification = plan.GetFortificationAt(stack.Position);

        Position = stack.Position;
        PortraitKey = new AssetSpriteKey.UnitEventPortrait(ScenarioEventPortraitId.Unit(leader.DefinitionId)) { ModId = definitions.ModId };
        LeaderName = UnitNameResolver.Resolve(leader, definitions, texts);
        Level = leader.Level;
        LeaderTypeOrder = leaderDefinition.LeaderCategory is { } category ? (int)category : int.MaxValue;
        Experience = leader.Experience;
        MovementPoints = stack.MovementPoints;
        MaxMovementPoints = stackStats.MaxMovementPoints;
        IsSelected = isSelected;
        IsFinished = isFinished;
        IsInFortification = fortification is not null && fortification.Owner == stack.OwnerId;
        HasMoveOrder = hasMoveOrder;
        OrderTurns = orderTurns;
        IsExploring = isExploring && !isAutoRodding;
        IsAutoRodding = isAutoRodding;
        IsRodPlanter = leader.IsAlive && stats.GetWorldUnitAbilities(leader).HasFlag(LeaderAbility.Rod);
    }
}
