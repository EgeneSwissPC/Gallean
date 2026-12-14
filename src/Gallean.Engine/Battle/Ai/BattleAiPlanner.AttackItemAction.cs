namespace Gallean.Engine;

internal sealed partial class BattleAiPlanner
{
    private sealed record AttackItemAction(IEngineContext Context, int Priority) : AbstractAction(Context, Priority)
    {
        private const int MaxPowerPercent = 70;

        private BattleAiEstimator BattleEstimator { get; } = new(Context);
        private WorldAiEstimator WorldEstimator { get; } = new(Context);
        private BattleAiTargetProvider TargetProvider { get; } = new(Context);

        // Gallean Upgrade (v0.21.0 merge, decision Q6): a designed battle AI's target preferences and protect-the-leader
        // steer orb and talisman targets the same way as attack targets (AttackAction); Classic = upstream's scores.
        public BattleAiProfile Profile { get; init; } = BattleAiProfile.Classic;

        public override BattleAiActionPlan? Plan(BattleState state, BattleUnit unit)
        {
            (int Score, BattleUseItemCommand Command)? best = null;
            BattleAiPreferences? preferences = Profile.HasTargetPreferences || Profile.ProtectLeader ? new BattleAiPreferences(Context, Profile, state, unit) : null;

            foreach ((BattleAttackTarget target, BattleItem item) in TargetProvider.GetItemTargets(state, unit))
            {
                ItemDefinition itemDefinition = Context.Definitions.GetItem(item.ItemId);

                if (itemDefinition.Effect is AttackItemEffect effect)
                {
                    UnitAttackDefinition attack = Context.Definitions.GetAttack(effect.AttackId);
                    AttackScorer.Context scorerContext = new(Context, BattleEstimator, state, unit, attack);
                    int score = UtilityScore.Combine([Target(target, scorerContext), Outmatched(state, unit.Side)]);

                    if (preferences is not null && score > 0 && target is BattleAttackUnitTarget unitTarget)
                    {
                        score = preferences.Apply(score, state.GetUnit(unitTarget.UnitId), attack);
                    }

                    if (score > 0 && (best is null || score > best.Value.Score))
                    {
                        best = (score, new BattleUseItemCommand(unit.Id, item.Slot, target));
                    }
                }
            }

            if (best is null)
            {
                return null;
            }
            else
            {
                return MakePlan(best.Value.Score, best.Value.Command);
            }
        }

        private static UtilityScore.Consideration Target(BattleAttackTarget target, AttackScorer.Context scorerContext)
        {
            return UtilityScore.Of(AttackScorer.Score(target, scorerContext));
        }

        private UtilityScore.Consideration Outmatched(BattleState state, BattleSide side)
        {
            WorldAiEstimator.PowerEstimate estimate = WorldEstimator.EstimatePower(state);

            return UtilityScore.Flag(!estimate.AtLeast(side, MaxPowerPercent));
        }
    }
}
