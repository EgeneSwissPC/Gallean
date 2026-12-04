namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner
{
    // Gallean Upgrade (AI speed): when set (tests, or env GALLEAN_AI_VERIFY_LAZY_SCORING=1 for whole games), every lazy
    // move-target scoring is also done eagerly like upstream and a different sequence throws.
    internal static bool VerifyLazyTargetScoring { get; set; } =
        Environment.GetEnvironmentVariable("GALLEAN_AI_VERIFY_LAZY_SCORING") == "1";

    private static long lazyTargetScoringChecks;

    internal static long LazyTargetScoringChecks => Interlocked.Read(ref lazyTargetScoringChecks);

    private sealed partial record MoveAction
    {
        private sealed record ScoredCandidate(WorldAiPathfinding.TargetPath TargetPath, int Score, BattleInfo? BattleInfo);

        // Gallean Upgrade (AI speed): upstream 996c763c added TargetBattleOutcome, an auto-resolved battle for every
        // scored move target (7x the scoring time on a 1024 map). TargetBattleOutcome, TargetSurvival and
        // VitalStackSurvival are flags (score 0 or MaxScore). A MaxScore factor leaves UtilityScore.Combine's rounded
        // product unchanged, and a 0 makes the score 0 (target dropped). So the score with those three set to Full is
        // the target's exact score when they pass, and the target is dropped when one fails. Candidates are ranked by
        // that score (same stable order and tie-breaks) and the costly flags run only as PlanScoredMove walks the
        // ranking. The estimator uses a FixedRandomProvider, so skipping estimates consumes no game randomness.
        private IEnumerable<WorldAiPathfinding.TargetPath> ScoreTargetsLazily(
            ActionContext context,
            WorldPathMap pathMap,
            IReadOnlyList<WorldAiPathfinding.TargetPath> targetPaths,
            ScoringType scoring,
            WorldAiStackMemory stackMemory)
        {
            WorldPlayer player = context.State.Players[context.Stack.OwnerId];
            WorldAiAttitudeDefinition attitude = Context.Engine.Definitions.GetAiAttitude(player.AiAttitude);
            WorldAiTargetInterestVisitor interestVisitor = new(attitude);
            WorldAiTargetInterestVisitor.Context interestContext = new(context.State, context.Stack.OwnerId);
            WorldAiTargetPriorityVisitor priorityVisitor = new();
            WorldAiTargetPriorityVisitor.Context priorityContext = new(context.State);
            StackStats stackStats = Context.Engine.UnitStats.GetWorldStackStats(context.Stack);
            List<ScoredCandidate> candidates = [];

            foreach (WorldAiPathfinding.TargetPath targetPath in targetPaths)
            {
                int interest = targetPath.Target.Accept(interestVisitor, interestContext);
                int priority = targetPath.Target.Accept(priorityVisitor, priorityContext);
                PathTraversalCalculator.TraversalInfo traversal = Context.Pathfinding.GetTraversalInfo(context.State, context.Stack, targetPath.Path);
                BattleInfo? battleInfo = GetBattleInfo(
                    Context, context.State, context.Stack, targetPath.Target, targetPath.Position, traversal.Encounter);

                // Same list and order as EnumerateScoredTargets, the three costly flags as Full.
                List<UtilityScore.Consideration> considerations =
                [
                    Considerations.TargetInterest(interest),
                    Considerations.TargetPriority(priority),
                    Considerations.TargetMoveCost(targetPath.Path.Cost, stackStats.MaxMovementPoints * MoveTurnLimit),
                    Considerations.RouteSafety(context, targetPath.Path),
                    Considerations.PowerPrefilter(battleInfo),
                    UtilityScore.Full,
                    UtilityScore.Full,
                    UtilityScore.Full,
                    Considerations.ScenarioObjectiveTarget(context, targetPath.Target),
                    Considerations.ScenarioBlockedTarget(context, targetPath.Target)
                ];

                int score = UtilityScore.Combine(considerations);

                if (score > 0)
                {
                    candidates.Add(new ScoredCandidate(targetPath, score, battleInfo));
                }
            }

            Func<ScoredCandidate, bool>? first = scoring is ScoringType.Committed
                ? candidate => candidate.TargetPath.Target == stackMemory.Target
                : null;

            IEnumerable<WorldAiPathfinding.TargetPath> ranked = WorldAiLazyRanking
                .Rank(candidates, candidate => candidate.Score, first, Passes)
                .Select(candidate => candidate.TargetPath);

            if (!VerifyLazyTargetScoring)
            {
                return ranked;
            }

            List<WorldAiPathfinding.TargetPath> lazy = [.. ranked];
            IReadOnlyList<WorldAiPathfinding.TargetPath> eager = ScoreTargetsEagerly(context, pathMap, targetPaths, scoring, stackMemory);

            if (!lazy.SequenceEqual(eager))
            {
                throw new InvalidOperationException(
                    $"Lazy move-target scoring differs from eager scoring for stack {context.Stack.Id}: " +
                    $"lazy [{string.Join(", ", lazy.Select(path => path.Target))}], eager [{string.Join(", ", eager.Select(path => path.Target))}].");
            }

            Interlocked.Increment(ref lazyTargetScoringChecks);

            return lazy;

            bool Passes(ScoredCandidate candidate)
            {
                return Considerations.TargetBattleOutcome(Context.Estimator, candidate.BattleInfo).Score > 0 &&
                    Considerations.TargetSurvival(Context.Estimator, context, candidate.BattleInfo).Score > 0 &&
                    Considerations.VitalStackSurvival(Context, context, pathMap, candidate.TargetPath).Score > 0;
            }
        }
    }
}
