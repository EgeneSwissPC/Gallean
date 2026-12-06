using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: the Courier leader (docs/courier-leader.md): the Mountain Clans Ram Rider (phase 1) and the
// Ram Pens he needs (phase 1b), and the other four races' Couriers and buildings (phase 4, data).
public sealed class CourierLeaderTests
{
    // Race, Courier, Explorer (stats source), building, Guild, the race's three lords, HP, damage, move.
    private static readonly (WorldRace Race, string Courier, string Explorer, string Building, string Guild, string[] Lords, int Hp, int Damage, int Move)[] Couriers =
    [
        (WorldRace.Dwarf, "g000uu5991", "g000uu0045", "g000bb5991", "g000bb0049", ["g000LR0004", "g000LR0005", "g000LR0006"], 140, 30, 45),
        (WorldRace.Human, "g000uu5992", "g000uu0020", "g000bb5992", "g000bb0025", ["g000LR0001", "g000LR0002", "g000LR0003"], 120, 30, 45),
        (WorldRace.Heretic, "g000uu5993", "g000uu0071", "g000bb5993", "g000bb0074", ["g000LR0007", "g000LR0008", "g000LR0009"], 110, 35, 45),
        (WorldRace.Undead, "g000uu5994", "g000uu0097", "g000bb5994", "g000bb0099", ["g000LR0010", "g000LR0011", "g000LR0012"], 100, 30, 50),
        (WorldRace.Elf, "g000uu5995", "g000uu8011", "g000bb5995", "g000bb0120", ["g000LR0016", "g000LR0017", "g000LR0018"], 110, 30, 50)
    ];

    private static readonly WorldRace[] PlayableRaces = [WorldRace.Dwarf, WorldRace.Human, WorldRace.Heretic, WorldRace.Undead, WorldRace.Elf];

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

    // Phase 4: every playable race has six leaders, the sixth its own Courier with the agreed stats.
    [TestCaseSource(nameof(PlayableRaces))]
    public void EveryRaceHasItsCourierTest(WorldRace race)
    {
        var entry = Couriers.Single(courier => courier.Race == race);
        WorldRaceDefinition definition = definitions.GetRace(race);
        UnitDefinitionId[] leaders = [.. definition.Leaders];

        Assert.That(leaders, Has.Length.EqualTo(6));
        Assert.That(leaders[5], Is.EqualTo(new UnitDefinitionId(entry.Courier)));
        Assert.That(leaders.Select(definitions.GetUnit).Count(unit => unit.LeaderCategory == UnitLeaderCategory.Courier), Is.EqualTo(1));

        UnitDefinition courier = definitions.GetUnit(new UnitDefinitionId(entry.Courier));
        UnitDefinition explorer = definitions.GetUnit(new UnitDefinitionId(entry.Explorer));
        Assert.That(courier.LeaderCategory, Is.EqualTo(UnitLeaderCategory.Courier));
        Assert.That(courier.Category, Is.EqualTo(UnitCategory.Leader));
        Assert.That(courier.Race, Is.EqualTo(race));
        Assert.That(courier.MaxHitpoints, Is.EqualTo(entry.Hp));
        Assert.That(courier.MovementPoints, Is.EqualTo(entry.Move));
        Assert.That(courier.VisionRadius, Is.EqualTo(7));
        Assert.That(courier.Leadership, Is.EqualTo(3));
        Assert.That(courier.PurchaseCost, Is.EqualTo(new WorldResourceSet(500, 0, 0, 0, 0, 0)));
        Assert.That(courier.LeaderAbilities, Is.EqualTo(LeaderAbility.TravelItemUse));
        Assert.That(courier.Negotiate, Is.EqualTo(explorer.Negotiate));
        Assert.That(courier.ExperienceNextLevel, Is.EqualTo(explorer.ExperienceNextLevel));
        Assert.That(courier.Attack.Reach, Is.EqualTo(UnitAttackReach.Adjacent));
        Assert.That(courier.Attack.Source, Is.EqualTo(UnitAttackSource.Weapon));
        Assert.That(courier.Attack.Damage, Is.EqualTo(entry.Damage));
        Assert.That(courier.Attack.Initiative, Is.EqualTo(60));
        Assert.That(courier.Attack.Accuracy, Is.EqualTo(80));
        Assert.That(courier.SecondaryAttack, Is.Null);
        Assert.That(explorer.LeaderCategory, Is.EqualTo(UnitLeaderCategory.Explorer), "the Explorer keeps his own type");
        Assert.That(explorer.MovementPoints, Is.EqualTo(entry.Race == WorldRace.Dwarf ? 30 : 35), "the Explorer keeps his own stats");
    }

