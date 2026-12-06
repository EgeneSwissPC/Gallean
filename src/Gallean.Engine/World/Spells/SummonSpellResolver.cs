using Gallean.Common;

namespace Gallean.Engine;

internal sealed class SummonSpellResolver : IWorldSpellResolver<WorldSummonStackSpellEffect>, IStaticInstance<SummonSpellResolver>
{
    public WorldCommandResult Resolve(
        WorldState state,
        IEngineContext context,
        WorldPlayerId? casterId,
        WorldSpellTarget? target,
        WorldSpellDefinition spell,
        WorldSummonStackSpellEffect effect)
    {
        return Resolve(state, context, casterId, target, spell, effect, isUpgradeCeremony: false);
    }

    /// <summary>
    /// Gallean Upgrade: with <paramref name="isUpgradeCeremony"/> the army is a plain neutral that stands where it
    /// appears forever (neutral owner, Stand order, no upkeep, no expiry), and it must appear on the caster's own land.
    /// </summary>
    public WorldCommandResult Resolve(
        WorldState state,
        IEngineContext context,
        WorldPlayerId? casterId,
        WorldSpellTarget? target,
        WorldSpellDefinition spell,
        WorldSummonStackSpellEffect effect,
        bool isUpgradeCeremony)
    {
        if (target is null)
        {
            return WorldCommandResult.Fail(WorldCommandError.SpellTargetInvalid);
        }

        UnitDefinition unitDefinition = context.Definitions.GetUnit(effect.Unit);
        WorldPosition? tile = SpellTargetCalculator.FindSummonTarget(state, target, unitDefinition);

        if (tile is null)
        {
            WorldMovementCalculator.MovementProfile movementProfile = new(
                unitDefinition.MoveAbility,
                unitDefinition.IsWaterOnly,
                IsLeaderDead: false,
                IsThief: false,
                IsIllusion: unitDefinition.Category == UnitCategory.Illusion,
                IsRodPlanter: false);

            if (state.Map.IsValidPosition(target.Center) &&
                WorldMovementCalculator.IsPassable(state.Map, target.Center, movementProfile))
            {
                return WorldCommandResult.Fail(WorldCommandError.TargetOccupied);
            }
            else
            {
                return WorldCommandResult.Fail(WorldCommandError.SpellTargetInvalid);
            }
        }

        if (isUpgradeCeremony &&
            (casterId is null || !OwnLandVisionCalculator.IsOwnLand(state, state.Players[casterId.Value], tile.Value)))
        {
            return WorldCommandResult.Fail(WorldCommandError.CeremonyNotOwnLand);
        }

        WorldStackBuilder stackBuilder = new WorldStackBuilder(context.Definitions)
            .PlaceUnit(
                new WorldUnit(
                    WorldCommandHelpers.GenerateUnitIds(state).First(),
                    effect.Unit,
                    unitDefinition.MaxHitpoints,
                    0,
                    unitDefinition.Level,
                    [],
                    Name: null,
                    IsTypeLocked: false),
                GridPosition.FrontCenter);

        if (!stackBuilder.TryBuild(out UnitGrid<WorldUnit>? units, out WorldCommandError? error))
        {
            return WorldCommandResult.Fail(error.Value);
        }

        WorldPlayerId? racePlayerId = FindPlayerId(state, unitDefinition.Race);
        WorldPlayerId ownerId;

        if (isUpgradeCeremony)
        {
            ownerId = WorldCommandHelpers.GetNeutralPlayerId(state);
        }
        else if (casterId is not null)
        {
            ownerId = casterId.Value;
        }
        else if (racePlayerId is not null)
        {
            ownerId = racePlayerId.Value;
        }
        else
        {
            ownerId = WorldCommandHelpers.GetNeutralPlayerId(state);
        }

        int? expirationTurn;
        WorldResourceSet? summonUpkeep = null;

        if (isUpgradeCeremony)
        {
            // A ceremony army has no link to the caster: it never expires and costs nothing per turn.
            expirationTurn = null;
        }
        else if (LargeMapRules.AppliesTo(state.Map))
        {
            // Large maps: the army stays as long as its owner pays the casting cost again every turn.
            expirationTurn = null;
            summonUpkeep = spell.CastingCost;
        }
        else if (unitDefinition.Lifetime is not null)
        {
            expirationTurn = state.TurnInfo.TurnNumber + unitDefinition.Lifetime.Value;
        }
        else
        {
            expirationTurn = null;
        }

        WorldStack stack = new(
            WorldCommandHelpers.GenerateStackId(state),
            ownerId,
            tile.Value,
            WorldStackDirection.South,
            units,
            unitDefinition.MovementPoints ?? 0,
            Inventory: WorldInventory.Empty,
            LeaderEquipment.Empty,
            WorldCommandHelpers.GetPlayerSubraceId(state, ownerId),
            context.Globals.AiDefaultPriority,
            AiIgnore: false,
            Concealed: false,
            isUpgradeCeremony ? WorldStackOrder.Stand.Instance : WorldStackOrder.Normal.Instance,
            expirationTurn,
            PendingLeaderUpgrades: 0,
            BattlesWon: 0,
            SourceTemplateId: null)
        {
            SummonUpkeep = summonUpkeep
        };

        return WorldCommandResult.Success(
            Empty.Value,
            [
                new WorldStackCreatedEvent(stack, WorldResourceSet.Empty),
                new WorldScenarioCheckEvent(new ScenarioEventStackCreatedTrigger(stack.Id), [])
            ]);
    }

    private static WorldPlayerId? FindPlayerId(WorldState state, WorldRace race)
    {
        foreach (WorldPlayer player in state.Players.Values)
        {
            if (player.Race == race)
            {
                return player.Id;
            }
        }

        return null;
    }
}
