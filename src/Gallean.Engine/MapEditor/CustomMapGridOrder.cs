namespace Gallean.Engine;

// Gallean Upgrade (v0.21.0 merge, decision Q1): upstream 1b0bc412 changed how scenario unit groups decode POS
// (GridPositionDecoder: 0 = front top, 1 = back top, ...). Editor maps saved before the merge wrote POS in the old
// order (p = line + 2 * flank, so 0 = front bottom), so their armies, garrisons, ruin guards and templates would load
// mirrored top <-> bottom. The writer marks maps in the new order with SRules GRID_ORDER = CurrentVersion; an editor
// map (S600-S899) without the marker is read in the old order, in the editor and in the game alike, and the next save
// rewrites it in the new order (so it is flipped exactly once).
internal static class CustomMapGridOrder
{
    public const int CurrentVersion = 1;

    // Raw POS index in the old encoding -> the index GridPositionDecoder decodes to the same slot.
    private static readonly int[] fromLegacy = BuildFromLegacy();

    public static bool IsLegacy(ScenarioDatabase scenarioDb, Db.ScenarioId scenarioId)
    {
        return CustomMapStore.IsCustomMapId(scenarioId.Value) &&
               IsLegacy(scenarioDb.ScenarioRulesByScenario[scenarioId].FirstOrDefault());
    }

    public static bool IsLegacy(Db.ScenarioRules? rules)
    {
        return rules?.GridOrder is not >= CurrentVersion;
    }

    public static GridPosition DecodeLegacy(int position)
    {
        return new GridPosition(position % GridPosition.LineCount, position / GridPosition.LineCount);
    }

    public static int FromLegacy(int position)
    {
        return position is >= 0 and < GridPosition.Count ? fromLegacy[position] : position;
    }

    public static IReadOnlyDictionary<Db.Id, Db.ScenarioUnitGroup> Upgrade(IReadOnlyDictionary<Db.Id, Db.ScenarioUnitGroup> groups, bool legacy)
    {
        return legacy ? groups.ToDictionary(pair => pair.Key, pair => Upgrade(pair.Value)) : groups;
    }

    public static Db.ScenarioUnitGroup Upgrade(Db.ScenarioUnitGroup group)
    {
        int[] positions = Upgrade([group.Pos0, group.Pos1, group.Pos2, group.Pos3, group.Pos4, group.Pos5]);

        return group with { Pos0 = positions[0], Pos1 = positions[1], Pos2 = positions[2], Pos3 = positions[3], Pos4 = positions[4], Pos5 = positions[5] };
    }

    public static Db.ScenarioStackTemplate Upgrade(Db.ScenarioStackTemplate template)
    {
        int[] positions = Upgrade([template.Position0, template.Position1, template.Position2, template.Position3, template.Position4, template.Position5]);

        return template with { Position0 = positions[0], Position1 = positions[1], Position2 = positions[2], Position3 = positions[3], Position4 = positions[4], Position5 = positions[5] };
    }

    public static Db.ScenarioStackTemplateModifier Upgrade(Db.ScenarioStackTemplateModifier modifier)
    {
        return modifier with { UnitPos = FromLegacy(modifier.UnitPos) };
    }

    // positions[p] = the unit index at raw position p; the result holds the same units at the new raw positions.
    private static int[] Upgrade(int[] positions)
    {
        int[] result = [.. Enumerable.Repeat(-1, GridPosition.Count)];

        for (int p = 0; p < GridPosition.Count; p++)
        {
            result[fromLegacy[p]] = positions[p];
        }

        return result;
    }

    private static int[] BuildFromLegacy()
    {
        int[] result = new int[GridPosition.Count];

        for (int p = 0; p < GridPosition.Count; p++)
        {
            GridPosition slot = DecodeLegacy(p);
            result[p] = Enumerable.Range(0, GridPosition.Count).Single(q => GridPositionDecoder.Decode(q) == slot);
        }

        return result;
    }
}