    [Test]
    public void CourierAttacksAreSeparateRowsTest()
    {
        UnitAttackDefinition[] attacks = [.. Couriers.Select(entry => definitions.GetUnit(new UnitDefinitionId(entry.Courier)).Attack)];

        Assert.That(attacks.Select(attack => attack.Id), Is.Unique);
    }

    // Phase 4: each race's Courier building: Stable category, 300 gold, no prerequisite, listed only for that race's lords.
    [TestCaseSource(nameof(PlayableRaces))]
    public void EveryRaceHasItsCourierBuildingTest(WorldRace race)
    {
        var entry = Couriers.Single(courier => courier.Race == race);
        WorldPlayerBuildingDefinitionId id = new(entry.Building);
        WorldPlayerBuildingDefinition building = definitions.GetPlayerBuilding(id);

        Assert.That(building.Category, Is.EqualTo(WorldPlayerBuildingCategory.Stable));
        Assert.That(building.Cost, Is.EqualTo(new WorldResourceSet(300, 0, 0, 0, 0, 0)));
        Assert.That(building.RequiredId, Is.Null);
        Assert.That(building.UnitBranch, Is.Null);
        Assert.That(building.Level, Is.EqualTo(definitions.GetPlayerBuilding(new WorldPlayerBuildingDefinitionId(entry.Guild)).Level));

        foreach (Db.Lord lord in globalDb.Lords.Values)
        {
            LordDefinition definition = definitions.GetLord(new LordDefinitionId(lord.LordId));
            bool own = entry.Lords.Contains(lord.LordId.Value);

            Assert.That(own, Is.EqualTo(definition.Race == race), $"{lord.LordId.Value} belongs to {definition.Race}");
            Assert.That(definition.BuildingIds.Contains(id), Is.EqualTo(own), lord.LordId.Value);
        }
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
                Is.EqualTo(definition.Race == WorldRace.Neutral ? 0 : 1), lord.LordId.Value);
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

