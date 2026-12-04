using static Gallean.Engine.WorldAiTargetEnumerator;

namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner
{
    private sealed partial record MoveAction(WorldAiContext Context, int Priority) : AbstractStackAction(Context, Priority)
    {
        private enum ScoringType
        {
            Default,
            Ordered,
            Committed
        }

        private const int HoldDistance = 2;
        private const int RoamBagDistance = 3;
        private const int MoveTurnLimit = 10;

        public override WorldAiActionPlan? Visit(WorldStackOrder.Normal order, ActionContext context)
        {
            return PlanNormalMove(context) ?? PlanRetreat(context);
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Stand order, ActionContext context)
        {
            return null;
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Guard order, ActionContext context)
        {
            return null;
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.AttackStack order, ActionContext context)
        {
            if (context.State.Stacks.TryGetValue(order.TargetId, out WorldStack? target) && !target.Concealed)
            {
                return PlanMove(context, [new WorldAiTarget.Stack(order.TargetId)], ScoringType.Ordered);
            }
            else
            {
                return null;
            }
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.DefendStack order, ActionContext context)
        {
            return PlanMove(context, [new WorldAiTarget.Stack(order.TargetId)], ScoringType.Ordered);
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.SecureCity order, ActionContext context)
        {
            return PlanMove(context, [new WorldAiTarget.Fortification(order.TargetId)], ScoringType.Ordered);
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Roam order, ActionContext context)
        {
            WorldState state = context.State;
            WorldStack stack = context.Stack;

            WorldPlan plan = WorldPlan.For(state);
            WorldFortification? fortification = plan.GetFortificationAt(stack.Position);

            if (fortification is not (WorldCity or WorldCapital { CapturedById: null }))
            {
                IEnumerable<WorldAiTarget> targets = Enumerate(state, stack, TargetType.Enemy, area: null, Context.Engine.Definitions);

                if (CanPickUpBags(state, stack))
                {
                    TargetArea bagArea = new(stack.Position, RoamBagDistance);

                    targets = targets.Concat(Enumerate(state, stack, TargetType.Bag, bagArea, Context.Engine.Definitions));
                }

                return PlanMove(context, targets, ScoringType.Default);
            }
            else
            {
                return null;
            }
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Explore order, ActionContext context)
        {
            WorldStack stack = context.Stack;

            if (stack.MovementPoints <= 0)
            {
                return null;
            }

            WorldPathMap? pathMap = Context.Pathfinding.GetPathMap(context.State, stack, context.AvoidBattles);

            if (pathMap is null)
            {
                return null;
            }

            return PlanExploreMove(context, pathMap) ?? PlanRetreat(context);
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.MoveToLocation order, ActionContext context)
        {
            if (context.Stack.Position.GetDistance(order.TargetPosition) > order.Radius)
            {
                TargetArea area = new(order.TargetPosition, order.Radius);

                return PlanMove(context, EnumerateFreeTiles(context.State, context.Stack, area, Context.Engine.Definitions), ScoringType.Ordered);
            }
            else
            {
                return null;
            }
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.DefendLocation order, ActionContext context)
        {
            if (context.Stack.Position.GetDistance(order.TargetPosition) > order.Radius)
            {
                TargetArea area = new(order.TargetPosition, order.Radius);

                return PlanMove(context, EnumerateFreeTiles(context.State, context.Stack, area, Context.Engine.Definitions), ScoringType.Ordered);
            }
            else
            {
                return null;
            }
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Berserk order, ActionContext context)
        {
            return PlanMove(context, Enumerate(context.State, context.Stack, TargetType.Enemy, area: null, Context.Engine.Definitions), ScoringType.Committed);
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Assist order, ActionContext context)
        {
            return null;
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Steal order, ActionContext context)
        {
            return null;
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.DefendCity order, ActionContext context)
        {
            return null;
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Heal order, ActionContext context)
        {
            return PlanMove(context, EnumerateOwnFortifications(context), ScoringType.Ordered);
        }

        public override WorldAiActionPlan? Visit(WorldStackOrder.Reinforce order, ActionContext context)
        {
            return PlanMove(context, [new WorldAiTarget.Fortification(order.TargetId)], ScoringType.Ordered);
        }

        private WorldAiActionPlan? PlanNormalMove(ActionContext context)
        {
            WorldState state = context.State;
            WorldStack stack = context.Stack;

            if (stack.MovementPoints <= 0)
            {
                return null;
            }

            WorldPathMap? pathMap = Context.Pathfinding.GetPathMap(state, stack, context.AvoidBattles);

            if (pathMap is null)
            {
                return null;
            }

            TargetType targetType = TargetType.Enemy | TargetType.Ruin;

            if (CanPickUpBags(state, stack))
            {
                targetType |= TargetType.Bag;
            }

            IEnumerable<WorldAiTarget> targets = Enumerate(state, stack, targetType, area: null, Context.Engine.Definitions);

            IEnumerable<WorldAiPathfinding.TargetPath> paths = ScoreTargets(context, pathMap, targets, ScoringType.Default);

            // Gallean Upgrade (AI speed): the scored targets are checked lazily, so "any target" is known once the
            // walk over them has started (same as paths.Count > 0 on the full list).
            WorldAiActionPlan? plan = PlanScoredMove(context, pathMap, paths, ScoringType.Default, out bool hasTargets);

            if (hasTargets)
            {
                return plan;
            }
            else
            {
                return PlanExploreMove(context, pathMap);
            }
        }

        private WorldAiActionPlan? PlanRetreat(ActionContext context)
        {
            if (context.Threat.Value.Threatens(context.Stack.Position))
            {
                return PlanMove(context, EnumerateOwnFortifications(context), ScoringType.Ordered);
            }
            else
            {
                return null;
            }
        }

        private static IEnumerable<WorldAiTarget> EnumerateOwnFortifications(ActionContext context)
        {
            foreach (WorldFortification fortification in context.State.Fortifications.Values)
            {
                if (FortificationCalculator.GetOwner(fortification) == context.Stack.OwnerId)
                {
                    yield return new WorldAiTarget.Fortification(fortification.Id);
                }
            }
        }

        private WorldAiActionPlan? PlanMove(ActionContext context, IEnumerable<WorldAiTarget> targets, ScoringType scoring)
        {
            WorldState state = context.State;
            WorldStack stack = context.Stack;

            if (stack.MovementPoints <= 0)
            {
                return null;
            }

            // Gallean Upgrade (AI speed): the search stops once every target is settled (same paths as a full search).
            // Ordered scoring takes only the cheapest target, so its search stops at the cheapest one.
            List<WorldAiTarget> targetList = [.. targets];
            WorldPathMap? pathMap = scoring == ScoringType.Ordered
                ? Context.Pathfinding.GetPathMapToNearestTarget(state, stack, WorldAiPathfinding.GetPositions(state, targetList), context.AvoidBattles)
                : Context.Pathfinding.GetPathMapToTargets(state, stack, targetList, context.AvoidBattles);

            if (pathMap is null)
            {
                return null;
            }

            return PlanScoredMove(context, pathMap, ScoreTargets(context, pathMap, targetList, scoring), scoring);
        }

        private WorldAiActionPlan? PlanScoredMove(
            ActionContext context,
            WorldPathMap pathMap,
            IEnumerable<WorldAiPathfinding.TargetPath> paths,
            ScoringType scoring)
        {
            return PlanScoredMove(context, pathMap, paths, scoring, out _);
        }

        private WorldAiActionPlan? PlanScoredMove(
            ActionContext context,
            WorldPathMap pathMap,
            IEnumerable<WorldAiPathfinding.TargetPath> paths,
            ScoringType scoring,
            out bool hasTargets)
        {
            WorldStack stack = context.Stack;
            hasTargets = false;

            foreach (WorldAiPathfinding.TargetPath path in paths)
            {
                hasTargets = true;
                WorldAiMemory memory = RememberTarget(context, path.Target, scoring);
                WorldAiActionPlan? plan = PlanMoveToward(context, pathMap, path.Position, memory);

                if (plan is not null)
                {
                    return plan;
                }

                if (stack.Position.GetDistance(path.Position) <= HoldDistance)
                {
                    return null;
                }
            }

            return null;
        }

        private WorldAiActionPlan? PlanExploreMove(ActionContext context, WorldPathMap pathMap)
        {
            WorldState state = context.State;
            WorldStack stack = context.Stack;
            WorldPlayer player = state.Players[stack.OwnerId];
            WorldAiStackMemory stackMemory = context.Memory.GetStackMemory(stack);
            StackStats stackStats = Context.Engine.UnitStats.GetWorldStackStats(stack);
            WorldMovementLimit movementLimit = new(stack.MovementPoints, stackStats.MaxMovementPoints, TurnLimit: int.MaxValue);

            if (stackMemory.Target is WorldAiTarget.Location exploreTarget)
            {
                if (ScoreFrontier(exploreTarget.Position) is not null)
                {
                    WorldAiActionPlan? plan = PlanMoveToward(context, pathMap, exploreTarget.Position, context.Memory);

                    if (plan is not null)
                    {
                        return plan;
                    }
                }
            }

            WorldPosition? best = FindBestFrontier();

            if (best is null)
            {
                return null;
            }

            WorldAiTarget.Location frontier = new(best.Value);
            WorldAiMemory memory = context.Memory.WithStackMemory(stack.Id, stackMemory with { Target = frontier });

            return PlanMoveToward(context, pathMap, frontier.Position, memory);

            // Gallean Upgrade (AI speed): the frontier cell with the highest ScoreFrontier, the first in row order on a tie,
            // like a scan of every cell. ScoreFrontier's score is hidden neighbours x 10 minus the path cost, which the map
            // gives without building the path, so the cells are ranked by that first and only checked fully (blocked
            // target, path, battle on the way) in rank order until one passes. The full checks of every visible frontier
            // cell were ~45 % of the computer players' time on a 1024 map.
            WorldPosition? FindBestFrontier()
            {
                int width = state.Map.Width;
                List<(int Score, int Index)> candidates = [];

                for (int y = 0; y < state.Map.Height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        if (!player.FogOfWar.Get(x, y))
                        {
                            continue;
                        }

                        WorldPosition target = new(x, y);
                        int hiddenCount = CountAdjacentHiddenCells(state, player, target);

                        if (hiddenCount <= 0)
                        {
                            continue;
                        }

                        int cost = pathMap.GetCost(target);

                        if (cost < int.MaxValue)
                        {
                            candidates.Add((hiddenCount * 10 - cost, y * width + x));
                        }
                    }
                }

                candidates.Sort(static (a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Index.CompareTo(b.Index));

                foreach ((_, int index) in candidates)
                {
                    WorldPosition target = new(index % width, index / width);

                    if (ScoreFrontier(target) is not null)
                    {
                        return target;
                    }
                }

                return null;
            }

            int? ScoreFrontier(WorldPosition target)
            {
                if (!state.Map.IsValidPosition(target) || !player.FogOfWar.Get(target.X, target.Y))
                {
                    return null;
                }

                if (context.BlockedTargets.Contains(new WorldAiTarget.Location(target)))
                {
                    return null;
                }

                int hiddenCount = CountAdjacentHiddenCells(state, player, target);

                if (hiddenCount <= 0)
                {
                    return null;
                }

                if (!pathMap.TryGetPath(target, movementLimit, out WorldPath? path))
                {
                    return null;
                }

                if (path.Positions.IsEmpty)
                {
                    return null;
                }

                if (context.Threat.Value.Threatens(path))
                {
                    return null;
                }

                PathTraversalCalculator.TraversalInfo traversal = Context.Pathfinding.GetTraversalInfo(state, stack, path);

                if (traversal.Encounter is PathTraversalCalculator.Encounter.Battle)
                {
                    return null;
                }

                return hiddenCount * 10 - path.Cost;
            }

            static int CountAdjacentHiddenCells(WorldState state, WorldPlayer player, WorldPosition position)
            {
                int count = 0;

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx != 0 || dy != 0)
                        {
                            WorldPosition adjacent = new(position.X + dx, position.Y + dy);

                            if (state.Map.IsValidPosition(adjacent) && !player.FogOfWar.Get(adjacent.X, adjacent.Y))
                            {
                                count++;
                            }
                        }
                    }
                }

                return count;
            }
        }

        private WorldAiActionPlan? PlanMoveToward(ActionContext context, WorldPathMap pathMap, WorldPosition targetPosition, WorldAiMemory memory)
        {
            WorldStack stack = context.Stack;

            WorldPosition? movePosition = Context.Pathfinding.FindMoveTowardCell(context.State, stack, pathMap, targetPosition, context.AvoidBattles);

            if (movePosition is not null && pathMap.TryGetPath(movePosition.Value, WorldMovementLimit.Unlimited, out WorldPath? path))
            {
                UtilityScore.Consideration consideration = UtilityScore.Ratio(path.Cost, stack.MovementPoints);

                return MakePlan(consideration.Score, new WorldAiMoveStackCommand(stack.Id, movePosition.Value, context.AvoidBattles), memory);
            }

            return null;
        }

        private static WorldAiMemory RememberTarget(ActionContext context, WorldAiTarget target, ScoringType scoring)
        {
            WorldAiStackMemory stackMemory = context.Memory.GetStackMemory(context.Stack);

            return scoring switch
            {
                ScoringType.Default => context.Memory,
                ScoringType.Ordered => context.Memory,
                ScoringType.Committed => context.Memory.WithStackMemory(context.Stack.Id, stackMemory with { Target = target })
            };
        }

        private IEnumerable<WorldAiPathfinding.TargetPath> ScoreTargets(
            ActionContext context,
            WorldPathMap pathMap,
            IEnumerable<WorldAiTarget> targets,
            ScoringType scoring)
        {
            IReadOnlyList<WorldAiPathfinding.TargetPath> targetPaths =
                Context.Pathfinding.GetTargetPaths(context.State, context.Stack, pathMap, targets);
            WorldAiStackMemory stackMemory = context.Memory.GetStackMemory(context.Stack);

            // Gallean Upgrade (AI speed): same sequence as the eager scoring below, battle estimates only in rank order
            // (WorldAiPlanner.MoveAction.LazyScoring.cs).
            if (scoring is not ScoringType.Ordered)
            {
                return ScoreTargetsLazily(context, pathMap, targetPaths, scoring, stackMemory);
            }

            return ScoreTargetsEagerly(context, pathMap, targetPaths, scoring, stackMemory);
        }

        // Gallean Upgrade (AI speed): upstream's ScoreTargets body, kept for Ordered scoring and as the reference the
        // lazy scoring is checked against (VerifyLazyTargetScoring).
        private IReadOnlyList<WorldAiPathfinding.TargetPath> ScoreTargetsEagerly(
            ActionContext context,
            WorldPathMap pathMap,
            IReadOnlyList<WorldAiPathfinding.TargetPath> targetPaths,
            ScoringType scoring,
            WorldAiStackMemory stackMemory)
        {
            return scoring switch
            {
                ScoringType.Default =>
                [
                    .. EnumerateScoredTargets(context, pathMap, targetPaths)
                        .OrderByDescending(entry => entry.Score)
                        .Select(entry => entry.TargetPath)
                ],
                ScoringType.Ordered =>
                [
                    .. targetPaths
                        .OrderBy(targetPath => targetPath.Path.Cost)
                        .Take(1)
                ],
                ScoringType.Committed =>
                [
                    .. EnumerateScoredTargets(context, pathMap, targetPaths)
                        .OrderByDescending(entry => entry.TargetPath.Target == stackMemory.Target)
                        .ThenByDescending(entry => entry.Score)
                        .Select(entry => entry.TargetPath)
                ]
            };
        }

        private IEnumerable<(WorldAiPathfinding.TargetPath TargetPath, int Score)> EnumerateScoredTargets(
            ActionContext context,
            WorldPathMap pathMap,
            IReadOnlyList<WorldAiPathfinding.TargetPath> targetPaths)
        {
            WorldPlayer player = context.State.Players[context.Stack.OwnerId];
            WorldAiAttitudeDefinition attitude = Context.Engine.Definitions.GetAiAttitude(player.AiAttitude);
            WorldAiTargetInterestVisitor interestVisitor = new(attitude);
            WorldAiTargetInterestVisitor.Context interestContext = new(context.State, context.Stack.OwnerId);
            WorldAiTargetPriorityVisitor priorityVisitor = new();
            WorldAiTargetPriorityVisitor.Context priorityContext = new(context.State);
            StackStats stackStats = Context.Engine.UnitStats.GetWorldStackStats(context.Stack);

            foreach (WorldAiPathfinding.TargetPath targetPath in targetPaths)
            {
                int interest = targetPath.Target.Accept(interestVisitor, interestContext);
                int priority = targetPath.Target.Accept(priorityVisitor, priorityContext);
                PathTraversalCalculator.TraversalInfo traversal = Context.Pathfinding.GetTraversalInfo(context.State, context.Stack, targetPath.Path);
                BattleInfo? battleInfo = GetBattleInfo(
                    Context, context.State, context.Stack, targetPath.Target, targetPath.Position, traversal.Encounter);

                List<UtilityScore.Consideration> considerations =
                [
                    Considerations.TargetInterest(interest),
                    Considerations.TargetPriority(priority),
                    Considerations.TargetMoveCost(targetPath.Path.Cost, stackStats.MaxMovementPoints * MoveTurnLimit),
                    Considerations.RouteSafety(context, targetPath.Path),
                    Considerations.PowerPrefilter(battleInfo),
                    Considerations.TargetBattleOutcome(Context.Estimator, battleInfo),
                    Considerations.TargetSurvival(Context.Estimator, context, battleInfo),
                    Considerations.VitalStackSurvival(Context, context, pathMap, targetPath),
                    Considerations.ScenarioObjectiveTarget(context, targetPath.Target),
                    Considerations.ScenarioBlockedTarget(context, targetPath.Target)
                ];

                int score = UtilityScore.Combine(considerations);

                if (score > 0)
                {
                    yield return (targetPath, score);
                }
            }
        }
    }
}
