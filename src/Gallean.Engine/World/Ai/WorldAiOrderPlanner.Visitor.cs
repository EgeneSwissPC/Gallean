using Gallean.Common;

namespace Gallean.Engine;

internal partial class WorldAiOrderPlanner
{
    public readonly record struct OrderContext(WorldState State, WorldStack Stack);

    private const int HitpointsScale = 1000;
    // Gallean Upgrade: thresholds come from the personality (Classic: 800 / 900 / 800).
    private int HurtThreshold => Context.Profile.HurtThreshold;
    private int HealedThreshold => Context.Profile.HealedThreshold;

    private const int StrengthScale = 1000;
    private int ReinforceThreshold => Context.Profile.ReinforceThreshold;

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Normal order, OrderContext context)
    {
        return PlanHeal(context) ?? SelectBasicOrder(context);
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Stand order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Guard order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.AttackStack order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.DefendStack order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.SecureCity order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Roam order, OrderContext context)
    {
        return PlanHeal(context) ?? SelectBasicOrder(context);
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Explore order, OrderContext context)
    {
        return SelectBasicOrder(context);
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.MoveToLocation order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.DefendLocation order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Berserk order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Assist order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Steal order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.DefendCity order, OrderContext context)
    {
        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Heal order, OrderContext context)
    {
        if (GetHitpointsRatio(context.Stack) >= HealedThreshold)
        {
            return SelectBasicOrder(context);
        }

        return order;
    }

    WorldStackOrder IWorldStackOrderVisitor<OrderContext, WorldStackOrder>.Visit(WorldStackOrder.Reinforce order, OrderContext context)
    {
        return PlanHeal(context) ?? SelectBasicOrder(context);
    }

    private WorldStackOrder SelectBasicOrder(OrderContext context)
    {
        WorldStackOrder? order = null;

        order ??= PlanExplore(context);
        order ??= PlanReinforce(context);

        return order ?? WorldStackOrder.Normal.Instance;
    }

    private WorldStackOrder? PlanHeal(OrderContext context)
    {
        if (GetHitpointsRatio(context.Stack) < HurtThreshold)
        {
            return WorldStackOrder.Heal.Instance;
        }
        else
        {
            return null;
        }
    }

    private WorldStackOrder? PlanExplore(OrderContext context)
    {
        if (IsRodLeader(context.Stack) || IsThiefLeader(context.Stack))
        {
            return WorldStackOrder.Explore.Instance;
        }
        else
        {
            return null;
        }
    }

    private int GetHitpointsRatio(WorldStack stack)
    {
        int current = 0;
        int max = 0;

        foreach ((WorldUnit unit, _) in stack.Units.GetUnits())
        {
            current += unit.Hitpoints;
            max += Context.Engine.UnitStats.GetWorldUnitStats(unit).MaxHitpoints;
        }

        if (max > 0)
        {
            return current * HitpointsScale / max;
        }
        else
        {
            return HitpointsScale;
        }
    }

    private WorldStackOrder? PlanReinforce(OrderContext context)
    {
        WorldState state = context.State;
        WorldStack stack = context.Stack;
        int strength = GetStrengthRatio(stack.Units);

        if (strength >= ReinforceThreshold)
        {
            return null;
        }

        WorldPlan plan = WorldPlan.For(state);

        List<WorldAiTarget> targets =
        [
            .. state.Fortifications.Values
                .Where(fortification => FortificationCalculator.GetOwner(fortification) == stack.OwnerId)
                .Select(fortification => new WorldAiTarget.Fortification(fortification.Id))
        ];

        // Gallean Upgrade (AI speed): whether a fortification would reinforce the army doesn't depend on the path, so the
        // search only has to reach the cheapest fortification that would; that map orders every fortification up to
        // its cost like a full map does. A full map cost ~16 ms per army on a 1024 map (~20 % of computer turns).
        List<WorldPosition> reinforcingPositions = [];

        foreach (WorldAiTarget target in targets)
        {
            if (target.Accept(WorldAiTargetPositionVisitor.Instance, state) is WorldPosition position &&
                CanReinforce(target, position))
            {
                reinforcingPositions.Add(position);
            }
        }

        WorldPathMap? pathMap = Context.Pathfinding.GetPathMapToNearestTarget(state, stack, reinforcingPositions, avoidBattles: false);

        if (pathMap is null)
        {
            return null;
        }

        IReadOnlyList<WorldAiPathfinding.TargetPath> targetPaths = Context.Pathfinding.GetTargetPaths(state, stack, pathMap, targets);

        foreach (WorldAiPathfinding.TargetPath targetPath in targetPaths.OrderBy(targetPath => targetPath.Path.Cost))
        {
            if (targetPath.Target is WorldAiTarget.Fortification fortificationTarget &&
                CanReinforce(targetPath.Target, targetPath.Position))
            {
                return new WorldStackOrder.Reinforce(fortificationTarget.FortificationId);
            }
        }

        WorldFortification? stackFortification = plan.GetFortificationAt(stack.Position);

        if (stackFortification is not null && FortificationCalculator.GetOwner(stackFortification) == stack.OwnerId)
        {
            return new WorldStackOrder.Reinforce(stackFortification.Id);
        }

        return null;

        bool CanReinforce(WorldAiTarget target, WorldPosition position)
        {
            WorldStack? fortificationStack = plan.GetStackAt(position);

            if (target is WorldAiTarget.Fortification fortificationTarget &&
                (fortificationStack is null || fortificationStack.Id == stack.Id))
            {
                WorldFortification fortification = state.Fortifications[fortificationTarget.FortificationId];

                StackAutoFitCalculator.Result autoFitResult = StackAutoFitCalculator.Calculate(
                    stack.Units,
                    fortification.Garrison,
                    stack.Inventory,
                    fortification.Inventory,
                    stack.Equipment,
                    GarrisonCalculator.GetTotalCapacity(fortification, Context.Engine.Globals),
                    Context.Engine.Definitions);

                return GetStrengthRatio(autoFitResult.StackUnits) > strength;
            }

            return false;
        }
    }

    private int GetStrengthRatio(UnitGrid<WorldUnit> units)
    {
        int totalCapacity = 0;
        int occupiedCapacity = 0;

        foreach ((WorldUnit unit, _) in units.GetUnits())
        {
            UnitDefinition definition = Context.Engine.Definitions.GetUnit(unit.DefinitionId);

            if (definition.Leadership is > 0)
            {
                int leadership = UnitStatsCalculator.GetLeadership(definition, unit.Level, unit.Modifiers, Context.Engine.Definitions);

                totalCapacity = Math.Min(leadership, GridPosition.Count);
            }

            if (unit.IsAlive)
            {
                occupiedCapacity += definition.IsLarge ? GridPosition.LineCount : 1;
            }
        }

        if (totalCapacity > 0)
        {
            return occupiedCapacity * StrengthScale / totalCapacity;
        }
        else
        {
            return StrengthScale;
        }
    }

    private bool IsRodLeader(WorldStack stack)
    {
        foreach ((WorldUnit unit, _) in stack.Units.GetUnits())
        {
            UnitDefinition definition = Context.Engine.Definitions.GetUnit(unit.DefinitionId);

            if (definition.Leadership is > 0)
            {
                return definition.LeaderCategory == UnitLeaderCategory.Rod;
            }
        }

        return false;
    }

    private bool IsThiefLeader(WorldStack stack)
    {
        return ThiefCalculator.IsThief(stack, Context.Engine.Definitions);
    }
}
