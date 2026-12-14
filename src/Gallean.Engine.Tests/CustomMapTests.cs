using System.Collections.Immutable;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

public sealed class CustomMapTests
{
    private GlobalDatabase globalDb = null!;
    private CampaignDatabase campaignDb = null!;
    private IGameDefinitionProvider definitions = null!;
    private string mapsDirectory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        globalDb = GlobalDatabaseLoader.Load(GameDataCommon.Path);
        campaignDb = CampaignDatabaseLoader.Load(GameDataCommon.Path);
        definitions = new GameDefinitionProvider(globalDb, modId: null);
    }

    [SetUp]
    public void SetUp()
    {
        mapsDirectory = Path.Combine(Path.GetTempPath(), "gallean-custom-maps-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(mapsDirectory))
        {
            Directory.Delete(mapsDirectory, recursive: true);
        }
    }

    private static CustomMap CreateMap(int size = 48)
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Test map", size, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Elf]);
        Random random = new(1);

        map.Paint(new WorldPosition(24, 24), 4, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(10, 30), 2, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(36, 10), 1, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(40, 40), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(30, 36), 2, CustomMapBrush.Land, WorldMapTerrain.Undead, random);
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Elf, new WorldPosition(38, 4)), Is.Null);

        return map;
    }

    [Test]
    public void PaintTest()
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Paint", 32, WorldMapTerrain.Neutral, [WorldRace.Dwarf]);
        Random random = new(1);

        Assert.That(map.Paint(new WorldPosition(10, 10), 1, CustomMapBrush.Water, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(map.GetCell(new WorldPosition(10, 10)).Terrain, Is.EqualTo(WorldMapTerrain.Water));
        Assert.That(map.GetCell(new WorldPosition(11, 10)).Terrain, Is.EqualTo(WorldMapTerrain.Water));
        Assert.That(map.GetCell(new WorldPosition(12, 12)).Terrain, Is.EqualTo(WorldMapTerrain.Neutral));

        // Forests and mountains are not placed on water.
        Assert.That(map.Paint(new WorldPosition(10, 10), 0, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.Paint(new WorldPosition(10, 10), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.False);

        Assert.That(map.Paint(new WorldPosition(20, 20), 1, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(map.Mountains, Has.Count.EqualTo(1));
        Assert.That(map.Mountains[0].Footprint, Is.EqualTo(new WorldFootprint(new WorldPosition(19, 19), 3, 3)));
        Assert.That(map.GetCell(new WorldPosition(21, 21)).Feature, Is.EqualTo(WorldMapFeature.Mountain));

        // Clearing any tile of a mountain removes the whole mountain.
        Assert.That(map.Paint(new WorldPosition(19, 19), 0, CustomMapBrush.Clear, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(map.Mountains, Is.Empty);
        Assert.That(map.GetCell(new WorldPosition(21, 21)).Feature, Is.EqualTo(WorldMapFeature.None));

        // Land turns water back into (race) land.
        Assert.That(map.Paint(new WorldPosition(10, 10), 0, CustomMapBrush.Land, WorldMapTerrain.Dwarf, random), Is.True);
        Assert.That(map.GetCell(new WorldPosition(10, 10)).Terrain, Is.EqualTo(WorldMapTerrain.Dwarf));
    }

    [Test]
    public void CapitalTest()
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Capital", 32, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Undead]);
        Random random = new(1);

        Assert.That(map.Validate(), Has.Count.EqualTo(2));
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(30, 30)), Is.EqualTo(CustomMapPlacementError.OutsideMap), "Capital outside the map.");
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(2, 2)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Undead, new WorldPosition(4, 4)), Is.EqualTo(CustomMapPlacementError.Blocked), "Overlaps the human capital.");
        Assert.That(map.PlaceCapital(WorldRace.Elf, new WorldPosition(20, 20)), Is.EqualTo(CustomMapPlacementError.UnknownOwner), "Elves are not on this map.");
        Assert.That(map.PlaceCapital(WorldRace.Undead, new WorldPosition(20, 20)), Is.Null);
        Assert.That(map.Validate(), Is.Empty);
        Assert.That(map.GetCell(new WorldPosition(4, 4)).Terrain, Is.EqualTo(WorldMapTerrain.Human));

        // Capitals are protected from painting.
        Assert.That(map.Paint(new WorldPosition(4, 4), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.GetCell(new WorldPosition(4, 4)).Terrain, Is.EqualTo(WorldMapTerrain.Human));

        // Moving a capital keeps one capital per player.
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(10, 2)), Is.Null);
        Assert.That(map.Players.Single(player => player.Race == WorldRace.Human).Capital, Is.EqualTo(new WorldPosition(10, 2)));
    }

    [Test]
    public void SaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        store.Save(map);

        Assert.That(store.List(), Is.EqualTo(new[] { new CustomMapInfo("S600SC0000", "Test map", 48, PlayerCount: 2) }));

        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables());
        WorldState state = scenario.State;

        Assert.That(state.Map.Width, Is.EqualTo(48));
        Assert.That(state.Map.Cells, Is.EqualTo(map.Cells));
        Assert.That(state.Mountains.Values.Select(mountain => (mountain.Id.Value, mountain.Footprint)), Is.EquivalentTo(map.Mountains.Select(mountain => (mountain.Id, mountain.Footprint))));
        Assert.That(state.Players.Values.Select(player => player.Race), Is.EqualTo(new[] { WorldRace.Neutral, WorldRace.Human, WorldRace.Elf }));

        WorldCapital[] capitals = [.. state.Fortifications.Values.OfType<WorldCapital>()];
        Assert.That(capitals.Select(capital => capital.Footprint.TopLeft), Is.EquivalentTo(new[] { new WorldPosition(4, 4), new WorldPosition(38, 4) }));
        Assert.That(capitals.All(capital => !capital.Garrison.IsEmpty), Is.True, "Capitals have their guardian.");
        Assert.That(state.Stacks.Values.Count(stack => capitals.Any(capital => capital.Footprint.Contains(stack.Position))), Is.EqualTo(2), "Each capital has a leader stack.");

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Name, Is.EqualTo(map.Name));
        Assert.That(reopened.Cells, Is.EqualTo(map.Cells));
        Assert.That(reopened.Mountains, Is.EquivalentTo(map.Mountains));
        Assert.That(reopened.Players, Is.EqualTo(map.Players));
    }

    [Test]
    public void PlayTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        // The quest list starts a new game like this: the chosen race becomes the human player.
        ScenarioConfiguration configuration = new([new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")], WorldDifficulty.Average, Leader: null);
        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Create(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals, configuration);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        GameSession session = new(context, scenario.State);

        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        Assert.That(session.World.State.Players.Values.Single(player => player.Race == WorldRace.Human).IsAi, Is.False);

        // Let the AI play both sides for a few turns.
        WorldState aiState = session.World.State with
        {
            Players = session.World.State.Players.SetItems(session.World.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = true })))
        };
        GameSession aiSession = new(context, aiState);
        TestWorldAiRunner runner = new(aiSession, context);

        for (int i = 0; i < 9; i++)
        {
            runner.PlayTurn();
        }

        Assert.That(aiSession.World.State.TurnInfo.TurnNumber, Is.GreaterThanOrEqualTo(3));
    }

    [Test]
    public void LargeMapTest()
    {
        CustomMap map = CustomMap.Create("S601SC0000", "Large", 300, WorldMapTerrain.Water, [WorldRace.Dwarf]);
        map.Paint(new WorldPosition(290, 290), 5, CustomMapBrush.Land, WorldMapTerrain.Neutral, new Random(1));
        map.PlaceCapital(WorldRace.Dwarf, new WorldPosition(286, 286));
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        WorldState state = store.BuildPreview(map, definitions).State;

        Assert.That(state.Map.Width, Is.EqualTo(300));
        Assert.That(state.Map.Cells, Is.EqualTo(map.Cells));
        Assert.That(Directory.EnumerateDirectories(mapsDirectory).Select(Path.GetFileName), Is.EquivalentTo(new[] { "S601SC0000", ".preview" }));
        Assert.That(Directory.EnumerateFileSystemEntries(Path.Combine(mapsDirectory, ".preview")), Is.Empty);
    }

    [Test]
    public void IdsTest()
    {
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        Assert.That(store.NextId(), Is.EqualTo("S600SC0000"));
        store.Save(CreateMap());
        Assert.That(store.NextId(), Is.EqualTo("S601SC0000"));
        Assert.That(CustomMapStore.IsCustomMapId("S600SC0000"), Is.True);
        Assert.That(CustomMapStore.IsCustomMapId("S216SC0000"), Is.False);

        store.Delete("S600SC0000");
        Assert.That(store.List(), Is.Empty);
        Assert.That(store.NextId(), Is.EqualTo("S600SC0000"));
    }

    [Test]
    public void ApplyTerrainTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        WorldState before = store.BuildPreview(map, definitions).State;
        Random random = new(2);

        map.Paint(new WorldPosition(20, 40), 3, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(24, 24), 1, CustomMapBrush.Land, WorldMapTerrain.Heretic, random);
        map.Paint(new WorldPosition(36, 10), 0, CustomMapBrush.Clear, WorldMapTerrain.Neutral, random);
        map.PlaceResource(new WorldPosition(14, 20), WorldResourceType.Gold);
        map.PlaceResource(new WorldPosition(16, 20), WorldResourceType.RuneMana);

        WorldState applied = CustomMapStore.ApplyTerrain(before, map);
        WorldState rebuilt = store.BuildPreview(map, definitions).State;

        Assert.That(applied.Map, Is.EqualTo(rebuilt.Map));
        Assert.That(applied.Mountains, Is.EqualTo(rebuilt.Mountains));
        Assert.That(applied.Fortifications, Is.EqualTo(rebuilt.Fortifications));
        Assert.That(applied.ResourceNodes, Is.EqualTo(rebuilt.ResourceNodes));
        Assert.That(applied.ResourceNodes, Has.Count.EqualTo(2));
    }

    [Test]
    public void QuestListTest()
    {
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        ScenarioDatabaseIndex bundled = ScenarioDatabaseLoader.LoadIndex(GameDataCommon.Path);

        Assert.That(store.MergeInto(bundled), Is.SameAs(bundled));

        store.Save(CreateMap());
        ScenarioDatabaseIndex merged = store.MergeInto(bundled);
        IReadOnlyList<ScenarioCampaign> campaigns = ScenarioLoader.EnumerateCampaigns(GlobalDatabaseLoader.LoadIndex(GameDataCommon.Path), merged, campaignDb);
        ScenarioCampaign skirmish = campaigns.Single(campaign => campaign.IsSkirmish);
        ScenarioMetadata custom = skirmish.Scenarios.Last();

        Assert.That(custom.Id, Is.EqualTo(new ScenarioId("S600SC0000")));
        Assert.That(custom.MapSize, Is.EqualTo(48));
        Assert.That(custom.PlayableRaces.Select(race => race.Race), Is.EquivalentTo(new[] { WorldRace.Human, WorldRace.Elf }));
        Assert.That(skirmish.Scenarios.Count, Is.EqualTo(ScenarioLoader.EnumerateCampaigns(GlobalDatabaseLoader.LoadIndex(GameDataCommon.Path), bundled, campaignDb).Single(campaign => campaign.IsSkirmish).Scenarios.Count + 1));
    }

    private IReadOnlyList<UnitDefinition> Units => new CustomMapStore(mapsDirectory, globalDb, campaignDb).ListUnits(definitions);

    private CustomMapUnit FindUnit(Func<UnitDefinition, bool> predicate)
    {
        return CustomMapUnit.From(Units.Where(predicate).OrderBy(unit => unit.Id.Value, StringComparer.Ordinal).First());
    }

    private CustomMapUnit NeutralLeader => FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Neutral, IsLarge: false, Leadership: >= 4 });
    private CustomMapUnit NeutralSoldier => FindUnit(unit => unit is { Category: UnitCategory.Soldier, Race: WorldRace.Neutral, IsLarge: false });
    private CustomMapUnit LargeSoldier => FindUnit(unit => unit is { Category: UnitCategory.Soldier, Race: WorldRace.Neutral, IsLarge: true });
    private CustomMapUnit HumanLeader => FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Human, IsLarge: false });
    private CustomMapUnit SeaLeader => FindUnit(unit => unit is { Category: UnitCategory.Leader, IsWaterOnly: true, IsLarge: false });
    private CustomMapUnit SeaSoldier => FindUnit(unit => unit is { Category: UnitCategory.Soldier, Subrace: WorldSubraceType.NeutralWater, IsLarge: false });

    private static CustomMapUnit?[] Slots(params (GridPosition Position, CustomMapUnit Unit)[] units)
    {
        CustomMapUnit?[] slots = new CustomMapUnit?[GridPosition.Count];

        foreach ((GridPosition position, CustomMapUnit unit) in units)
        {
            slots[position.ToIndex()] = unit;
        }

        return slots;
    }

    [Test]
    public void StackRulesTest()
    {
        CustomMap map = CreateMap();
        CustomMapUnit?[] guard = Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.BackCenter, NeutralSoldier));

        Assert.That(CustomMapStack.ValidateSlots(guard), Is.Null);
        Assert.That(CustomMapStack.ValidateSlots(Slots((GridPosition.FrontCenter, NeutralSoldier))), Is.EqualTo(CustomMapStackError.NoLeader));
        Assert.That(CustomMapStack.ValidateSlots(Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.FrontTop, HumanLeader))), Is.EqualTo(CustomMapStackError.MultipleLeaders));
        Assert.That(CustomMapStack.ValidateSlots(Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.BackTop, LargeSoldier))), Is.EqualTo(CustomMapStackError.InvalidSlot), "Large units stand in the front slot.");
        Assert.That(CustomMapStack.ValidateSlots(Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.FrontTop, LargeSoldier), (GridPosition.BackTop, NeutralSoldier))), Is.EqualTo(CustomMapStackError.InvalidSlot), "A large unit fills both lines.");

        CustomMapUnit?[] full = [.. Enumerable.Repeat<CustomMapUnit?>(NeutralSoldier, GridPosition.Count)];
        full[GridPosition.FrontCenter.ToIndex()] = HumanLeader with { Leadership = 3 };
        Assert.That(CustomMapStack.ValidateSlots(full), Is.EqualTo(CustomMapStackError.LeadershipExceeded));

        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, guard).Error, Is.Null);
        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, guard).Error, Is.EqualTo(CustomMapStackError.Occupied));
        Assert.That(map.Clone().PlaceStack(new WorldPosition(24, 24), WorldRace.Neutral, guard).Error, Is.Null, "Water: the army sails in a boat.");
        Assert.That(map.PlaceStack(new WorldPosition(5, 5), WorldRace.Neutral, guard).Error, Is.EqualTo(CustomMapStackError.Blocked), "Capital.");
        Assert.That(map.PlaceStack(new WorldPosition(21, 40), WorldRace.Dwarf, guard).Error, Is.EqualTo(CustomMapStackError.UnknownOwner));
        Assert.That(map.PlaceStack(new WorldPosition(60, 40), WorldRace.Neutral, guard).Error, Is.EqualTo(CustomMapStackError.OutsideMap));

        // Armies block mountains under them (water is fine: they sail), and capitals cannot be moved onto them.
        Random random = new(1);
        map.Paint(new WorldPosition(20, 40), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random);
        Assert.That(map.GetCell(new WorldPosition(20, 40)), Is.EqualTo(new WorldMapCell(WorldMapTerrain.Neutral, WorldMapFeature.None, new WorldObjectVariant(0))));
        map.Paint(new WorldPosition(20, 40), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        Assert.That(map.GetCell(new WorldPosition(20, 40)).Terrain, Is.EqualTo(WorldMapTerrain.Water));
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(18, 38)), Is.EqualTo(CustomMapPlacementError.Occupied));

        int id = map.Stacks.Single().Id;
        Assert.That(map.UpdateStack(id, WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))), Is.Null);
        Assert.That(map.Stacks.Single().Owner, Is.EqualTo(WorldRace.Human));
        Assert.That(map.RemoveStack(id), Is.True);
        Assert.That(map.Stacks, Is.Empty);
    }

    [Test]
    public void StackSaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, Slots((GridPosition.BackCenter, NeutralLeader), (GridPosition.FrontTop, LargeSoldier), (GridPosition.FrontBottom, NeutralSoldier))).Error, Is.Null);
        Assert.That(map.PlaceStack(new WorldPosition(12, 6), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.Null);
        store.Save(map);

        WorldState state = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldStack guard = state.Stacks.Values.Single(stack => stack.Position == new WorldPosition(20, 40));
        WorldStack human = state.Stacks.Values.Single(stack => stack.Position == new WorldPosition(12, 6));

        Assert.That(state.Players[guard.OwnerId].Race, Is.EqualTo(WorldRace.Neutral));
        Assert.That(state.Players[human.OwnerId].Race, Is.EqualTo(WorldRace.Human));
        Assert.That(guard.Units[GridPosition.BackCenter]!.DefinitionId, Is.EqualTo(NeutralLeader.TypeId));
        Assert.That(guard.Units[GridPosition.FrontTop]!.DefinitionId, Is.EqualTo(LargeSoldier.TypeId));
        Assert.That(guard.Units[GridPosition.BackTop], Is.SameAs(guard.Units[GridPosition.FrontTop]), "The large unit fills both lines.");
        Assert.That(guard.Units[GridPosition.FrontBottom]!.DefinitionId, Is.EqualTo(NeutralSoldier.TypeId));
        Assert.That(guard.GetLeader(definitions).Unit.DefinitionId, Is.EqualTo(NeutralLeader.TypeId));

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Stacks, Is.EquivalentTo(map.Stacks));
        Assert.That(reopened.Players, Is.EqualTo(map.Players), "Capital garrisons are not read back as armies.");
    }

    // v0.21.0 merge (decision Q1): a unit in a top slot stays on top from the editor to the game and back. The saved
    // POS follows upstream's GridPositionDecoder (POS 0 = front top), and the map is marked with SRules GRID_ORDER.
    [Test]
    public void GridOrderEditorGameEditorRoundTripTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        CustomMapUnit?[] slots = Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.FrontTop, NeutralSoldier), (GridPosition.BackBottom, NeutralSoldier));

        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, slots).Error, Is.Null);
        store.Save(map);

        Db.ScenarioRules rules = DbTableFile.Read<Db.ScenarioRules>(Path.Combine(mapsDirectory, map.Id, "SRules.json")).Single();
        Assert.That(rules.GridOrder, Is.EqualTo(CustomMapGridOrder.CurrentVersion));
        Assert.That(File.ReadAllText(Path.Combine(mapsDirectory, map.Id, "SRules.json")), Does.Contain("\"GRID_ORDER\": 1"));

        ScenarioLibrary library = new(new FixedRandomProvider(), GameDataCommon.Path, modId: null) { CustomMapsDirectory = mapsDirectory };
        (GameSession session, _) = library.LoadScenario(new ScenarioId(map.Id), file: null, worldState: null, Language.English);
        WorldStack army = session.World.State.Stacks.Values.Single(stack => stack.Position == new WorldPosition(20, 40));

        Assert.That(army.Units[GridPosition.FrontTop]?.DefinitionId, Is.EqualTo(NeutralSoldier.TypeId), "Top stays top in the game.");
        Assert.That(army.Units[GridPosition.BackBottom]?.DefinitionId, Is.EqualTo(NeutralSoldier.TypeId));
        Assert.That(army.Units[GridPosition.FrontBottom], Is.Null);
        Assert.That(army.Units[GridPosition.BackTop], Is.Null);

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Stacks.Single(stack => stack.Position == new WorldPosition(20, 40)).Slots, Is.EqualTo(slots), "Top stays top back in the editor.");
    }

    // v0.21.0 merge (decision Q1): an editor map saved before the merge (old POS order, no GRID_ORDER) loads with its
    // armies, garrisons, ruin guards and templates where the author put them, in the editor and in the game, even
    // when it is played without being saved again. Saving it writes the new order once; reopening doesn't flip it back.
    [Test]
    public void OldGridOrderMapLoadsUnmirroredTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        WorldPosition armyAt = new(20, 40);
        CustomMapUnit?[] army = Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.FrontTop, NeutralSoldier), (GridPosition.BackBottom, NeutralSoldier));
        CustomMapUnit?[] garrison = Slots((GridPosition.FrontTop, LargeSoldier), (GridPosition.BackCenter, NeutralSoldier));
        CustomMapUnit?[] guards = Slots((GridPosition.FrontBottom, NeutralSoldier), (GridPosition.BackTop, NeutralSoldier));
        CustomMapUnit?[] template = Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.BackTop, NeutralSoldier));
        CustomMapUnit?[] capital = store.GetCapitalDefaults(WorldRace.Human, definitions).Garrison;
        capital[GridPosition.FrontTop.ToIndex()] = NeutralSoldier;

        Assert.That(map.PlaceStack(armyAt, WorldRace.Neutral, army).Error, Is.Null);
        CustomMapVillage village = map.PlaceVillage(new WorldPosition(20, 12), 3, WorldRace.Neutral, "Greyford").Village!;
        Assert.That(map.UpdateVillage(village.Id, 3, WorldRace.Neutral, "Greyford", garrison), Is.Null);
        CustomMapRuin ruin = map.PlaceRuin(new WorldPosition(30, 20), 0, "Old tower").Ruin!;
        Assert.That(map.UpdateRuin(ruin.Id, 0, "Old tower", 100, null, guards), Is.Null);
        Assert.That(map.UpdateCapital(WorldRace.Human, capital), Is.Null);
        map.AddTemplate(new CustomMapArmyTemplate(0, "Raiders", WorldRace.Neutral, [.. template], CustomMapArmyOrder.Normal));
        store.Save(map);

        string folder = Path.Combine(mapsDirectory, map.Id);
        string newGroups = File.ReadAllText(Path.Combine(folder, "SUGroup.json"));
        WriteOldGridOrder(folder);
        Assert.That(File.ReadAllText(Path.Combine(folder, "SUGroup.json")), Is.Not.EqualTo(newGroups), "The fixture holds the old order.");
        Assert.That(File.ReadAllText(Path.Combine(folder, "SRules.json")), Does.Not.Contain("GRID_ORDER"));

        void AssertGame(string because)
        {
            ScenarioLibrary library = new(new FixedRandomProvider(), GameDataCommon.Path, modId: null) { CustomMapsDirectory = mapsDirectory };
            (GameSession session, _) = library.LoadScenario(new ScenarioId(map.Id), file: null, worldState: null, Language.English);
            WorldState state = session.World.State;

            Assert.That(SlotTypes(state.Stacks.Values.Single(stack => stack.Position == armyAt).Units), Is.EqualTo(SlotTypes(army)), because);
            Assert.That(SlotTypes(state.Fortifications.Values.OfType<WorldCity>().Single().Garrison), Is.EqualTo(SlotTypes(garrison)), because);
            Assert.That(SlotTypes(state.Fortifications.Values.OfType<WorldRuin>().Single().Garrison), Is.EqualTo(SlotTypes(guards)), because);
            Assert.That(SlotTypes(state.Fortifications.Values.OfType<WorldCapital>().Single(city => state.Players[city.OwnerId].Race == WorldRace.Human).Garrison), Is.EqualTo(SlotTypes(capital)), because);
            Assert.That(SlotTypes(session.EngineContext.Scenario.StackTemplates.Single().Units), Is.EqualTo(SlotTypes(template)), because);
        }

        void AssertEditor(CustomMap opened, string because)
        {
            Assert.That(opened.Stacks.Single(stack => stack.Position == armyAt).Slots, Is.EqualTo(army), because);
            Assert.That(opened.Villages.Single().Garrison, Is.EqualTo(garrison), because);
            Assert.That(opened.Ruins.Single().Guards, Is.EqualTo(guards), because);
            Assert.That(opened.Players.Single(player => player.Race == WorldRace.Human).Garrison, Is.EqualTo(capital), because);
            Assert.That(opened.Templates.Single().Slots, Is.EqualTo(template), because);
        }

        AssertGame("An old map played without saving it again.");

        ScenarioLibrary importer = new(new FixedRandomProvider(), GameDataCommon.Path, modId: null);
        using MemoryStream stream = new(CustomMapSgExporter.Export(mapsDirectory, map.Id), writable: false);
        ScenarioLibraryFile file = importer.OpenScenarioFile(stream);
        ScenarioMetadata exported = importer.LoadCampaign(file, Language.English).Campaign.Scenarios.Single();
        (GameSession imported, _) = importer.LoadScenario(exported.Id, file, worldState: null, Language.English);
        Assert.That(SlotTypes(imported.World.State.Stacks.Values.Single(stack => stack.Position == armyAt).Units), Is.EqualTo(SlotTypes(army)), "An old map exported as .sg without saving it again.");

        CustomMap reopened = store.Open(map.Id, definitions);
        AssertEditor(reopened, "An old map opened in the editor.");

        store.Save(reopened);
        Assert.That(DbTableFile.Read<Db.ScenarioRules>(Path.Combine(folder, "SRules.json")).Single().GridOrder, Is.EqualTo(CustomMapGridOrder.CurrentVersion));
        Assert.That(File.ReadAllText(Path.Combine(folder, "SUGroup.json")), Is.EqualTo(newGroups), "Saving writes the new order.");
        AssertEditor(store.Open(map.Id, definitions), "Reopened after the save: not flipped again.");
        AssertGame("Played after the save.");
    }

    // Unit type per slot (GridPosition.ToIndex order); a large unit counts in its front slot only.
    private static string?[] SlotTypes(IReadOnlyList<CustomMapUnit?> slots)
    {
        return [.. slots.Select(unit => unit?.TypeId.Value)];
    }

    private static string?[] SlotTypes<T>(UnitGrid<T> grid) where T : class
    {
        return [.. GridPosition.All.Select(position =>
            grid[position] is { } unit && !(position.IsBackLine && grid[GridPosition.AtFrontLine(position.Flank)] == unit)
                ? unit switch { WorldUnit worldUnit => worldUnit.DefinitionId.Value, ScenarioStackTemplateUnit templateUnit => templateUnit.DefinitionId.Value, _ => null }
                : null)];
    }

    // Rewrites a saved map the way the pre-merge writer saved it: POS p = line + 2 * flank (0 = front bottom) and no
    // GRID_ORDER marker.
    private static void WriteOldGridOrder(string folder)
    {
        static int[] ToOld(int[] positions)
        {
            int[] old = new int[GridPosition.Count];

            for (int q = 0; q < GridPosition.Count; q++)
            {
                GridPosition slot = GridPositionDecoder.Decode(q);
                old[slot.Line + (GridPosition.LineCount * slot.Flank)] = positions[q];
            }

            return old;
        }

        string groupsPath = Path.Combine(folder, "SUGroup.json");
        DbTableFile.Write(groupsPath, [.. DbTableFile.Read<Db.ScenarioUnitGroup>(groupsPath).Select(group =>
        {
            int[] old = ToOld([group.Pos0, group.Pos1, group.Pos2, group.Pos3, group.Pos4, group.Pos5]);
            return group with { Pos0 = old[0], Pos1 = old[1], Pos2 = old[2], Pos3 = old[3], Pos4 = old[4], Pos5 = old[5] };
        })]);

        string templatesPath = Path.Combine(folder, "SStkTemp.json");
        DbTableFile.Write(templatesPath, [.. DbTableFile.Read<Db.ScenarioStackTemplate>(templatesPath).Select(template =>
        {
            int[] old = ToOld([template.Position0, template.Position1, template.Position2, template.Position3, template.Position4, template.Position5]);
            return template with { Position0 = old[0], Position1 = old[1], Position2 = old[2], Position3 = old[3], Position4 = old[4], Position5 = old[5] };
        })]);

        string rulesPath = Path.Combine(folder, "SRules.json");
        string rules = File.ReadAllText(rulesPath);
        string oldRules = System.Text.RegularExpressions.Regex.Replace(rules, @",\s*""GRID_ORDER"":\s*\d+", string.Empty);
        Assert.That(oldRules, Is.Not.EqualTo(rules));
        File.WriteAllText(rulesPath, oldRules);
    }

    // Gallean Upgrade (map editor "Export as .sg"): an exported editor map loads through upstream's custom scenario
    // importer (ScenarioLibrary.OpenScenarioFile) into the same world the editor map plays as: terrain, armies, towns,
    // capitals, mines, ruins, bags and the scenario name.
    [Test]
    public void ExportAsSgRoundTripsThroughImporterTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, Slots((GridPosition.BackCenter, NeutralLeader), (GridPosition.FrontTop, LargeSoldier), (GridPosition.FrontBottom, NeutralSoldier))).Error, Is.Null);
        Assert.That(map.PlaceStack(new WorldPosition(12, 6), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(20, 12), 2, WorldRace.Neutral, "Greyford").Error, Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(14, 20), WorldResourceType.Gold), Is.Null);
        Assert.That(map.PlaceRuin(new WorldPosition(30, 20), 0, "Old tower").Error, Is.Null);
        Assert.That(map.PlaceBag(new WorldPosition(8, 40), 0).Error, Is.Null);
        store.Save(map);

        WorldState editor = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;

        byte[] data = CustomMapSgExporter.Export(mapsDirectory, map.Id);

        ScenarioLibrary library = new(new FixedRandomProvider(), GameDataCommon.Path, modId: null);
        using MemoryStream stream = new(data, writable: false);
        ScenarioLibraryFile file = library.OpenScenarioFile(stream);
        (ScenarioCampaign campaign, IGameTextProvider texts) = library.LoadCampaign(file, Language.English);
        ScenarioMetadata scenario = campaign.Scenarios.Single();
        (GameSession session, _) = library.LoadScenario(scenario.Id, file, worldState: null, Language.English);
        WorldState imported = session.World.State;

        // Two placed armies + the capital armies the writer adds; two capitals, the village and the ruin.
        Assert.That((editor.Stacks.Count, editor.Fortifications.Count, editor.ResourceNodes.Count, editor.Bags.Count), Is.EqualTo((4, 4, 1, 1)), "What the map holds.");
        Assert.That(texts.GetScenarioText(scenario.InfoTexts.Name), Is.EqualTo("Test map"));
        Assert.That(campaign.IsSkirmish, Is.True);
        Assert.That((imported.Map.Width, imported.Map.Height), Is.EqualTo((editor.Map.Width, editor.Map.Height)));
        Assert.That(imported.Map.Cells, Is.EqualTo(editor.Map.Cells), "Terrain, forests, water and mountains.");

        Assert.That(Stacks(imported), Is.EquivalentTo(Stacks(editor)));
        Assert.That(Fortifications(imported), Is.EquivalentTo(Fortifications(editor)));
        Assert.That(imported.ResourceNodes.Values.Select(node => (node.Position, node.ResourceType)), Is.EquivalentTo(editor.ResourceNodes.Values.Select(node => (node.Position, node.ResourceType))));
        Assert.That(imported.Sites.Count + imported.Fortifications.Values.OfType<WorldRuin>().Count(), Is.EqualTo(editor.Sites.Count + editor.Fortifications.Values.OfType<WorldRuin>().Count()));
        Assert.That(imported.Bags.Values.Select(bag => bag.Position), Is.EquivalentTo(editor.Bags.Values.Select(bag => bag.Position)));
        Assert.That(imported.Mountains.Values.Select(mountain => mountain.Footprint), Is.EquivalentTo(editor.Mountains.Values.Select(mountain => mountain.Footprint)));
        Assert.That(imported.Players.Values.Select(player => player.Race), Is.EquivalentTo(editor.Players.Values.Select(player => player.Race)));

        static IEnumerable<string> Stacks(WorldState state)
        {
            return state.Stacks.Values.Select(stack => $"{stack.Position} {state.Players[stack.OwnerId].Race} " +
                string.Join(",", stack.Units.GetUnits().Select(entry => $"{entry.Position}:{entry.Unit.DefinitionId}:{entry.Unit.Level}:{entry.Unit.Hitpoints}")));
        }

        static IEnumerable<string> Fortifications(WorldState state)
        {
            return state.Fortifications.Values.Select(fortification => $"{fortification.GetType().Name} {fortification.Footprint} {fortification.Entrance} " +
                string.Join(",", fortification switch
                {
                    WorldCapital capital => capital.Garrison.GetUnits().Select(entry => $"{entry.Position}:{entry.Unit.DefinitionId}"),
                    WorldCity city => city.Garrison.GetUnits().Select(entry => $"{entry.Position}:{entry.Unit.DefinitionId}"),
                    WorldRuin ruin => ruin.Garrison.GetUnits().Select(entry => $"{entry.Position}:{entry.Unit.DefinitionId}"),
                    _ => []
                }));
        }
    }

    [Test]
    public void StackPlayTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        // A neutral guard next to each capital and a human raiding party in the middle.
        map.PlaceStack(new WorldPosition(10, 6), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.FrontTop, NeutralSoldier)));
        map.PlaceStack(new WorldPosition(36, 8), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.FrontBottom, LargeSoldier)));
        map.PlaceStack(new WorldPosition(14, 18), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader)));
        store.Save(map);

        ScenarioConfiguration configuration = new([new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")], WorldDifficulty.Average, Leader: null);
        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Create(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals, configuration);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState aiState = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = true })))
        };
        GameSession session = new(context, aiState);

        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        TestWorldAiRunner runner = new(session, context);

        for (int i = 0; i < 12; i++)
        {
            runner.PlayTurn();
        }

        Assert.That(session.World.State.TurnInfo.TurnNumber, Is.GreaterThanOrEqualTo(4));
    }

    // Armies on water: any army may stand on water (the game draws it in a boat); a sea creature's army (Mermaid, Sea
    // Serpent, Kraken lead it) only on open water, where the tile and the eight around it are water, and brushes and
    // buildings keep that water.
    [Test]
    public void SeaArmyRulesTest()
    {
        CustomMap map = CreateMap();
        CustomMapUnit?[] sea = Slots((GridPosition.FrontCenter, SeaLeader), (GridPosition.BackCenter, SeaSoldier));
        CustomMapUnit?[] boat = Slots((GridPosition.FrontCenter, NeutralLeader));

        Assert.That(SeaLeader.IsWaterOnly, Is.True);
        Assert.That(CustomMapStack.IsLedBySeaCreature(sea), Is.True);
        Assert.That(CustomMapStack.IsLedBySeaCreature(Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.BackCenter, SeaSoldier))), Is.False, "Sea soldiers under a land leader sail.");

        // The lake is a radius-4 disk around 24, 24: 27, 24 is open water, 28, 24 is water on the shore.
        Assert.That((map.IsOpenWater(new WorldPosition(24, 24)), map.IsOpenWater(new WorldPosition(27, 24)), map.IsOpenWater(new WorldPosition(28, 24)), map.IsOpenWater(new WorldPosition(20, 40))),
            Is.EqualTo((true, true, false, false)));
        Assert.That(map.Clone().PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, sea).Error, Is.EqualTo(CustomMapStackError.OpenWater), "Land.");
        Assert.That(map.Clone().PlaceStack(new WorldPosition(28, 24), WorldRace.Neutral, sea).Error, Is.EqualTo(CustomMapStackError.OpenWater), "Shore.");
        Assert.That(map.Clone().PlaceStack(new WorldPosition(28, 24), WorldRace.Neutral, boat).Error, Is.Null, "A boat on the shore.");

        // The preview for a sea army on the shore shows the land tiles that stop it, before the tile itself.
        CustomMapPlacementPreview shore = map.PreviewStack(new WorldPosition(28, 24), WorldRace.Neutral, sea: true);
        Assert.That(shore.StackError, Is.EqualTo(CustomMapStackError.OpenWater));
        Assert.That(TilesWith(shore, CustomMapTileStatus.Blocked), Is.EquivalentTo(new WorldPosition[] { new(29, 23), new(29, 24), new(29, 25), new(28, 24) }));
        Assert.That(shore.FirstBlocked!.Value.Reason, Is.EqualTo(CustomMapTileReason.Land));
        Assert.That(map.PreviewStack(new WorldPosition(24, 24), WorldRace.Neutral, sea: true).Fits, Is.True);

        (CustomMapStack? kraken, CustomMapStackError? error) = map.PlaceStack(new WorldPosition(27, 24), WorldRace.Neutral, sea);
        Assert.That((error, kraken!.IsSeaArmy), Is.EqualTo(((CustomMapStackError?)null, true)));
        (CustomMapStack? sailors, _) = map.PlaceStack(new WorldPosition(28, 26), WorldRace.Neutral, boat);
        Assert.That(map.UpdateStack(sailors!.Id, WorldRace.Neutral, sea), Is.EqualTo(CustomMapStackError.OpenWater), "A boat on the shore can't get a sea leader.");

        // Land brushes leave the sea creature's 3x3 water alone and paint around it (also under the boat at 28, 26);
        // Water paints under the boat again.
        Random random = new(1);
        map.Paint(new WorldPosition(29, 25), 1, CustomMapBrush.Land, WorldMapTerrain.Neutral, random);
        Assert.That(map.GetCell(new WorldPosition(28, 24)).Terrain, Is.EqualTo(WorldMapTerrain.Water), "Next to the sea creature.");
        Assert.That(map.GetCell(new WorldPosition(28, 25)).Terrain, Is.EqualTo(WorldMapTerrain.Water), "Next to the sea creature.");
        Assert.That(map.GetCell(new WorldPosition(28, 26)).Terrain, Is.EqualTo(WorldMapTerrain.Neutral), "The boat's tile is two tiles away.");
        Assert.That(map.IsOpenWater(new WorldPosition(27, 24)), Is.True);
        map.Paint(new WorldPosition(28, 26), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        Assert.That(map.GetCell(new WorldPosition(28, 26)).Terrain, Is.EqualTo(WorldMapTerrain.Water));

        // Buildings turn water into land, so they can't cover it; landmarks keep water and may stand next to it.
        CustomMapPlacementPreview village = map.PreviewVillage(new WorldPosition(28, 21), 1, WorldRace.Neutral);
        Assert.That(village.Error, Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(village.Tiles.Single(tile => tile.Position == new WorldPosition(28, 23)).Reason, Is.EqualTo(CustomMapTileReason.SeaArmy));
        Assert.That(map.PreviewLandmark(new WorldPosition(28, 23), 1, 1).Error, Is.Null);

        // A sea creature can't lead a stationed army: the entrance is land.
        CustomMapVillage free = map.PlaceVillage(new WorldPosition(10, 40), 1, WorldRace.Neutral, "Free").Village!;
        Assert.That(map.Clone().PlaceStack(free.Entrance, WorldRace.Neutral, sea).Error, Is.EqualTo(CustomMapStackError.OpenWater));
    }

    // The editor's open water is the game's: on every tile of a map with a lake, a coast at the map edge and a
    // one-tile channel, IsOpenWater agrees with where the game lets a water-only army move.
    [Test]
    public void OpenWaterAgreesWithGameTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);
        map.Paint(new WorldPosition(47, 24), 3, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(24, 47), 2, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);

        for (int x = 0; x < 12; x++)
        {
            map.Paint(new WorldPosition(x, 46), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        }

        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);
        WorldState state = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldMovementCalculator.MovementProfile sea = new(UnitMoveAbility.None, IsWaterOnly: true, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);
        int open = 0;
        int edge = 0;

        for (int y = 0; y < map.Size; y++)
        {
            for (int x = 0; x < map.Size; x++)
            {
                WorldPosition tile = new(x, y);
                bool game = WorldMovementCalculator.IsPassable(state.Map, tile, sea);
                Assert.That(map.IsOpenWater(tile), Is.EqualTo(game), $"{tile}");
                open += game ? 1 : 0;
                edge += game && (x == 0 || y == 0 || x == map.Size - 1 || y == map.Size - 1) ? 1 : 0;
            }
        }

        TestContext.Out.WriteLine($"open water: {open} tiles, {edge} on the map edge");
        Assert.That((open > 0, edge > 0), Is.EqualTo((true, true)), "Open water in the lake and at the map edge.");
    }

    // A sea creature's army and a boat survive save and reopen and load into the game as they were: the sea creature
    // moves on open water only, the boat sails to the next water tile. A template led by a sea creature keeps it.
    [Test]
    public void SeaArmySaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        CustomMapUnit?[] sea = Slots((GridPosition.FrontCenter, CustomMapUnit.From(definitions.GetUnit(SeaLeader.TypeId), 3, definitions)), (GridPosition.BackCenter, SeaSoldier));

        Assert.That(map.PlaceStack(new WorldPosition(24, 24), WorldRace.Neutral, sea).Error, Is.Null);
        Assert.That(map.PlaceStack(new WorldPosition(21, 24), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.Null);
        map.AddTemplate(new CustomMapArmyTemplate(0, "Kraken", WorldRace.Neutral, [.. sea], new CustomMapArmyOrder(CustomMapOrderKind.Stand)));
        store.Save(map);

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Stacks, Is.EquivalentTo(map.Stacks));
        Assert.That(reopened.Stacks.Single(stack => stack.Position == new WorldPosition(24, 24)).IsSeaArmy, Is.True);
        Assert.That(reopened.Templates.Single().Slots, Is.EqualTo(map.Templates.Single().Slots), "waterOnly is kept in EditorEvents.json.");
        Assert.That(CustomMapStack.IsLedBySeaCreature(reopened.Templates.Single().Slots), Is.True);

        ScenarioConfiguration configuration = new([new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")], WorldDifficulty.Average, Leader: null);
        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Create(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals, configuration);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        GameSession session = new(context, scenario.State);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        WorldState state = session.World.State;
        WorldStack kraken = state.Stacks.Values.Single(stack => stack.Position == new WorldPosition(24, 24));
        Assert.That(kraken.GetLeader(definitions).Definition.IsWaterOnly, Is.True);
        Assert.That(kraken.GetLeader(definitions).Unit.Level, Is.EqualTo(3));
        WorldMovementCalculator.MovementProfile profile = WorldMovementCalculator.GetMovementProfile(kraken, definitions);
        Assert.That(WorldMovementCalculator.IsPassable(state.Map, new WorldPosition(25, 24), profile), Is.True, "Open water.");
        Assert.That(WorldMovementCalculator.IsPassable(state.Map, new WorldPosition(28, 24), profile), Is.False, "Shore.");

        WorldStack boat = state.Stacks.Values.Single(stack => stack.Position == new WorldPosition(21, 24));
        Assert.That(state.Map.GetCellAt(boat.Position).Terrain, Is.EqualTo(WorldMapTerrain.Water));
        Assert.That(session.World.DispatchCommand(new WorldStepStackCommand(boat.Id, new WorldPosition(21, 25), AvoidBattles: false)).Error, Is.Null, "The boat sails.");
        Assert.That(session.World.State.Stacks[boat.Id].Position, Is.EqualTo(new WorldPosition(21, 25)));
    }

    // Callers may put one unit object into several slots (the editor makes a new one per slot, a script may not):
    // the writer keeps every slot's unit, so the game loads all of them.
    [Test]
    public void SharedUnitObjectTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        CustomMapUnit soldier = NeutralSoldier;

        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.BackTop, soldier), (GridPosition.BackBottom, soldier))).Error, Is.Null);
        store.Save(map);

        WorldState state = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldStack stack = state.Stacks.Values.Single(candidate => candidate.Position == new WorldPosition(20, 40));
        Assert.That((stack.Units[GridPosition.BackTop]?.DefinitionId, stack.Units[GridPosition.BackBottom]?.DefinitionId), Is.EqualTo((soldier.TypeId, soldier.TypeId)));
        Assert.That(stack.Units[GridPosition.BackTop], Is.Not.SameAs(stack.Units[GridPosition.BackBottom]));
    }

    [Test]
    public void MoveUnitTest()
    {
        CustomMapUnit leader = NeutralLeader;
        CustomMapUnit soldier = NeutralSoldier;
        CustomMapUnit large = LargeSoldier;
        CustomMapUnit?[] slots = Slots((GridPosition.FrontCenter, leader), (GridPosition.BackCenter, soldier), (GridPosition.FrontTop, large));

        // Small unit into a free slot, then swapping two small units.
        CustomMapUnit?[] moved = CustomMapStack.MoveUnit(slots, GridPosition.BackCenter, GridPosition.BackBottom);
        Assert.That(moved, Is.EqualTo(Slots((GridPosition.FrontCenter, leader), (GridPosition.BackBottom, soldier), (GridPosition.FrontTop, large))));
        moved = CustomMapStack.MoveUnit(slots, GridPosition.FrontCenter, GridPosition.BackCenter);
        Assert.That(moved, Is.EqualTo(Slots((GridPosition.BackCenter, leader), (GridPosition.FrontCenter, soldier), (GridPosition.FrontTop, large))));

        // A large unit swaps rows, also when dropped on its back slot or when a small unit is dropped onto it.
        moved = CustomMapStack.MoveUnit(slots, GridPosition.BackTop, GridPosition.FrontBottom);
        Assert.That(moved, Is.EqualTo(Slots((GridPosition.FrontCenter, leader), (GridPosition.BackCenter, soldier), (GridPosition.FrontBottom, large))));
        moved = CustomMapStack.MoveUnit(slots, GridPosition.BackCenter, GridPosition.BackTop);
        Assert.That(moved, Is.EqualTo(Slots((GridPosition.FrontTop, leader), (GridPosition.BackTop, soldier), (GridPosition.FrontCenter, large))));
        Assert.That(CustomMapStack.ValidateSlots(moved), Is.Null);

        // Placing: a large unit needs its whole row.
        Assert.That(CustomMapStack.TryPlaceUnit(slots, GridPosition.BackBottom, large), Is.EqualTo(Slots((GridPosition.FrontCenter, leader), (GridPosition.BackCenter, soldier), (GridPosition.FrontTop, large), (GridPosition.FrontBottom, large))));
        Assert.That(CustomMapStack.TryPlaceUnit(slots, GridPosition.FrontCenter, large), Is.Null);
        Assert.That(CustomMapStack.TryPlaceUnit(slots, GridPosition.BackTop, soldier), Is.Null, "The large unit's back slot is taken.");
        Assert.That(CustomMapStack.GetOccupiedLeadership(slots), Is.EqualTo(4));
        Assert.That(CustomMapStack.GetLeadership(slots), Is.EqualTo(leader.Leadership));
    }

    [Test]
    public void ResourceRulesTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);
        WorldPosition gold = new(20, 20);

        Assert.That(map.PlaceResource(gold, WorldResourceType.Gold), Is.Null);
        Assert.That(map.GetResourceAt(gold)!.Type, Is.EqualTo(WorldResourceType.Gold));
        Assert.That(map.PlaceResource(new WorldPosition(24, 24), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Blocked), "Water.");
        Assert.That(map.PlaceResource(new WorldPosition(36, 10), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Blocked), "Mountain.");
        Assert.That(map.PlaceResource(new WorldPosition(5, 5), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Blocked), "Capital.");
        Assert.That(map.PlaceResource(new WorldPosition(48, 5), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.OutsideMap));

        // A forest under a new resource is cleared.
        Assert.That(map.GetCell(new WorldPosition(10, 30)).Feature, Is.EqualTo(WorldMapFeature.Forest));
        Assert.That(map.PlaceResource(new WorldPosition(10, 30), WorldResourceType.GroveMana), Is.Null);
        Assert.That(map.GetCell(new WorldPosition(10, 30)).Feature, Is.EqualTo(WorldMapFeature.None));

        // Placing on a resource changes its type.
        Assert.That(map.PlaceResource(gold, WorldResourceType.LifeMana), Is.Null);
        Assert.That(map.Resources, Has.Count.EqualTo(2));
        Assert.That(map.GetResourceAt(gold)!.Type, Is.EqualTo(WorldResourceType.LifeMana));

        // Armies cannot stand on resources and resources cannot go under armies.
        CustomMapUnit?[] guard = Slots((GridPosition.FrontCenter, NeutralLeader));
        Assert.That(map.PlaceStack(gold, WorldRace.Neutral, guard).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.PlaceStack(new WorldPosition(30, 30), WorldRace.Neutral, guard).Error, Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(30, 30), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Occupied));

        // Water, forests and mountains leave the resource tile alone; repainting the land under it is allowed.
        map.Paint(gold, 1, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        Assert.That(map.GetCell(gold).Terrain, Is.EqualTo(WorldMapTerrain.Neutral));
        Assert.That(map.GetCell(new WorldPosition(21, 20)).Terrain, Is.EqualTo(WorldMapTerrain.Water));
        map.Paint(new WorldPosition(20, 18), 2, CustomMapBrush.Land, WorldMapTerrain.Human, random);
        map.Paint(gold, 0, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);
        Assert.That(map.Paint(gold, 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.GetCell(gold), Is.EqualTo(new WorldMapCell(WorldMapTerrain.Human, WorldMapFeature.None, new WorldObjectVariant(0))));
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(18, 18)), Is.EqualTo(CustomMapPlacementError.Occupied), "A capital cannot cover a resource.");

        Assert.That(map.RemoveResource(gold), Is.True);
        Assert.That(map.RemoveResource(gold), Is.False);
        Assert.That(map.Resources.Select(resource => resource.Type), Is.EqualTo(new[] { WorldResourceType.GroveMana }));
    }

    [Test]
    public void VillageRulesTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);

        (CustomMapVillage? village, CustomMapPlacementError? error) = map.PlaceVillage(new WorldPosition(14, 14), 2, WorldRace.Neutral, "Errgok");
        Assert.That(error, Is.Null);
        Assert.That(village!.Footprint, Is.EqualTo(new WorldFootprint(new WorldPosition(14, 14), 4, 4)));
        Assert.That(map.GetVillageAt(new WorldPosition(17, 17)), Is.EqualTo(village));
        Assert.That(map.GetVillageAt(new WorldPosition(18, 17)), Is.Null);

        Assert.That(map.PlaceVillage(new WorldPosition(16, 16), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Overlaps a village.");
        Assert.That(map.PlaceVillage(new WorldPosition(6, 6), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Overlaps a capital.");
        Assert.That(map.PlaceVillage(new WorldPosition(45, 45), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.OutsideMap));
        Assert.That(map.PlaceVillage(new WorldPosition(20, 2), 1, WorldRace.Dwarf, "").Error, Is.EqualTo(CustomMapPlacementError.UnknownOwner));
        Assert.That(map.PlaceVillage(new WorldPosition(20, 2), 6, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.InvalidLevel));

        // The land under a village becomes its owner's and loses forests and mountains.
        map.Paint(new WorldPosition(30, 18), 1, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);
        Assert.That(map.PlaceVillage(new WorldPosition(29, 17), 1, WorldRace.Human, "Ford").Error, Is.Null);
        Assert.That(map.GetCell(new WorldPosition(30, 18)), Is.EqualTo(new WorldMapCell(WorldMapTerrain.Human, WorldMapFeature.None, new WorldObjectVariant(0))));

        // Villages are protected like capitals and block armies, resources and capitals.
        Assert.That(map.Paint(new WorldPosition(15, 15), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.Paint(new WorldPosition(15, 15), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.PlaceStack(new WorldPosition(15, 15), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader))).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.PlaceResource(new WorldPosition(15, 15), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(12, 12)), Is.EqualTo(CustomMapPlacementError.Blocked));

        // Nothing can be built over an army or a resource.
        map.PlaceResource(new WorldPosition(22, 32), WorldResourceType.Gold);
        Assert.That(map.PlaceVillage(new WorldPosition(20, 30), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.Occupied));

        // Garrisons: no leaders, at most Level units, a large unit counts twice.
        CustomMapUnit?[] two = Slots((GridPosition.FrontCenter, NeutralSoldier), (GridPosition.BackCenter, NeutralSoldier));
        Assert.That(CustomMapVillage.ValidateGarrison(two, 2), Is.Null);
        Assert.That(CustomMapVillage.ValidateGarrison(two, 1), Is.EqualTo(CustomMapPlacementError.GarrisonFull));
        Assert.That(CustomMapVillage.ValidateGarrison(Slots((GridPosition.FrontTop, LargeSoldier), (GridPosition.FrontCenter, NeutralSoldier)), 2), Is.EqualTo(CustomMapPlacementError.GarrisonFull));
        Assert.That(CustomMapVillage.ValidateGarrison(Slots((GridPosition.FrontTop, LargeSoldier), (GridPosition.FrontCenter, NeutralSoldier)), 3), Is.Null);
        Assert.That(CustomMapVillage.ValidateGarrison(Slots((GridPosition.FrontCenter, NeutralLeader)), 5), Is.EqualTo(CustomMapPlacementError.LeaderInGarrison));
        Assert.That(CustomMapVillage.ValidateGarrison(Slots((GridPosition.BackTop, LargeSoldier)), 5), Is.EqualTo(CustomMapPlacementError.InvalidSlot));
        Assert.That(CustomMapVillage.ValidateGarrison(two, 0), Is.EqualTo(CustomMapPlacementError.InvalidLevel));

        Assert.That(map.UpdateVillage(village.Id, 1, WorldRace.Neutral, "Errgok", two), Is.EqualTo(CustomMapPlacementError.GarrisonFull));
        Assert.That(map.UpdateVillage(village.Id, 3, WorldRace.Elf, "Errgok", two), Is.Null);
        CustomMapVillage updated = map.Villages.Single(candidate => candidate.Id == village.Id);
        Assert.That((updated.Level, updated.Owner, updated.Garrison.Count(unit => unit is not null)), Is.EqualTo((3, WorldRace.Elf, 2)));
        Assert.That(map.GetCell(new WorldPosition(15, 15)).Terrain, Is.EqualTo(WorldMapTerrain.Elf), "A new owner claims the land under the village.");

        // Undo snapshots are independent copies.
        CustomMap copy = map.Clone();
        Assert.That(map.RemoveVillage(village.Id), Is.True);
        Assert.That(map.Villages, Has.Count.EqualTo(1));
        Assert.That(copy.Villages, Has.Count.EqualTo(2));
    }

    [Test]
    public void VillageAndResourceSaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Random random = new(1);

        map.Paint(new WorldPosition(14, 20), 2, CustomMapBrush.Land, WorldMapTerrain.Human, random);
        Assert.That(map.PlaceResource(new WorldPosition(14, 20), WorldResourceType.Gold), Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(15, 21), WorldResourceType.LifeMana), Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(30, 36), WorldResourceType.DeathMana), Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(44, 20), WorldResourceType.InfernalMana), Is.Null);
        int guarded = map.PlaceVillage(new WorldPosition(20, 30), 3, WorldRace.Neutral, "Errgok").Village!.Id;
        Assert.That(map.UpdateVillage(guarded, 3, WorldRace.Neutral, "Errgok", Slots((GridPosition.FrontTop, LargeSoldier), (GridPosition.BackCenter, NeutralSoldier))), Is.Null);
        int human = map.PlaceVillage(new WorldPosition(12, 12), 1, WorldRace.Human, "Ford").Village!.Id;
        int unnamed = map.PlaceVillage(new WorldPosition(30, 14), 5, WorldRace.Elf, "  ").Village!.Id;
        store.Save(map);

        ScenarioDatabase database = store.LoadDatabase(map.Id);
        WorldState state = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;

        Assert.That(state.ResourceNodes.Values.Select(node => (node.Position, node.ResourceType)), Is.EquivalentTo(map.Resources.Select(resource => (resource.Position, resource.Type))));

        WorldCity[] cities = [.. state.Fortifications.Values.OfType<WorldCity>()];
        Assert.That(cities.Select(city => (city.Footprint.TopLeft, city.DefinitionId.Level, state.Players[city.OwnerId].Race)), Is.EquivalentTo(new[]
        {
            (new WorldPosition(20, 30), 3, WorldRace.Neutral),
            (new WorldPosition(12, 12), 1, WorldRace.Human),
            (new WorldPosition(30, 14), 5, WorldRace.Elf)
        }));
        WorldCity errgok = cities.Single(city => city.Footprint.TopLeft == new WorldPosition(20, 30));
        Assert.That(errgok.Garrison[GridPosition.FrontTop]!.DefinitionId, Is.EqualTo(LargeSoldier.TypeId));
        Assert.That(errgok.Garrison[GridPosition.BackTop], Is.SameAs(errgok.Garrison[GridPosition.FrontTop]));
        Assert.That(errgok.Garrison[GridPosition.BackCenter]!.DefinitionId, Is.EqualTo(NeutralSoldier.TypeId));
        Assert.That(cities.Single(city => city.Footprint.TopLeft == new WorldPosition(12, 12)).Garrison.IsEmpty, Is.True);
        Assert.That(errgok.SubraceId, Is.EqualTo(state.Subraces.Values.Single(subrace => subrace.PlayerId == errgok.OwnerId).Id));

        string? Name(int id) => database.TextScenariosByScenario[new Db.ScenarioId(map.Id)]
            .Single(text => text.IdObject.Value == CustomMapWriter.GetVillageId(map.Id, id) && text.IdString == Db.TextScenario.NameTextId).Text;
        Assert.That((Name(guarded), Name(human), Name(unnamed)), Is.EqualTo(("Errgok", "Ford", $"Village {unnamed}")));

        // Gold on Empire land pays the Empire; the neutral land mana source pays nobody.
        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldPlayer empire = state.Players.Values.Single(player => player.Race == WorldRace.Human);
        WorldPlayer elves = state.Players.Values.Single(player => player.Race == WorldRace.Elf);
        WorldResourceSet empireNodes = PlayerIncomeCalculator.GetIncomeInfo(empire, state, context).ResourceNodes;
        Assert.That(empireNodes.Gold, Is.GreaterThan(0));
        Assert.That(empireNodes.LifeMana, Is.GreaterThan(0));
        Assert.That(empireNodes.InfernalMana, Is.Zero);
        Assert.That(PlayerIncomeCalculator.GetIncomeInfo(elves, state, context).ResourceNodes, Is.EqualTo(WorldResourceSet.Empty));

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Resources, Is.EquivalentTo(map.Resources));
        Assert.That(reopened.Villages.Where(village => village.Id != unnamed), Is.EquivalentTo(map.Villages.Where(village => village.Id != unnamed)));
        Assert.That(reopened.Villages.Single(village => village.Id == unnamed).Name, Is.EqualTo($"Village {unnamed}"));
        Assert.That(reopened.Cells, Is.EqualTo(map.Cells));
        Assert.That(reopened.Players, Is.EqualTo(map.Players));
        Assert.That(reopened.Stacks, Is.Empty, "Village garrisons are not read back as armies.");
    }

    [Test]
    public void StationedArmyTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        CustomMapUnit?[] guard = Slots((GridPosition.FrontCenter, NeutralLeader), (GridPosition.BackCenter, NeutralSoldier));
        CustomMapVillage village = map.PlaceVillage(new WorldPosition(14, 14), 2, WorldRace.Neutral, "Errgok").Village!;

        // Only the entrance takes an army, and only one of the village's owner.
        Assert.That(village.Entrance, Is.EqualTo(new WorldPosition(17, 17)));
        Assert.That(map.PlaceStack(new WorldPosition(15, 15), WorldRace.Neutral, guard).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.PlaceStack(village.Entrance, WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.EqualTo(CustomMapStackError.VillageOwner));
        Assert.That(map.PlaceStack(village.Entrance, WorldRace.Neutral, guard).Error, Is.Null);
        Assert.That(map.GetStationedStack(village)!.Position, Is.EqualTo(village.Entrance));
        store.Save(map);

        WorldState state = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldCity city = state.Fortifications.Values.OfType<WorldCity>().Single();
        WorldStack stationed = state.Stacks.Values.Single(stack => stack.Position == city.Entrance);
        Assert.That(stationed.OwnerId, Is.EqualTo(city.OwnerId));
        Assert.That(store.LoadDatabase(map.Id).ScenarioStacksByScenario[new Db.ScenarioId(map.Id)].Single(stack => stack.StackId.Value == CustomMapWriter.GetArmyStackId(map.Id, map.Stacks.Single().Id)).InsideId?.Value,
            Is.EqualTo(CustomMapWriter.GetVillageId(map.Id, village.Id)));
        Assert.That(store.Open(map.Id, definitions).Stacks, Is.EquivalentTo(map.Stacks), "The stationed army is read back.");

        // A new owner takes the army along; removing the village removes its army.
        Assert.That(map.UpdateVillage(village.Id, 2, WorldRace.Human, "Errgok", CustomMapVillage.EmptyGarrison), Is.Null);
        Assert.That(map.Stacks.Single().Owner, Is.EqualTo(WorldRace.Human));
        Assert.That(map.RemoveVillage(village.Id), Is.True);
        Assert.That(map.Stacks, Is.Empty);
    }

    [Test]
    public void UnitLevelTest()
    {
        UnitDefinition soldier = definitions.GetUnit(NeutralSoldier.TypeId);
        UnitDefinition leader = definitions.GetUnit(NeutralLeader.TypeId);

        // A levelled unit has the full hit points of that level; levels stay between its own level and 99.
        CustomMapUnit veteran = CustomMapUnit.From(soldier, soldier.Level + 4, definitions);
        Assert.That(veteran.Level, Is.EqualTo(soldier.Level + 4));
        Assert.That(veteran.Hitpoints, Is.EqualTo(UnitStatsCalculator.GetStats(soldier, veteran.Level, soldier.MaxHitpoints, [], definitions, new GlobalVariables()).MaxHitpoints));
        Assert.That(veteran.Hitpoints, Is.GreaterThan(soldier.MaxHitpoints));
        Assert.That(CustomMapUnit.From(soldier, 0, definitions), Is.EqualTo(CustomMapUnit.From(soldier)));
        Assert.That(CustomMapUnit.From(soldier, 500, definitions).Level, Is.EqualTo(CustomMapUnit.MaxLevel));

        CustomMapUnit hero = CustomMapUnit.From(leader, leader.Level + 6, definitions);
        Assert.That(CustomMapStack.ValidateSlots(Slots((GridPosition.FrontCenter, hero with { Level = 100 }))), Is.EqualTo(CustomMapStackError.InvalidLevel));
        Assert.That(CustomMapVillage.ValidateUnits(Slots((GridPosition.FrontCenter, veteran with { Level = 0 })), 2), Is.EqualTo(CustomMapPlacementError.InvalidUnitLevel));

        // Levels are saved for armies, garrisons and ruin guards and the game loads them at full health.
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That(map.PlaceStack(new WorldPosition(20, 40), WorldRace.Neutral, Slots((GridPosition.FrontCenter, hero), (GridPosition.BackCenter, veteran))).Error, Is.Null);
        CustomMapVillage village = map.PlaceVillage(new WorldPosition(14, 14), 2, WorldRace.Neutral, "Errgok").Village!;
        Assert.That(map.UpdateVillage(village.Id, 2, WorldRace.Neutral, "Errgok", Slots((GridPosition.FrontTop, CustomMapUnit.From(soldier, 9, definitions)))), Is.Null);
        CustomMapRuin ruin = map.PlaceRuin(new WorldPosition(30, 14), 0, "Rigel").Ruin!;
        Assert.That(map.UpdateRuin(ruin.Id, 0, "Rigel", 0, null, Slots((GridPosition.FrontCenter, CustomMapUnit.From(soldier, 99, definitions)))), Is.Null);
        store.Save(map);

        WorldState state = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldUnit[] stackUnits = [.. state.Stacks.Values.Single(stack => stack.Position == new WorldPosition(20, 40)).Units.GetUnits().Select(entry => entry.Unit)];
        Assert.That(stackUnits.Select(unit => unit.Level), Is.EquivalentTo(new[] { hero.Level, veteran.Level }));
        WorldUnit cityUnit = state.Fortifications.Values.OfType<WorldCity>().Single().Garrison.GetUnits().Single().Unit;
        WorldUnit ruinUnit = state.Fortifications.Values.OfType<WorldRuin>().Single().Garrison.GetUnits().Single().Unit;
        Assert.That((cityUnit.Level, ruinUnit.Level), Is.EqualTo((9, 99)));

        foreach (WorldUnit unit in stackUnits.Append(cityUnit).Append(ruinUnit))
        {
            Assert.That(unit.Hitpoints, Is.EqualTo(UnitStatsCalculator.GetStats(definitions.GetUnit(unit.DefinitionId), unit.Level, unit.Hitpoints, [], definitions, new GlobalVariables()).MaxHitpoints));
        }

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Stacks, Is.EquivalentTo(map.Stacks));
        Assert.That(reopened.Villages, Is.EqualTo(map.Villages));
        Assert.That(reopened.Ruins, Is.EqualTo(map.Ruins));
    }

    [Test]
    public void CapitalGarrisonAndArmyTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        CustomMapPlayer human = map.Players.Single(player => player.Race == WorldRace.Human);
        (CustomMapUnit?[] garrison, CustomMapUnit?[] army) = store.GetCapitalDefaults(WorldRace.Human, definitions);
        CustomMapUnit guardian = garrison.Single(unit => unit is not null)!;

        // The garrison keeps the race's guardian and holds 6 places in all.
        Assert.That(guardian.IsGuardian, Is.True);
        Assert.That(army.Single(unit => unit is not null)!.IsLeader, Is.True);
        Assert.That(human.Garrison, Is.Empty, "Unset until changed in the editor.");
        Assert.That(map.GetCapitalAt(new WorldPosition(6, 6)), Is.EqualTo(human));
        Assert.That(human.Entrance, Is.EqualTo(new WorldPosition(8, 8)));
        Assert.That(map.UpdateCapital(WorldRace.Human, Slots((GridPosition.FrontTop, NeutralSoldier))), Is.EqualTo(CustomMapPlacementError.Guardian));
        Assert.That(map.UpdateCapital(WorldRace.Human, Slots((GridPosition.FrontTop, guardian), (GridPosition.FrontCenter, guardian))), Is.EqualTo(CustomMapPlacementError.Guardian));
        Assert.That(map.UpdateCapital(WorldRace.Human, Slots((GridPosition.FrontCenter, guardian), (GridPosition.FrontTop, HumanLeader))), Is.EqualTo(CustomMapPlacementError.LeaderInGarrison));
        Assert.That(map.UpdateCapital(WorldRace.Human, Slots((GridPosition.FrontCenter, guardian), (GridPosition.FrontTop, LargeSoldier), (GridPosition.FrontBottom, LargeSoldier), (GridPosition.BackCenter, NeutralSoldier))), Is.Null, "A full grid fits: 6 places.");
        Assert.That(CustomMapVillage.ValidateUnits(Slots((GridPosition.FrontCenter, guardian)), 5), Is.EqualTo(CustomMapPlacementError.Guardian), "Guardians stay in capitals.");
        Assert.That(CustomMapStack.ValidateSlots(Slots((GridPosition.FrontCenter, HumanLeader), (GridPosition.BackCenter, guardian))), Is.EqualTo(CustomMapStackError.Guardian));

        CustomMapUnit veteran = CustomMapUnit.From(definitions.GetUnit(NeutralSoldier.TypeId), 4, definitions);
        CustomMapUnit?[] defenders = Slots((GridPosition.FrontCenter, guardian), (GridPosition.FrontTop, veteran), (GridPosition.FrontBottom, LargeSoldier), (GridPosition.BackCenter, NeutralSoldier));
        Assert.That(map.UpdateCapital(WorldRace.Human, defenders), Is.Null);

        // An army of the capital's owner can be stationed on its entrance.
        Assert.That(map.PlaceStack(new WorldPosition(6, 6), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.PlaceStack(new WorldPosition(8, 8), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader))).Error, Is.EqualTo(CustomMapStackError.VillageOwner));
        Assert.That(map.PlaceStack(new WorldPosition(8, 8), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader), (GridPosition.BackCenter, NeutralSoldier))).Error, Is.Null);
        human = map.Players.Single(player => player.Race == WorldRace.Human);
        Assert.That(map.GetStationedStack(human)!.Position, Is.EqualTo(new WorldPosition(8, 8)));
        store.Save(map);

        WorldState state = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldPlayerId humanId = state.Players.Values.Single(player => player.Race == WorldRace.Human).Id;
        WorldCapital capital = state.Fortifications.Values.OfType<WorldCapital>().Single(fortification => fortification.OwnerId == humanId);
        Assert.That(capital.Garrison.GetUnits().Select(entry => entry.Unit.DefinitionId), Is.EquivalentTo(new[] { guardian.TypeId, veteran.TypeId, LargeSoldier.TypeId, NeutralSoldier.TypeId }));
        Assert.That(capital.Garrison.GetUnits().Count(entry => entry.Unit.DefinitionId == veteran.TypeId && entry.Unit.Level == 4), Is.EqualTo(1));
        WorldStack stationed = state.Stacks.Values.Single(stack => stack.Position == capital.Entrance);
        Assert.That((stationed.OwnerId, stationed.Units.GetUnits().Count()), Is.EqualTo((humanId, 2)));
        Assert.That(state.Stacks.Values.Count(stack => stack.OwnerId == humanId), Is.EqualTo(1), "No extra starting leader.");
        WorldPlayerId elfId = state.Players.Values.Single(player => player.Race == WorldRace.Elf).Id;
        Assert.That(state.Stacks.Values.Count(stack => stack.OwnerId == elfId), Is.EqualTo(1), "A capital without an army still gets its starting leader.");

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Players, Is.EqualTo(map.Players));
        Assert.That(reopened.Stacks, Is.EquivalentTo(map.Stacks), "The Elf starting leader is not turned into an editor army.");

        // Moving the capital takes the garrison and the army along.
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(6, 12)), Is.Null);
        human = map.Players.Single(player => player.Race == WorldRace.Human);
        Assert.That(human.Garrison, Is.EqualTo(defenders));
        Assert.That(map.Stacks.Single().Position, Is.EqualTo(new WorldPosition(10, 16)));
    }

    private ItemDefinitionId[] SomeItems(int count) => [.. globalDb.Items.Keys.Select(id => new ItemDefinitionId(id.Value)).OrderBy(id => id.Value, StringComparer.Ordinal).Take(count)];

    private WorldSpellDefinitionId[] SomeSpells(int count) => [.. globalDb.Spells.Keys.Select(id => new WorldSpellDefinitionId(id.Value)).OrderBy(id => id.Value, StringComparer.Ordinal).Take(count)];

    [Test]
    public void RuinBagSiteRulesTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);

        // Structures never overlap each other.
        CustomMapRuin ruin = map.PlaceRuin(new WorldPosition(14, 14), 3, "Rigel Ruin").Ruin!;
        Assert.That(ruin.Footprint, Is.EqualTo(new WorldFootprint(new WorldPosition(14, 14), 3, 3)));
        Assert.That(map.PlaceRuin(new WorldPosition(16, 16), 0, "").Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceSite(new WorldPosition(12, 12), CustomMapSiteType.Merchant, 0, "", "").Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceVillage(new WorldPosition(11, 11), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(12, 12)), Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceSite(new WorldPosition(46, 46), CustomMapSiteType.Trainer, 0, "", "").Error, Is.EqualTo(CustomMapPlacementError.OutsideMap));

        // A site on the lake shore turns its water into land; variants wrap around.
        CustomMapSite site = map.PlaceSite(new WorldPosition(18, 23), CustomMapSiteType.Mercenaries, 7, "Camp", "Hi").Site!;
        Assert.That(site.Variant, Is.EqualTo(2), "Mercenary camps have five looks.");
        Assert.That(site.Footprint.EnumerateTiles().All(tile => map.GetCell(tile).Terrain != WorldMapTerrain.Water), Is.True);

        // Bags lie on land or water, but not on mountains, structures, armies or resources.
        Assert.That(map.PlaceBag(new WorldPosition(25, 25), 9).Bag!.Variant, Is.EqualTo(1));
        Assert.That(map.PlaceBag(new WorldPosition(36, 10), 0).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Mountain.");
        Assert.That(map.PlaceBag(new WorldPosition(15, 15), 0).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Ruin.");
        Assert.That(map.PlaceBag(new WorldPosition(10, 30), 0).Error, Is.Null);
        Assert.That(map.GetCell(new WorldPosition(10, 30)).Feature, Is.EqualTo(WorldMapFeature.None), "The forest under a bag is cleared.");
        Assert.That(map.PlaceBag(new WorldPosition(10, 30), 0).Error, Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(map.PlaceResource(new WorldPosition(10, 30), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(map.PlaceStack(new WorldPosition(10, 30), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader))).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.Paint(new WorldPosition(10, 30), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.PlaceRuin(new WorldPosition(9, 29), 0, "").Error, Is.EqualTo(CustomMapPlacementError.Occupied));

        // Structures are protected from brushes and block armies.
        Assert.That(map.Paint(new WorldPosition(15, 15), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.PlaceStack(new WorldPosition(16, 16), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader))).Error, Is.EqualTo(CustomMapStackError.Blocked));

        // Ruin guards: soldiers only, room for six.
        CustomMapUnit?[] guards = Slots((GridPosition.FrontTop, LargeSoldier), (GridPosition.FrontCenter, LargeSoldier), (GridPosition.FrontBottom, LargeSoldier));
        Assert.That(map.UpdateRuin(ruin.Id, 4, "Rigel Ruin", 12000, SomeItems(1)[0], guards), Is.Null);
        CustomMapRuin updated = map.Ruins.Single();
        Assert.That((updated.Variant, updated.Gold, updated.Item), Is.EqualTo((4, CustomMapRuin.MaxGold, SomeItems(1)[0])));
        Assert.That(map.UpdateRuin(ruin.Id, 4, "", 0, null, Slots((GridPosition.FrontCenter, NeutralLeader))), Is.EqualTo(CustomMapPlacementError.LeaderInGarrison));

        // Sites keep only the goods of their type.
        Assert.That(map.UpdateSite(site.Id, 1, "Camp", "Hi", [new CustomMapMerchantItem(SomeItems(1)[0], 2)], SomeSpells(2), [new CustomMapMercenary(NeutralSoldier.TypeId, 3)]), Is.Null);
        CustomMapSite camp = map.Sites.Single();
        Assert.That((camp.Items.Length, camp.Spells.Length, camp.Units.Single()), Is.EqualTo((0, 0, new CustomMapMercenary(NeutralSoldier.TypeId, 3))));
        Assert.That(map.UpdateSite(site.Id, 1, "", "", [], [], [.. Enumerable.Repeat(new CustomMapMercenary(NeutralSoldier.TypeId, 1), CustomMapSite.MaxGoods + 1)]), Is.EqualTo(CustomMapPlacementError.TooManyGoods));
        Assert.That(map.UpdateBag(map.Bags[0].Id, 3, SomeItems(CustomMapBag.MaxItems + 1)), Is.EqualTo(CustomMapPlacementError.TooManyGoods));

        CustomMap copy = map.Clone();
        Assert.That(map.RemoveRuin(ruin.Id) && map.RemoveSite(site.Id) && map.RemoveBag(map.Bags[0].Id), Is.True);
        Assert.That((copy.Ruins.Count, copy.Sites.Count, copy.Bags.Count), Is.EqualTo((1, 1, 2)));
    }

    [Test]
    public void RuinBagSiteSaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        ItemDefinitionId[] items = SomeItems(4);
        WorldSpellDefinitionId[] spells = SomeSpells(3);

        int ruin = map.PlaceRuin(new WorldPosition(14, 14), 5, "Rigel Ruin").Ruin!.Id;
        map.UpdateRuin(ruin, 5, "Rigel Ruin", 750, items[0], Slots((GridPosition.FrontTop, LargeSoldier), (GridPosition.BackCenter, NeutralSoldier)));
        int unguarded = map.PlaceRuin(new WorldPosition(20, 40), 0, "").Ruin!.Id;
        int bag = map.PlaceBag(new WorldPosition(30, 30), 2).Bag!.Id;
        map.UpdateBag(bag, 2, [items[1], items[2], items[1]]);
        map.PlaceBag(new WorldPosition(24, 24), 1);
        int merchant = map.PlaceSite(new WorldPosition(18, 6), CustomMapSiteType.Merchant, 3, "Ebhon's Shop", "My wares can help you.").Site!.Id;
        map.UpdateSite(merchant, 3, "Ebhon's Shop", "My wares can help you.", [new CustomMapMerchantItem(items[3], 2), new CustomMapMerchantItem(items[0], 1)], [], []);
        int mage = map.PlaceSite(new WorldPosition(26, 6), CustomMapSiteType.MageTower, 1, "Malavien's Tower", "").Site!.Id;
        map.UpdateSite(mage, 1, "Malavien's Tower", "", [], spells, []);
        int camp = map.PlaceSite(new WorldPosition(10, 20), CustomMapSiteType.Mercenaries, 4, "Guther's Camp", "Finest soldiers.").Site!.Id;
        map.UpdateSite(camp, 4, "Guther's Camp", "Finest soldiers.", [], [], [new CustomMapMercenary(NeutralSoldier.TypeId, 2), new CustomMapMercenary(LargeSoldier.TypeId, 1)]);
        map.PlaceSite(new WorldPosition(30, 18), CustomMapSiteType.Trainer, 2, "Metaca's Camp", "");
        store.Save(map);

        ScenarioDatabase database = store.LoadDatabase(map.Id);
        WorldState state = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;

        WorldRuin rigel = state.Fortifications.Values.OfType<WorldRuin>().Single(candidate => candidate.Footprint.TopLeft == new WorldPosition(14, 14));
        Assert.That((rigel.Variant.Value, rigel.Resources.Gold, rigel.Item, rigel.LooterId), Is.EqualTo((5, 750, (ItemDefinitionId?)items[0], (WorldPlayerId?)null)));
        Assert.That(rigel.Garrison[GridPosition.FrontTop]!.DefinitionId, Is.EqualTo(LargeSoldier.TypeId));
        Assert.That(rigel.Garrison[GridPosition.BackCenter]!.DefinitionId, Is.EqualTo(NeutralSoldier.TypeId));
        WorldRuin empty = state.Fortifications.Values.OfType<WorldRuin>().Single(candidate => candidate.Footprint.TopLeft == new WorldPosition(20, 40));
        Assert.That((empty.Garrison.IsEmpty, empty.Resources, empty.Item), Is.EqualTo((true, WorldResourceSet.Empty, (ItemDefinitionId?)null)));

        WorldBag loot = state.Bags.Values.Single(candidate => candidate.Position == new WorldPosition(30, 30));
        Assert.That(loot.Inventory.Items.Select(item => item.DefinitionId), Is.EqualTo(new[] { items[1], items[2], items[1] }));
        Assert.That(loot.Variant.Value, Is.EqualTo(2));
        Assert.That(state.Bags.Values.Single(candidate => candidate.Position == new WorldPosition(24, 24)).Inventory.Items, Is.Empty);

        Assert.That(state.Sites.Values.OfType<WorldMerchantSite>().Single().Items, Is.EqualTo(new[] { new WorldMerchantItem(items[3], 2), new WorldMerchantItem(items[0], 1) }));
        Assert.That(state.Sites.Values.OfType<WorldMageSite>().Single().Spells, Is.EqualTo(spells));
        Assert.That(state.Sites.Values.OfType<WorldMercenarySite>().Single().Units.Select(unit => (unit.DefinitionId, unit.Level)), Is.EqualTo(new[] { (NeutralSoldier.TypeId, 2), (LargeSoldier.TypeId, 1) }));
        Assert.That(state.Sites.Values.OfType<WorldTrainerSite>().Single().Variant.Value, Is.EqualTo(2));

        string? Text(string objectId, string textId) => database.TextScenariosByScenario[new Db.ScenarioId(map.Id)]
            .Single(text => text.IdObject.Value == objectId && text.IdString == textId).Text;
        Assert.That(Text(CustomMapWriter.GetRuinId(map.Id, ruin), Db.TextScenario.RuinTitleTextId), Is.EqualTo("Rigel Ruin"));
        Assert.That(Text(CustomMapWriter.GetRuinId(map.Id, unguarded), Db.TextScenario.RuinTitleTextId), Is.EqualTo($"Ruin {unguarded}"));
        Assert.That(Text(CustomMapWriter.GetSiteId(map.Id, merchant), Db.TextScenario.SiteDescriptionTextId), Is.EqualTo("My wares can help you."));

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Ruins.Where(candidate => candidate.Id != unguarded), Is.EquivalentTo(map.Ruins.Where(candidate => candidate.Id != unguarded)));
        Assert.That(reopened.Bags, Is.EquivalentTo(map.Bags));
        Assert.That(reopened.Sites, Is.EquivalentTo(map.Sites));
        Assert.That(reopened.Cells, Is.EqualTo(map.Cells));
        Assert.That(reopened.Stacks, Is.Empty, "Ruin guards are not read back as armies.");
    }

    // A landmark of the given size; mountain picks a landmark of the mountain type.
    private WorldLandmarkDefinition Landmark(int size, bool mountain = false)
    {
        return globalDb.Landmarks.Keys
            .Select(id => definitions.GetLandmark(new WorldLandmarkDefinitionId(id.Value)))
            .OrderBy(definition => definition.Id.Value, StringComparer.OrdinalIgnoreCase)
            .First(definition => definition.Width == size && definition.Height == size && definition.Mountain == mountain);
    }

    [Test]
    public void LandmarkRulesTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);
        WorldLandmarkDefinition big = Landmark(3);
        WorldLandmarkDefinition small = Landmark(1);

        // On land, on the lake and half in it; the forest under one is cleared.
        CustomMapLandmark landmark = map.PlaceLandmark(new WorldPosition(14, 14), big).Landmark!;
        Assert.That((landmark.Id, landmark.Type, landmark.Footprint), Is.EqualTo((1, big.Id, new WorldFootprint(new WorldPosition(14, 14), 3, 3))));
        Assert.That(map.PlaceLandmark(new WorldPosition(23, 23), small).Error, Is.Null, "Water.");
        Assert.That(map.GetCell(new WorldPosition(23, 23)).Terrain, Is.EqualTo(WorldMapTerrain.Water), "The water stays.");
        Assert.That(map.PlaceLandmark(new WorldPosition(9, 29), big).Error, Is.Null);
        Assert.That(new WorldFootprint(new WorldPosition(9, 29), 3, 3).EnumerateTiles().All(tile => map.GetCell(tile).Feature == WorldMapFeature.None), Is.True);

        // Nothing overlaps a landmark, and it overlaps nothing.
        Assert.That(map.PlaceLandmark(new WorldPosition(16, 16), small).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Landmark.");
        Assert.That(map.PlaceLandmark(new WorldPosition(5, 5), small).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Capital.");
        Assert.That(map.PlaceLandmark(new WorldPosition(36, 10), small).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Mountain.");
        Assert.That(map.PlaceLandmark(new WorldPosition(46, 46), big).Error, Is.EqualTo(CustomMapPlacementError.OutsideMap));
        Assert.That(map.PlaceRuin(new WorldPosition(12, 12), 0, "").Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceVillage(new WorldPosition(15, 16), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(12, 12)), Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceStack(new WorldPosition(15, 15), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader))).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.PlaceResource(new WorldPosition(15, 15), WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceBag(new WorldPosition(15, 15), 0).Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        map.PlaceBag(new WorldPosition(30, 14), 0);
        Assert.That(map.PlaceLandmark(new WorldPosition(29, 13), big).Error, Is.EqualTo(CustomMapPlacementError.Occupied), "Bag.");

        // Land and water can be painted under it; forests and mountains can't.
        Assert.That(map.Paint(new WorldPosition(15, 15), 0, CustomMapBrush.Land, WorldMapTerrain.Undead, random), Is.True);
        Assert.That(map.GetCell(new WorldPosition(15, 15)).Terrain, Is.EqualTo(WorldMapTerrain.Undead));
        Assert.That(map.Paint(new WorldPosition(15, 15), 0, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.Paint(new WorldPosition(15, 15), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.GetLandmarkAt(new WorldPosition(16, 16)), Is.EqualTo(landmark));

        CustomMap copy = map.Clone();
        Assert.That(map.RemoveLandmark(landmark.Id), Is.True);
        Assert.That(map.GetLandmarkAt(new WorldPosition(16, 16)), Is.Null);
        Assert.That((map.Landmarks.Count, copy.Landmarks.Count), Is.EqualTo((2, 3)));
        Assert.That(map.PlaceLandmark(new WorldPosition(14, 14), small).Landmark!.Id, Is.EqualTo(4), "IDs are not reused.");
    }

    [Test]
    public void LandmarkSaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        WorldLandmarkDefinition big = Landmark(3);
        WorldLandmarkDefinition small = Landmark(1);
        WorldLandmarkDefinition mountain = Landmark(3, mountain: true);

        map.PlaceLandmark(new WorldPosition(14, 14), big);
        map.PlaceLandmark(new WorldPosition(23, 23), small);
        int rocky = map.PlaceLandmark(new WorldPosition(20, 40), mountain).Landmark!.Id;
        store.Save(map);

        ScenarioDatabase database = store.LoadDatabase(map.Id);
        WorldState state = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;

        Assert.That(state.Landmarks.Values.Select(landmark => (landmark.Id.Value, landmark.DefinitionId, landmark.Footprint)), Is.EquivalentTo(new[]
        {
            ("S600MM0001", big.Id, new WorldFootprint(new WorldPosition(14, 14), 3, 3)),
            ("S600MM0002", small.Id, new WorldFootprint(new WorldPosition(23, 23), 1, 1)),
            (CustomMapWriter.GetLandmarkId(map.Id, rocky), mountain.Id, new WorldFootprint(new WorldPosition(20, 40), 3, 3))
        }));

        // In the game landmarks block armies. Since upstream 141b43cd the mountain type no longer turns its tiles into
        // mountain tiles (so removing it by an event frees them); it blocks them as a landmark like the others.
        WorldPlan plan = WorldPlan.For(state);
        Assert.That(plan.IsObstacleAt(new WorldPosition(15, 15)), Is.True);
        Assert.That(plan.GetLandmarkAt(new WorldPosition(23, 23))!.DefinitionId, Is.EqualTo(small.Id));
        Assert.That(plan.IsObstacleAt(new WorldPosition(21, 41)), Is.True);
        Assert.That(state.Map.GetCellAt(new WorldPosition(21, 41)).Feature, Is.EqualTo(WorldMapFeature.None));
        Assert.That(state.Map.GetCellAt(new WorldPosition(15, 15)).Feature, Is.EqualTo(WorldMapFeature.None));

        // Reopened, the map is the same, with the mountain-type landmark's tiles free again.
        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Landmarks, Is.EquivalentTo(map.Landmarks));
        Assert.That(reopened.Cells, Is.EqualTo(map.Cells));
        Assert.That(reopened.RemoveLandmark(rocky), Is.True);
        Assert.That(reopened.PlaceStack(new WorldPosition(21, 41), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader))).Error, Is.Null);

        // The editor's quick preview update shows landmarks too.
        WorldState preview = CustomMapStore.ApplyTerrain(state with { Landmarks = System.Collections.Immutable.ImmutableSortedDictionary<WorldLandmarkId, WorldLandmark>.Empty }, map);
        Assert.That(preview.Landmarks.Values.Select(landmark => landmark.Footprint), Is.EquivalentTo(state.Landmarks.Values.Select(landmark => landmark.Footprint)));
    }

    [Test]
    public void RoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Random random = new(1);

        // A road over open land and through the forest (which it clears); never on water, mountains, capitals or landmarks.
        for (int x = 6; x <= 14; x++)
        {
            Assert.That(map.SetRoad(new WorldPosition(x, 30), true), Is.True, $"Road at {x}.");
        }

        Assert.That(map.SetRoad(new WorldPosition(14, 31), true), Is.True);
        Assert.That(map.GetCell(new WorldPosition(10, 30)).Feature, Is.EqualTo(WorldMapFeature.Road), "Forest cleared.");
        Assert.That(map.SetRoad(new WorldPosition(10, 30), true), Is.False, "Already a road.");
        Assert.That(map.SetRoad(new WorldPosition(24, 24), true), Is.False, "Water.");
        Assert.That(map.SetRoad(new WorldPosition(36, 10), true), Is.False, "Mountain.");
        Assert.That(map.SetRoad(new WorldPosition(5, 5), true), Is.False, "Capital.");
        map.PlaceLandmark(new WorldPosition(20, 4), Landmark(1));
        Assert.That(map.SetRoad(new WorldPosition(20, 4), true), Is.False, "Landmark.");
        Assert.That(map.SetRoad(new WorldPosition(60, 4), true), Is.False, "Outside the map.");

        // Land brushes keep it, water replaces it; lifting a road leaves open land.
        map.Paint(new WorldPosition(7, 30), 0, CustomMapBrush.Land, WorldMapTerrain.Undead, random);
        Assert.That(map.GetCell(new WorldPosition(7, 30)), Is.EqualTo(new WorldMapCell(WorldMapTerrain.Undead, WorldMapFeature.Road, new WorldObjectVariant(0))));
        map.Paint(new WorldPosition(6, 30), 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        Assert.That(map.GetCell(new WorldPosition(6, 30)).Terrain, Is.EqualTo(WorldMapTerrain.Water));
        Assert.That(map.SetRoad(new WorldPosition(8, 30), false), Is.True);
        Assert.That(map.SetRoad(new WorldPosition(8, 30), false), Is.False);
        Assert.That(map.GetCell(new WorldPosition(8, 30)).Feature, Is.EqualTo(WorldMapFeature.None));

        // Saved as SRoad rows: the game loads the roads (cheaper to walk) and the editor reads them back.
        store.Save(map);
        ScenarioDatabase database = store.LoadDatabase(map.Id);
        Assert.That(database.ScenarioRoadsByScenario[new Db.ScenarioId(map.Id)].Single(road => road.PositionX == 14 && road.PositionY == 30).Index, Is.EqualTo(10), "South + west, numbered like the original maps.");
        WorldState state = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        WorldPosition[] roads = [.. Enumerable.Range(0, map.Size * map.Size).Select(i => new WorldPosition(i % map.Size, i / map.Size)).Where(p => state.Map.GetCellAt(p).Feature == WorldMapFeature.Road)];
        Assert.That(roads, Has.Length.EqualTo(8));
        Assert.That(store.Open(map.Id, definitions).Cells, Is.EqualTo(map.Cells));
    }

    [Test]
    public void RoadPathTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);

        static void AssertJoined(IReadOnlyList<WorldPosition> path)
        {
            for (int i = 1; i < path.Count; i++)
            {
                Assert.That(Math.Abs(path[i].X - path[i - 1].X) + Math.Abs(path[i].Y - path[i - 1].Y), Is.EqualTo(1), $"Step {i} shares an edge.");
            }
        }

        // Open land: the shortest road over tile edges, as an even staircase along the straight line.
        ImmutableArray<WorldPosition> open = map.FindRoadPath(new WorldPosition(10, 12), new WorldPosition(16, 18))!.Value;
        AssertJoined(open);
        Assert.That((open[0], open[^1], open.Length), Is.EqualTo((new WorldPosition(10, 12), new WorldPosition(16, 18), 13)));
        Assert.That(open.All(tile => Math.Abs((tile.X - 10) - (tile.Y - 12)) <= 1), Is.True, "Close to the line.");
        Assert.That(map.FindRoadPath(new WorldPosition(10, 12), new WorldPosition(10, 12)), Is.EqualTo(ImmutableArray.Create(new WorldPosition(10, 12))));

        // Around the lake, never on water; nothing starts or ends on water, a capital or outside the map.
        ImmutableArray<WorldPosition> around = map.FindRoadPath(new WorldPosition(16, 24), new WorldPosition(32, 24))!.Value;
        AssertJoined(around);
        Assert.That(around.Any(tile => map.GetRoadBlock(tile) != CustomMapTileReason.None), Is.False);
        Assert.That(around.Length, Is.GreaterThan(17));
        Assert.That(map.FindRoadPath(new WorldPosition(16, 24), new WorldPosition(24, 24)), Is.Null);
        Assert.That(map.FindRoadPath(new WorldPosition(5, 5), new WorldPosition(16, 24)), Is.Null);
        Assert.That(map.FindRoadPath(new WorldPosition(16, 24), new WorldPosition(60, 24)), Is.Null);
        Assert.That(map.GetRoadBlock(new WorldPosition(36, 10)), Is.EqualTo(CustomMapTileReason.Mountain));

        // An island can't be reached.
        map.Paint(new WorldPosition(10, 40), 2, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(10, 40), 0, CustomMapBrush.Land, WorldMapTerrain.Neutral, random);
        Assert.That(map.FindRoadPath(new WorldPosition(4, 46), new WorldPosition(10, 40)), Is.Null);

        // A new road joins and follows an existing one instead of running beside it.
        for (int x = 16; x <= 36; x++)
        {
            map.SetRoad(new WorldPosition(x, 44), true);
        }

        ImmutableArray<WorldPosition> joined = map.FindRoadPath(new WorldPosition(16, 43), new WorldPosition(36, 43))!.Value;
        AssertJoined(joined);
        Assert.That(joined.Count(tile => tile.Y == 44), Is.GreaterThanOrEqualTo(19));

        // Preview and laying: new tiles green, forest tiles amber (cleared), existing road left out; the shown
        // map has the roads before anything is laid.
        ImmutableArray<WorldPosition> forest = map.FindRoadPath(new WorldPosition(6, 30), new WorldPosition(14, 30))!.Value;
        CustomMapPlacementPreview preview = map.PreviewRoad(forest);
        Assert.That(preview.Fits, Is.True);
        Assert.That(preview.Count(CustomMapTileReason.ClearsForest), Is.GreaterThan(0));
        WorldMap shown = map.ToWorldMap(forest);
        Assert.That(forest.All(tile => shown.GetCellAt(tile).Feature == WorldMapFeature.Road), Is.True);
        Assert.That(map.GetCell(forest[0]).Feature, Is.Not.EqualTo(WorldMapFeature.Road));
        Assert.That(map.LayRoad(forest), Is.EqualTo((preview.Tiles.Length, (CustomMapPlacementError?)null)));
        Assert.That(forest.All(tile => map.GetCell(tile).Feature == WorldMapFeature.Road), Is.True);
        Assert.That(map.PreviewRoad(forest).Tiles, Is.Empty);
        Assert.That(map.LayRoad(forest).Laid, Is.Zero);
        Assert.That(map.LayRoad([new WorldPosition(20, 30), new WorldPosition(24, 24)]), Is.EqualTo((0, (CustomMapPlacementError?)CustomMapPlacementError.Blocked)));
        Assert.That(map.GetCell(new WorldPosition(20, 30)).Feature, Is.Not.EqualTo(WorldMapFeature.Road), "Nothing laid when blocked.");
    }

    [Test]
    public void VillagePlayTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Random random = new(1);

        // Neutral villages between the capitals, a guarded one and a free one, and mines on both sides.
        int guarded = map.PlaceVillage(new WorldPosition(14, 4), 2, WorldRace.Neutral, "Errgok").Village!.Id;
        map.UpdateVillage(guarded, 2, WorldRace.Neutral, "Errgok", Slots((GridPosition.FrontCenter, NeutralSoldier)));
        map.PlaceVillage(new WorldPosition(28, 4), 1, WorldRace.Neutral, "Cusnelle");
        map.PlaceVillage(new WorldPosition(4, 16), 2, WorldRace.Human, "Ford");
        map.Paint(new WorldPosition(12, 10), 1, CustomMapBrush.Land, WorldMapTerrain.Human, random);
        map.PlaceResource(new WorldPosition(12, 10), WorldResourceType.Gold);
        map.PlaceResource(new WorldPosition(34, 12), WorldResourceType.GroveMana);

        // A stationed army, a guarded ruin, treasure and one site of each type.
        map.PlaceStack(new WorldPosition(7, 19), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader)));
        int ruin = map.PlaceRuin(new WorldPosition(20, 12), 2, "Rigel Ruin").Ruin!.Id;
        map.UpdateRuin(ruin, 2, "Rigel Ruin", 500, SomeItems(1)[0], Slots((GridPosition.FrontCenter, NeutralSoldier)));
        int bag = map.PlaceBag(new WorldPosition(12, 14), 0).Bag!.Id;
        map.UpdateBag(bag, 0, SomeItems(2));
        int merchant = map.PlaceSite(new WorldPosition(10, 20), CustomMapSiteType.Merchant, 0, "Shop", "").Site!.Id;
        map.UpdateSite(merchant, 0, "Shop", "", [new CustomMapMerchantItem(SomeItems(3)[2], 3)], [], []);
        int mage = map.PlaceSite(new WorldPosition(30, 14), CustomMapSiteType.MageTower, 0, "Tower", "").Site!.Id;
        map.UpdateSite(mage, 0, "Tower", "", [], SomeSpells(2), []);
        int camp = map.PlaceSite(new WorldPosition(20, 20), CustomMapSiteType.Mercenaries, 0, "Camp", "").Site!.Id;
        map.UpdateSite(camp, 0, "Camp", "", [], [], [new CustomMapMercenary(NeutralSoldier.TypeId, 1)]);
        map.PlaceSite(new WorldPosition(30, 20), CustomMapSiteType.Trainer, 0, "Trainer", "");

        // Landmarks in the way, one of the mountain type, and one in the lake.
        map.PlaceLandmark(new WorldPosition(20, 4), Landmark(3));
        map.PlaceLandmark(new WorldPosition(16, 16), Landmark(1));
        map.PlaceLandmark(new WorldPosition(26, 28), Landmark(3, mountain: true));
        map.PlaceLandmark(new WorldPosition(24, 24), Landmark(1));
        Assert.That((map.Stacks.Count, map.Ruins.Count, map.Bags.Count, map.Sites.Count, map.Landmarks.Count), Is.EqualTo((1, 1, 1, 4, 4)));
        store.Save(map);

        ScenarioConfiguration configuration = new([new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")], WorldDifficulty.Average, Leader: null);
        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Create(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals, configuration);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState aiState = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = true })))
        };
        GameSession session = new(context, aiState);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        WorldPlayer empire = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Human);
        int goldBefore = empire.Resources.Gold;
        TestWorldAiRunner runner = new(session, context);

        for (int i = 0; i < 12; i++)
        {
            runner.PlayTurn();
        }

        Assert.That(session.World.State.TurnInfo.TurnNumber, Is.GreaterThanOrEqualTo(4));
        Assert.That(session.World.State.Fortifications.Values.OfType<WorldCity>().Count(), Is.EqualTo(3));
        TestContext.Out.WriteLine(string.Join(", ", session.World.State.Fortifications.Values.OfType<WorldCity>().Select(city => $"{city.Id}: {session.World.State.Players[city.OwnerId].Race}")));
        TestContext.Out.WriteLine($"Turn {session.World.State.TurnInfo.TurnNumber}, Empire gold {goldBefore} -> {session.World.State.Players[empire.Id].Resources.Gold}");
    }

    [Test]
    public void RodRulesTest()
    {
        CustomMap map = CreateMap();
        Random random = new(1);

        // On open land: the rod turns 2 tiles into its race's land, in the game's order (south, then north first).
        CustomMapRod rod = map.PlaceRod(new WorldPosition(14, 14), WorldRace.Human).Rod!;
        Assert.That((rod.Id, rod.Position, rod.Owner), Is.EqualTo((1, new WorldPosition(14, 14), WorldRace.Human)));
        Assert.That(map.GetRodAt(new WorldPosition(14, 14)), Is.EqualTo(rod));
        Assert.That(TerrainTiles(map, WorldMapTerrain.Human).Where(tile => tile.GetDistance(new WorldPosition(14, 14)) <= 3),
            Is.EquivalentTo(new[] { new WorldPosition(14, 15), new WorldPosition(14, 13) }));
        Assert.That(map.GetCell(new WorldPosition(14, 14)).Terrain, Is.EqualTo(WorldMapTerrain.Neutral), "The rod's own tile isn't claimed.");

        // No other rod within 2 tiles; the preview points at the rod that is too close.
        CustomMapPlacementPreview tooClose = map.PreviewRod(new WorldPosition(16, 16), WorldRace.Elf);
        Assert.That(tooClose.Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(tooClose.FirstBlocked!.Value.Position, Is.EqualTo(new WorldPosition(14, 14)));
        Assert.That(map.PlaceRod(new WorldPosition(16, 14), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(map.PlaceRod(new WorldPosition(14, 14), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "A rod is already there.");

        // Water, mountains, capitals and landmarks block it; an army, resource or bag is in the way.
        map.PlaceLandmark(new WorldPosition(20, 4), Landmark(1));
        map.PlaceStack(new WorldPosition(30, 14), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader)));
        map.PlaceResource(new WorldPosition(12, 20), WorldResourceType.Gold);
        map.PlaceBag(new WorldPosition(16, 22), 0);
        Assert.That(map.PlaceRod(new WorldPosition(24, 24), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Water.");
        Assert.That(map.PlaceRod(new WorldPosition(36, 10), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Mountain.");
        Assert.That(map.PlaceRod(new WorldPosition(6, 6), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Capital.");
        Assert.That(map.PlaceRod(new WorldPosition(20, 4), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Blocked), "Landmark.");
        Assert.That(map.PlaceRod(new WorldPosition(30, 14), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Occupied), "Army.");
        Assert.That(map.PlaceRod(new WorldPosition(12, 20), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Occupied), "Resource.");
        Assert.That(map.PlaceRod(new WorldPosition(16, 22), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.Occupied), "Bag.");
        Assert.That(map.PlaceRod(new WorldPosition(60, 4), WorldRace.Human).Error, Is.EqualTo(CustomMapPlacementError.OutsideMap));

        // Only races on the map: no neutral rods.
        Assert.That(map.PlaceRod(new WorldPosition(30, 20), WorldRace.Neutral).Error, Is.EqualTo(CustomMapPlacementError.UnknownOwner));
        Assert.That(map.PlaceRod(new WorldPosition(30, 20), WorldRace.Dwarf).Error, Is.EqualTo(CustomMapPlacementError.UnknownOwner));

        // Forests and roads are fine and stay.
        Assert.That(map.PlaceRod(new WorldPosition(10, 30), WorldRace.Elf).Error, Is.Null);
        Assert.That(map.GetCell(new WorldPosition(10, 30)).Feature, Is.EqualTo(WorldMapFeature.Forest));
        Assert.That(map.GetCell(new WorldPosition(10, 31)), Is.EqualTo(map.GetCell(new WorldPosition(10, 31)) with { Terrain = WorldMapTerrain.Elf, Feature = WorldMapFeature.Forest }));
        Assert.That(map.SetRoad(new WorldPosition(20, 10), true), Is.True);
        Assert.That(map.PlaceRod(new WorldPosition(20, 10), WorldRace.Human).Error, Is.Null);
        Assert.That(map.GetCell(new WorldPosition(20, 10)).Feature, Is.EqualTo(WorldMapFeature.Road));

        // Nothing else goes on a rod; water and mountain brushes leave it alone, land can be painted under it.
        WorldPosition at = new(14, 14);
        Assert.That(map.PlaceStack(at, WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.EqualTo(CustomMapStackError.Blocked));
        Assert.That(map.PlaceResource(at, WorldResourceType.Gold), Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(map.PlaceBag(at, 0).Error, Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(map.PlaceVillage(new WorldPosition(12, 12), 1, WorldRace.Neutral, "").Error, Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(map.PlaceLandmark(new WorldPosition(13, 13), Landmark(3)).Error, Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(map.SetRoad(at, true), Is.False);
        Assert.That(map.FindRoadPath(new WorldPosition(14, 17), new WorldPosition(14, 11))!.Value, Does.Not.Contain(at), "Roads go around rods.");
        Assert.That(map.Paint(at, 0, CustomMapBrush.Water, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.Paint(at, 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.False);
        Assert.That(map.Paint(at, 0, CustomMapBrush.Land, WorldMapTerrain.Undead, random), Is.True);
        Assert.That(map.GetCell(at).Terrain, Is.EqualTo(WorldMapTerrain.Undead));

        // Removing a rod leaves its land, as in the game; IDs are not reused and copies keep their rods.
        CustomMap copy = map.Clone();
        Assert.That(map.RemoveRod(at), Is.True);
        Assert.That(map.RemoveRod(at), Is.False);
        Assert.That(map.GetCell(new WorldPosition(14, 15)).Terrain, Is.EqualTo(WorldMapTerrain.Human));
        Assert.That((map.Rods.Count, copy.Rods.Count), Is.EqualTo((2, 3)));
        Assert.That(map.PlaceRod(new WorldPosition(14, 14), WorldRace.Human).Rod!.Id, Is.EqualTo(4));
    }

    [Test]
    public void RodResourceTest()
    {
        CustomMap map = CreateMap();

        // Land that reaches a resource takes the whole 3x3 around it along: the mine changes owner.
        map.PlaceResource(new WorldPosition(34, 18), WorldResourceType.Gold);
        CustomMapPlacementPreview preview = map.PreviewRod(new WorldPosition(34, 20), WorldRace.Elf);
        Assert.That(preview.Error, Is.Null);
        Assert.That(preview.Count(CustomMapTileReason.ClaimsLand), Is.EqualTo(10), "2 tiles plus the mine's 3x3.");
        Assert.That(TilesWith(preview, CustomMapTileStatus.Ok), Is.EquivalentTo(new[] { new WorldPosition(34, 20) }));
        Assert.That(map.GetLandOwner(new WorldPosition(34, 18)), Is.Null);
        map.PlaceRod(new WorldPosition(34, 20), WorldRace.Elf);
        Assert.That(map.GetLandOwner(new WorldPosition(34, 18)), Is.EqualTo(WorldRace.Elf));
        Assert.That(new WorldFootprint(new WorldPosition(33, 17), 3, 3).EnumerateTiles().All(tile => map.GetLandOwner(tile) == WorldRace.Elf), Is.True);
        Assert.That(TerrainTiles(map, WorldMapTerrain.Elf).Count(tile => tile.GetDistance(new WorldPosition(34, 19)) <= 3), Is.EqualTo(10));

        // A rod next to a mine protects it: another race's land doesn't spread into the 3x3 around it.
        map.PlaceResource(new WorldPosition(40, 30), WorldResourceType.LifeMana);
        map.PlaceRod(new WorldPosition(41, 31), WorldRace.Human);
        Assert.That(map.GetLandOwner(new WorldPosition(40, 30)), Is.EqualTo(WorldRace.Human));
        CustomMapPlacementPreview blocked = map.PreviewRod(new WorldPosition(40, 28), WorldRace.Elf);
        Assert.That(blocked.Tiles.Where(tile => tile.Reason == CustomMapTileReason.ClaimsLand).Select(tile => tile.Position),
            Is.EquivalentTo(new[] { new WorldPosition(40, 27), new WorldPosition(41, 28) }), "(40, 29) is next to the protected mine, so it is skipped.");
        map.PlaceRod(new WorldPosition(40, 28), WorldRace.Elf);
        Assert.That(map.GetLandOwner(new WorldPosition(40, 30)), Is.EqualTo(WorldRace.Human));

        // Capitals and villages of a race stop the spread; tiles that are already the race's land are walked over.
        CustomMap open = CustomMap.Create("S600SC0000", "Open", 32, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Elf]);
        open.PlaceCapital(WorldRace.Elf, new WorldPosition(10, 11));
        open.PlaceRod(new WorldPosition(10, 10), WorldRace.Human);
        Assert.That(TerrainTiles(open, WorldMapTerrain.Human), Is.EquivalentTo(new[] { new WorldPosition(10, 9), new WorldPosition(11, 10) }), "South is the Elf capital.");
        open.Paint(new WorldPosition(20, 20), 1, CustomMapBrush.Land, WorldMapTerrain.Human, new Random(1));
        open.PlaceRod(new WorldPosition(20, 20), WorldRace.Human);
        Assert.That(TerrainTiles(open, WorldMapTerrain.Human).Where(tile => tile.GetDistance(new WorldPosition(20, 20)) == 2),
            Is.EquivalentTo(new[] { new WorldPosition(20, 22), new WorldPosition(20, 18) }), "Inside its own land the rod claims the nearest tiles beyond it.");
    }

    private static IEnumerable<WorldPosition> TerrainTiles(CustomMap map, WorldMapTerrain terrain)
    {
        for (int y = 0; y < map.Size; y++)
        {
            for (int x = 0; x < map.Size; x++)
            {
                if (map.GetCell(new WorldPosition(x, y)).Terrain == terrain)
                {
                    yield return new WorldPosition(x, y);
                }
            }
        }
    }

    // A map for the rod tests: one of everything, race land patches, villages of both kinds, a mountain-type
    // landmark, a cluster of resources and rods of both races, one of them guarding a mine.
    private CustomMap CreateRodMap()
    {
        CustomMap map = CreateBusyMap();
        Random random = new(3);

        map.PlaceVillage(new WorldPosition(26, 10), 1, WorldRace.Neutral, "Free");
        map.PlaceVillage(new WorldPosition(34, 30), 2, WorldRace.Elf, "Grove");
        map.PlaceLandmark(new WorldPosition(10, 36), Landmark(3, mountain: true));
        map.Paint(new WorldPosition(20, 36), 2, CustomMapBrush.Land, WorldMapTerrain.Human, random);
        map.Paint(new WorldPosition(40, 20), 2, CustomMapBrush.Land, WorldMapTerrain.Elf, random);
        map.Paint(new WorldPosition(14, 40), 1, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);

        foreach (WorldPosition position in new WorldPosition[] { new(24, 34), new(25, 36), new(27, 35), new(36, 22), new(8, 40), new(30, 42), new(44, 12) })
        {
            Assert.That(map.PlaceResource(position, WorldResourceType.Gold), Is.Null, $"Resource at {position}.");
        }

        Assert.That(map.PlaceRod(new WorldPosition(31, 43), WorldRace.Elf).Error, Is.Null, "Guards the mine at 30, 42.");
        Assert.That(map.PlaceRod(new WorldPosition(22, 32), WorldRace.Human).Error, Is.Null);
        Assert.That(map.PlaceRod(new WorldPosition(42, 14), WorldRace.Elf).Error, Is.Null);

        return map;
    }

    // The editor's rod spread is a port of the game's: on every tile where a rod fits, for both races, placing it in
    // the editor gives the same land as the game's ExpansionCalculator does for a rod planted on the loaded map.
    [Test]
    public void RodPaintAgreesWithGameTest()
    {
        CustomMap map = CreateRodMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State;
        Assert.That(state.Rods.Count, Is.EqualTo(3));
        Assert.That(state.Map.Cells.Select(cell => cell.Terrain), Is.EqualTo(map.Cells.Select(cell => cell.Terrain)), "The game loads the editor's land.");

        int placed = 0;
        int withResources = 0;

        foreach (WorldRace race in new[] { WorldRace.Human, WorldRace.Elf })
        {
            WorldPlayerId playerId = state.Players.Values.Single(player => player.Race == race).Id;
            WorldMapTerrain terrain = WorldHelpers.GetNativeTerrain(race);

            for (int y = 0; y < map.Size; y++)
            {
                for (int x = 0; x < map.Size; x++)
                {
                    WorldPosition tile = new(x, y);

                    if (map.PreviewRod(tile, race).Error is not null)
                    {
                        continue;
                    }

                    CustomMap copy = map.Clone();
                    Assert.That(copy.PlaceRod(tile, race).Error, Is.Null);

                    WorldRod rod = new(new WorldRodId("Rod0001"), playerId, tile);
                    WorldState planted = state with { Rods = state.Rods.Add(rod.Id, rod) };
                    WorldMap game = ExpansionCalculator.ExpandRodTerrain(planted, context, rod, terrain);

                    Assert.That(copy.Cells.Select(cell => cell.Terrain), Is.EqualTo(game.Cells.Select(cell => cell.Terrain)), $"{race} rod at {tile}");

                    placed++;

                    if (copy.Cells.Select(cell => cell.Terrain).Zip(map.Cells.Select(cell => cell.Terrain)).Count(pair => pair.First != pair.Second) > CustomMap.RodTilesPerTurn)
                    {
                        withResources++;
                    }
                }
            }
        }

        TestContext.Out.WriteLine($"{placed} rods compared, {withResources} took a resource's 3x3 along");
        Assert.That(placed, Is.GreaterThan(1000));
        Assert.That(withResources, Is.GreaterThan(20));
    }

    [Test]
    public void RodSaveAndLoadTest()
    {
        CustomMap map = CreateRodMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        // Saved as SRod rows owned by the race's player, the first rods ever read from a scenario file.
        ScenarioDatabase database = store.LoadDatabase(map.Id);
        Assert.That(database.ScenarioRodsByScenario[new Db.ScenarioId(map.Id)].Select(row => (row.RodId.Value, row.OwnerId.Value, row.PositionX, row.PositionY)), Is.EquivalentTo(new[]
        {
            ("S600RO0001", "S600PL0002", 31, 43),
            ("S600RO0002", "S600PL0001", 22, 32),
            ("S600RO0003", "S600PL0002", 42, 14)
        }));

        WorldState state = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        Assert.That(state.Rods.Values.Select(rod => (rod.Id.Value, state.Players[rod.OwnerId].Race, rod.Position)), Is.EquivalentTo(new[]
        {
            (CustomMapWriter.GetRodId(map.Id, 1), WorldRace.Elf, new WorldPosition(31, 43)),
            (CustomMapWriter.GetRodId(map.Id, 2), WorldRace.Human, new WorldPosition(22, 32)),
            (CustomMapWriter.GetRodId(map.Id, 3), WorldRace.Elf, new WorldPosition(42, 14))
        }));
        Assert.That(WorldPlan.For(state).IsObstacleAt(new WorldPosition(22, 32)), Is.True, "Rods block armies.");

        // Reopened, the map is the same; the editor's quick preview update shows rods too.
        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Rods, Is.EquivalentTo(map.Rods));
        Assert.That(reopened.Cells, Is.EqualTo(map.Cells));
        Assert.That(reopened.Landmarks.Single(landmark => landmark.Mountain).TopLeft, Is.EqualTo(new WorldPosition(10, 36)), "Mountain-type flag read back.");
        Assert.That(reopened.Landmarks, Is.EquivalentTo(map.Landmarks));

        WorldState preview = CustomMapStore.ApplyTerrain(state with { Rods = ImmutableSortedDictionary<WorldRodId, WorldRod>.Empty }, map);
        Assert.That(preview.Rods, Is.EqualTo(state.Rods));
    }

    // Locations: default names, snapping onto the map, picking among overlaps, move/resize/rename/remove.
    [Test]
    public void LocationRulesTest()
    {
        CustomMap map = CreateMap();

        CustomMapLocation first = map.PlaceLocation(new WorldPosition(10, 10), 2);
        CustomMapLocation second = map.PlaceLocation(new WorldPosition(11, 11), 0, "  Trap  ");
        CustomMapLocation third = map.PlaceLocation(new WorldPosition(0, 47), 3);
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(new CustomMapLocation(1, "Location 1", new WorldPosition(10, 10), 2)));
            Assert.That(second.Name, Is.EqualTo("Trap"), "Names are trimmed.");
            Assert.That(third.Name, Is.EqualTo("Location 2"), "Default names count only default names.");
            Assert.That(third.Center, Is.EqualTo(new WorldPosition(3, 44)), "A square leaving the map snaps to the nearest fitting centre.");
            Assert.That(first.Footprint, Is.EqualTo(new WorldFootprint(new WorldPosition(8, 8), 5, 5)));
        });

        // Overlaps: the selected location wins, otherwise the smallest; both are listed under the cursor.
        Assert.Multiple(() =>
        {
            Assert.That(map.PickLocation(new WorldPosition(11, 11))!.Id, Is.EqualTo(second.Id));
            Assert.That(map.PickLocation(new WorldPosition(11, 11), first.Id)!.Id, Is.EqualTo(first.Id));
            Assert.That(map.PickLocation(new WorldPosition(12, 12), second.Id)!.Id, Is.EqualTo(first.Id), "The selected one only wins where it covers the tile.");
            Assert.That(map.PickLocation(new WorldPosition(20, 20)), Is.Null);
            Assert.That(map.GetLocationsAt(new WorldPosition(11, 11)).Select(location => location.Id), Is.EqualTo(new[] { first.Id, second.Id }));
        });

        // Move and resize keep ID and name and snap; a blank rename is ignored.
        Assert.That(map.MoveLocation(first.Id, new WorldPosition(47, 0)), Is.EqualTo(first with { Center = new WorldPosition(45, 2) }));
        Assert.That(map.ResizeLocation(first.Id, 3)!.Center, Is.EqualTo(new WorldPosition(44, 3)));
        Assert.That(map.RenameLocation(first.Id, "Northern Pass")!.Name, Is.EqualTo("Northern Pass"));
        Assert.That(map.RenameLocation(first.Id, "   ")!.Name, Is.EqualTo("Northern Pass"));
        Assert.That(() => map.ResizeLocation(first.Id, 4), Throws.TypeOf<ArgumentOutOfRangeException>(), "Radius stays 0-3 like the engine.");
        Assert.That(map.MoveLocation(99, new WorldPosition(5, 5)), Is.Null);

        // Removing frees the default name and the clone is independent.
        CustomMap clone = map.Clone();
        Assert.That(map.RemoveLocation(third.Id), Is.True);
        Assert.That(map.RemoveLocation(third.Id), Is.False);
        Assert.That(clone.Locations, Has.Count.EqualTo(3));
        Assert.That(map.PlaceLocation(new WorldPosition(30, 30), 1).Name, Is.EqualTo("Location 1"));
        Assert.That(map.Locations.Max(location => location.Id), Is.EqualTo(3), "New IDs are the highest + 1, like the other objects.");
    }

    // Locations save as SLoc rows with Tscen names, load into the game's scenario provider with the same tiles, and
    // read back into the editor unchanged. On their own they change nothing in the game.
    [Test]
    public void LocationSaveAndLoadTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        WorldState before = ScenarioLoader.Load(globalDb, SaveAndLoadDatabase(store, map), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;

        map.PlaceLocation(new WorldPosition(20, 20), 0, "Северный перевал");
        map.PlaceLocation(new WorldPosition(21, 21), 1);
        map.PlaceLocation(new WorldPosition(30, 12), 2, "Silk Wood Warning");
        map.PlaceLocation(new WorldPosition(47, 47), 3);
        ScenarioDatabase database = SaveAndLoadDatabase(store, map);

        Assert.That(database.ScenarioLocationsByScenario[new Db.ScenarioId(map.Id)].Select(row => (row.LocationId.Value, row.PositionX, row.PositionY, row.Radius)), Is.EqualTo(new[]
        {
            ("S600LO0001", 20, 20, 0),
            ("S600LO0002", 21, 21, 1),
            ("S600LO0003", 30, 12, 2),
            ("S600LO0004", 44, 44, 3)
        }));
        Assert.That(database.TextScenariosByScenario[new Db.ScenarioId(map.Id)].Single(text => text.IdObject.Value == "S600LO0001").Text, Is.EqualTo("Северный перевал"));

        Scenario scenario = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables());
        Assert.That(scenario.Provider.Locations.Select(location => location.Id.Value), Is.EqualTo(map.Locations.Select(location => CustomMapWriter.GetLocationId(map.Id, location.Id))));

        // Agreement: the editor's square is exactly the game's zone, tile for tile.
        foreach (CustomMapLocation location in map.Locations)
        {
            ScenarioLocationDefinition loaded = scenario.Provider.GetLocation(new ScenarioLocationId(CustomMapWriter.GetLocationId(map.Id, location.Id)));
            Assert.That(ScenarioLocationCalculator.EnumerateTiles(loaded, scenario.State.Map), Is.EquivalentTo(location.Footprint.EnumerateTiles()), location.Name);

            for (int y = 0; y < map.Size; y++)
            {
                for (int x = 0; x < map.Size; x++)
                {
                    WorldPosition position = new(x, y);

                    if (ScenarioLocationCalculator.Contains(loaded, position) != location.Contains(position))
                    {
                        Assert.Fail($"{location.Name}: editor and game disagree at {position}.");
                    }
                }
            }
        }

        // Nothing in the world changes: locations aren't world objects.
        Assert.That(scenario.State.Stacks.Keys, Is.EqualTo(before.Stacks.Keys));
        Assert.That(scenario.State.Fortifications.Keys, Is.EqualTo(before.Fortifications.Keys));

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.Locations, Is.EqualTo(map.Locations));

        // Saving the reopened map keeps the IDs, so later events and orders still point at the same zones.
        reopened.RemoveLocation(2);
        reopened.PlaceLocation(new WorldPosition(5, 5), 0);
        store.Save(reopened);
        Assert.That(store.Open(map.Id, definitions).Locations.Select(location => (location.Id, location.Name)), Is.EqualTo(new[]
        {
            (1, "Северный перевал"),
            (3, "Silk Wood Warning"),
            (4, "Location 2"),
            (5, "Location 1")
        }));
    }

    // Gallean Upgrade (switchable AI): on a fresh custom map Classic's capital leader used to wait to save up
    // for a second leader (the custom-map idle loop); Classic+ (and every personality) doesn't, so its leader goes out.
    // Since upstream 0.16.5 (8b60959d, no leader purchase while the entrance is occupied) Classic's leader leaves too.
    [TestCase(AiBrainRegistry.ClassicId, true)]
    [TestCase(AiPersonalities.ClassicPlusId, true)]
    public void CapitalLeaderLeavesWithClassicPlusTest(string worldAi, bool leaves)
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = true })))
        };
        GameSession session = new(context, state) { AllowAiOnly = true, Ai = new AiSelection(worldAi, null) };
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        WorldPlayerId human = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Human).Id;
        WorldPosition entrance = WorldPlan.For(session.World.State).GetCapital(human)!.Entrance;

        bool left = false;

        while (session.World.State.TurnInfo.TurnNumber <= 6)
        {
            session.ExecuteAiAction();
            left |= session.World.State.Stacks.Values.Any(stack => stack.OwnerId == human && stack.Position != entrance);
        }

        // (Classic+ leaves on turn 3 here; whether the army survives what it meets doesn't matter.)
        Assert.That(left, Is.EqualTo(leaves));
    }

    // Gallean Upgrade, overflow spending phase 3b: with 9999 gold Classic+ upgrades its cities (one level per city
    // per turn); Classic never upgrades cities.
    [TestCase(AiBrainRegistry.ClassicId, 1)]
    [TestCase(AiPersonalities.ClassicPlusId, 2)]
    public void CityUpgradeTest(string worldAi, int expectedLevel)
    {
        CustomMap map = CreateMap();
        Assert.That(map.PlaceVillage(new WorldPosition(10, 10), 1, WorldRace.Human, "North").Error, Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(10, 16), 1, WorldRace.Human, "South").Error, Is.Null);
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with
            {
                IsAi = true,
                Resources = pair.Value.Resources with { Gold = 9999 }
            })))
        };
        GameSession session = new(context, state) { AllowAiOnly = true, Ai = new AiSelection(worldAi, null) };
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        WorldPlayerId human = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Human).Id;

        while (session.World.State.TurnInfo.TurnNumber == 1)
        {
            session.ExecuteAiAction();
        }

        int[] levels = [.. session.World.State.Fortifications.Values.OfType<WorldCity>().Where(city => city.Owner == human).Select(city => city.DefinitionId.Level)];
        Assert.That(levels, Has.Length.EqualTo(2));
        Assert.That(levels, Is.All.EqualTo(expectedLevel));
    }

    // Gallean Upgrade, overflow spending (docs/ai-overflow-spending.md, phase 3): with 9999 gold Classic buys one
    // unit per turn; Classic+ (every personality) keeps buying units and hires extra leaders.
    [Test]
    public void GoldSpendingTest()
    {
        (int Units, int Gold) PlayFirstTurn(string worldAi)
        {
            CustomMap map = CreateMap();
            CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
            store.Save(map);

            GlobalVariables globals = new();
            Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
            EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
            WorldState state = scenario.State with
            {
                Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with
                {
                    IsAi = true,
                    Resources = pair.Value.Resources with { Gold = 9999 }
                })))
            };
            GameSession session = new(context, state) { AllowAiOnly = true, Ai = new AiSelection(worldAi, null) };
            Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

            WorldPlayerId first = session.World.State.TurnInfo.CurrentPlayerId;
            int Units() => session.World.State.Stacks.Values.Where(stack => stack.OwnerId == first).Sum(stack => stack.Units.GetUnits().Count()) +
                           session.World.State.Fortifications.Values.Where(fortification => fortification.Owner == first).Sum(fortification => fortification.Garrison.GetUnits().Count());
            int before = Units();

            while (session.World.State.TurnInfo.CurrentPlayerId == first)
            {
                session.ExecuteAiAction();
            }

            return (Units() - before, session.World.State.Players[first].Resources.Gold);
        }

        (int classicUnits, int classicGold) = PlayFirstTurn(AiBrainRegistry.ClassicId);
        (int spenderUnits, int spenderGold) = PlayFirstTurn(AiPersonalities.ClassicPlusId);

        Assert.That(classicUnits, Is.LessThanOrEqualTo(2), "Classic: one unit, at most one leader");
        Assert.That(spenderUnits, Is.GreaterThan(classicUnits + 1));
        Assert.That(spenderGold, Is.LessThan(classicGold));
        TestContext.Out.WriteLine($"Classic +{classicUnits} units, {classicGold} gold; Classic+ +{spenderUnits} units, {spenderGold} gold");
    }

    // Gallean Upgrade (AI designer, phase 5): an AI-only game on CreateMap's map where the Human player uses a
    // designed AI with these rules (every other player Classic+). Optional: the whole map explored.
    private (GameSession Session, WorldPlayerId Human, WorldPosition HumanEntrance, WorldPosition ElfEntrance) DesignedGame(DesignedWorldRules rules, bool reveal = false)
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        Gallean.Common.ImmutableBitmap explored = Gallean.Common.ImmutableBitmap.Create(scenario.State.Map.Width, scenario.State.Map.Height, initialValue: true);

        WorldState state = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with
            {
                IsAi = true,
                FogOfWar = reveal ? explored : pair.Value.FogOfWar,
                AiOverride = pair.Value.Race == WorldRace.Human ? new WorldAiOverride("custom:behaviour-test", null) : null
            })))
        };

        AiBrainRegistry.SetDesignedWorldAis([new DesignedWorldAi("custom:behaviour-test", "Behaviour test", [DesignedWorldStage.Classic with { Rules = rules }])]);
        GameSession session = new(context, state) { AllowAiOnly = true, Ai = new AiSelection(AiPersonalities.ClassicPlusId, null) };
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        WorldPlayerId human = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Human).Id;
        WorldPlayerId elf = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Elf).Id;
        WorldPlan plan = WorldPlan.For(session.World.State);

        return (session, human, plan.GetCapital(human)!.Entrance, plan.GetCapital(elf)!.Entrance);
    }

    private static void PlayUntilTurn(GameSession session, int turn, Action? afterEachAction = null)
    {
        while (session.World.State.TurnInfo.TurnNumber <= turn && !session.World.State.ScenarioState.IsEnded)
        {
            session.ExecuteAiAction();
            afterEachAction?.Invoke();
        }
    }

    [Test]
    [NonParallelizable]
    public void KeepArmiesHomeTest()
    {
        try
        {
            int Furthest(DesignedWorldRules rules)
            {
                (GameSession session, WorldPlayerId human, WorldPosition home, _) = DesignedGame(rules);
                int furthest = 0;
                PlayUntilTurn(session, 6, () => furthest = Math.Max(furthest,
                    session.World.State.Stacks.Values.Where(stack => stack.OwnerId == human).Select(stack => stack.Position.GetDistance(home)).DefaultIfEmpty(0).Max()));

                return furthest;
            }

            // Without the block the capital leader leaves on turn 3 (CapitalLeaderLeavesWithClassicPlusTest).
            Assert.That(Furthest(new DesignedWorldRules(WaitForFreeCapital: true)), Is.GreaterThan(WorldAiPlanner.HomeRadius));
            Assert.That(Furthest(new DesignedWorldRules(WaitForFreeCapital: true, KeepArmiesHome: 1)), Is.LessThanOrEqualTo(WorldAiPlanner.HomeRadius));
        }
        finally
        {
            AiBrainRegistry.SetDesignedWorldAis([]);
        }
    }

    [Test]
    [NonParallelizable]
    public void GatherBeforeAttackingTest()
    {
        try
        {
            // With one army and "gather 2" it never attacks (Classic+ attacks on turn 3-4 on this map).
            (GameSession session, WorldPlayerId human, _, _) = DesignedGame(new DesignedWorldRules(WaitForFreeCapital: true, GatherArmies: 2));
            List<WorldPlayerId?> attackers = [];
            using IDisposable subscription = session.BattleStarted.Subscribe(battle => attackers.Add(battle.AttackerOwnerId));

            PlayUntilTurn(session, 6);

            Assert.That(attackers, Does.Not.Contain(human));

            (GameSession classic, WorldPlayerId classicHuman, _, _) = DesignedGame(new DesignedWorldRules(WaitForFreeCapital: true));
            List<WorldPlayerId?> classicAttackers = [];
            using IDisposable classicSubscription = classic.BattleStarted.Subscribe(battle => classicAttackers.Add(battle.AttackerOwnerId));
            PlayUntilTurn(classic, 6);
            Assert.That(classicAttackers, Does.Contain(classicHuman), "the same AI without the block attacks on this map");
        }
        finally
        {
            AiBrainRegistry.SetDesignedWorldAis([]);
        }
    }

    [Test]
    [NonParallelizable]
    public void RushEnemyCapitalTest()
    {
        try
        {
            int ClosestAfter(DesignedWorldRules rules)
            {
                (GameSession session, WorldPlayerId human, _, WorldPosition enemy) = DesignedGame(rules, reveal: true);
                int closest = int.MaxValue;
                PlayUntilTurn(session, 5, () => closest = Math.Min(closest,
                    session.World.State.Stacks.Values.Where(stack => stack.OwnerId == human).Select(stack => stack.Position.GetDistance(enemy)).DefaultIfEmpty(int.MaxValue).Min()));

                return closest;
            }

            int plain = ClosestAfter(new DesignedWorldRules(WaitForFreeCapital: true));
            int rush = ClosestAfter(new DesignedWorldRules(WaitForFreeCapital: true, RushEnemyCapital: true));
            TestContext.Out.WriteLine($"closest to the elven capital by turn 5: plain {plain}, rush {rush}");

            Assert.That(rush, Is.LessThan(plain));
        }
        finally
        {
            AiBrainRegistry.SetDesignedWorldAis([]);
        }
    }

    [Test]
    [NonParallelizable]
    public void GoldReserveTest()
    {
        try
        {
            int LowestGold(DesignedWorldRules rules, out WorldPlayerId humanId)
            {
                (GameSession session, WorldPlayerId human, _, _) = DesignedGame(rules);
                humanId = human;
                int lowest = int.MaxValue;
                PlayUntilTurn(session, 6, () => lowest = Math.Min(lowest, session.World.State.Players[human].Resources.Gold));

                return lowest;
            }

            int plain = LowestGold(new DesignedWorldRules(WaitForFreeCapital: true), out _);
            int reserve = LowestGold(new DesignedWorldRules(WaitForFreeCapital: true, GoldReserve: 400), out _);
            TestContext.Out.WriteLine($"lowest treasury in 6 turns: plain {plain}, reserve 400 -> {reserve}");

            Assert.That(plain, Is.LessThan(400), "the same AI without the block spends below 400");
            Assert.That(reserve, Is.GreaterThanOrEqualTo(400));
        }
        finally
        {
            AiBrainRegistry.SetDesignedWorldAis([]);
        }
    }

    // Gallean Upgrade (AI designer, phase 4): the shared tournament runner counts a designed AI's stages and
    // replays a seed exactly.
    [Test]
    [NonParallelizable]
    public void TournamentRunnerCountsStagesTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);
        DesignedWorldAi design = new("custom:runner-test", "Runner test", [
            DesignedWorldStage.Classic with { Name = "Late", When = [[new DesignedStageCondition.FromTurn(4)]] },
            DesignedWorldStage.Classic with { Name = "Early" }
        ]);

        try
        {
            AiBrainRegistry.SetDesignedWorldAis([design]);
            AiTournamentRunner runner = new(globalDb, campaignDb, store.LoadDatabase(map.Id), map.Id, maxTurns: 6);
            AiContender designed = new(design.Id, AiBrainRegistry.ClassicId);
            AiContender classic = new(AiBrainRegistry.ClassicId, AiBrainRegistry.ClassicId);

            IReadOnlyList<(AiContender[] Seating, int Seed)> plan = runner.Plan([designed, classic], gamesPerRotation: 1, firstSeed: 7);
            Assert.That(plan.Select(game => (game.Seating[0], game.Seed)), Is.EqualTo(new[] { (designed, 7), (classic, 8) }));

            AiGameResult first = runner.Play(plan[0].Seating, plan[0].Seed);
            AiGameResult again = runner.Play(plan[0].Seating, plan[0].Seed);

            AiPlayerResult mine = first.Players.Single(player => player.Contender == designed);
            Assert.That(mine.StageTurns.Keys, Is.EquivalentTo(new[] { "Early", "Late" }));
            Assert.That(mine.StageTurns.Values.Sum(), Is.EqualTo(mine.Turns + 1).Or.EqualTo(mine.Turns));
            Assert.That(first.Players.Single(player => player.Contender == classic).StageTurns, Is.Empty);
            Assert.That(again.Players.Select(player => (player.CitiesAtEnd, player.FirstCaptureTurn, player.IsDefeated, player.Turns)),
                Is.EqualTo(first.Players.Select(player => (player.CitiesAtEnd, player.FirstCaptureTurn, player.IsDefeated, player.Turns))));

            IReadOnlyList<AiContenderSummary> summary = AiContenderSummary.Summarize([designed, classic], [first]);
            Assert.That(summary[0].StageTurns, Is.EqualTo(mine.StageTurns));
        }
        finally
        {
            AiBrainRegistry.SetDesignedWorldAis([]);
        }
    }

    private static ScenarioDatabase SaveAndLoadDatabase(CustomMapStore store, CustomMap map)
    {
        store.Save(map);

        return store.LoadDatabase(map.Id);
    }

    // The AI plays a map with rods: the game spreads their land every turn.
    [Test]
    public void RodPlayTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        WorldPosition humanRod = new(20, 40);

        map.PlaceRod(humanRod, WorldRace.Human);
        map.PlaceRod(new WorldPosition(40, 20), WorldRace.Elf);
        map.PlaceResource(new WorldPosition(20, 43), WorldResourceType.Gold);
        store.Save(map);

        ScenarioConfiguration configuration = new([new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")], WorldDifficulty.Average, Leader: null);
        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Create(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals, configuration);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState aiState = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = true })))
        };
        GameSession session = new(context, aiState);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        int HumanLandNearRod()
        {
            WorldMap world = session.World.State.Map;

            return Enumerable.Range(0, world.Width * world.Height)
                .Select(index => new WorldPosition(index % world.Width, index / world.Width))
                .Count(position => position.GetDistance(humanRod) <= 4 && world.GetCellAt(position).Terrain == WorldMapTerrain.Human);
        }

        int before = HumanLandNearRod();
        TestWorldAiRunner runner = new(session, context);

        for (int i = 0; i < 9; i++)
        {
            runner.PlayTurn();
        }

        int after = HumanLandNearRod();
        TestContext.Out.WriteLine($"Turn {session.World.State.TurnInfo.TurnNumber}: Empire land near its rod {before} -> {after}, rods {session.World.State.Rods.Count}");
        Assert.That(session.World.State.Rods.Count, Is.GreaterThanOrEqualTo(2));
        Assert.That(after, Is.GreaterThanOrEqualTo(before + (2 * CustomMap.RodTilesPerTurn)));
    }

    // The economy overview counts resources by the land under them and takes income from the game's own code, at
    // Average difficulty whatever the map's difficulty.
    [Test]
    public void EconomyTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Random random = new(1);

        map.Paint(new WorldPosition(14, 12), 1, CustomMapBrush.Land, WorldMapTerrain.Human, random);
        map.Paint(new WorldPosition(34, 16), 1, CustomMapBrush.Land, WorldMapTerrain.Elf, random);
        Assert.That(map.PlaceResource(new WorldPosition(14, 12), WorldResourceType.Gold), Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(14, 13), WorldResourceType.LifeMana), Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(34, 16), WorldResourceType.GroveMana), Is.Null);
        Assert.That(map.PlaceResource(new WorldPosition(20, 40), WorldResourceType.Gold), Is.Null, "Neutral land.");
        Assert.That(map.PlaceResource(new WorldPosition(30, 36), WorldResourceType.Gold), Is.Null, "Undead land: no Undead player, so nobody's.");
        Assert.That(map.PlaceResource(new WorldPosition(30, 37), WorldResourceType.DeathMana), Is.Null);
        Assert.That(map.PlaceRod(new WorldPosition(16, 20), WorldRace.Human).Error, Is.Null);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        CustomMapEconomy economy = CustomMapEconomy.Calculate(scenario.State, context);

        // Base income: 100 gold and 25 of the race's own mana; 50 per resource on its land.
        CustomMapEconomyRace empire = economy.GetRace(WorldRace.Human)!;
        Assert.That(empire.Rows, Is.EqualTo(new[]
        {
            new CustomMapEconomyRow(WorldResourceType.Gold, 1, 100, 50),
            new CustomMapEconomyRow(WorldResourceType.LifeMana, 1, 25, 50)
        }));
        Assert.That(empire.GetRow(WorldResourceType.Gold)!.Total, Is.EqualTo(150));
        Assert.That(empire.Rods, Is.EqualTo(1));
        Assert.That(empire.LandTiles, Is.EqualTo(map.Cells.Count(cell => cell.Terrain == WorldMapTerrain.Human)));
        Assert.That(empire.LandPercent, Is.EqualTo(TerrainTransformCalculator.GetTransformedPercentage(scenario.State.Map, WorldMapTerrain.Human)));
        Assert.That(empire.LandPercent, Is.GreaterThan(0));

        CustomMapEconomyRace elves = economy.GetRace(WorldRace.Elf)!;
        Assert.That(elves.Rows, Is.EqualTo(new[]
        {
            new CustomMapEconomyRow(WorldResourceType.Gold, 0, 100, 0),
            new CustomMapEconomyRow(WorldResourceType.GroveMana, 1, 25, 50)
        }));
        Assert.That(elves.Rods, Is.Zero);
        Assert.That(economy.Races.Select(race => race.Race), Is.EquivalentTo(new[] { WorldRace.Human, WorldRace.Elf }));
        Assert.That(economy.Unclaimed, Is.EqualTo(new[] { (WorldResourceType.Gold, 2), (WorldResourceType.DeathMana, 1) }));

        // The same numbers as the game's own income query for a human player at Average.
        WorldPlayer player = scenario.State.Players.Values.Single(candidate => candidate.Race == WorldRace.Human);
        WorldState humanAverage = scenario.State with
        {
            Difficulty = WorldDifficulty.Average,
            Players = scenario.State.Players.SetItem(player.Id, player with { IsAi = false })
        };
        WorldGetPlayerInfoCommand.Result info = new WorldGetPlayerInfoCommand(player.Id).Execute(humanAverage, context).Data!;
        Assert.That((info.TotalIncome.Gold, info.TotalIncome.LifeMana), Is.EqualTo((150, 75)));

        // Always Average: an Easy map (+30 % income) shows the same numbers.
        CustomMapEconomy easy = CustomMapEconomy.Calculate(scenario.State with { Difficulty = WorldDifficulty.Easy }, context);
        Assert.That(easy.GetRace(WorldRace.Human)!.Rows, Is.EqualTo(empire.Rows));
    }

    [Test]
    public void StartingBankTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        // By default 500 gold and 1500 of the race's own mana, the others 0.
        Assert.That(map.Players[0].StartingBank, Is.EqualTo(new WorldResourceSet(500, 0, 0, 1500, 0, 0)), "Empire: life mana.");
        Assert.That(map.Players[1].StartingBank, Is.EqualTo(new WorldResourceSet(500, 0, 0, 0, 0, 1500)), "Elves: grove mana.");

        // Every amount can be set; each stays within 0 and 9999.
        Assert.That(map.SetStartingBank(WorldRace.Human, new WorldResourceSet(800, 50, 0, 2000, 12000, -5)), Is.True);
        WorldResourceSet empire = new(800, 50, 0, 2000, 9999, 0);
        Assert.That(map.Players[0].StartingBank, Is.EqualTo(empire));
        Assert.That(map.SetStartingBank(WorldRace.Human, empire), Is.False, "Nothing changed.");
        Assert.That(map.SetStartingBank(WorldRace.Dwarf, empire), Is.False, "Not on the map.");
        CustomMap copy = map.Clone();
        Assert.That(copy.Players, Is.EqualTo(map.Players));
        Assert.That(map.SetStartingBank(WorldRace.Human, empire with { Gold = 1 }), Is.True);
        Assert.That(copy.Players, Is.Not.EqualTo(map.Players), "Undo copies keep their banks.");
        map.SetStartingBank(WorldRace.Human, empire);

        // Saved as the player's bank, loaded as the player's resources, read back by the editor.
        store.Save(map);
        ScenarioDatabase database = store.LoadDatabase(map.Id);
        Assert.That(database.ScenarioPlayersByScenario[new Db.ScenarioId(map.Id)].Single(row => row.PlayerId.Value == "S600PL0001").Bank,
            Is.EqualTo(new Db.ResourceSet(800, 50, 0, 2000, 9999, 0)));
        WorldState state = ScenarioLoader.Load(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).State;
        Assert.That(state.Players.Values.Single(player => player.Race == WorldRace.Human).Resources, Is.EqualTo(empire));
        Assert.That(state.Players.Values.Single(player => player.Race == WorldRace.Elf).Resources, Is.EqualTo(new WorldResourceSet(500, 0, 0, 0, 0, 1500)));
        Assert.That(store.Open(map.Id, definitions).Players, Is.EqualTo(map.Players));

        // In the game a human player gets it scaled by difficulty (Hard: 50 %), a computer player as it is.
        ScenarioConfiguration configuration = new([new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")], WorldDifficulty.Hard, Leader: null);
        WorldState hard = ScenarioLoader.Create(globalDb, database, campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables(), configuration).State;
        Assert.That(hard.Players.Values.Single(player => player.Race == WorldRace.Human).Resources, Is.EqualTo(new WorldResourceSet(400, 25, 0, 1000, 4999, 0)));
        Assert.That(hard.Players.Values.Single(player => player.Race == WorldRace.Elf).Resources.GroveMana, Is.EqualTo(1500));

        // Same for all: gold and the other manas as they are, the race's own mana gets the source's own mana (the two swap).
        Assert.That(map.CopyStartingBankToAll(WorldRace.Human), Is.True);
        Assert.That(map.Players[1].StartingBank, Is.EqualTo(new WorldResourceSet(800, 50, 0, 0, 9999, 2000)), "Elves: 2000 grove, the Empire's 0 grove as life.");
        Assert.That(map.Players[0].StartingBank, Is.EqualTo(empire));
        Assert.That(map.CopyStartingBankToAll(WorldRace.Human), Is.False);
    }

    // The spread preview gives the same land as the game's own turns when nobody does anything: every player human
    // and only ending turns, so each turn start spreads land and nothing else changes it.
    [Test]
    public void SpreadPreviewAgreesWithGameTest()
    {
        CustomMap map = CreateRodMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        map.PlaceVillage(new WorldPosition(14, 36), 5, WorldRace.Human, "Big");
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        CustomMapSpreadPreview preview = new(scenario.State, context);
        Assert.That(preview.TurnOrder, Is.EqualTo(new[] { WorldRace.Human, WorldRace.Elf }));
        Assert.That(preview.GetState(0), Is.SameAs(scenario.State));

        WorldState humans = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = false })))
        };
        GameSession session = new(context, humans);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        int players = humans.Players.Count;
        int changed = 0;

        void EndRound()
        {
            for (int i = 0; i < players; i++)
            {
                Assert.That(session.World.DispatchCommand(new WorldEndTurnCommand()).Error, Is.Null);
            }
        }

        // All human: the neutral player (first by ID) starts each round, so a round's spread is complete when the
        // next round begins. Turn 1 has no spread.
        EndRound();

        for (int turn = 1; turn <= 8; turn++)
        {
            EndRound();
            Assert.That(session.World.State.TurnInfo.TurnNumber, Is.EqualTo(turn + 2));
            Assert.That(preview.GetState(turn).Map.Cells.Select(cell => cell.Terrain), Is.EqualTo(session.World.State.Map.Cells.Select(cell => cell.Terrain)), $"After {turn} turns.");
            changed += preview.GetState(turn).Map.Cells.Zip(preview.GetState(turn - 1).Map.Cells).Count(pair => pair.First.Terrain != pair.Second.Terrain);
        }

        TestContext.Out.WriteLine($"{changed} tiles changed owner in 8 turns");
        Assert.That(changed, Is.GreaterThan(200));

        Assert.That((preview.ComputedTurns, preview.AverageTurnTime > TimeSpan.Zero), Is.EqualTo((8, true)));

        // Going back and forth reuses the turns already computed; more than MaxTurns is MaxTurns.
        Assert.That(preview.GetState(3).Map, Is.SameAs(preview.GetState(3).Map));
        Assert.That(preview.GetState(CustomMapSpreadPreview.MaxTurns + 50).Map, Is.SameAs(preview.GetState(CustomMapSpreadPreview.MaxTurns).Map));
    }

    // A map with one of everything close together, for the preview tests.
    private CustomMap CreateBusyMap()
    {
        CustomMap map = CreateMap();
        Random random = new(2);

        map.PlaceVillage(new WorldPosition(4, 16), 2, WorldRace.Human, "Ford");
        map.PlaceStack(new WorldPosition(7, 19), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader)));
        map.PlaceStack(new WorldPosition(14, 12), WorldRace.Neutral, Slots((GridPosition.FrontCenter, NeutralLeader)));
        map.PlaceStack(new WorldPosition(8, 8), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader)));
        Assert.That(map.PlaceStack(new WorldPosition(25, 25), WorldRace.Neutral, Slots((GridPosition.FrontCenter, SeaLeader))).Error, Is.Null, "A sea creature in the lake.");
        map.PlaceRuin(new WorldPosition(20, 12), 0, "Rigel Ruin");
        map.PlaceBag(new WorldPosition(12, 14), 0);
        map.PlaceBag(new WorldPosition(22, 22), 0);
        map.PlaceResource(new WorldPosition(16, 8), WorldResourceType.Gold);
        map.PlaceSite(new WorldPosition(30, 20), CustomMapSiteType.Merchant, 0, "Shop", "");
        map.PlaceLandmark(new WorldPosition(20, 4), Landmark(3));
        map.PlaceLandmark(new WorldPosition(14, 30), Landmark(1));
        map.Paint(new WorldPosition(30, 30), 0, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(18, 18), 1, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(34, 28), 1, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);
        Assert.That((map.Villages.Count, map.Stacks.Count, map.Ruins.Count, map.Bags.Count, map.Resources.Count, map.Sites.Count, map.Landmarks.Count, map.Mountains.Count),
            Is.EqualTo((1, 4, 1, 2, 1, 1, 2, 4)));

        return map;
    }

    // Tiles whose change a player sees on the map: forests and mountains gone, water turned into land.
    private static HashSet<WorldPosition> VisibleChanges(CustomMap before, CustomMap after)
    {
        HashSet<WorldPosition> changed = [];

        for (int y = 0; y < before.Size; y++)
        {
            for (int x = 0; x < before.Size; x++)
            {
                WorldPosition position = new(x, y);
                WorldMapCell old = before.GetCell(position);
                WorldMapCell now = after.GetCell(position);

                if ((old.Feature != WorldMapFeature.None && now.Feature == WorldMapFeature.None) ||
                    (old.Terrain == WorldMapTerrain.Water && now.Terrain != WorldMapTerrain.Water))
                {
                    changed.Add(position);
                }
            }
        }

        return changed;
    }

    private static HashSet<WorldPosition> TilesWith(CustomMapPlacementPreview preview, CustomMapTileStatus status)
    {
        return [.. preview.Tiles.Where(tile => tile.Status == status).Select(tile => tile.Position)];
    }

    // Every tool's preview, on every tile of a busy map, matches what the click does on a copy of the map: the
    // same error, the same footprint, and the amber tiles are exactly the tiles that visibly change.
    [Test]
    public void PreviewAgreesWithPlaceTest()
    {
        CustomMap map = CreateBusyMap();
        WorldLandmarkDefinition landmark = Landmark(3);
        WorldLandmarkDefinition small = Landmark(2);
        Dictionary<string, (int Fits, int Blocked)> counts = [];

        void Check(string tool, CustomMapPlacementPreview preview, Func<CustomMap, (CustomMapPlacementError? Error, WorldFootprint? Footprint)> place)
        {
            CustomMap copy = map.Clone();
            (CustomMapPlacementError? error, WorldFootprint? footprint) = place(copy);

            Assert.That(preview.Error, Is.EqualTo(error), $"{tool} at {preview.Footprint}");

            if (error is null)
            {
                if (footprint is not null)
                {
                    Assert.That(preview.Footprint, Is.EqualTo(footprint), tool);
                }

                Assert.That(TilesWith(preview, CustomMapTileStatus.Changes), Is.EquivalentTo(VisibleChanges(map, copy)), $"{tool} at {preview.Footprint}");
                Assert.That(TilesWith(preview, CustomMapTileStatus.Blocked), Is.Empty, tool);
            }
            else
            {
                Assert.That(copy.Cells, Is.EqualTo(map.Cells), tool);
                Assert.That(TilesWith(preview, CustomMapTileStatus.Blocked), Is.Not.Empty, $"{tool}: a blocked placement shows what blocks it.");
            }

            (int fits, int blocked) = counts.GetValueOrDefault(tool);
            counts[tool] = error is null ? (fits + 1, blocked) : (fits, blocked + 1);
        }

        for (int y = 0; y < map.Size; y++)
        {
            for (int x = 0; x < map.Size; x++)
            {
                WorldPosition tile = new(x, y);
                WorldPosition capital = map.CenterFootprint(tile, CustomMap.CapitalSize, CustomMap.CapitalSize);
                WorldPosition village = map.CenterFootprint(tile, CustomMapVillage.Size, CustomMapVillage.Size);
                WorldPosition ruin = map.CenterFootprint(tile, CustomMapRuin.Size, CustomMapRuin.Size);
                WorldPosition big = map.CenterFootprint(tile, landmark.Width, landmark.Height);
                WorldPosition little = map.CenterFootprint(tile, small.Width, small.Height);

                Check("capital", map.PreviewCapital(WorldRace.Elf, capital), copy => (copy.PlaceCapital(WorldRace.Elf, capital), copy.Players[1].Footprint));
                Check("village", map.PreviewVillage(village, 1, WorldRace.Neutral), copy => Result(copy.PlaceVillage(village, 1, WorldRace.Neutral, "")));
                Check("ruin", map.PreviewRuin(ruin), copy => Result(copy.PlaceRuin(ruin, 0, "")));
                Check("site", map.PreviewSite(ruin), copy => Result(copy.PlaceSite(ruin, CustomMapSiteType.Trainer, 0, "", "")));
                Check("landmark", map.PreviewLandmark(big, landmark.Width, landmark.Height), copy => Result(copy.PlaceLandmark(big, landmark)));
                Check("landmark 2x2", map.PreviewLandmark(little, small.Width, small.Height), copy => Result(copy.PlaceLandmark(little, small)));
                Check("bag", map.PreviewBag(tile), copy => (copy.PlaceBag(tile, 0).Error, new WorldFootprint(tile, 1, 1)));

                if (map.GetResourceAt(tile) is null)
                {
                    Check("resource", map.PreviewResource(tile), copy => (copy.PlaceResource(tile, WorldResourceType.LifeMana), new WorldFootprint(tile, 1, 1)));
                }

                // Rods: the amber tiles are exactly the tiles whose land changes owner.
                CustomMapPlacementPreview rodPreview = map.PreviewRod(tile, WorldRace.Human);
                CustomMap rodCopy = map.Clone();
                CustomMapPlacementError? rodError = rodCopy.PlaceRod(tile, WorldRace.Human).Error;
                Assert.That(rodPreview.Error, Is.EqualTo(rodError), $"rod at {tile}");

                if (rodError is null)
                {
                    HashSet<WorldPosition> claimed = [.. Enumerable.Range(0, map.Size * map.Size)
                        .Where(index => map.Cells[index].Terrain != rodCopy.Cells[index].Terrain)
                        .Select(index => new WorldPosition(index % map.Size, index / map.Size))];
                    Assert.That(TilesWith(rodPreview, CustomMapTileStatus.Changes), Is.EquivalentTo(claimed), $"rod at {tile}");
                    Assert.That(TilesWith(rodPreview, CustomMapTileStatus.Blocked), Is.Empty, $"rod at {tile}");
                }
                else
                {
                    Assert.That(rodCopy.Cells, Is.EqualTo(map.Cells), $"rod at {tile}");
                    Assert.That(rodCopy.Rods, Is.Empty, $"rod at {tile}");
                    Assert.That(TilesWith(rodPreview, CustomMapTileStatus.Blocked), Is.Not.Empty, $"rod at {tile}: a blocked placement shows what blocks it.");
                }

                (int rodFits, int rodBlocked) = counts.GetValueOrDefault("rod");
                counts["rod"] = rodError is null ? (rodFits + 1, rodBlocked) : (rodFits, rodBlocked + 1);

                // Armies: the editor probes the tile with an empty army, which fails with NoLeader when the tile is fine.
                foreach (WorldRace owner in new[] { WorldRace.Neutral, WorldRace.Human })
                {
                    CustomMapPlacementPreview army = map.PreviewStack(tile, owner);
                    CustomMapStackError? placed = map.Clone().PlaceStack(tile, owner, new CustomMapUnit?[GridPosition.Count]).Error;
                    Assert.That(army.StackError ?? CustomMapStackError.NoLeader, Is.EqualTo(placed), $"army of {owner} at {tile}");
                    Assert.That(army.Tiles.Single().Status == CustomMapTileStatus.Blocked, Is.EqualTo(army.StackError is not null), $"army at {tile}");
                }

                // Sea creatures: the preview for a sea army gives the error a real sea army gets.
                CustomMapPlacementPreview sea = map.PreviewStack(tile, WorldRace.Neutral, sea: true);
                CustomMapStackError? seaPlaced = map.Clone().PlaceStack(tile, WorldRace.Neutral, Slots((GridPosition.FrontCenter, SeaLeader))).Error;
                Assert.That(sea.StackError, Is.EqualTo(seaPlaced), $"sea army at {tile}");
                Assert.That(TilesWith(sea, CustomMapTileStatus.Blocked).Count > 0, Is.EqualTo(seaPlaced is not null), $"sea army at {tile}");
                (int seaFits, int seaBlocked) = counts.GetValueOrDefault("sea army");
                counts["sea army"] = seaPlaced is null ? (seaFits + 1, seaBlocked) : (seaFits, seaBlocked + 1);
            }
        }

        foreach ((string tool, (int fits, int blocked)) in counts)
        {
            TestContext.Out.WriteLine($"{tool}: {fits} fit, {blocked} blocked");
            Assert.That((fits > 0, blocked > 0), Is.EqualTo((true, true)), $"{tool} is tested both ways.");
        }
    }

    private static (CustomMapPlacementError? Error, WorldFootprint? Footprint) Result<T>((T? Placed, CustomMapPlacementError? Error) result)
        where T : class
    {
        WorldFootprint? footprint = result.Placed switch
        {
            CustomMapVillage village => village.Footprint,
            CustomMapRuin ruin => ruin.Footprint,
            CustomMapSite site => site.Footprint,
            CustomMapLandmark landmark => landmark.Footprint,
            _ => null
        };

        return (result.Error, footprint);
    }

    // Brush previews: the tiles a stroke paints, the ones it leaves alone and the mountains it removes or creates,
    // checked against Paint on a copy.
    [Test]
    public void PreviewPaintAgreesWithPaintTest()
    {
        CustomMap map = CreateBusyMap();
        int checkedStrokes = 0;

        foreach (CustomMapBrush brush in Enum.GetValues<CustomMapBrush>())
        {
            foreach (int radius in new[] { 0, 1, 2, 3, 8 })
            {
                for (int y = 0; y < map.Size; y += 3)
                {
                    for (int x = 0; x < map.Size; x += 3)
                    {
                        WorldPosition center = new(x, y);
                        CustomMapPlacementPreview preview = map.PreviewPaint(center, radius, brush);
                        CustomMap copy = map.Clone();
                        copy.Paint(center, radius, brush, WorldMapTerrain.Dwarf, new Random(3));
                        string where = $"{brush} r{radius} at {center}";

                        HashSet<WorldPosition> changed = [.. Enumerable.Range(0, map.Size * map.Size)
                            .Select(index => new WorldPosition(index % map.Size, index / map.Size))
                            .Where(position => map.GetCell(position) != copy.GetCell(position))];
                        HashSet<WorldPosition> covered = [.. preview.Tiles.Where(tile => tile.Status != CustomMapTileStatus.Blocked).Select(tile => tile.Position)];

                        Assert.That(changed.IsSubsetOf(covered), Is.True, $"{where}: every painted tile is in the preview.");
                        Assert.That(TilesWith(preview, CustomMapTileStatus.Blocked).Overlaps(changed), Is.False, $"{where}: red tiles stay as they are.");
                        Assert.That(preview.RemovedMountains, Is.EquivalentTo(map.Mountains.Except(copy.Mountains).Select(mountain => mountain.Footprint)), where);
                        Assert.That(preview.NewMountains, Is.EquivalentTo(copy.Mountains.Except(map.Mountains).Select(mountain => mountain.Footprint)), where);

                        if (brush != CustomMapBrush.Mountain)
                        {
                            HashSet<WorldPosition> disk = [.. CustomMap.GetBrushArea(center, radius).Where(map.IsValidPosition)];
                            Assert.That(preview.Tiles.Select(tile => tile.Position).Where(disk.Contains).Count(), Is.EqualTo(disk.Count), $"{where}: the whole disk is shown.");
                        }

                        checkedStrokes++;
                    }
                }
            }
        }

        Assert.That(checkedStrokes, Is.EqualTo(5 * 5 * 16 * 16));
    }

    [Test]
    public void PreviewTileReasonsTest()
    {
        CustomMap map = CreateBusyMap();

        CustomMapTileReason ReasonAt(CustomMapPlacementPreview preview, int x, int y)
        {
            return preview.Tiles.Single(tile => tile.Position == new WorldPosition(x, y)).Reason;
        }

        // A village whose corner touches the ruin and the 3x3 mountain: just those tiles are red, the rest green.
        CustomMapPlacementPreview village = map.PreviewVillage(new WorldPosition(17, 9), 1, WorldRace.Neutral);
        Assert.That(village.Error, Is.EqualTo(CustomMapPlacementError.Blocked));
        Assert.That(ReasonAt(village, 20, 12), Is.EqualTo(CustomMapTileReason.Structure));
        Assert.That(ReasonAt(village, 17, 9), Is.EqualTo(CustomMapTileReason.None));
        Assert.That(village.FirstBlocked!.Value.Position, Is.EqualTo(new WorldPosition(20, 12)));

        // A bag inside the footprint: Occupied, with the bag tile named.
        CustomMapPlacementPreview ruin = map.PreviewRuin(new WorldPosition(11, 13));
        Assert.That(ruin.Error, Is.EqualTo(CustomMapPlacementError.Occupied));
        Assert.That(ReasonAt(ruin, 12, 14), Is.EqualTo(CustomMapTileReason.Bag));

        // A ruin on the lake shore turns water into land; on the 3x3 mountain it removes all of it, also outside.
        CustomMapPlacementPreview shore = map.PreviewRuin(new WorldPosition(19, 23));
        Assert.That(shore.Error, Is.Null);
        Assert.That(ReasonAt(shore, 21, 24), Is.EqualTo(CustomMapTileReason.WaterToLand));
        CustomMapPlacementPreview mountain = map.PreviewSite(new WorldPosition(15, 15));
        Assert.That(mountain.Error, Is.Null);
        Assert.That(mountain.RemovedMountains, Is.EqualTo(new[] { new WorldFootprint(new WorldPosition(17, 17), 3, 3) }));
        Assert.That(ReasonAt(mountain, 19, 19), Is.EqualTo(CustomMapTileReason.RemovesMountain), "Outside the footprint.");
        Assert.That(mountain.Tiles, Has.Length.EqualTo(9 + 8));

        // A landmark can't stand on that mountain; a village can be pushed back inside at the map edge.
        CustomMapPlacementPreview rocky = map.PreviewLandmark(new WorldPosition(16, 16), 2, 2);
        Assert.That((rocky.Error, ReasonAt(rocky, 17, 17), ReasonAt(rocky, 16, 16)), Is.EqualTo((CustomMapPlacementError.Blocked, CustomMapTileReason.Mountain, CustomMapTileReason.None)));
        Assert.That(map.CenterFootprint(new WorldPosition(47, 0), CustomMapVillage.Size, CustomMapVillage.Size), Is.EqualTo(new WorldPosition(44, 0)));

        // A forest under a resource or bag is cleared.
        Assert.That(ReasonAt(map.PreviewBag(new WorldPosition(10, 30)), 10, 30), Is.EqualTo(CustomMapTileReason.ClearsForest));
        Assert.That(map.PreviewResource(new WorldPosition(23, 23)).Tiles.Single().Reason, Is.EqualTo(CustomMapTileReason.Water));

        // The village entrance takes an army of its owner only.
        Assert.That(map.PreviewStack(new WorldPosition(7, 19), WorldRace.Human).StackError, Is.EqualTo(CustomMapStackError.Occupied), "Its stationed army stands there.");
        map.RemoveStack(map.GetStackAt(new WorldPosition(7, 19))!.Id);
        Assert.That(map.PreviewStack(new WorldPosition(7, 19), WorldRace.Human).Fits, Is.True);
        CustomMapPlacementPreview stranger = map.PreviewStack(new WorldPosition(7, 19), WorldRace.Neutral);
        Assert.That((stranger.StackError, stranger.Tiles.Single().Reason), Is.EqualTo((CustomMapStackError.VillageOwner, CustomMapTileReason.WrongOwner)));
        Assert.That(map.PreviewStack(new WorldPosition(6, 18), WorldRace.Human).Tiles.Single().Reason, Is.EqualTo(CustomMapTileReason.Structure));

        // Moving a capital onto its own old place is fine and takes its stationed army along; the old place is shown.
        CustomMapPlacementPreview moved = map.PreviewCapital(WorldRace.Human, new WorldPosition(6, 5));
        Assert.That(moved.Error, Is.Null, "Overlaps its own old place and its own army at (8, 8).");
        Assert.That(moved.MovesFrom, Is.EqualTo(new WorldFootprint(new WorldPosition(4, 4), 5, 5)));
        Assert.That(map.PreviewCapital(WorldRace.Human, new WorldPosition(4, 4)).MovesFrom, Is.Null);
        CustomMapPlacementPreview onElves = map.PreviewCapital(WorldRace.Human, new WorldPosition(36, 4));
        Assert.That((onElves.Error, ReasonAt(onElves, 38, 4)), Is.EqualTo((CustomMapPlacementError.Blocked, CustomMapTileReason.Structure)));

        // Brushes: Water paints under armies (they sail) and removes a touched mountain whole; Land keeps the open
        // water around a sea creature; Mountains shows its blocks.
        CustomMapPlacementPreview water = map.PreviewPaint(new WorldPosition(17, 17), 0, CustomMapBrush.Water);
        Assert.That(water.RemovedMountains, Has.Length.EqualTo(1));
        Assert.That(TilesWith(water, CustomMapTileStatus.Changes), Has.Count.EqualTo(9));
        Assert.That(ReasonAt(map.PreviewPaint(new WorldPosition(14, 12), 1, CustomMapBrush.Water), 14, 12), Is.EqualTo(CustomMapTileReason.None));
        CustomMapPlacementPreview land = map.PreviewPaint(new WorldPosition(27, 25), 1, CustomMapBrush.Land);
        Assert.That((ReasonAt(land, 26, 25), ReasonAt(land, 27, 25)), Is.EqualTo((CustomMapTileReason.SeaArmy, CustomMapTileReason.None)));
        CustomMapPlacementPreview peaks = map.PreviewPaint(new WorldPosition(40, 26), 4, CustomMapBrush.Mountain);
        Assert.That(peaks.NewMountains, Is.EqualTo(new[] { new WorldFootprint(new WorldPosition(36, 22), 5, 5) }));
        Assert.That(TilesWith(peaks, CustomMapTileStatus.Ok), Has.Count.EqualTo(25));
    }

    // Map rule: mage towers charge the markup for another race's spells only; diplomacy keeps the list price, and the
    // rule survives save and reopen (SRules.json). Original scenarios (no SRules.json) keep normal prices.
    [Test]
    public void ForeignSpellMarkupTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        WorldSpellDefinition[] spells = [.. store.ListSpells(definitions).Where(spell => spell.PurchaseCost.Gold > 0).OrderBy(spell => spell.Id.Value, StringComparer.Ordinal)];
        WorldSpellDefinition own = spells.First(spell => spell.Race == WorldRace.Human);
        WorldSpellDefinition foreign = spells.First(spell => spell.Race == WorldRace.Elf);
        CustomMapSite tower = map.PlaceSite(new WorldPosition(16, 16), CustomMapSiteType.MageTower, 0, "Tower", "").Site!;
        Assert.That(map.UpdateSite(tower.Id, 0, "Tower", "", [], [own.Id, foreign.Id], []), Is.Null);
        Assert.That(map.PlaceStack(new WorldPosition(20, 12), WorldRace.Human, Slots((GridPosition.FrontCenter, HumanLeader))).Error, Is.Null);
        Assert.That((map.SetForeignSpellMarkup(50), map.SetForeignSpellMarkup(50), map.SetForeignSpellMarkup(900), map.ForeignSpellMarkup), Is.EqualTo((true, false, true, CustomMap.MaxSpellMarkup)));
        Assert.That(map.SetForeignSpellMarkup(50), Is.True);
        Assert.That(map.Clone().ForeignSpellMarkup, Is.EqualTo(50));
        store.Save(map);
        Assert.That(store.Open(map.Id, definitions).ForeignSpellMarkup, Is.EqualTo(50));

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        Assert.That(scenario.Provider.Definition.ForeignSpellMarkup, Is.EqualTo(50));
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State;
        WorldPlayer human = state.Players.Values.Single(player => player.Race == WorldRace.Human);
        WorldMageSite site = state.Sites.Values.OfType<WorldMageSite>().Single();
        WorldStack army = state.Stacks.Values.Single(stack => stack.OwnerId == human.Id && stack.Position == new WorldPosition(20, 12));
        human = human with { Resources = new WorldResourceSet(99999, 99999, 99999, 99999, 99999, 99999) };

        WorldResourceSet Price(WorldSpellDefinition spell) => MageSiteCalculator.GetPurchaseInfo(site, army, human, spell.Id, context).Cost;
        WorldResourceSet Marked(WorldResourceSet price) => new(
            price.Gold + (int)Math.Round(price.Gold / 2.0, MidpointRounding.AwayFromZero),
            price.DeathMana + (int)Math.Round(price.DeathMana / 2.0, MidpointRounding.AwayFromZero),
            price.RuneMana + (int)Math.Round(price.RuneMana / 2.0, MidpointRounding.AwayFromZero),
            price.LifeMana + (int)Math.Round(price.LifeMana / 2.0, MidpointRounding.AwayFromZero),
            price.InfernalMana + (int)Math.Round(price.InfernalMana / 2.0, MidpointRounding.AwayFromZero),
            price.GroveMana + (int)Math.Round(price.GroveMana / 2.0, MidpointRounding.AwayFromZero));

        Assert.That(Price(own), Is.EqualTo(own.PurchaseCost), "Own race: list price.");
        Assert.That(Price(foreign), Is.EqualTo(Marked(foreign.PurchaseCost)), "Another race: +50 %.");
        Assert.That(Price(foreign).Gold, Is.GreaterThan(foreign.PurchaseCost.Gold));
        Assert.That(DiplomacyProposalCalculator.GetTradeValue(foreign.Id, context), Is.EqualTo(foreign.PurchaseCost.Gold), "Diplomacy keeps the list price.");

        // Without the rule (0, and original scenarios with no SRules.json) prices stay as they were.
        map.SetForeignSpellMarkup(0);
        store.Save(map);
        Scenario plain = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext plainContext = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, plain.Provider.Definition), plain.Provider, globals);
        Assert.That(MageSiteCalculator.GetPurchaseInfo(site, army, human, foreign.Id, plainContext).Cost, Is.EqualTo(foreign.PurchaseCost));
        Assert.That(ScenarioLoader.Load(globalDb, ScenarioDatabaseLoader.Load(GameDataCommon.Path, new Db.ScenarioId("S135SC0000")), campaignDb, new ScenarioId("S135SC0000"), definitions, globals).Provider.Definition.ForeignSpellMarkup, Is.Zero);
    }

    // Map rule "town income" (docs/town-income.md): towns pay their owner gold by level from the map's table, an
    // uncaptured capital pays the level-5 value, a rioting town nothing, and the gold is scaled like all other income.
    // The table survives save and reopen; maps made in code and original scenarios have the rule off.
    [Test]
    public void TownIncomeTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That(map.TownIncome, Is.Empty, "Off unless set.");
        Assert.That(map.PlaceVillage(new WorldPosition(14, 36), 1, WorldRace.Human, "Ford").Error, Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(20, 12), 3, WorldRace.Human, "Hill").Error, Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(34, 14), 2, WorldRace.Elf, "Glade").Error, Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(10, 40), 4, WorldRace.Neutral, "Wild").Error, Is.Null);

        Assert.That(map.SetTownIncome(CustomMap.DefaultTownIncome), Is.True);
        Assert.That(map.SetTownIncome([10, 25, 50, 75, 100]), Is.False, "No change.");
        Assert.That(map.SetTownIncome([-5, 25, 50, 75, 20000]), Is.True);
        Assert.That(map.TownIncome, Is.EqualTo(new[] { 0, 25, 50, 75, CustomMap.MaxTownIncome }));
        Assert.Throws<ArgumentException>(() => map.SetTownIncome([10, 20]));
        Assert.That(map.SetTownIncome(CustomMap.DefaultTownIncome), Is.True);
        Assert.That(map.Clone().TownIncome, Is.EqualTo(CustomMap.DefaultTownIncome));
        store.Save(map);
        Assert.That(store.Open(map.Id, definitions).TownIncome, Is.EqualTo(CustomMap.DefaultTownIncome));

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        Assert.That(scenario.Provider.Definition.TownIncome, Is.EqualTo(CustomMap.DefaultTownIncome));
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State with
        {
            Difficulty = WorldDifficulty.Average,
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = false })))
        };
        WorldPlayer human = state.Players.Values.Single(player => player.Race == WorldRace.Human);
        WorldPlayer elf = state.Players.Values.Single(player => player.Race == WorldRace.Elf);
        WorldPlayer neutral = state.Players.Values.First(player => player.Race == WorldRace.Neutral);
        int Towns(WorldPlayer player, WorldState world) => PlayerIncomeCalculator.GetIncomeInfo(world.Players[player.Id], world, context).Towns.Gold;

        // Empire: level 1 (10) + level 3 (50) + capital (100); Elves: level 2 (25) + capital (100). Gold only, on top
        // of the base income (100 gold + 25 own mana).
        Assert.That(Towns(human, state), Is.EqualTo(160));
        Assert.That(Towns(elf, state), Is.EqualTo(125));
        Assert.That(Towns(neutral, state), Is.EqualTo(75), "Neutrals earn from their own towns (level 4), nothing else.");
        Assert.That(PlayerIncomeCalculator.GetIncomeInfo(neutral, state, context).Total, Is.EqualTo(new WorldResourceSet(75, 0, 0, 0, 0, 0)));
        PlayerIncomeCalculator.IncomeInfo humanIncome = PlayerIncomeCalculator.GetIncomeInfo(human, state, context);
        Assert.That(humanIncome.Towns, Is.EqualTo(new WorldResourceSet(160, 0, 0, 0, 0, 0)));
        Assert.That((humanIncome.Total.Gold, humanIncome.Total.LifeMana, humanIncome.Capital.Gold, humanIncome.ResourceNodes.Gold), Is.EqualTo((260, 25, 100, 0)));
        Assert.That(new WorldGetPlayerInfoCommand(human.Id).Execute(state, context).Data!.TotalIncome.Gold, Is.EqualTo(260));

        // A rioting town pays nothing.
        WorldCity hill = state.Fortifications.Values.OfType<WorldCity>().Single(city => city.OwnerId == human.Id && definitions.GetCity(city.DefinitionId).Level == 3);
        WorldState riot = state with { Fortifications = state.Fortifications.SetItem(hill.Id, hill with { RiotTurns = 2 }) };
        Assert.That(Towns(human, riot), Is.EqualTo(110));

        // The city screen and the income table get the same numbers: this town, one level up, and the towns total.
        WorldState humanTurn = state with { TurnInfo = state.TurnInfo with { CurrentPlayerId = human.Id } };
        WorldGetCityInfoCommand.Result CityInfo(WorldFortification fortification) => new WorldGetCityInfoCommand(fortification.Id).Execute(humanTurn, context).Data!;
        WorldFortification humanCapital = state.Fortifications.Values.OfType<WorldCapital>().Single(capital => capital.OwnerId == human.Id);
        WorldFortification glade = state.Fortifications.Values.OfType<WorldCity>().Single(city => city.OwnerId == elf.Id);
        Assert.That((CityInfo(hill).TownIncome, CityInfo(hill).NextLevelTownIncome), Is.EqualTo(((int?)50, (int?)75)));
        Assert.That((CityInfo(humanCapital).TownIncome, CityInfo(humanCapital).NextLevelTownIncome), Is.EqualTo(((int?)100, (int?)null)));
        Assert.That(CityInfo(glade).TownIncome, Is.Null, "Not the viewer's town.");
        Assert.That(new WorldGetCityInfoCommand(hill.Id).Execute(riot with { TurnInfo = humanTurn.TurnInfo }, context).Data!.TownIncome, Is.Zero, "Rioting.");
        Assert.That(new WorldGetPlayerInfoCommand(human.Id).Execute(state, context).Data!.TownsIncome, Is.EqualTo(new WorldResourceSet(160, 0, 0, 0, 0, 0)));

        // A captured capital pays neither its owner nor the captor.
        WorldCapital elfCapital = state.Fortifications.Values.OfType<WorldCapital>().Single(capital => capital.OwnerId == elf.Id);
        WorldState captured = state with { Fortifications = state.Fortifications.SetItem(elfCapital.Id, elfCapital with { CapturedById = human.Id }) };
        // Upstream 0.20: a player whose capital is captured is defeated and earns nothing at all.
        Assert.That((Towns(elf, captured), Towns(human, captured)), Is.EqualTo((0, 160)));

        // Scaled like all other income: +30 % for everyone on Easy, then the AI attitude's percent for computers.
        WorldAiAttitudeDefinition attitude = definitions.GetAiAttitude(human.AiAttitude);
        Assert.That((attitude.EasyIncomePercent, attitude.HardIncomePercent, attitude.VeryHardIncomePercent), Is.EqualTo((70, 130, 145)));
        Assert.That(Towns(human, state with { Difficulty = WorldDifficulty.Easy }), Is.EqualTo(208), "Human on Easy: 160 x 130 %.");
        WorldState ai = state with { Players = state.Players.SetItem(human.Id, human with { IsAi = true }) };
        Assert.That(Towns(human, ai with { Difficulty = WorldDifficulty.Easy }), Is.EqualTo(145), "Computer on Easy: 160 x 130 % x 70 %.");
        Assert.That(Towns(human, ai with { Difficulty = WorldDifficulty.VeryHard }), Is.EqualTo(232), "Computer on Very hard: 160 x 145 %.");

        // The editor's economy overview shows the same towns column, or the table being edited.
        Assert.That(CustomMapEconomy.Calculate(state, context).GetRace(WorldRace.Human)!.GetRow(WorldResourceType.Gold), Is.EqualTo(new CustomMapEconomyRow(WorldResourceType.Gold, 0, 100, 0) { TownsIncome = 160 }));
        Assert.That(CustomMapEconomy.Calculate(state, context).GetRace(WorldRace.Human)!.GetRow(WorldResourceType.Gold)!.Total, Is.EqualTo(260));
        Assert.That(CustomMapEconomy.Calculate(state, context, [1, 2, 3, 4, 5]).GetRace(WorldRace.Human)!.GetRow(WorldResourceType.Gold)!.TownsIncome, Is.EqualTo(9));
        Assert.That(CustomMapEconomy.Calculate(state, context, []).GetRace(WorldRace.Human)!.GetRow(WorldResourceType.Gold)!.TownsIncome, Is.Zero);

        // The game pays it at the turn start: the Elves' treasury grows by exactly the predicted income.
        GameSession session = new(context, state);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        int elfGold = session.World.State.Players[elf.Id].Resources.Gold;

        while (session.World.State.TurnInfo.CurrentPlayerId != elf.Id)
        {
            elfGold = session.World.State.Players[elf.Id].Resources.Gold;
            Assert.That(session.World.DispatchCommand(new WorldEndTurnCommand()).Error, Is.Null);
        }

        Assert.That(session.World.State.Players[elf.Id].Resources.Gold - elfGold, Is.EqualTo(225), "100 base + 125 towns.");

        // Without the rule (empty table, and original scenarios with no SRules.json) towns pay nothing.
        map.SetTownIncome([]);
        store.Save(map);
        Assert.That(store.Open(map.Id, definitions).TownIncome, Is.Empty);
        Scenario plain = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        Assert.That(plain.Provider.Definition.TownIncome, Is.Empty);
        EngineContext plainContext = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, plain.Provider.Definition), plain.Provider, globals);
        Assert.That(PlayerIncomeCalculator.GetIncomeInfo(human, state, plainContext).Total.Gold, Is.EqualTo(100));
        Assert.That(PlayerIncomeCalculator.GetIncomeInfo(neutral, state, plainContext).Total, Is.EqualTo(WorldResourceSet.Empty), "Rule off: neutrals earn nothing.");
        Assert.That(new WorldGetCityInfoCommand(hill.Id).Execute(humanTurn, plainContext).Data!.TownIncome, Is.Null, "Rule off: no line on the city screen.");
        Assert.That(ScenarioLoader.Load(globalDb, ScenarioDatabaseLoader.Load(GameDataCommon.Path, new Db.ScenarioId("S135SC0000")), campaignDb, new ScenarioId("S135SC0000"), definitions, globals).Provider.Definition.TownIncome, Is.Empty);
    }

    // Town income phase 3: every neutral side starts with the map's neutral gold and earns from its own towns at its
    // turn start, scaled like all other income (neutrals are computer players). Each kind's side keeps its own gold.
    [Test]
    public void NeutralTreasuryTest()
    {
        CustomMapUnit Kind(Db.SubraceType kind) => CustomMapUnit.From(Units
            .Where(unit => unit.Race == WorldRace.Neutral && !unit.IsLarge && unit.Category != UnitCategory.Leader)
            .Where(unit => globalDb.Units[new Db.Id(unit.Id.Value)].SubraceType == kind)
            .OrderBy(unit => unit.Id.Value, StringComparer.Ordinal)
            .First());

        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That(map.NeutralStartingGold, Is.Zero);
        CustomMapVillage orcs = map.PlaceVillage(new WorldPosition(4, 16), 3, WorldRace.Neutral, "Orc town").Village!;
        Assert.That(map.UpdateVillage(orcs.Id, 3, WorldRace.Neutral, "Orc town", Slots((GridPosition.FrontCenter, Kind(Db.SubraceType.NeutralGreenSkin)))), Is.Null);
        CustomMapVillage huts = map.PlaceVillage(new WorldPosition(14, 36), 1, WorldRace.Neutral, "Wolf huts").Village!;
        Assert.That(map.UpdateVillage(huts.Id, 1, WorldRace.Neutral, "Wolf huts", Slots((GridPosition.FrontCenter, Kind(Db.SubraceType.NeutralWolf)))), Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(20, 12), 2, WorldRace.Neutral, "Empty").Error, Is.Null, "No garrison: plain neutrals.");

        Assert.That((map.SetNeutralStartingGold(300), map.SetNeutralStartingGold(300), map.SetNeutralStartingGold(20000), map.NeutralStartingGold), Is.EqualTo((true, false, true, CustomMapPlayer.MaxStartingAmount)));
        Assert.That(map.SetNeutralStartingGold(300), Is.True);
        Assert.That(map.Clone().NeutralStartingGold, Is.EqualTo(300));
        map.NeutralKinds = true;
        map.SetTownIncome(CustomMap.DefaultTownIncome);
        store.Save(map);
        Assert.That(store.Open(map.Id, definitions).NeutralStartingGold, Is.EqualTo(300));

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State;
        WorldPlayerId OwnerOf(CustomMapVillage village) => ((WorldCity)state.Fortifications[new WorldFortificationId(CustomMapWriter.GetVillageId(map.Id, village.Id))]).OwnerId;
        WorldPlayerId greenskins = OwnerOf(orcs);
        WorldPlayerId wolves = OwnerOf(huts);
        WorldPlayerId primary = WorldCommandHelpers.GetNeutralPlayerId(state);
        WorldPlayer[] neutrals = [.. state.Players.Values.Where(player => player.Race == WorldRace.Neutral)];
        Assert.That(neutrals.Select(player => player.Id), Is.EquivalentTo(new[] { primary, greenskins, wolves }));
        Assert.That(neutrals.Select(player => player.Resources), Is.All.EqualTo(new WorldResourceSet(300, 0, 0, 0, 0, 0)), "Every neutral side starts with the map's gold.");
        Assert.That(neutrals.All(player => player.IsAi), Is.True);

        // Level 3 = 50 for the greenskins, level 1 = 10 for the wolves, level 2 = 25 for plain neutrals; the AI
        // attitude percent at Average is 100.
        int Income(WorldPlayerId id) => PlayerIncomeCalculator.GetIncomeInfo(state.Players[id], state, context).Total.Gold;
        Assert.That((Income(greenskins), Income(wolves), Income(primary)), Is.EqualTo((50, 10, 25)));
        Assert.That(CustomMapEconomy.Calculate(state, context).NeutralTownsIncome, Is.EqualTo(85), "The editor's total for all neutral sides.");

        // A full round: each side's treasury grows by exactly its own towns' gold at its own turn start.
        WorldState humans = state with
        {
            Difficulty = WorldDifficulty.Average,
            Players = state.Players.SetItems(state.Players.Values.Where(player => player.Race != WorldRace.Neutral).Select(player => KeyValuePair.Create(player.Id, player with { IsAi = false })))
        };
        GameSession session = new(context, humans);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        int Gold(WorldPlayerId id) => session.World.State.Players[id].Resources.Gold;
        Dictionary<WorldPlayerId, int> before = neutrals.ToDictionary(player => player.Id, player => Gold(player.Id));
        int round = session.World.State.TurnInfo.TurnNumber;
        TestWorldAiRunner runner = new(session, context);

        // Humans move first, then the computer players: every neutral side starts one turn before the round ends.
        while (session.World.State.TurnInfo.TurnNumber == round)
        {
            if (session.World.State.CurrentPlayer.IsAi)
            {
                runner.PlayTurn();
            }
            else
            {
                Assert.That(session.World.DispatchCommand(new WorldEndTurnCommand()).Error, Is.Null);
            }
        }

        Assert.That(neutrals.Select(player => Gold(player.Id) - before[player.Id]), Is.EqualTo(neutrals.Select(player => player.Id == greenskins ? 50 : player.Id == wolves ? 10 : 25)));

        // Without town income neutrals keep their starting gold.
        map.SetTownIncome([]);
        store.Save(map);
        Scenario plain = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext plainContext = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, plain.Provider.Definition), plain.Provider, globals);
        Assert.That(plain.State.Players.Values.Where(player => player.Race == WorldRace.Neutral).Sum(player => PlayerIncomeCalculator.GetIncomeInfo(player, plain.State, plainContext).Total.Gold), Is.Zero);
    }

    // Map rule "neutrals buy units" (town income phase 4): kind pools and the price rank per village level, the
    // gold-weighted pick, and the buying order per village: garrison, then (below factor x levels units) the army at
    // the entrance or a new leader, then upgrades of full villages; one purchase per village unless above the spending line.
    [Test]
    public void NeutralEconomyTest()
    {
        CustomMapUnit Kind(Db.SubraceType kind) => CustomMapUnit.From(Units
            .Where(unit => unit.Race == WorldRace.Neutral && !unit.IsLarge && unit.Category != UnitCategory.Leader)
            .Where(unit => globalDb.Units[new Db.Id(unit.Id.Value)].SubraceType == kind)
            .OrderBy(unit => unit.Id.Value, StringComparer.Ordinal)
            .First());

        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That((map.NeutralBuying, map.NeutralUnitFactor), Is.EqualTo((false, 3)), "Off in maps made in code.");
        CustomMapVillage orcs = map.PlaceVillage(new WorldPosition(4, 16), 3, WorldRace.Neutral, "Orc town").Village!;
        Assert.That(map.UpdateVillage(orcs.Id, 3, WorldRace.Neutral, "Orc town", Slots((GridPosition.FrontCenter, Kind(Db.SubraceType.NeutralGreenSkin)))), Is.Null);
        CustomMapVillage huts = map.PlaceVillage(new WorldPosition(14, 36), 1, WorldRace.Neutral, "Wolf huts").Village!;
        Assert.That(map.UpdateVillage(huts.Id, 1, WorldRace.Neutral, "Wolf huts", Slots((GridPosition.FrontCenter, Kind(Db.SubraceType.NeutralWolf)))), Is.Null);
        map.NeutralKinds = true;
        map.NeutralBuying = true;
        map.SetTownIncome(CustomMap.DefaultTownIncome);
        Assert.That((map.SetNeutralUnitFactor(0), map.NeutralUnitFactor, map.SetNeutralUnitFactor(99), map.NeutralUnitFactor), Is.EqualTo((true, 1, true, CustomMap.MaxNeutralUnitFactor)));
        Assert.That(map.SetNeutralUnitFactor(3), Is.True);
        Assert.That(map.Clone().NeutralBuying, Is.True);
        store.Save(map);
        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That((reopened.NeutralBuying, reopened.NeutralUnitFactor), Is.EqualTo((true, 3)));

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        Assert.That((scenario.Provider.Definition.NeutralBuying, scenario.Provider.Definition.NeutralUnitFactor), Is.EqualTo((true, 3)));
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State;
        WorldFortificationId orcTownId = new(CustomMapWriter.GetVillageId(map.Id, orcs.Id));
        WorldFortificationId hutsId = new(CustomMapWriter.GetVillageId(map.Id, huts.Id));
        WorldCity orcTown = (WorldCity)state.Fortifications[orcTownId];
        WorldCity wolfHuts = (WorldCity)state.Fortifications[hutsId];
        WorldPlayer greenskins = state.Players[orcTown.OwnerId];
        WorldPlayer wolves = state.Players[wolfHuts.OwnerId];

        // Pools: the kind's soldiers and leaders by price (water-only leaders never); a level-N village sells the
        // cheapest N/5, rounded up, at least one.
        NeutralEconomyPlanner.Pools greenskinPools = NeutralEconomyPlanner.GetPools(WorldSubraceType.NeutralGreenSkin, definitions);
        Assert.That((greenskinPools.Soldiers.Length, greenskinPools.Leaders.Length), Is.EqualTo((9, 6)));
        Assert.That(greenskinPools.Soldiers.Select(unit => unit.PurchaseCost.Gold), Is.Ordered);
        Assert.That(new[] { 1, 2, 3, 4, 5 }.Select(level => NeutralEconomyPlanner.GetAllowed(greenskinPools.Soldiers, level).Count()), Is.EqualTo(new[] { 2, 4, 6, 8, 9 }));
        Assert.That(NeutralEconomyPlanner.GetAllowed(NeutralEconomyPlanner.GetPools(WorldSubraceType.NeutralWolf, definitions).Soldiers, 1).Count(), Is.EqualTo(1));
        Assert.That(NeutralEconomyPlanner.GetPools(WorldSubraceType.NeutralWater, definitions).Leaders, Is.Empty, "All sea creature leaders are water-only.");

        // The weight: 1 for everything at 2000 gold, 1/price when poor, price when rich.
        Assert.That((NeutralEconomyPlanner.GetWeight(850, 2000), NeutralEconomyPlanner.GetWeight(1000, 0), NeutralEconomyPlanner.GetWeight(1000, 4000), NeutralEconomyPlanner.GetWeight(1000, 9000)), Is.EqualTo((1.0, 0.001, 1000.0, 1000.0)));

        WorldState With(WorldState world, WorldPlayer player, int gold) => world with { Players = world.Players.SetItem(player.Id, world.Players[player.Id] with { Resources = new WorldResourceSet(gold, 0, 0, 0, 0, 0) }) };
        ImmutableArray<WorldEvent> Plan(WorldState world, WorldPlayer player) => NeutralEconomyPlanner.Plan(world, world.Players[player.Id], context);

        // Greenskins (level 3, 1 of 3 slots taken): one soldier for the garrison, drawn from the allowed six. With 1000
        // gold the weights are 1/sqrt(price), so the test random's draw of 0.5 lands on the second goblin type.
        ImmutableArray<WorldEvent> orcBuy = Plan(With(state, greenskins, 1000), greenskins);
        WorldUnitPurchasedEvent garrisonBuy = (WorldUnitPurchasedEvent)orcBuy.Single();
        Assert.That((garrisonBuy.FortificationId, garrisonBuy.Unit.DefinitionId, garrisonBuy.Cost.Gold), Is.EqualTo((orcTownId, greenskinPools.Soldiers[1].Id, greenskinPools.Soldiers[1].PurchaseCost.Gold)));
        Assert.That(Plan(With(state, greenskins, 10), greenskins), Is.Empty, "Too poor: it saves the gold.");

        // Wolves (level 1, full garrison, 1 unit < 3 x 1): a new leader at the entrance, waiting there.
        WorldStackCreatedEvent hired = (WorldStackCreatedEvent)Plan(With(state, wolves, 1000), wolves).Single();
        Assert.That((hired.Stack.Position, hired.Stack.OwnerId, hired.Stack.Order is WorldStackOrder.Stand, hired.Stack.Units.GetUnits().Count()), Is.EqualTo((wolfHuts.Entrance, wolves.Id, true, 1)));
        Assert.That(hired.Cost.Gold, Is.EqualTo(definitions.GetUnit(hired.Stack.Units.GetUnits().Single().Unit.DefinitionId).PurchaseCost.Gold));

        // With that army waiting (and still below 3 units) the next purchase fills it.
        WorldState waiting = With(state with { Stacks = state.Stacks.Add(hired.Stack.Id, hired.Stack) }, wolves, 1000);
        Assert.That(Plan(waiting, wolves).Single(), Is.TypeOf<WorldNeutralUnitHiredEvent>());

        // Enough units (3 x 1): the army waiting at the entrance is still filled first while it isn't full (decision
        // X1); with no army there, the full village grows (150 gold for level 2).
        WorldStack army = hired.Stack;
        WorldUnit soldier = new(new WorldUnitId("Extra"), NeutralEconomyPlanner.GetPools(WorldSubraceType.NeutralWolf, definitions).Soldiers[0].Id, 100, 0, 1, [], null, false);
        army = army with { Units = new WorldStackBuilder(definitions).PlaceUnit(army.Units.GetUnits().Single().Unit, GridPosition.FrontCenter).PlaceUnit(soldier, GridPosition.FrontTop).Build() };
        Assert.That(Plan(With(state with { Stacks = state.Stacks.Add(army.Id, army) }, wolves, 1000), wolves).Single(), Is.TypeOf<WorldNeutralUnitHiredEvent>(), "X1: fill the waiting army first.");
        WorldStack away = army with { Position = wolfHuts.Entrance with { X = wolfHuts.Entrance.X + 3 } };
        WorldState strong = With(state with { Stacks = state.Stacks.Add(away.Id, away) }, wolves, 1000);
        WorldCityUpgradedEvent grow = (WorldCityUpgradedEvent)Plan(strong, wolves).Single();
        Assert.That((grow.CityId, grow.DefinitionId.Level, grow.Cost.Gold), Is.EqualTo((hutsId, 2, 150)));

        // Above the spending line (6999) purchases go on in the same turn: garrison, then the upgrade is next.
        ImmutableArray<WorldEvent> rich = Plan(With(state, greenskins, 9000), greenskins);
        Assert.That(rich.Length, Is.GreaterThan(1));
        Assert.That(rich.OfType<WorldUnitPurchasedEvent>().Count(), Is.EqualTo(2), "The two free garrison slots.");

        // A whole round in the game: the rule runs at each neutral side's turn start and the state follows.
        WorldState game = With(With(state, greenskins, 1000), wolves, 1000);
        game = game with { Players = game.Players.SetItems(game.Players.Values.Where(player => player.Race != WorldRace.Neutral).Select(player => KeyValuePair.Create(player.Id, player with { IsAi = false }))) };
        GameSession session = new(context, game);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        int round = session.World.State.TurnInfo.TurnNumber;
        TestWorldAiRunner runner = new(session, context);

        while (session.World.State.TurnInfo.TurnNumber == round)
        {
            if (session.World.State.CurrentPlayer.IsAi)
            {
                runner.PlayTurn();
            }
            else
            {
                Assert.That(session.World.DispatchCommand(new WorldEndTurnCommand()).Error, Is.Null);
            }
        }

        WorldState after = session.World.State;
        Assert.That(after.Fortifications[orcTownId].Garrison.GetUnits().Count(), Is.EqualTo(2), "The greenskins bought one garrison unit.");
        WorldStack wolfArmy = after.Stacks.Values.Single(stack => stack.OwnerId == wolves.Id);
        Assert.That((wolfArmy.Position, wolfArmy.Order is WorldStackOrder.Stand), Is.EqualTo((wolfHuts.Entrance, true)), "The wolves' new army waits at its village.");
        Assert.That(after.Players[wolves.Id].Resources.Gold, Is.EqualTo(1000 + 10 - hired.Cost.Gold), "Start + income (level 1 = 10) - the leader.");

        // Rule off: nothing is bought.
        map.NeutralBuying = false;
        store.Save(map);
        Scenario plain = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        Assert.That(plain.Provider.Definition.NeutralBuying, Is.False);
        EngineContext plainContext = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, plain.Provider.Definition), plain.Provider, globals);
        WorldState plainGame = With(plain.State, greenskins, 1000);
        plainGame = plainGame with { Players = plainGame.Players.SetItems(plainGame.Players.Values.Where(player => player.Race != WorldRace.Neutral).Select(player => KeyValuePair.Create(player.Id, player with { IsAi = false }))) };
        GameSession plainSession = new(plainContext, plainGame);
        Assert.That(plainSession.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        TestWorldAiRunner plainRunner = new(plainSession, plainContext);

        while (plainSession.World.State.TurnInfo.TurnNumber == round)
        {
            if (plainSession.World.State.CurrentPlayer.IsAi)
            {
                plainRunner.PlayTurn();
            }
            else
            {
                Assert.That(plainSession.World.DispatchCommand(new WorldEndTurnCommand()).Error, Is.Null);
            }
        }

        Assert.That(plainSession.World.State.Fortifications[orcTownId].Garrison.GetUnits().Count(), Is.EqualTo(1), "Rule off: the garrison stays as placed.");
        Assert.That(plainSession.World.State.Stacks.Values.Any(stack => stack.OwnerId == wolves.Id), Is.False);
    }

    // Large-map economy (docs/large-map-economy.md): the mine upgrade map rules go through SRules.json into the loaded
    // scenario definition; maps without them keep the engine defaults (empty tables).
    [Test]
    public void MineUpgradeRulesTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That((map.MineIncome.Length, map.MineUpgradeCost.Length, map.MineUpgradeTurns.Length), Is.EqualTo((0, 0, 0)));
        store.Save(map);
        ScenarioDefinition defaults = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).Provider.Definition;
        Assert.That((defaults.MineIncome.Length, defaults.MineUpgradeCost.Length, defaults.MineUpgradeTurns.Length), Is.EqualTo((0, 0, 0)));

        Assert.That(map.SetMineIncome([10, 20, 30, 40, -5]), Is.True);
        Assert.That(map.SetMineUpgradeCost([100, 200, 300, 2_000_000]), Is.True);
        Assert.That(map.SetMineUpgradeTurns([0, 1, 2, 3]), Is.True);
        Assert.That(map.SetMineUpgradeTurns([1, 1, 2, 3]), Is.False, "Turns clamp to at least 1.");
        Assert.Throws<ArgumentException>(() => map.SetMineIncome([1, 2]));
        Assert.That(map.Clone().MineUpgradeCost, Is.EqualTo(new[] { 100, 200, 300, CustomMap.MaxMineUpgradeCost }));
        store.Save(map);

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.MineIncome, Is.EqualTo(new[] { 10, 20, 30, 40, 0 }));
        Assert.That(reopened.MineUpgradeTurns, Is.EqualTo(new[] { 1, 1, 2, 3 }));
        ScenarioDefinition loaded = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).Provider.Definition;
        Assert.That(loaded.MineUpgradeCost, Is.EqualTo(new[] { 100, 200, 300, CustomMap.MaxMineUpgradeCost }));
        Assert.That(loaded.MineIncome, Is.EqualTo(new[] { 10, 20, 30, 40, 0 }));
    }

    // Large-map shop restock (docs/large-map-shop-restock.md): rarity weights and interval go through SRules.json into
    // the loaded scenario definition; maps without them (and original scenarios, old saves) get the defaults.
    [Test]
    public void ShopRestockRulesTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That((map.ShopRestockWeights.Length, map.ShopRestockInterval), Is.EqualTo((0, 1)));
        store.Save(map);
        ScenarioDefinition defaults = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).Provider.Definition;
        Assert.That((defaults.ShopRestockWeights.Length, defaults.ShopRestockInterval), Is.EqualTo((0, 1)));
        Assert.That(ShopRestockCalculator.GetWeights(defaults), Is.EqualTo(new[] { 50, 25, 15, 7, 3 }));

        Assert.That(map.SetShopRestockWeights([60, 20, 10, 500, -1]), Is.True);
        Assert.That(map.SetShopRestockInterval(0), Is.False, "The interval clamps to at least 1, which it already is.");
        Assert.That(map.SetShopRestockInterval(4), Is.True);
        Assert.That(map.SetShopRestockInterval(99), Is.True);
        Assert.That(map.ShopRestockInterval, Is.EqualTo(CustomMap.MaxShopRestockInterval));
        Assert.That(map.SetShopRestockInterval(4), Is.True);
        Assert.Throws<ArgumentException>(() => map.SetShopRestockWeights([1, 2]));
        Assert.That(map.Clone().ShopRestockWeights, Is.EqualTo(new[] { 60, 20, 10, CustomMap.MaxShopRestockWeight, 0 }));
        Assert.That(map.Clone().ShopRestockInterval, Is.EqualTo(4));
        store.Save(map);

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That((reopened.ShopRestockWeights, reopened.ShopRestockInterval), Is.EqualTo((ImmutableArray.Create(60, 20, 10, 100, 0), 4)));
        ScenarioDefinition loaded = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).Provider.Definition;
        Assert.That(loaded.ShopRestockWeights, Is.EqualTo(new[] { 60, 20, 10, 100, 0 }));
        Assert.That(loaded.ShopRestockInterval, Is.EqualTo(4));
    }

    // Shop restock item types (docs/shop-restock-item-types.md): the 14 type weights go through SRules.json
    // SHOP_RESTOCK_TYPE_WEIGHTS; a map without them gets the defaults.
    [Test]
    public void ShopRestockTypeWeightsRulesTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That(map.ShopRestockTypeWeights, Is.Empty);
        store.Save(map);
        Assert.That(File.ReadAllText(Directory.GetFiles(mapsDirectory, "SRules.json", SearchOption.AllDirectories).Single()), Does.Not.Contain("SHOP_RESTOCK_TYPE_WEIGHTS\":\""), "Defaults are written as null.");
        ScenarioDefinition defaults = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).Provider.Definition;
        Assert.That(defaults.ShopRestockTypeWeights, Is.Empty);
        Assert.That(ShopRestockCalculator.GetTypeWeights(defaults), Is.EqualTo(CustomMap.DefaultShopRestockTypeWeights));

        int[] weights = [0, 5, 0, 0, 0, 2000, -4, 0, 1, 0, 100, 0, 0, 7];
        Assert.That(map.SetShopRestockTypeWeights(weights), Is.True);
        Assert.That(map.SetShopRestockTypeWeights(weights), Is.False, "Same table.");
        Assert.Throws<ArgumentException>(() => map.SetShopRestockTypeWeights([1, 2, 3]));
        int[] expected = [0, 5, 0, 0, 0, CustomMap.MaxShopRestockTypeWeight, 0, 0, 1, 0, 100, 0, 0, 7];
        Assert.That(map.Clone().ShopRestockTypeWeights, Is.EqualTo(expected));
        Assert.That(map.ShopRestockWeights, Is.Empty, "The rarity weights are separate.");
        store.Save(map);

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That(reopened.ShopRestockTypeWeights, Is.EqualTo(expected));
        Assert.That(reopened.ShopRestockWeights, Is.Empty);
        ScenarioDefinition loaded = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables()).Provider.Definition;
        Assert.That(loaded.ShopRestockTypeWeights, Is.EqualTo(expected));

        Assert.That(reopened.SetShopRestockTypeWeights([]), Is.True, "Back to defaults.");
        store.Save(reopened);
        Assert.That(store.Open(map.Id, definitions).ShopRestockTypeWeights, Is.Empty);
    }

    // Large-map tower restock (docs/large-map-tower-restock.md): level weights and interval go through SRules.json, the
    // tower type through the site row's TOWER_RACES; maps without them (original scenarios, old maps) get the defaults
    // and towers without a type.
    [Test]
    public void TowerRestockRulesTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        Assert.That((map.TowerRestockWeights.Length, map.TowerRestockInterval), Is.EqualTo((0, 1)));
        int typed = map.PlaceSite(new WorldPosition(26, 6), CustomMapSiteType.MageTower, 1, "Typed", "").Site!.Id;
        int untyped = map.PlaceSite(new WorldPosition(18, 6), CustomMapSiteType.MageTower, 0, "Untyped", "").Site!.Id;
        int merchant = map.PlaceSite(new WorldPosition(10, 20), CustomMapSiteType.Merchant, 0, "Shop", "").Site!.Id;
        store.Save(map);
        Scenario defaults = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables());
        Assert.That((defaults.Provider.Definition.TowerRestockWeights.Length, defaults.Provider.Definition.TowerRestockInterval), Is.EqualTo((0, 1)));
        Assert.That(TowerRestockCalculator.GetWeights(defaults.Provider.Definition), Is.EqualTo(new[] { 35, 25, 20, 12, 8 }));
        Assert.That(defaults.State.Sites.Values.OfType<WorldMageSite>().Select(site => site.TowerRaces.Length), Is.All.EqualTo(0));

        Assert.That(map.SetSiteTowerRaces(typed, [WorldRace.Elf, WorldRace.Human, WorldRace.Elf]), Is.True);
        Assert.That(map.SetSiteTowerRaces(typed, [WorldRace.Human, WorldRace.Elf]), Is.False, "Same set.");
        Assert.That(map.SetSiteTowerRaces(merchant, [WorldRace.Human]), Is.False, "Only mage towers have a type.");
        Assert.That(map.SetSiteTowerRaces(untyped, TowerRestockCalculator.PlayableRaces), Is.False, "All five = no type, which it already is.");
        Assert.That(map.SetTowerRestockWeights([60, 20, 10, 500, -1]), Is.True);
        Assert.That(map.SetTowerRestockInterval(0), Is.False, "The interval clamps to at least 1, which it already is.");
        Assert.That(map.SetTowerRestockInterval(99), Is.True);
        Assert.That(map.TowerRestockInterval, Is.EqualTo(CustomMap.MaxTowerRestockInterval));
        Assert.That(map.SetTowerRestockInterval(4), Is.True);
        Assert.Throws<ArgumentException>(() => map.SetTowerRestockWeights([1, 2]));
        CustomMap clone = map.Clone();
        Assert.That((clone.TowerRestockWeights, clone.TowerRestockInterval), Is.EqualTo((ImmutableArray.Create(60, 20, 10, 100, 0), 4)));
        Assert.That(clone.Sites.Single(site => site.Id == typed).TowerRaces, Is.EqualTo(new[] { WorldRace.Human, WorldRace.Elf }));
        Assert.That(map.ShopRestockInterval, Is.EqualTo(1), "The shop interval is separate.");
        store.Save(map);

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That((reopened.TowerRestockWeights, reopened.TowerRestockInterval), Is.EqualTo((ImmutableArray.Create(60, 20, 10, 100, 0), 4)));
        Assert.That(reopened.Sites, Is.EquivalentTo(map.Sites));
        Scenario loaded = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables());
        Assert.That(loaded.Provider.Definition.TowerRestockWeights, Is.EqualTo(new[] { 60, 20, 10, 100, 0 }));
        Assert.That(loaded.Provider.Definition.TowerRestockInterval, Is.EqualTo(4));
        Assert.That(loaded.State.Sites.Values.OfType<WorldMageSite>().Single(site => site.Footprint.TopLeft == new WorldPosition(26, 6)).TowerRaces, Is.EqualTo(new[] { WorldRace.Human, WorldRace.Elf }));
        Assert.That(loaded.State.Sites.Values.OfType<WorldMageSite>().Single(site => site.Footprint.TopLeft == new WorldPosition(18, 6)).TowerRaces, Is.Empty);
    }

    // Neutral armies (town income phase 5): a bought army that is full hunts beatable hostile armies within the army
    // radius of its home, else takes a beatable hostile town within the town radius; one that isn't full stays or goes
    // home; a captured town becomes its home; placed armies are left alone; plain neutrals may take towns too.
    [Test]
    public void NeutralArmiesTest()
    {
        CustomMap map = CreateMap();
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        CustomMapVillage camp = map.PlaceVillage(new WorldPosition(14, 36), 2, WorldRace.Neutral, "Camp").Village!;
        CustomMapVillage farm = map.PlaceVillage(new WorldPosition(20, 30), 1, WorldRace.Human, "Farm").Village!;
        map.NeutralBuying = true;
        Assert.That((map.NeutralArmyRadius, map.NeutralTownRadius, map.NeutralAttackMargin), Is.EqualTo((10, 60, 140)), "Defaults.");
        Assert.That((map.SetNeutralArmyRadius(0), map.NeutralArmyRadius, map.SetNeutralAttackMargin(5), map.NeutralAttackMargin), Is.EqualTo((true, 1, true, CustomMap.MinNeutralAttackMargin)));
        map.SetNeutralArmyRadius(10);
        map.SetNeutralAttackMargin(140);
        Assert.That(map.SetNeutralTownRadius(60), Is.False);
        Assert.That(map.Clone().NeutralAttackMargin, Is.EqualTo(140));
        store.Save(map);
        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That((reopened.NeutralArmyRadius, reopened.NeutralTownRadius, reopened.NeutralAttackMargin), Is.EqualTo((10, 60, 140)));

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State;
        WorldCity campTown = (WorldCity)state.Fortifications[new WorldFortificationId(CustomMapWriter.GetVillageId(map.Id, camp.Id))];
        WorldCity farmTown = (WorldCity)state.Fortifications[new WorldFortificationId(CustomMapWriter.GetVillageId(map.Id, farm.Id))];
        WorldPlayer neutral = state.Players[campTown.OwnerId];
        WorldPlayer human = state.Players[farmTown.OwnerId];
        NeutralEconomyPlanner.Pools pools = NeutralEconomyPlanner.GetPools(WorldSubraceType.Neutral, definitions);
        int nextUnit = 1;
        WorldUnit Unit(UnitDefinition definition) => new(new WorldUnitId($"Test{nextUnit++:D3}"), definition.Id, definition.MaxHitpoints, 0, definition.Level, [], null, false);

        // A bought plain-neutral army filled up to its leadership with the strongest small soldiers there are.
        UnitDefinition leader = pools.Leaders.Where(unit => !unit.IsLarge).OrderBy(unit => unit.PurchaseCost.Gold).Last(unit => unit.PurchaseCost.Gold <= 3000);
        UnitDefinition soldier = pools.Soldiers.Where(unit => !unit.IsLarge).OrderBy(unit => unit.PurchaseCost.Gold).Last(unit => unit.PurchaseCost.Gold <= 3000);
        WorldStackBuilder builder = new WorldStackBuilder(definitions).PlaceUnit(Unit(leader), GridPosition.FrontCenter);
        List<WorldUnit> placed = [];

        foreach (GridPosition position in GridPosition.All.Where(position => position != GridPosition.FrontCenter))
        {
            WorldUnit extra = Unit(soldier);

            if (builder.TryPlaceUnit(extra, position) && builder.TryBuild(out _, out _))
            {
                placed.Add(extra);
            }
        }

        UnitGrid<WorldUnit> fullUnits = builder.Build();
        Assert.That(StackCalculator.GetOccupiedLeadership(fullUnits, definitions), Is.EqualTo(StackCalculator.GetTotalLeadership(fullUnits, definitions)), "Full.");
        WorldStack army = new(
            new WorldStackId("Bought"), neutral.Id, campTown.Entrance, WorldStackDirection.South, fullUnits, 20, WorldInventory.Empty, LeaderEquipment.Empty,
            WorldCommandHelpers.GetPlayerSubraceId(state, neutral.Id), 1, false, false, new WorldStackOrder.Stand(), null, 0, 0, null)
        {
            NeutralHomeId = campTown.Id
        };
        WorldStack placedArmy = army with { Id = new WorldStackId("Placed"), Position = campTown.Entrance with { X = campTown.Entrance.X + 3 }, NeutralHomeId = null };
        WorldState world = state with { Stacks = state.Stacks.Add(army.Id, army).Add(placedArmy.Id, placedArmy) };
        ImmutableArray<WorldEvent> Plan(WorldState s) => NeutralArmyPlanner.Plan(s, s.Players[neutral.Id], context);
        WorldNeutralArmyOrderedEvent Ordered(WorldState s) => (WorldNeutralArmyOrderedEvent)Plan(s).Single();

        // No hostile army near home: the weak Empire village 8 tiles away (empty garrison) is the target.
        Assert.That(campTown.Entrance.GetDistance(farmTown.Entrance), Is.LessThanOrEqualTo(60));
        WorldNeutralArmyOrderedEvent toTown = Ordered(world);
        Assert.That((toTown.StackId, toTown.Order, toTown.HomeId), Is.EqualTo((army.Id, (WorldCanonicalStackOrder)new WorldStackOrder.SecureCity(farmTown.Id), campTown.Id)), "Placed armies get no order.");

        // A weak Empire army 5 tiles from home comes first: hunt around home.
        UnitDefinition weakling = Units.Where(unit => unit.Race == WorldRace.Human && unit.Category == UnitCategory.Soldier).OrderBy(unit => unit.MaxHitpoints).First();
        UnitDefinition humanLeader = Units.Where(unit => unit.Race == WorldRace.Human && unit.Category == UnitCategory.Leader && !unit.IsLarge).OrderBy(unit => unit.MaxHitpoints).First();
        WorldStack scouts = army with
        {
            Id = new WorldStackId("Scouts"), OwnerId = human.Id, Position = campTown.Entrance with { Y = campTown.Entrance.Y - 5 },
            Units = new WorldStackBuilder(definitions).PlaceUnit(Unit(humanLeader), GridPosition.FrontCenter).Build(),
            SubraceId = WorldCommandHelpers.GetPlayerSubraceId(state, human.Id), NeutralHomeId = null
        };
        WorldNeutralArmyOrderedEvent hunt = Ordered(world with { Stacks = world.Stacks.Add(scouts.Id, scouts) });
        Assert.That(hunt.Order, Is.EqualTo((WorldCanonicalStackOrder)new WorldStackOrder.DefendLocation(NeutralArmyPlanner.HomeZoneId(campTown.Id), campTown.Entrance, 10)));

        // Not full: it stays at home (already Stand: no order), or walks back from elsewhere.
        WorldStack shortArmy = army with { Units = new WorldStackBuilder(definitions).PlaceUnit(Unit(leader), GridPosition.FrontCenter).Build() };
        Assert.That(Plan(state with { Stacks = state.Stacks.Add(army.Id, shortArmy) }), Is.Empty);
        WorldStack away = shortArmy with { Position = campTown.Entrance with { X = campTown.Entrance.X + 4 } };
        Assert.That(Ordered(state with { Stacks = state.Stacks.Add(army.Id, away) }).Order, Is.TypeOf<WorldStackOrder.MoveToLocation>());

        // A town it was sent to and now owns becomes its home.
        WorldState taken = world with
        {
            Stacks = world.Stacks.SetItem(army.Id, army with { Order = new WorldStackOrder.SecureCity(farmTown.Id), Position = farmTown.Entrance }),
            Fortifications = world.Fortifications.SetItem(farmTown.Id, farmTown with { OwnerId = neutral.Id })
        };
        Assert.That(Ordered(taken).HomeId, Is.EqualTo(farmTown.Id));

        // The home survives a save.
        using (MemoryStream stream = new())
        {
            WorldStateJsonSerializer.SerializeAsync(stream, world).GetAwaiter().GetResult();
            stream.Position = 0;
            WorldState back = WorldStateJsonSerializer.DeserializeAsync(stream).GetAwaiter().GetResult();
            Assert.That((back.Stacks[army.Id].NeutralHomeId, back.Stacks[placedArmy.Id].NeutralHomeId), Is.EqualTo(((WorldFortificationId?)campTown.Id, (WorldFortificationId?)null)));
        }

        // A margin nobody reaches: nothing to do, it stays home.
        map.SetNeutralAttackMargin(1000);
        store.Save(map);
        Scenario strict = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext strictContext = new(new FixedRandomProvider(), definitions, new UnitStatsProvider(definitions, globals, strict.Provider.Definition), strict.Provider, globals);
        WorldState guarded = world with
        {
            Fortifications = world.Fortifications.SetItem(farmTown.Id, farmTown with { Garrison = new WorldGarrisonBuilder(definitions, farmTown.Garrison, 1).PlaceUnit(Unit(weakling), GridPosition.FrontCenter).Build() })
        };
        Assert.That(Ordered(guarded).Order, Is.EqualTo((WorldCanonicalStackOrder)new WorldStackOrder.SecureCity(farmTown.Id)), "One weak defender: still worth it at 140 %.");
        UnitDefinition cheapLeader = pools.Leaders.Where(unit => !unit.IsLarge).OrderBy(unit => unit.PurchaseCost.Gold).First();
        UnitDefinition cheapSoldier = pools.Soldiers.Where(unit => !unit.IsLarge).OrderBy(unit => unit.PurchaseCost.Gold).First();
        WorldStackBuilder weakBuilder = new WorldStackBuilder(definitions).PlaceUnit(Unit(cheapLeader), GridPosition.FrontCenter);

        foreach (GridPosition position in GridPosition.All.Where(position => position != GridPosition.FrontCenter))
        {
            WorldUnit extra = Unit(cheapSoldier);

            if (!(weakBuilder.TryPlaceUnit(extra, position) && weakBuilder.TryBuild(out _, out _)))
            {
                break;
            }
        }

        UnitDefinition champion = Units.Where(unit => unit.Race == WorldRace.Human && unit.Category == UnitCategory.Soldier && !unit.IsLarge).OrderBy(unit => unit.MaxHitpoints).Last();
        WorldState strong = world with
        {
            Stacks = world.Stacks.SetItem(army.Id, army with { Units = weakBuilder.Build() }),
            Fortifications = world.Fortifications.SetItem(farmTown.Id, farmTown with { Garrison = new WorldGarrisonBuilder(definitions, farmTown.Garrison, 1).PlaceUnit(Unit(champion), GridPosition.FrontCenter).Build() })
        };
        Assert.That(NeutralArmyPlanner.Plan(strong, strong.Players[neutral.Id], strictContext), Is.Empty, "A weak army against a champion at 1000 %: nothing (an empty town is always beatable).");

        // In play (plain neutrals, neutral kinds off): the army is sent at the neutral turn start and takes the village.
        WorldState game = world with { Players = world.Players.SetItems(world.Players.Values.Where(player => player.Race != WorldRace.Neutral).Select(player => KeyValuePair.Create(player.Id, player with { IsAi = false }))) };
        GameSession session = new(context, game);
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);
        TestWorldAiRunner runner = new(session, context);

        for (int i = 0; i < 40 && ((WorldCity)session.World.State.Fortifications[farmTown.Id]).OwnerId != neutral.Id; i++)
        {
            if (session.World.State.CurrentPlayer.IsAi)
            {
                runner.PlayTurn();
            }
            else
            {
                Assert.That(session.World.DispatchCommand(new WorldEndTurnCommand()).Error, Is.Null);
            }
        }

        Assert.That(((WorldCity)session.World.State.Fortifications[farmTown.Id]).OwnerId, Is.EqualTo(neutral.Id), "The plain-neutral army took the Empire village.");
        Assert.That(session.World.State.Stacks[placedArmy.Id].Position, Is.EqualTo(placedArmy.Position), "The placed army never moved.");
    }

    // Map rule "neutral kinds": each neutral subrace type gets its own neutral player (only one kind per side, kinds
    // hostile to each other); plain neutrals stay with player 0; off = one neutral player. Survives save and reopen.
    [Test]
    public void NeutralKindsTest()
    {
        CustomMapUnit Named(string name, bool leader) => CustomMapUnit.From(Units
            .Where(unit => unit.Race == WorldRace.Neutral && unit.IsLarge == false && (leader ? unit.Category == UnitCategory.Leader : unit.Category != UnitCategory.Leader))
            .Where(unit => globalDb.Units[new Db.Id(unit.Id.Value)].SubraceType == (name switch { "greenskin" => Db.SubraceType.NeutralGreenSkin, "wolf" => Db.SubraceType.NeutralWolf, _ => Db.SubraceType.Neutral }))
            .OrderBy(unit => unit.Id.Value, StringComparer.Ordinal)
            .First());

        CustomMap map = CreateMap();
        CustomMapStack goblins = map.PlaceStack(new WorldPosition(14, 14), WorldRace.Neutral, Slots((GridPosition.FrontCenter, Named("greenskin", true)))).Stack!;
        CustomMapStack wolves = map.PlaceStack(new WorldPosition(14, 18), WorldRace.Neutral, Slots((GridPosition.FrontCenter, Named("wolf", true)))).Stack!;
        CustomMapStack plain = map.PlaceStack(new WorldPosition(18, 14), WorldRace.Neutral, Slots((GridPosition.FrontCenter, Named("plain", true)))).Stack!;
        CustomMapVillage village = map.PlaceVillage(new WorldPosition(4, 16), 2, WorldRace.Neutral, "Orc town").Village!;
        Assert.That(map.UpdateVillage(village.Id, 2, WorldRace.Neutral, "Orc town", Slots((GridPosition.FrontCenter, Named("greenskin", false)))), Is.Null);
        CustomMapArmyTemplate raiders = map.AddTemplate(new CustomMapArmyTemplate(0, "Raiders", WorldRace.Neutral, [.. Slots((GridPosition.FrontCenter, Named("wolf", true)))], CustomMapArmyOrder.Normal));
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);

        WorldPlayerId OwnerOfStack(WorldState state, int id) => state.Stacks[new WorldStackId(CustomMapWriter.GetArmyStackId(map.Id, id))].OwnerId;
        Scenario Load() => ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, new GlobalVariables());

        // Off: one neutral player owns everything neutral.
        store.Save(map);
        Assert.That(Load().State.Players.Values.Count(player => player.Race == WorldRace.Neutral), Is.EqualTo(1));

        map.NeutralKinds = true;
        store.Save(map);
        Scenario scenario = Load();
        WorldState state = scenario.State;
        Assert.That(state.Players.Values.Count(player => player.Race == WorldRace.Neutral), Is.EqualTo(3), "Player 0, greenskins, wolves.");
        WorldPlayerId greenskins = OwnerOfStack(state, goblins.Id);
        WorldPlayerId wolfSide = OwnerOfStack(state, wolves.Id);
        WorldPlayerId primary = OwnerOfStack(state, plain.Id);
        Assert.That(new[] { greenskins, wolfSide, primary }.Distinct().Count(), Is.EqualTo(3));
        Assert.That(primary, Is.EqualTo(WorldCommandHelpers.GetNeutralPlayerId(state)), "Plain neutrals stay with the primary neutral player.");
        Assert.That(((WorldCity)state.Fortifications[new WorldFortificationId(CustomMapWriter.GetVillageId(map.Id, village.Id))]).OwnerId, Is.EqualTo(greenskins), "An orc garrison makes it a greenskin village.");
        Assert.That(state.Players[scenario.Provider.StackTemplates.Single().OwnerId].Id, Is.EqualTo(wolfSide), "A wolf-led template joins the wolves.");
        Assert.That((DiplomacyCalculator.IsHostile(state, greenskins, wolfSide), DiplomacyCalculator.IsHostile(state, greenskins, primary)), Is.EqualTo((true, true)));
        Assert.That(state.Players.Values.Where(player => player.Race != WorldRace.Neutral).Select(player => player.Race), Is.EquivalentTo(new[] { WorldRace.Human, WorldRace.Elf }));

        CustomMap reopened = store.Open(map.Id, definitions);
        Assert.That((reopened.NeutralKinds, reopened.Stacks.Count(stack => stack.Owner == WorldRace.Neutral), reopened.Villages.Single().Owner), Is.EqualTo((true, 3, WorldRace.Neutral)));
        Assert.That(raiders.Id, Is.EqualTo(1));
    }
}