    // Phase 4: each race builds its own Courier building and then hires its own Courier (capital and a village);
    // before that he is refused, another race's Courier and building are not offered, and the other player is
    // not affected (the Stable check is per player).
    [TestCaseSource(nameof(PlayableRaces))]
    public void EachRaceBuildsItsBuildingAndHiresItsCourierTest(WorldRace race)
    {
        var entry = Couriers.Single(courier => courier.Race == race);
        var foreign = Couriers.First(courier => courier.Race != race);
        UnitDefinitionId courierId = new(entry.Courier);
        WorldPlayerBuildingDefinitionId buildingId = new(entry.Building);

        GameSession session = CreateSession(CreateMapWithVillage(race), isAi: false, new FixedRandomProvider(), human: race);
        WorldPlayerId playerId = session.World.State.TurnInfo.CurrentPlayerId;
        (WorldCapital capital, WorldFortification city) = GetClansCities(session, race);
        int gold = session.World.State.Players[playerId].Resources.Gold;

        Assert.That(session.World.State.Players[playerId].Buildings.Available, Does.Contain(buildingId));
        Assert.That(session.World.State.Players[playerId].Buildings.Available, Does.Not.Contain(new WorldPlayerBuildingDefinitionId(foreign.Building)));
        Assert.That(session.World.State.Players[playerId].Buildings.Acquired, Does.Not.Contain(buildingId));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(capital.Id, courierId)).Error, Is.EqualTo(WorldCommandError.StableBuildingRequired));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, courierId)).Error, Is.EqualTo(WorldCommandError.StableBuildingRequired));
        Assert.That(session.World.DispatchCommand(new WorldConstructBuildingCommand(playerId, new WorldPlayerBuildingDefinitionId(foreign.Building))).Error, Is.Not.Null,
            "another race's Courier building can't be built");

        Assert.That(session.World.DispatchCommand(new WorldConstructBuildingCommand(playerId, buildingId)).Error, Is.Null);
        Assert.That(session.World.State.Players[playerId].Resources.Gold, Is.EqualTo(gold - 300));
        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, new UnitDefinitionId(foreign.Courier))).Error, Is.EqualTo(WorldCommandError.UnitNotAvailable));

        foreach (WorldPlayer other in session.World.State.Players.Values.Where(other => other.Id != playerId))
        {
            Assert.That(PlayerBuildingsCalculator.IsAcquired(other.Buildings, WorldPlayerBuildingCategory.Stable, definitions), Is.False, $"{other.Race} got a Stable building");
        }

        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(city.Id, courierId)).Error, Is.Null);
        WorldStack cityStack = WorldPlan.For(session.World.State).GetStackAt(city.Entrance)!;
        Assert.That(cityStack.GetLeader(definitions).Unit.DefinitionId, Is.EqualTo(courierId));
        Assert.That(cityStack.MovementPoints, Is.EqualTo(entry.Move));

        Assert.That(session.World.DispatchCommand(new WorldPurchaseLeaderCommand(capital.Id, courierId)).Error, Is.Null);
        WorldStack capitalStack = WorldPlan.For(session.World.State).GetStackAt(capital.Entrance)!;
        Assert.That(capitalStack.GetLeader(definitions).Unit.DefinitionId, Is.EqualTo(courierId));
        Assert.That(capitalStack.MovementPoints, Is.EqualTo(entry.Move));
        Assert.That(session.World.State.Players[playerId].Resources.Gold, Is.EqualTo(gold - 300 - 500 - 500));
    }

    // Phases 1b and 4: Classic never builds a Courier building; it is the only building left to build, with plenty of gold.
    // (Phase 2: our AIs do, see AiBuildsCourierBuildingTest.)
    [Test]
    public void AiNeverBuildsCourierBuildingTest(
        [Values(AiBrainRegistry.ClassicId)] string worldAi,
        [ValueSource(nameof(PlayableRaces))] WorldRace race)
    {
        WorldPlayerBuildingDefinitionId building = new(Couriers.Single(courier => courier.Race == race).Building);
        WorldRace other = race == WorldRace.Human ? WorldRace.Dwarf : WorldRace.Human;
        CustomMap map = CustomMap.Create("S600SC0000", "Courier AI build", 48, WorldMapTerrain.Neutral, [race, other]);
        Assert.That(map.PlaceCapital(race, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(other, new WorldPosition(38, 38)), Is.Null);

        GameSession session = CreateSession(map, isAi: true, new RandomProvider(1), acquireAllBut: building, human: race);
        session.Ai = new AiSelection(worldAi, null);
        WorldPlayerId playerId = session.World.State.Players.Values.Single(player => player.Race == race).Id;
        Assert.That(session.World.State.Players[playerId].Buildings.Available.Except(session.World.State.Players[playerId].Buildings.Acquired), Is.EqualTo(new[] { building }));

        while (session.World.State.TurnInfo.TurnNumber <= 4 && !session.World.State.ScenarioState.IsEnded)
        {
            session.ExecuteAiAction();
            Assert.That(session.World.State.Players.Values.Any(player => PlayerBuildingsCalculator.IsAcquired(player.Buildings, WorldPlayerBuildingCategory.Stable, definitions)),
                Is.False, $"{worldAi} built a Courier building");
        }
    }

    private static CustomMap CreateMapWithVillage(WorldRace race = WorldRace.Dwarf)
    {
        WorldRace other = race == WorldRace.Human ? WorldRace.Dwarf : WorldRace.Human;
        CustomMap map = CustomMap.Create("S600SC0000", "Courier", 48, WorldMapTerrain.Neutral, [race, other]);
        Assert.That(map.PlaceCapital(race, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(other, new WorldPosition(38, 38)), Is.Null);
        Assert.That(map.PlaceVillage(new WorldPosition(20, 6), 1, race, "Ramhold").Error, Is.Null);

        return map;
    }

    private static (WorldCapital Capital, WorldFortification City) GetClansCities(GameSession session, WorldRace race = WorldRace.Dwarf)
    {
        WorldPlayerId clans = session.World.State.TurnInfo.CurrentPlayerId;
        Assert.That(session.World.State.Players[clans].Race, Is.EqualTo(race));
        WorldCapital capital = WorldPlan.For(session.World.State).GetCapital(clans)!;
        WorldFortification city = session.World.State.Fortifications.Values.Single(fortification => fortification is WorldCity && fortification.Owner == clans);

        return (capital, city);
    }

    // Phases 1 and 4: Classic never hires a Courier, even with his building; Classic must stay upstream's AI.
    // (Phase 2: our AIs do, see AiHiresAtMostMaxCouriersTest.)
    [TestCase(AiBrainRegistry.ClassicId, 1, WorldRace.Dwarf)]
    [TestCase(AiBrainRegistry.ClassicId, 2, WorldRace.Dwarf)]
    [TestCase(AiBrainRegistry.ClassicId, 3, WorldRace.Dwarf)]
    [TestCase(AiBrainRegistry.ClassicId, 1, WorldRace.Human)]
    [TestCase(AiBrainRegistry.ClassicId, 1, WorldRace.Heretic)]
    [TestCase(AiBrainRegistry.ClassicId, 1, WorldRace.Undead)]
    [TestCase(AiBrainRegistry.ClassicId, 1, WorldRace.Elf)]
    public void AiNeverHiresTheCourierTest(string worldAi, int seed, WorldRace race)
    {
        WorldRace other = race == WorldRace.Human ? WorldRace.Dwarf : WorldRace.Human;
        CustomMap map = CustomMap.Create("S600SC0000", "Courier AI", 48, WorldMapTerrain.Neutral, [race, other]);
        Assert.That(map.PlaceCapital(race, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(other, new WorldPosition(38, 38)), Is.Null);

        WorldPlayerBuildingDefinitionId building = new(Couriers.Single(courier => courier.Race == race).Building);
        GameSession session = CreateSession(map, isAi: true, new RandomProvider(seed), acquire: race == WorldRace.Dwarf ? null : [building], human: race);
        session.Ai = new AiSelection(worldAi, null);
        WorldPlayerId playerId = session.World.State.Players.Values.Single(player => player.Race == race).Id;
        int leadersBefore = CountLeaders(session.World.State, playerId);
        int maxLeaders = leadersBefore;

        while (session.World.State.TurnInfo.TurnNumber <= 4 && !session.World.State.ScenarioState.IsEnded)
        {
            session.ExecuteAiAction();
            Assert.That(HasCourier(session.World.State), Is.False, $"{worldAi} hired a Courier");
            maxLeaders = Math.Max(maxLeaders, CountLeaders(session.World.State, playerId));
        }

        Assert.That(maxLeaders, Is.GreaterThan(leadersBefore), "the AI hired other leaders, so the purchase path ran");
    }

    // Phase 2: the knob is off in Classic and on (1 Courier) in all our AIs, designed ones included.
    [Test]
    public void MaxCouriersProfilesTest()
    {
        Assert.That(WorldAiProfile.Classic.MaxCouriers, Is.Zero);
        Assert.That(WorldAiSpending.DefaultMaxCouriers, Is.EqualTo(1));

        foreach (IWorldAiBrain brain in AiPersonalities.CreateWorldBrains())
        {
            Assert.That(((ProfileWorldAiBrain)brain).Profile.MaxCouriers, Is.EqualTo(WorldAiSpending.DefaultMaxCouriers), brain.Info.Id);
        }

        DesignedWorldAi design = DesignedWorldAi.FromClassic("custom:courier", "Courier");
        Assert.That(DesignedStageEvaluator.ToProfile(design.Stages[0]).MaxCouriers, Is.EqualTo(WorldAiSpending.DefaultMaxCouriers));
    }

    // Phase 2: our AIs build their race's Courier building when it is the only one left and gold covers it plus a Courier.
    [Test]
    public void AiBuildsCourierBuildingTest(
        [Values(AiPersonalities.ClassicPlusId, AiPersonalities.AggressiveId, AiPersonalities.BuilderId, AiPersonalities.ExpansionistId)] string worldAi,
        [ValueSource(nameof(PlayableRaces))] WorldRace race)
    {
        WorldPlayerBuildingDefinitionId building = new(Couriers.Single(courier => courier.Race == race).Building);
        GameSession session = CreateSession(CreateTwoCapitalMap(race), isAi: true, new RandomProvider(1), acquireAllBut: building, human: race);
        session.Ai = new AiSelection(worldAi, null);
        WorldPlayerId playerId = session.World.State.Players.Values.Single(player => player.Race == race).Id;

        RunPlayerTurn(session, playerId);

        Assert.That(session.World.State.Players[playerId].Buildings.Acquired, Does.Contain(building), $"{worldAi} built its Courier building");
    }

    // Phase 2: below building cost + Courier price (300 + 500) our AIs leave the Courier building for later.
    [Test]
    public void AiWaitsForCourierGoldTest()
    {
        WorldPlayerBuildingDefinitionId building = new(Couriers.Single(courier => courier.Race == WorldRace.Dwarf).Building);
        GameSession session = CreateSession(CreateTwoCapitalMap(WorldRace.Dwarf), isAi: true, new RandomProvider(1), acquireAllBut: building, gold: 400);
        session.Ai = new AiSelection(AiPersonalities.ClassicPlusId, null);
        WorldPlayerId playerId = session.World.State.Players.Values.Single(player => player.Race == WorldRace.Dwarf).Id;
        int gold = session.World.State.Players[playerId].Resources.Gold;
        Assert.That(gold, Is.InRange(300, 799), "affordable building, but not building + Courier");

        RunPlayerTurn(session, playerId);

        Assert.That(session.World.State.Players[playerId].Buildings.Acquired, Does.Not.Contain(building));
    }

    // Phase 2: from nothing, an AI of ours builds the building and then hires a Courier; never more than MaxCouriers.
    [TestCase(AiPersonalities.ClassicPlusId, 1, WorldRace.Dwarf)]
    [TestCase(AiPersonalities.ClassicPlusId, 2, WorldRace.Dwarf)]
    [TestCase(AiPersonalities.AggressiveId, 1, WorldRace.Human)]
    [TestCase(AiPersonalities.BuilderId, 1, WorldRace.Heretic)]
    [TestCase(AiPersonalities.ExpansionistId, 1, WorldRace.Undead)]
    [TestCase(AiPersonalities.ClassicPlusId, 3, WorldRace.Elf)]
    public void AiHiresAtMostMaxCouriersTest(string worldAi, int seed, WorldRace race)
    {
        WorldPlayerBuildingDefinitionId building = new(Couriers.Single(courier => courier.Race == race).Building);
        GameSession session = CreateSession(CreateTwoCapitalMap(race), isAi: true, new RandomProvider(seed), human: race);
        session.Ai = new AiSelection(worldAi, null);
        WorldPlayerId playerId = session.World.State.Players.Values.Single(player => player.Race == race).Id;
        int maxCouriers = 0;
        int? firstTurn = null;

        while (session.World.State.TurnInfo.TurnNumber <= 8 && !session.World.State.ScenarioState.IsEnded)
        {
            session.ExecuteAiAction();
            int couriers = CountCouriers(session.World.State, playerId);
            maxCouriers = Math.Max(maxCouriers, couriers);
            firstTurn ??= couriers > 0 ? session.World.State.TurnInfo.TurnNumber : null;
        }

        Assert.That(session.World.State.Players[playerId].Buildings.Acquired, Does.Contain(building), "built the building");
        Assert.That(maxCouriers, Is.EqualTo(WorldAiSpending.DefaultMaxCouriers), $"{worldAi} hired a Courier and kept to the cap (first on turn {firstTurn})");
    }

    private static CustomMap CreateTwoCapitalMap(WorldRace race)
    {
        WorldRace other = race == WorldRace.Human ? WorldRace.Dwarf : WorldRace.Human;
        CustomMap map = CustomMap.Create("S600SC0000", "Courier AI phase 2", 48, WorldMapTerrain.Neutral, [race, other]);
        Assert.That(map.PlaceCapital(race, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(other, new WorldPosition(38, 38)), Is.Null);

        return map;
    }

    private static void RunPlayerTurn(GameSession session, WorldPlayerId playerId)
    {
        for (int i = 0; i < 400 && session.World.State.TurnInfo.CurrentPlayerId != playerId; i++)
        {
            session.ExecuteAiAction();
        }

        Assert.That(session.World.State.TurnInfo.CurrentPlayerId, Is.EqualTo(playerId), "the player's turn started");

        for (int i = 0; i < 200 && session.World.State.TurnInfo.CurrentPlayerId == playerId; i++)
        {
            session.ExecuteAiAction();
        }

        Assert.That(session.World.State.TurnInfo.CurrentPlayerId, Is.Not.EqualTo(playerId), "the turn ended");
    }

    private int CountCouriers(WorldState state, WorldPlayerId owner)
    {
        return state.Stacks.Values.Count(stack => stack.OwnerId == owner &&
            definitions.GetUnit(stack.GetLeader(definitions).Unit.DefinitionId).LeaderCategory == UnitLeaderCategory.Courier);
    }

    private GameSession CreateSession(
        CustomMap map,
        bool isAi,
        IRandomProvider random,
        WorldPlayerBuildingDefinitionId[]? acquire = null,
        WorldPlayerBuildingDefinitionId? acquireAllBut = null,
        WorldRace human = WorldRace.Dwarf,
        int gold = 9999)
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
                IsAi = isAi || pair.Value.Race != human,
                Resources = pair.Value.Resources with { Gold = gold },
                Buildings = pair.Value.Race != human ? pair.Value.Buildings : pair.Value.Buildings with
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
            WorldPlayerId clans = state.Players.Values.Single(player => player.Race == human).Id;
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
        return state.Stacks.Values.Any(stack => stack.Units.GetUnits().Any(unit => definitions.GetUnit(unit.Unit.DefinitionId).LeaderCategory == UnitLeaderCategory.Courier));
    }
}
