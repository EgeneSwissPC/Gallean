using Gallean.Common;

namespace Gallean.Engine;

public sealed record WorldCastSpellCommand(
    WorldSpellDefinitionId SpellId,
    WorldSpellTarget? Target) : IWorldCommand<Empty>
{
    /// <summary>
    /// Gallean Upgrade (large maps): cast a summon spell as an upgrade ceremony on the caster's own land. Costs
    /// <see cref="GlobalVariables.UpgradeCeremonyCostMultiplier"/> times the casting cost once, uses up one cast of the
    /// spell, and the army is a plain neutral (docs/upgrade-ceremony.md).
    /// </summary>
    public bool IsUpgradeCeremony { get; init; }

    public WorldCommandResult Execute(WorldState state, IEngineContext context)
    {
        WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;
        WorldPlayer player = state.CurrentPlayer;

        SpellCalculator.CastInfo? castInfo = IsUpgradeCeremony
            ? SpellCalculator.GetCeremonyCastInfo(SpellId, state, player, context)
            : SpellCalculator.GetSpellCastInfo(SpellId, player, context);

        if (castInfo is null)
        {
            return WorldCommandResult.Fail(
                player.Spellbook.Acquired.Contains(SpellId) ? WorldCommandError.CeremonyNotAvailable : WorldCommandError.SpellNotKnown);
        }

        if (castInfo.Error is not null)
        {
            return WorldCommandResult.Fail(castInfo.Error.Value);
        }

        WorldSpellDefinition definition = context.Definitions.GetSpell(SpellId);
        WorldResourceSet cost = castInfo.Cost;

        if (IsUpgradeCeremony &&
            (Target is null || !state.Map.IsValidPosition(Target.Center) ||
             !OwnLandVisionCalculator.IsOwnLand(state, player, Target.Center)))
        {
            return WorldCommandResult.Fail(WorldCommandError.CeremonyNotOwnLand);
        }

        if (!SpellTargetCalculator.IsTargetValid(state, player, definition, Target))
        {
            return WorldCommandResult.Fail(WorldCommandError.SpellTargetInvalid);
        }

        if (SpellTargetCalculator.IsTargetConcealed(state, playerId, Target))
        {
            return WorldCommandResult.Fail(WorldCommandError.SpellTargetConcealed);
        }

        WorldCommandResult checkResult = WorldSpellEffectResolver.Resolve(state, context, playerId, Target, definition, IsUpgradeCeremony);
        if (checkResult.Failed)
        {
            return WorldCommandResult.Fail(checkResult.Error.Value);
        }

        return WorldCommandResult.Success(
            Empty.Value,
            [new WorldSpellCastEvent(playerId, SpellId, Target, cost, WorldSpellCastSource.Player) { IsUpgradeCeremony = IsUpgradeCeremony }]);
    }
}
