namespace Gallean.Engine.Tests;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): the world map's army list numbers.
public sealed class WorldGetArmyListCommandTests
{
    private static readonly ItemDefinition Potion = Item("potion", ItemCategory.PotionHeal, new WorldResourceSet(100, 0, 0, 0, 0, 0));
    private static readonly ItemDefinition Talisman = Item("talisman", ItemCategory.Valuable, new WorldResourceSet(30, 0, 0, 20, 0, 0));
    private static readonly ItemDefinition Artifact = Item("artifact", ItemCategory.Jewel, new WorldResourceSet(250, 0, 50, 0, 0, 0));

    [Test]
    public void RowNumbersTest()
    {
        WorldMap map = TestHelpers.SimpleMap(8, 8);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map);
        WorldPlayer enemy = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Human, map);

        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints: 10, leadership: 5);
        UnitDefinition soldier = TestHelpers.SimpleUnitDefinition("soldier", maxHitpoints: 50, initiative: 40, damage: 10);
        UnitDefinition giant = TestHelpers.SimpleUnitDefinition("giant", maxHitpoints: 200, initiative: 30, damage: 30) with { IsLarge = true };

        // Leader 5, a living soldier, a dead soldier and a large unit (2 places): 1 + 1 + 1 + 2 = 5 of 5, 3 of 4 alive.
        WorldStack army = TestHelpers.SimpleStack(
                new WorldStackId("Army"),
                player.Id,
                new WorldPosition(1, 1),
                new UnitGrid<WorldUnit>.Builder()
                    .Place(TestHelpers.SimpleUnit(new WorldUnitId("leader"), leader), GridPosition.BackCenter, false)
                    .Place(TestHelpers.SimpleUnit(new WorldUnitId("alive"), soldier), GridPosition.BackTop, false)
                    .Place(TestHelpers.SimpleUnit(new WorldUnitId("dead"), soldier) with { Hitpoints = 0 }, GridPosition.FrontTop, false)
                    .Place(TestHelpers.SimpleUnit(new WorldUnitId("giant"), giant), GridPosition.FrontBottom, true)
                    .Build(),
                movementPoints: 10) with
            {
                // Two potions and a talisman in the bag, an artifact equipped: 2 * 100 + 30 + 250 gold, 50 rune, 20 life.
                Inventory = new WorldInventory(
                [
                    new WorldItem(new WorldItemId("potion1"), Potion.Id, Charges: null),
                    new WorldItem(new WorldItemId("potion2"), Potion.Id, Charges: null),
                    new WorldItem(new WorldItemId("talisman"), Talisman.Id, Charges: 3)
                ]),
                Equipment = LeaderEquipment.Empty.With(LeaderEquipmentSlot.Artifact1, new WorldItem(new WorldItemId("artifact"), Artifact.Id, Charges: null))
            };

        // A lone leader with nothing: 1 of 5, 1 of 1, no items.
        WorldStack scout = TestHelpers.SimpleStack(
            new WorldStackId("Scout"),
            player.Id,
            new WorldPosition(5, 5),
            new UnitGrid<WorldUnit>.Builder().Place(TestHelpers.SimpleUnit(new WorldUnitId("scout"), leader), GridPosition.FrontCenter, false).Build(),
            movementPoints: 10);

        // Somebody else's army isn't listed.
        WorldStack foreign = TestHelpers.SimpleStack(
            new WorldStackId("Foreign"),
            enemy.Id,
            new WorldPosition(6, 1),
            new UnitGrid<WorldUnit>.Builder().Place(TestHelpers.SimpleUnit(new WorldUnitId("foreign"), leader), GridPosition.FrontCenter, false).Build(),
            movementPoints: 10);

        (GameSession session, IEngineContext context) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(soldier)
            .WithDefinition(giant)
            .WithDefinition(Potion)
            .WithDefinition(Talisman)
            .WithDefinition(Artifact)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(enemy.LordId, enemy.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithPlayer(enemy)
            .WithStack(army)
            .WithStack(scout)
            .WithStack(foreign)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .BuildSession();

        ICommandResult<WorldCommandError, WorldEvent, WorldGetArmyListCommand.Result> result =
            new WorldGetArmyListCommand(player.Id).Execute(session.World.State, context);

        Assert.That(result.Failed, Is.False);
        Assert.That(result.Data.Armies, Is.EqualTo(new[]
        {
            new WorldGetArmyListCommand.Army(army.Id, 5, 5, 3, 4, new WorldResourceSet(480, 0, 50, 20, 0, 0)),
            new WorldGetArmyListCommand.Army(scout.Id, 1, 5, 1, 1, WorldResourceSet.Empty)
        }));
    }

    private static ItemDefinition Item(string id, ItemCategory category, WorldResourceSet value)
    {
        return new ItemDefinition(
            new ItemDefinitionId(id),
            new GlobalTextId("name"),
            new GlobalTextId("desc"),
            category,
            value,
            EquipmentModifierId: null,
            EquipmentAttackId: null,
            Effect: null,
            AnimationUnitId: null);
    }
}
