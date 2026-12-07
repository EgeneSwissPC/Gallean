using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: the Courier leader (docs/courier-leader.md): the Mountain Clans Ram Rider (phase 1) and the
// Ram Pens he needs (phase 1b).
public sealed class CourierLeaderTests
{
    private static readonly UnitDefinitionId RamRider = new("g000uu5991");
    private static readonly UnitDefinitionId Engineer = new("g000uu0045");
    private static readonly UnitDefinitionId ClansThief = new("g000uu0048");
    private static readonly WorldPlayerBuildingDefinitionId RamPens = new("g000bb5991");
    private static readonly WorldPlayerBuildingDefinitionId ClansGuild = new("g000bb0049");

    private GlobalDatabase globalDb = null!;
    private CampaignDatabase campaignDb = null!;
    private IGameDefinitionProvider definitions = null!;
    private string mapsDirectory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        globalDb = GlobalDatabaseLoader.Load(RiseOfTheElves.GlobalDatabasePath);
        campaignDb = CampaignDatabaseLoader.Load(RiseOfTheElves.CampaignDatabasePath);
        definitions = new GameDefinitionProvider(globalDb);
    }

    [SetUp]
    public void SetUp()
    {
        mapsDirectory = Path.Combine(Path.GetTempPath(), "gallean-courier-maps-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(mapsDirectory))
        {
            Directory.Delete(mapsDirectory, recursive: true);
        }
    }

    [Test]
    public void ClansHaveTheRamRiderTest()
    {
        WorldRaceDefinition clans = definitions.GetRace(WorldRace.Dwarf);

        Assert.That(clans.Leaders, Is.EqualTo(new[]
        {
            new UnitDefinitionId("g000uu0044"),
            new UnitDefinitionId("g000uu0045"),
            new UnitDefinitionId("g000uu0046"),
            new UnitDefinitionId("g000uu0047"),
            new UnitDefinitionId("g000uu0048"),
            RamRider
        }));
    }

    [TestCase(WorldRace.Human)]
    [TestCase(WorldRace.Undead)]
    [TestCase(WorldRace.Heretic)]
    [TestCase(WorldRace.Elf)]
    public void OtherRacesUnchangedTest(WorldRace race)
    {
        WorldRaceDefinition definition = definitions.GetRace(race);

        Assert.That(definition.Leaders.Count(), Is.EqualTo(5));
        Assert.That(definition.Leaders.Select(definitions.GetUnit).Any(unit => unit.LeaderCategory == UnitLeaderCategory.Courier), Is.False);
    }

    [Test]
    public void RamRiderStatsTest()
    {
        UnitDefinition rider = definitions.GetUnit(RamRider);
        UnitDefinition engineer = definitions.GetUnit(Engineer);

        Assert.That(rider.LeaderCategory, Is.EqualTo(UnitLeaderCategory.Courier));
        Assert.That(rider.Category, Is.EqualTo(UnitCategory.Leader));
        Assert.That(rider.Race, Is.EqualTo(WorldRace.Dwarf));
        Assert.That(rider.MaxHitpoints, Is.EqualTo(140));
        Assert.That(rider.MovementPoints, Is.EqualTo(45));
        Assert.That(rider.VisionRadius, Is.EqualTo(7));
        Assert.That(rider.Leadership, Is.EqualTo(3));
        Assert.That(rider.PurchaseCost, Is.EqualTo(new WorldResourceSet(500, 0, 0, 0, 0, 0)));
        Assert.That(rider.LeaderAbilities, Is.EqualTo(LeaderAbility.TravelItemUse));
        Assert.That(rider.Negotiate, Is.EqualTo(engineer.Negotiate));
        Assert.That(rider.ExperienceNextLevel, Is.EqualTo(engineer.ExperienceNextLevel));
        Assert.That(rider.Attack.Reach, Is.EqualTo(UnitAttackReach.Adjacent));
        Assert.That(rider.Attack.Source, Is.EqualTo(UnitAttackSource.Weapon));
        Assert.That(rider.Attack.Damage, Is.EqualTo(30));
        Assert.That(rider.Attack.Initiative, Is.EqualTo(60));
        Assert.That(rider.Attack.Accuracy, Is.EqualTo(80));
        Assert.That(rider.SecondaryAttack, Is.Null);
        Assert.That(engineer.MovementPoints, Is.EqualTo(30), "the Engineer keeps his own stats");
    }

    [Test]
    public void RamPensDefinitionTest()
    {
        WorldPlayerBuildingDefinition pens = definitions.GetPlayerBuilding(RamPens);

        Assert.That(pens.Category, Is.EqualTo(WorldPlayerBuildingCategory.Stable));
        Assert.That(pens.Cost, Is.EqualTo(new WorldResourceSet(300, 0, 0, 0, 0, 0)));
        Assert.That(pens.RequiredId, Is.Null, "no prerequisite, independent of the Guild");
        Assert.That(pens.UnitBranch, Is.Null);
        Assert.That(pens.Level, Is.EqualTo(definitions.GetPlayerBuilding(ClansGuild).Level));

        string[] clansLords = ["g000LR0004", "g000LR0005", "g000LR0006"];

        foreach (Db.Lord lord in globalDb.Lords.Values)
        {
            LordDefinition definition = definitions.GetLord(new LordDefinitionId(lord.LordId));
            bool clans = clansLords.Contains(lord.LordId.Value);

            Assert.That(definition.BuildingIds.Contains(RamPens), Is.EqualTo(clans), lord.LordId.Value);
            Assert.That(definition.BuildingIds.Select(definitions.GetPlayerBuilding).Count(building => building.Category == WorldPlayerBuildingCategory.Stable),
                Is.EqualTo(clans ? 1 : 0), lord.LordId.Value);
        }
    }

    [Test]
    public void RamPensNotGrantedAtStartTest()
    {
        GameSession session = CreateSession(CreateMapWithVillage(), isAi: false, new FixedRandomProvider());
        WorldPlayer clans = session.World.State.CurrentPlayer;

        Assert.That(clans.Race, Is.EqualTo(WorldRace.Dwarf));
        Assert.That(clans.Buildings.Available, Does.Contain(RamPens));
        Assert.That(clans.Buildings.Acquired, Does.Not.Contain(RamPens));
    }

    [Test]
    public void HireNeedsRamPensInCapitalAndCityTest()
    {
        GameSession session = CreateSession(CreateMapWithVillage(), isAi: false, new FixedRandomProvider());
        (WorldCapital capital, WorldFortification city) = GetClansCities(session);

        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(capital.Id, RamRider)).Error, Is.EqualTo(WorldCommandError.StableBuildingRequired));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, RamRider)).Error, Is.EqualTo(WorldCommandError.StableBuildingRequired));
    }

    [Test]
    public void GuildDoesNotUnlockTheCourierTest()
    {
        GameSession session = CreateSession(CreateMapWithVillage(), isAi: false, new FixedRandomProvider(), acquire: [ClansGuild]);
        (WorldCapital capital, WorldFortification city) = GetClansCities(session);

        Assert.That(session.World.State.CurrentPlayer.Buildings.Acquired, Does.Contain(ClansGuild));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(capital.Id, RamRider)).Error, Is.EqualTo(WorldCommandError.StableBuildingRequired));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, RamRider)).Error, Is.EqualTo(WorldCommandError.StableBuildingRequired));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, ClansThief)).Error, Is.Null, "the Guild still unlocks the thief");
    }

    [Test]
    public void RamPensDoNotUnlockTheThiefTest()
    {
        GameSession session = CreateSession(CreateMapWithVillage(), isAi: false, new FixedRandomProvider(), acquire: [RamPens]);
        (WorldCapital capital, _) = GetClansCities(session);
        WorldPlayer clans = session.World.State.CurrentPlayer;

        Assert.That(definitions.GetLord(clans.LordId).Category, Is.Not.EqualTo(LordCategory.Guildmaster), "a Guildmaster lord gets the Guild for free");
        Assert.That(clans.Buildings.Acquired, Does.Not.Contain(ClansGuild));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(capital.Id, ClansThief)).Error, Is.EqualTo(WorldCommandError.GuildBuildingRequired));
    }

    [Test]
    public void BuildRamPensThenHireInCapitalAndCityTest()
    {
        GameSession session = CreateSession(CreateMapWithVillage(), isAi: false, new FixedRandomProvider());
        WorldPlayerId clans = session.World.State.TurnInfo.CurrentPlayerId;
        (WorldCapital capital, WorldFortification city) = GetClansCities(session);
        int gold = session.World.State.Players[clans].Resources.Gold;

        Assert.That(session.World.DispatchCommand(new WorldConstructBuildingCommand(clans, RamPens)).Error, Is.Null);
        Assert.That(session.World.State.Players[clans].Buildings.Acquired, Does.Contain(RamPens));
        Assert.That(session.World.State.Players[clans].Resources.Gold, Is.EqualTo(gold - 300));

        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, RamRider)).Error, Is.Null);
        WorldStack cityStack = WorldPlan.For(session.World.State).GetStackAt(city.Entrance)!;
        Assert.That(cityStack.GetLeader(definitions).Unit.DefinitionId, Is.EqualTo(RamRider));
        Assert.That(cityStack.MovementPoints, Is.EqualTo(45));

        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(capital.Id, RamRider)).Error, Is.Null);
        WorldStack capitalStack = WorldPlan.For(session.World.State).GetStackAt(capital.Entrance)!;
        Assert.That(capitalStack.GetLeader(definitions).Unit.DefinitionId, Is.EqualTo(RamRider));
        Assert.That(session.World.State.Players[clans].Resources.Gold, Is.EqualTo(gold - 300 - 500 - 500));
    }

    // Phase 1b: no AI builds the Ram Pens; it is the only building left to build, with plenty of gold.
    [TestCase(AiBrainRegistry.ClassicId)]
    [TestCase(AiPersonalities.ClassicPlusId)]
    [TestCase(AiPersonalities.BuilderId)]
    public void AiNeverBuildsRamPensTest(string worldAi)
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Courier AI build", 48, WorldMapTerrain.Neutral, [WorldRace.Dwarf, WorldRace.Human]);
        Assert.That(map.PlaceCapital(WorldRace.Dwarf, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(38, 38)), Is.Null);

        GameSession session = CreateSession(map, isAi: true, new RandomProvider(1), acquireAllBut: RamPens);
        session.Ai = new AiSelection(worldAi, null);
        WorldPlayerId clans = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Dwarf).Id;
        Assert.That(session.World.State.Players[clans].Buildings.Available.Except(session.World.State.Players[clans].Buildings.Acquired), Is.EqualTo(new[] { RamPens }));

        while (session.World.State.TurnInfo.TurnNumber <= 4 && !session.World.State.ScenarioState.IsEnded)
        {
            session.ExecuteAiAction();
            Assert.That(session.World.State.Players[clans].Buildings.Acquired, Does.Not.Contain(RamPens), $"{worldAi} built the Ram Pens");
        }
    }

    private static CustomMap CreateMapWithVillage()
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Courier", 48, WorldMapTerrain.Neutral, [WorldRace.Dwarf, WorldRace.Human]);
        Assert.That(map.PlaceCapital(WorldRace.Dwarf, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(38, 38)), Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(20, 6), 1, WorldRace.Dwarf, "Ramhold").Error, Is.Null);

        return map;
    }

    private static (WorldCapital Capital, WorldFortification City) GetClansCities(GameSession session)
    {
        WorldPlayerId clans = session.World.State.TurnInfo.CurrentPlayerId;
        Assert.That(session.World.State.Players[clans].Race, Is.EqualTo(WorldRace.Dwarf));
        WorldCapital capital = WorldPlan.For(session.World.State).GetCapital(clans)!;
        WorldFortification city = session.World.State.Fortifications.Values.Single(fortification => fortification is WorldCity && fortification.Owner == clans);

        return (capital, city);
    }

    // Phase 1: no AI (Classic or ours) hires the Courier; Classic must stay upstream's AI.
    [TestCase(AiBrainRegistry.ClassicId, 1)]
    [TestCase(AiBrainRegistry.ClassicId, 2)]
    [TestCase(AiBrainRegistry.ClassicId, 3)]
    [TestCase(AiPersonalities.ClassicPlusId, 1)]
    [TestCase(AiPersonalities.ClassicPlusId, 2)]
    [TestCase(AiPersonalities.ClassicPlusId, 3)]
    public void AiNeverHiresTheCourierTest(string worldAi, int seed)
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Courier AI", 48, WorldMapTerrain.Neutral, [WorldRace.Dwarf, WorldRace.Human]);
        Assert.That(map.PlaceCapital(WorldRace.Dwarf, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(38, 38)), Is.Null);

        GameSession session = CreateSession(map, isAi: true, new RandomProvider(seed));
        session.Ai = new AiSelection(worldAi, null);
        WorldPlayerId clans = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Dwarf).Id;
        int leadersBefore = CountLeaders(session.World.State, clans);
        int maxLeaders = leadersBefore;

        while (session.World.State.TurnInfo.TurnNumber <= 4 && !session.World.State.ScenarioState.IsEnded)
        {
            session.ExecuteAiAction();
            Assert.That(HasCourier(session.World.State), Is.False, $"{worldAi} hired a Courier");
            maxLeaders = Math.Max(maxLeaders, CountLeaders(session.World.State, clans));
        }

        Assert.That(maxLeaders, Is.GreaterThan(leadersBefore), "the Clans AI hired other leaders, so the purchase path ran");
    }

    private GameSession CreateSession(
        CustomMap map,
        bool isAi,
        IRandomProvider random,
        WorldPlayerBuildingDefinitionId[]? acquire = null,
        WorldPlayerBuildingDefinitionId? acquireAllBut = null)
    {
        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(random, definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with
            {
                IsAi = isAi || pair.Value.Race != WorldRace.Dwarf,
                Resources = pair.Value.Resources with { Gold = 9999 },
                Buildings = pair.Value.Race != WorldRace.Dwarf ? pair.Value.Buildings : pair.Value.Buildings with
                {
                    Acquired = acquireAllBut is { } excluded
                        ? pair.Value.Buildings.Available.Remove(excluded).Union(pair.Value.Buildings.Acquired)
                        : pair.Value.Buildings.Acquired.Union(acquire ?? [])
                }
            })))
        };
        if (!isAi)
        {
            // Free the capital entrance (the starting leader stands there) so the test can hire.
            WorldPlayerId clans = state.Players.Values.Single(player => player.Race == WorldRace.Dwarf).Id;
            state = state with { Stacks = state.Stacks.RemoveRange(state.Stacks.Values.Where(stack => stack.OwnerId == clans).Select(stack => stack.Id)) };
        }

        GameSession session = new(context, state) { AllowAiOnly = true };
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        return session;
    }

    private int CountLeaders(WorldState state, WorldPlayerId owner)
    {
        return state.Stacks.Values.Count(stack => stack.OwnerId == owner);
    }

    private bool HasCourier(WorldState state)
    {
        return state.Stacks.Values.Any(stack => stack.Units.GetUnits().Any(unit => unit.Unit.DefinitionId == RamRider));
    }
}
