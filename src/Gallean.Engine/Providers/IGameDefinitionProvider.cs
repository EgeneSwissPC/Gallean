using System.Collections.Immutable;

namespace Gallean.Engine;

public interface IGameDefinitionProvider
{
    ModId? ModId { get; }

    UnitDefinition GetUnit(UnitDefinitionId id);
    UnitDefinition? TryGetUnit(UnitDefinitionId id);
    UnitAttackDefinition GetAttack(UnitAttackDefinitionId id);
    UnitAttackSourceDefinition GetAttackSource(UnitAttackSource source);
    ImmutableArray<UnitUpgradeDefinition> GetUnitUpgrades(UnitDefinitionId id);
    UnitDynamicUpgradeDefinition GetUnitDynamicUpgrade(UnitDefinitionId id);
    LordDefinition GetLord(LordDefinitionId id);
    ImmutableArray<LeaderUpgradeDefinition> GetLeaderUpgrades(LordDefinitionId id);
    UnitModifierDefinition GetUnitModifier(UnitModifierDefinitionId id);
    ItemDefinition GetItem(ItemDefinitionId id);
    WorldCityDefinition GetCity(WorldCityDefinitionId id);
    WorldLandmarkDefinition GetLandmark(WorldLandmarkDefinitionId id);
    WorldPlayerBuildingDefinition GetPlayerBuilding(WorldPlayerBuildingDefinitionId id);
    WorldAiAttitudeDefinition GetAiAttitude(WorldAiAttitudeType type);
    WorldRaceDefinition GetRace(WorldRace race);
    WorldSpellDefinition GetSpell(WorldSpellDefinitionId id);
    WorldThiefActionDefinition GetThiefAction(WorldThiefActionType type);
    WorldThiefActionDefinition? TryGetThiefAction(WorldThiefActionType type);
    ScenarioScriptModuleDefinition? TryGetScenarioScriptModule(string name);
    IReadOnlyDictionary<WorldSpellDefinitionId, WorldResourceSet> GetSpellResearchCosts(WorldRace race);

    // Gallean Upgrade (neutral economy): every unit of the neutral race, in data order. Providers without the data
    // (test providers) offer none.
    ImmutableArray<UnitDefinition> GetNeutralUnits() => [];

    // Gallean Upgrade (shop restock): every item definition, in item ID order. Providers without the data offer none.
    ImmutableArray<ItemDefinition> GetItems() => [];

    // Gallean Upgrade (tower restock): every spell definition, in spell ID order. Providers without the data offer none.
    ImmutableArray<WorldSpellDefinition> GetSpells() => [];
}
