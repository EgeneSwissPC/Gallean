namespace Gallean.Engine;

// Gallean Upgrade, courier leader phase 2b (docs/courier-leader.md): our AIs (WorldAiProfile.MaxCouriers > 0) play a
// Courier army as a scout. It still runs the Normal order's actions (explore, villages, ruins, bags, enemy armies),
// but a battle counts only when it is a near-certain win, it treats every hostile army that could beat it as a
// threat (not only the human player's, as Classic does): its moves avoid ending a turn where such an army can reach
// it, and when no safe move is left it pulls back to an own city (MoveAction.PlanRetreat).
// Classic never hires a Courier (MaxCouriers 0), so none of this runs for Classic.
internal static class WorldAiCourierScout
{
    // Decision taken without asking: a scout attacks only with at least twice the defender's estimated power AND an
    // auto-resolve estimate where it wins, its leader lives and no unit dies. Targets with no defenders always pass.
    public const int AttackPowerPercent = 200;

    // Decision taken without asking: a hostile army counts as a threat when the scout has less than its power
    // (below 100 %), i.e. every army at least as strong as the scout. Neutral armies on the Stand order never move
    // and are left out.
    public const int ThreatPowerPercent = 100;

    // The scout role: an army of a playable race on the Normal order led by a Courier, for a profile with Couriers.
    public static bool IsScout(WorldAiProfile profile, WorldState state, WorldStack stack, IGameDefinitionProvider definitions)
    {
        if (profile.MaxCouriers <= 0 || stack.Order is not WorldStackOrder.Normal ||
            !WorldHelpers.IsRacePlayable(state.Players[stack.OwnerId].Race))
        {
            return false;
        }

        (WorldUnit leader, _, UnitDefinition leaderDefinition) = stack.GetLeader(definitions);

        return leader.IsAlive &&
               leaderDefinition.Category is not (UnitCategory.Summon or UnitCategory.Illusion) &&
               leaderDefinition.LeaderCategory == UnitLeaderCategory.Courier;
    }

    // True when the scout may start this battle (see AttackPowerPercent).
    public static bool IsCertainWin(WorldAiEstimator estimator, WorldAiEstimator.PowerEstimate power, BattleState battle)
    {
        if (power.Defender <= 0)
        {
            return true;
        }

        if (!power.AtLeast(BattleSide.Attacker, AttackPowerPercent))
        {
            return false;
        }

        WorldAiEstimator.BattleEstimate estimate = estimator.EstimateBattle(battle);

        return estimate is { IsWinner: true, IsLeaderAlive: true, UnitsLost: 0 };
    }
}
