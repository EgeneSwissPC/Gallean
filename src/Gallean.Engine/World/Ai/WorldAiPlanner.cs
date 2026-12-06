using System.Collections.Immutable;

namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner(WorldAiContext context)
{
    private readonly WorldAiOrderPlanner orderPlanner = new(context);
    private readonly IReadOnlyList<AbstractStackAction> stackActions = CreateStackActions(context);
    private readonly IReadOnlyList<AbstractEconomyAction> economyActions = CreateEconomyActions(context);

    public WorldAiActionPlan? DecideStackAction(WorldState state, WorldStackId stackId, WorldAiMemory memory)
    {
        WorldStack stack = state.Stacks[stackId];

        WorldStackOrder stackOrder;
        Lazy<WorldAiEstimator.ThreatEstimate> threat;
        if (stack.Order is WorldStackOrder.Normal)
        {
            WorldAiAttackPowerPercent attackPowerPercent = GetAttackPowerPercent(state.Difficulty, context.Engine.Globals);

            stackOrder = memory.GetStackMemory(stack).Order;

            // Gallean Upgrade, courier phase 2b: a Courier scout of our AIs also fears computer and roaming armies.
            threat = WorldAiCourierScout.IsScout(context.Profile, state, stack, context.Engine.Definitions)
                ? new(() => context.Estimator.EstimateScoutThreat(state, stack, WorldAiCourierScout.ThreatPowerPercent))
                : new(() => context.Estimator.EstimateThreat(state, stack, attackPowerPercent.HumanTarget));
        }
        else
        {
            stackOrder = stack.Order;
            threat = new(WorldAiEstimator.ThreatEstimate.None);
        }

        ImmutableHashSet<WorldAiTarget> objectiveTargets;
        if (state.TurnInfo.TurnNumber >= GetObjectiveStartTurn(state.Difficulty))
        {
            objectiveTargets = context.Scenario.GetObjectiveTargets(state, stack.OwnerId);
        }
        else
        {
            objectiveTargets = [];
        }

        AbstractStackAction.ActionContext actionContext = new(
            state,
            stack,
            memory,
            objectiveTargets,
            context.Scenario.GetBlockedTargets(state, stack),
            context.Scenario.IsStackVital(state, stack),
            threat,
            true);

        (AbstractStackAction Action, WorldAiActionPlan Plan)? result = null;

        result ??= PlanStackAction(stackOrder, actionContext with { AvoidBattles = true });
        result ??= PlanStackAction(stackOrder, actionContext with { AvoidBattles = false });

        if (result is not null && !CanExecutePlan(state, result.Value.Plan))
        {
            result = null;
        }

        // Gallean Upgrade (AI designer): new behaviours may veto or replace the choice (Classic: none).
        if (HasStackBehaviours)
        {
            return ApplyBehaviours(state, stack, result, memory);
        }

        if (result is not null)
        {
            context.Trace.SelectStackAction(stack, result.Value.Action, result.Value.Plan);

            return result.Value.Plan;
        }

        return null;
    }

    public WorldAiMemory DecideStackOrder(WorldState state, WorldStack stack, WorldAiMemory memory)
    {
        if (stack.Order is WorldStackOrder.Normal)
        {
            WorldAiStackMemory stackMemory = memory.GetStackMemory(stack);
            WorldStackOrder stackOrder = orderPlanner.Decide(state, stack, stackMemory.Order);

            return memory.WithStackMemory(stack.Id, stackMemory with { Order = stackOrder });
        }
        else
        {
            return memory;
        }
    }

    public WorldAiActionPlan? DecideEconomyAction(WorldState state, WorldPlayerId playerId, WorldAiMemory memory)
    {
        // Gallean Upgrade (AI designer): a gold reserve is kept out of the economy's reach (Classic: none).
        state = WithoutReserve(state, playerId);

        (AbstractEconomyAction Action, WorldAiActionPlan Plan)? best = null;

        foreach (AbstractEconomyAction action in economyActions)
        {
            WorldAiActionPlan? plan = action.Plan(state, playerId, memory);

            context.Trace.EvaluateEconomyAction(playerId, action, plan);

            if (plan is not null && (best is null || plan.Value.Score > best.Value.Plan.Score))
            {
                best = (action, plan.Value);
            }
        }

        if (best is not null && CanExecutePlan(state, best.Value.Plan))
        {
            context.Trace.SelectEconomyAction(playerId, best.Value.Action, best.Value.Plan);

            return best.Value.Plan;
        }

        return null;
    }

    private (AbstractStackAction Action, WorldAiActionPlan Plan)? PlanStackAction(
        WorldStackOrder order,
        AbstractStackAction.ActionContext actionContext)
    {
        (AbstractStackAction Action, WorldAiActionPlan Plan)? best = null;

        foreach (AbstractStackAction action in stackActions)
        {
            WorldAiActionPlan? plan = order.Accept(action, actionContext);

            context.Trace.EvaluateStackAction(actionContext.Stack, action, plan);

            if (plan is not null && (best is null || plan.Value.Score > best.Value.Plan.Score))
            {
                best = (action, plan.Value);
            }
        }

        return best;
    }

    private bool CanExecutePlan(WorldState state, WorldAiActionPlan plan)
    {
        WorldCommandResult commandResult = plan.Command.Execute(state, context.Engine);

        return !commandResult.Failed;
    }

    private int GetObjectiveStartTurn(WorldDifficulty difficulty)
    {
        return difficulty switch
        {
            WorldDifficulty.Easy => context.Engine.Globals.AiObjectiveTurnEasy,
            WorldDifficulty.Average => context.Engine.Globals.AiObjectiveTurnAverage,
            WorldDifficulty.Hard => context.Engine.Globals.AiObjectiveTurnHard,
            WorldDifficulty.VeryHard => context.Engine.Globals.AiObjectiveTurnVeryHard
        };
    }

    private static WorldAiAttackPowerPercent GetAttackPowerPercent(WorldDifficulty difficulty, GlobalVariables globals)
    {
        return difficulty switch
        {
            WorldDifficulty.Easy => globals.AiAttackPowerPercentEasy,
            WorldDifficulty.Average => globals.AiAttackPowerPercentAverage,
            WorldDifficulty.Hard => globals.AiAttackPowerPercentHard,
            WorldDifficulty.VeryHard => globals.AiAttackPowerPercentVeryHard
        };
    }

    private static IReadOnlyList<AbstractStackAction> CreateStackActions(WorldAiContext context)
    {
        // Gallean Upgrade (AI designer): a profile with Priorities orders and switches off actions.
        System.Collections.Immutable.ImmutableDictionary<WorldAiActionKind, int>? priorities = context.Profile.Priorities;

        if (priorities is not null)
        {
            List<AbstractStackAction> designed = [];

            void Add(WorldAiActionKind kind, Func<int, AbstractStackAction> create)
            {
                if (priorities.TryGetValue(kind, out int priority))
                {
                    designed.Add(create(priority));
                }
            }

            Add(WorldAiActionKind.UseItem, p => new UseItemAction(context, Priority: p));
            Add(WorldAiActionKind.Resurrect, p => new ResurrectAction(context, Priority: p));
            Add(WorldAiActionKind.Heal, p => new HealAction(context, Priority: p));
            Add(WorldAiActionKind.AutoFit, p => new AutoFitAction(context, Priority: p));
            Add(WorldAiActionKind.Attack, p => new AttackAction(context, Priority: p));
            Add(WorldAiActionKind.Thief, p => new ThiefAction(context, Priority: p));
            Add(WorldAiActionKind.Rod, p => new RodAction(context, Priority: p));
            Add(WorldAiActionKind.EnterCity, p => new EnterCityAction(context, Priority: p));
            Add(WorldAiActionKind.TakeBag, p => new TakeBagAction(context, Priority: p));
            Add(WorldAiActionKind.Move, p => new MoveAction(context, Priority: p));
            designed.Add(new ChangeOrderAction(context, Priority: 0));
            // Gallean Upgrade: site visits are a rule of every designed AI (docs/ai-unused-features.md phase 4).
            designed.Add(new VisitSiteAction(context, Priority: 2));
            designed.Add(new EquipItemAction(context, Priority: 6));

            return designed;
        }

        return
        [
            new UseItemAction(context, Priority: 6),
            new ResurrectAction(context, Priority: 5),
            new HealAction(context, Priority: 4),
            new AutoFitAction(context, Priority: 3),
            new AttackAction(context, Priority: 2),
            new ThiefAction(context, Priority: 2),
            new RodAction(context, Priority: context.Profile.RodPriority),
            new EnterCityAction(context, Priority: 2),
            new TakeBagAction(context, Priority: 2),
            new MoveAction(context, Priority: 1),
            new ChangeOrderAction(context, Priority: 0),
            // Gallean Upgrade: does nothing unless the profile has VisitSites (never for Classic).
            new VisitSiteAction(context, Priority: 2),
            // Gallean Upgrade: does nothing unless the profile has EquipItems (never for Classic).
            new EquipItemAction(context, Priority: 6)
        ];
    }

    private static IReadOnlyList<AbstractEconomyAction> CreateEconomyActions(WorldAiContext context)
    {
        System.Collections.Immutable.ImmutableDictionary<WorldAiActionKind, int>? priorities = context.Profile.Priorities;

        if (priorities is not null)
        {
            List<AbstractEconomyAction> designed = [];

            void Add(WorldAiActionKind kind, Func<int, AbstractEconomyAction> create)
            {
                if (priorities.TryGetValue(kind, out int priority))
                {
                    designed.Add(create(priority));
                }
            }

            Add(WorldAiActionKind.CastSpell, p => new CastSpellAction(context, Priority: p));
            Add(WorldAiActionKind.ResearchSpell, p => new ResearchSpellAction(context, Priority: p));
            Add(WorldAiActionKind.HireLeader, p => new PurchaseLeaderAction(context, Priority: p));
            Add(WorldAiActionKind.ConstructBuilding, p => new ConstructBuildingAction(context, Priority: p));
            Add(WorldAiActionKind.PurchaseUnit, p => new PurchaseUnitAction(context, Priority: p));

            // Gallean Upgrade: overflow spending is a rule of every designed AI, not a designer block.
            designed.Add(new UpgradeCityAction(context, Priority: 0));
            designed.Add(new UpgradeMineAction(context, Priority: UpgradeMineAction.ActionPriority));

            return designed;
        }

        return
        [
            new CastSpellAction(context, Priority: 4),
            new ResearchSpellAction(context, Priority: 3),
            new PurchaseLeaderAction(context, Priority: 2),
            new ConstructBuildingAction(context, Priority: context.Profile.BuildingPriority),
            new PurchaseUnitAction(context, Priority: context.Profile.UnitPriority),
            // Gallean Upgrade: only acts while gold spending (never for Classic).
            new UpgradeCityAction(context, Priority: 0),
            // Gallean Upgrade: only with the profile's UpgradeMines on large maps (never for Classic).
            new UpgradeMineAction(context, Priority: UpgradeMineAction.ActionPriority)
        ];
    }
}
