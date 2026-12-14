using System.Collections.Immutable;
using Gallean.Common;
using Gallean.Tests.Common;

namespace Gallean.Engine.Tests;

public sealed class PathMapCalculatorTests
{
    private static readonly WorldMovementCalculator.MovementProfile DefaultProfile =
        new(MoveAbility: UnitMoveAbility.None, IsWaterOnly: false, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);

    private static WorldState CreateEmptyState(WorldMap map)
    {
        return new WorldState(
            map,
            new WorldTurnInfo(1, new WorldPlayerId(0)),
            WorldDifficulty.Average,
            ImmutableSortedDictionary<WorldPlayerId, WorldPlayer>.Empty,
            ImmutableSortedDictionary<WorldRelationId, WorldRelation>.Empty,
            ImmutableSortedDictionary<WorldStackId, WorldStack>.Empty,
            ImmutableSortedDictionary<WorldFortificationId, WorldFortification>.Empty,
            ImmutableSortedDictionary<WorldResourceNodeId, WorldResourceNode>.Empty,
            ImmutableSortedDictionary<WorldRodId, WorldRod>.Empty,
            ImmutableSortedDictionary<WorldBagId, WorldBag>.Empty,
            ImmutableSortedDictionary<WorldTombId, WorldTomb>.Empty,
            ImmutableSortedDictionary<WorldLandmarkId, WorldLandmark>.Empty,
            ImmutableSortedDictionary<WorldMountainId, WorldMountain>.Empty,
            ImmutableSortedDictionary<WorldSiteId, WorldSite>.Empty,
            ImmutableSortedDictionary<WorldSubraceId, WorldSubrace>.Empty,
            WorldScenarioState.Empty,
            ImmutableSortedDictionary<WorldPlayerId, WorldAiMemory>.Empty);
    }

    private static ImmutableBitmap CreateFullFog(WorldMap map)
    {
        return ImmutableBitmap.Create(map.Width, map.Height, true);
    }

    private static string[] SerializePathMap(WorldMap map, WorldPath path)
    {
        WorldPosition start = path.Segments[0].Start;
        HashSet<WorldPosition> pathPositions = [start, .. path.Positions];
        WorldPosition end = path.Positions[^1];

        return SerializeMap(map, position =>
        {
            if (position == start)
            {
                return 'S';
            }
            else if (position == end)
            {
                return 'E';
            }
            else if (pathPositions.Contains(position))
            {
                return '*';
            }
            else
            {
                return null;
            }
        });
    }

    private static string[] SerializeMap(WorldMap map, Func<WorldPosition, char?> getOverlay)
    {
        List<string> rows = [];

        for (int y = 0; y < map.Height; y++)
        {
            List<char> cells = [];

            for (int x = 0; x < map.Width; x++)
            {
                WorldPosition position = new(x, y);
                char? overlay = getOverlay(position);
                cells.Add(overlay ?? GetTerrainChar(map.GetCellAt(position)));
            }

            rows.Add(string.Join("", cells));
        }

        return [.. rows];
    }

    private static char GetTerrainChar(WorldMapCell cell)
    {
        if (cell.Terrain == WorldMapTerrain.Water)
        {
            return '~';
        }

        return cell.Feature switch
        {
            WorldMapFeature.None => '.',
            WorldMapFeature.Forest => 'T',
            WorldMapFeature.Mountain => '^',
            WorldMapFeature.Road => '='
        };
    }

    [Test]
    public void StraightLinePathTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 1);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(4, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S***E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(8));
    }

    [Test]
    public void VerticalLinePathTest()
    {
        WorldMap map = TestHelpers.SimpleMap(1, 5);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(0, 4), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S",
            "*",
            "*",
            "*",
            "E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(8));
    }

    [Test]
    public void DiagonalPathTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 3);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 2), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S..",
            ".*.",
            "..E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void PathAroundMountainTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".^.",
            "...",
            "..."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S^E",
            ".*.",
            "..."
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void PathAroundWaterTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".~.",
            "...",
            "..."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S~E",
            ".*.",
            "..."
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void MountainBlockedNoPathTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".^^."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(3, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void SameStartAndEndTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 1);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(1, 0), new WorldPosition(1, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.EqualTo(new WorldPath([])));
    }

    [Test]
    public void BlockedStartPositionTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "^."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(1, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void BlockedEndPositionTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".^"
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(1, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void HiddenEndPositionTest()
    {
        WorldMap map = TestHelpers.SimpleMap(2, 1);
        ImmutableBitmap fogOfWar = TestHelpers.BuildFogOfWar([
            ".?"
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(1, 0), fogOfWar, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void ExploredCellsConstrainPathTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 2);
        ImmutableBitmap fogOfWar = TestHelpers.BuildFogOfWar([
            "?.?",
            ".?."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 1), new WorldPosition(2, 1), fogOfWar, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            ".*.",
            "S.E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void NoFogTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 1);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), fogOfWar: null, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S*E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void PathCostWithForestTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".+."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S*E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(6));
    }

    [Test]
    public void PrefersRoadTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".===.",
            ".+++.",
            ".^^^."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 1), new WorldPosition(4, 1), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            ".***.",
            "STTTE",
            ".^^^."
        ]));
        Assert.That(path.Cost, Is.EqualTo(5));
    }

    [Test]
    public void AvoidsImpassableTerrainTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".^.",
            ".^.",
            "..."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 2), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S^.",
            "*^.",
            ".*E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(6));
    }

    [Test]
    public void AvoidsResourceNodesTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 3);

        WorldResourceNode node1 = new(new WorldResourceNodeId("0"), new WorldPosition(1, 0), default, AiPriority: 3);
        WorldResourceNode node2 = new(new WorldResourceNodeId("1"), new WorldPosition(1, 1), default, AiPriority: 3);
        WorldState state = CreateEmptyState(map) with
        {
            ResourceNodes = ImmutableSortedDictionary<WorldResourceNodeId, WorldResourceNode>.Empty
                .Add(node1.Id, node1)
                .Add(node2.Id, node2)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S.E",
            "*.*",
            ".*."
        ]));
        Assert.That(path.Cost, Is.EqualTo(8));
    }

    [Test]
    public void LandmarkImpassableTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 3);

        WorldLandmark landmark = new(new WorldLandmarkId("0"), new WorldLandmarkDefinitionId("def"), new WorldFootprint(new WorldPosition(1, 0), 1, 1));
        WorldState state = CreateEmptyState(map) with
        {
            Landmarks = ImmutableSortedDictionary<WorldLandmarkId, WorldLandmark>.Empty
                .Add(landmark.Id, landmark)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S.E",
            ".*.",
            "..."
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void LandmarkBlocksEndPositionTest()
    {
        WorldMap map = TestHelpers.SimpleMap(2, 1);

        WorldLandmark landmark = new(new WorldLandmarkId("0"), new WorldLandmarkDefinitionId("def"), new WorldFootprint(new WorldPosition(1, 0), 1, 1));
        WorldState state = CreateEmptyState(map) with
        {
            Landmarks = ImmutableSortedDictionary<WorldLandmarkId, WorldLandmark>.Empty
                .Add(landmark.Id, landmark)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(1, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void LandmarkBlocksPathTest()
    {
        WorldMap map = TestHelpers.SimpleMap(4, 1);

        WorldLandmark landmark = new(new WorldLandmarkId("0"), new WorldLandmarkDefinitionId("def"), new WorldFootprint(new WorldPosition(1, 0), 2, 1));
        WorldState state = CreateEmptyState(map) with
        {
            Landmarks = ImmutableSortedDictionary<WorldLandmarkId, WorldLandmark>.Empty
                .Add(landmark.Id, landmark)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void PrefersStraightHorizontalTest()
    {
        WorldMap map = TestHelpers.SimpleMap(4, 2);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 1), new WorldPosition(3, 1), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "....",
            "S**E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(6));
    }

    [Test]
    public void PrefersStraightVerticalTest()
    {
        WorldMap map = TestHelpers.SimpleMap(2, 4);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(0, 3), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S.",
            "*.",
            "*.",
            "E."
        ]));
        Assert.That(path.Cost, Is.EqualTo(6));
    }

    [Test]
    public void DiagonalBetweenBlocksTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".^.",
            "^.^",
            ".^."
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(1, 1), new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "E^.",
            "^S^",
            ".^."
        ]));
        Assert.That(path.Cost, Is.EqualTo(2));
    }

    [Test]
    public void DiagonalForestCostTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "..",
            ".+"
        ]);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(1, 1), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S.",
            ".E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void WaterBonusCostTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".~."
        ]);

        WorldMovementCalculator.MovementProfile profile = new(MoveAbility: UnitMoveAbility.Water, IsWaterOnly: false, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), profile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S*E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void ForestBonusCostTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".+."
        ]);

        WorldMovementCalculator.MovementProfile profile = new(MoveAbility: UnitMoveAbility.Forest, IsWaterOnly: false, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), profile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S*E"
        ]));
        Assert.That(path.Cost, Is.EqualTo(4));
    }

    [Test]
    public void WaterOnlyDeepCostTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "~~~~",
            "~~~~",
            "~~~."
        ]);

        WorldMovementCalculator.MovementProfile profile = new(MoveAbility: UnitMoveAbility.None, IsWaterOnly: true, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(3, 0), CreateFullFog(map), profile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "S**E",
            "~~~~",
            "~~~."
        ]));
        Assert.That(path.Cost, Is.EqualTo(6));
    }

    [Test]
    public void WaterOnlyCoastBlockedTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "~~."
        ]);

        WorldMovementCalculator.MovementProfile profile = new(MoveAbility: UnitMoveAbility.None, IsWaterOnly: true, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(1, 0), CreateFullFog(map), profile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void WaterOnlyLandBlockedTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "~~."
        ]);

        WorldMovementCalculator.MovementProfile profile = new(MoveAbility: UnitMoveAbility.None, IsWaterOnly: true, IsLeaderDead: false, IsThief: false, IsIllusion: false, IsRodPlanter: false);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPath? path = plan.GetPath(new WorldPosition(0, 0), new WorldPosition(2, 0), CreateFullFog(map), profile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        Assert.That(path, Is.Null);
    }

    [Test]
    public void CityEntranceNoDetourTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "....",
            "....",
            "..+."
        ]);

        WorldCity city = new(
            new WorldFortificationId("city"),
            new ScenarioTextId("Name"),
            new WorldCityDefinitionId(WorldRace.Human, 1),
            new WorldPlayerId(0),
            TestHelpers.NeutralSubrace.Id,
            FortificationCalculator.CreateFootprint(new WorldPosition(2, 1), 1),
            UnitGrid<WorldUnit>.Empty,
            WorldInventory.Empty,
            AiPriority: 3,
            RiotTurns: 0,
            GrowthTurn: 0);
        WorldState state = CreateEmptyState(map) with
        {
            Fortifications = ImmutableSortedDictionary<WorldFortificationId, WorldFortification>.Empty.Add(city.Id, city)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(0, 2), new WorldPosition(2, 2), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            "....",
            "....",
            "S*E."
        ]));
        Assert.That(path.Cost, Is.EqualTo(6));
    }

    [Test]
    public void BoundedSearchMatchesUnboundedTest()
    {
        // Forests, water, roads and mountains give unequal step costs, so a truncated search could pick a worse
        // predecessor if it stopped settling cells too early.
        WorldMap map = TestHelpers.BuildMap([
            "..++~~..==..",
            ".^^+~~.==...",
            "..++..==.^^.",
            "~~..==...++.",
            "~~==....~~+.",
            "..=..^^.~~..",
            ".==.++..^...",
            "=....++....."
        ]);
        WorldPosition start = new(0, 0);
        WorldMovementCalculator.MovementProfile deadLeader = DefaultProfile with { IsLeaderDead = true };

        foreach (WorldMovementCalculator.MovementProfile profile in (WorldMovementCalculator.MovementProfile[])[DefaultProfile, deadLeader])
        {
            WorldPathMap full = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), profile, interceptingCells: null, new GlobalVariables()));

            foreach (int maxCost in (int[])[0, 5, 9, 14, 20])
            {
                WorldPathMap bounded = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), profile, interceptingCells: null, new GlobalVariables(), maxCost));

                for (int y = 0; y < map.Height; y++)
                {
                    for (int x = 0; x < map.Width; x++)
                    {
                        WorldPosition target = new(x, y);
                        bool inFull = full.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? fullPath);
                        bool inBounded = bounded.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? boundedPath);

                        if (inFull && fullPath!.Cost <= maxCost)
                        {
                            Assert.That(inBounded, Is.True, $"{target} within {maxCost}");
                            Assert.That(boundedPath!.Positions, Is.EqualTo(fullPath.Positions), $"{target} within {maxCost}");
                            Assert.That(bounded.IsSettled(target), Is.True);
                        }
                        else if (target != start)
                        {
                            Assert.That(inBounded, Is.False, $"{target} beyond {maxCost}");
                            Assert.That(bounded.IsSettled(target), Is.False);
                        }
                    }
                }

                Assert.That(bounded.GetReachablePositions(maxCost - WorldMovementCalculator.GetMaxMovementCost(new GlobalVariables())), Is.EqualTo(full.GetReachablePositions(maxCost - WorldMovementCalculator.GetMaxMovementCost(new GlobalVariables()))));
            }
        }
    }

    // Gallean Upgrade: movement costs come from the globals (a mod's Globals.json). The bound of our searches and the
    // shared per-map cost tables follow them: the same map searched with other costs gets other paths, and a bounded
    // search under those costs still matches the full one.
    [Test]
    public void ModMovementCostsTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            "..~~~~..",
            "..~~~~..",
            "........"
        ]);
        GlobalVariables vanilla = new();
        GlobalVariables mod = new() { MovementCosts = vanilla.MovementCosts with { Water = 20, WaterLeaderDead = 30 } };
        WorldPosition start = new(0, 0);
        WorldPosition water = new(2, 0);

        Assert.That(WorldMovementCalculator.GetMaxMovementCost(vanilla), Is.EqualTo(12));
        Assert.That(WorldMovementCalculator.GetMaxMovementCost(mod), Is.EqualTo(30));

        // One map, both cost sets: the cost table is per (profile, costs), so neither search sees the other's costs.
        WorldPathMap vanillaMap = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, vanilla));
        WorldPathMap modMap = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, mod));
        Assert.That(vanillaMap.TryGetPath(water, WorldMovementLimit.Unlimited, out WorldPath? vanillaPath), Is.True);
        Assert.That(modMap.TryGetPath(water, WorldMovementLimit.Unlimited, out WorldPath? modPath), Is.True);
        Assert.That(vanillaPath!.Cost, Is.EqualTo(2 + 6));
        Assert.That(modPath!.Cost, Is.EqualTo(2 + 20));
        Assert.That(WorldPlan.For(CreateEmptyState(map)).GetMaxStepCost(DefaultProfile, vanilla), Is.EqualTo(6));
        Assert.That(WorldPlan.For(CreateEmptyState(map)).GetMaxStepCost(DefaultProfile, mod), Is.EqualTo(20));

        // The move-info bound (movement points + the largest step) keeps the reachable cells exact under the mod.
        foreach (int movementPoints in (int[])[1, 5, 21, 40])
        {
            int maxCost = movementPoints + WorldMovementCalculator.GetMaxMovementCost(mod);
            WorldPathMap bounded = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, mod, maxCost));

            Assert.That(bounded.GetReachablePositions(movementPoints), Is.EqualTo(modMap.GetReachablePositions(movementPoints)), $"MP {movementPoints}");
        }
    }

    [Test]
    public void TargetSearchMatchesFullSearchTest()
    {
        // Gallean Upgrade (AI speed): a search that stops once its targets are settled must give the paths of a full
        // search to every target, on a map with unequal step costs and an unreachable island.
        WorldMap map = TestHelpers.BuildMap([
            "..++~~..==..",
            ".^^+~~.==...",
            "..++..==.^^.",
            "~~..==...++.",
            "~~==....~~+.",
            "..=..^^.~~..",
            ".==.++..^.~~",
            "=....++...~."
        ]);
        WorldPosition start = new(0, 0);
        WorldPosition island = new(11, 7);
        WorldPathMap full = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, new GlobalVariables()));
        WorldPosition[][] targetSets =
        [
            [new(1, 0)],
            [new(3, 2), new(7, 1)],
            [new(11, 0), new(0, 7), new(6, 6)],
            [new(2, 2), island]
        ];

        foreach (WorldPosition[] targets in targetSets)
        {
            WorldPathMap partial = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMapToTargets(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, new GlobalVariables(), targets));

            foreach (WorldPosition target in targets)
            {
                bool inFull = full.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? fullPath);
                bool inPartial = partial.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? partialPath);

                Assert.That(inPartial, Is.EqualTo(inFull), $"{target}");
                Assert.That(partial.IsSettled(target), Is.True, $"{target}");

                if (inFull)
                {
                    Assert.That(partialPath!.Positions, Is.EqualTo(fullPath!.Positions), $"{target}");
                    Assert.That(partialPath.Cost, Is.EqualTo(fullPath.Cost), $"{target}");
                }
            }

            // Stopping early is the point: a set of near targets must not settle the far corner.
            if (targets.Length == 1)
            {
                Assert.That(partial.IsSettled(new WorldPosition(11, 6)), Is.False);
            }
        }
    }

    [Test]
    public void GetPathStopsAtTargetTest()
    {
        // Gallean Upgrade (walk speed): GetPath stops its search at the target, with the path and cost of a full search
        // to every cell, and a near target doesn't settle the far corner.
        WorldMap map = TestHelpers.BuildMap([
            "..++~~..==..",
            ".^^+~~.==...",
            "..++..==.^^.",
            "~~..==...++.",
            "~~..==...++.",
            "..=..^^.~~..",
            ".==.++..^.~~",
            "=....++...~."
        ]);
        WorldPosition start = new(0, 0);
        ImmutableBitmap fog = CreateFullFog(map);
        WorldPathMap full = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables()));

        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                WorldPosition target = new(x, y);
                bool inFull = full.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? fullPath);
                WorldPath? path = WorldPlan.For(CreateEmptyState(map)).GetPath(start, target, fog, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

                Assert.That(path is not null, Is.EqualTo(inFull), $"{target}");

                if (inFull)
                {
                    Assert.That(path!.Positions, Is.EqualTo(fullPath!.Positions), $"{target}");
                    Assert.That(path.Cost, Is.EqualTo(fullPath.Cost), $"{target}");
                }
            }
        }

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        Assert.That(plan.GetPath(start, new WorldPosition(1, 0), fog, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()), Is.Not.Null);
        WorldPathMap cached = Assert.NotNull(plan.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(1, 0)]));
        Assert.That(cached.IsSettled(new WorldPosition(11, 6)), Is.False);
    }

    [Test]
    public void TargetSearchReusesWiderCachedMapTest()
    {
        // Gallean Upgrade (AI speed): a full map cached on the plan answers later target searches, and a narrow target
        // map never replaces it, so callers that need the whole map still get it.
        WorldMap map = TestHelpers.SimpleMap(20, 20);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPosition start = new(0, 0);
        ImmutableBitmap fog = CreateFullFog(map);

        WorldPathMap full = Assert.NotNull(plan.GetPathMap(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables()));
        Assert.That(plan.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(1, 1)]), Is.SameAs(full));

        WorldPlan other = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap near = Assert.NotNull(other.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(1, 1)]));
        Assert.That(near.IsSettled(new WorldPosition(19, 19)), Is.False);
        WorldPathMap far = Assert.NotNull(other.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(19, 19)]));
        Assert.That(far.IsSettled(new WorldPosition(19, 19)), Is.True);
        Assert.That(other.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(1, 1)]), Is.SameAs(far));
        Assert.That(other.GetPathMap(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables())!.IsSettled(new WorldPosition(19, 19)), Is.True);
    }

    [Test]
    public void NearestTargetSearchMatchesFullSearchTest()
    {
        // Gallean Upgrade (AI speed): a search that stops at the cheapest target must hold every target that costs no
        // more than the cheapest one with the path of a full search, and leave out every dearer one.
        WorldMap map = TestHelpers.BuildMap([
            "..++~~..==..",
            ".^^+~~.==...",
            "..++..==.^^.",
            "~~..==...++.",
            "~~==....~~+.",
            "..=..^^.~~..",
            ".==.++..^.~~",
            "=....++...~."
        ]);
        WorldPosition start = new(0, 0);
        WorldPosition island = new(11, 7);
        WorldPathMap full = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, new GlobalVariables()));
        WorldPosition[][] targetSets =
        [
            [new(6, 6), new(1, 0)],
            [new(3, 2), new(7, 1), new(11, 0)],
            [island, new(2, 2), new(0, 7)],
            [new(4, 0), new(0, 4)]
        ];

        foreach (WorldPosition[] targets in targetSets)
        {
            WorldPathMap nearest = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMapToNearestTarget(start, CreateFullFog(map), DefaultProfile, interceptingCells: null, new GlobalVariables(), targets));
            int cheapest = targets.Min(full.GetCost);

            foreach (WorldPosition target in targets)
            {
                int cost = full.GetCost(target);

                if (cost <= cheapest)
                {
                    Assert.That(nearest.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? path), Is.True, $"{target}");
                    Assert.That(full.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? fullPath), Is.True, $"{target}");
                    Assert.That(path!.Positions, Is.EqualTo(fullPath!.Positions), $"{target}");
                    Assert.That(path.Cost, Is.EqualTo(fullPath.Cost), $"{target}");
                }
                else
                {
                    Assert.That(nearest.IsSettled(target), Is.EqualTo(cost == int.MaxValue), $"{target}");
                }
            }
        }
    }

    [Test]
    public void NearestTargetSearchBoundaryTest()
    {
        // Gallean Upgrade (AI speed): the cut is the cheapest target's cost. A target one step dearer is left out, one of
        // the same cost is in; with only unreachable targets the whole map is searched; without targets only the start.
        WorldMap map = TestHelpers.SimpleMap(20, 20);
        ImmutableBitmap fog = CreateFullFog(map);
        WorldPosition start = new(0, 0);
        WorldPathMap full = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables()));
        Assert.That(full.GetCost(new WorldPosition(6, 0)), Is.GreaterThan(full.GetCost(new WorldPosition(5, 0))));
        Assert.That(full.GetCost(new WorldPosition(0, 5)), Is.EqualTo(full.GetCost(new WorldPosition(5, 0))));

        WorldPathMap nearest = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMapToNearestTarget(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(6, 0), new WorldPosition(5, 0)]));
        Assert.That(nearest.IsSettled(new WorldPosition(5, 0)), Is.True);
        Assert.That(nearest.IsSettled(new WorldPosition(0, 5)), Is.True);
        Assert.That(nearest.IsSettled(new WorldPosition(6, 0)), Is.False);

        ImmutableBitmap.Builder partialFogBuilder = CreateFullFog(map).ToBuilder();
        partialFogBuilder.Clear(19, 19);
        ImmutableBitmap partialFog = partialFogBuilder.ToImmutable();
        WorldPathMap unreachable = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMapToNearestTarget(start, partialFog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(19, 19)]));
        Assert.That(unreachable.IsSettled(new WorldPosition(18, 18)), Is.True);

        WorldPathMap none = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMapToNearestTarget(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), []));
        Assert.That(none.IsSettled(start), Is.True);
        Assert.That(none.IsSettled(new WorldPosition(1, 0)), Is.False);

        // A wider cached map answers the search and a narrower one never replaces it.
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap wide = Assert.NotNull(plan.GetPathMap(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables()));
        Assert.That(plan.GetPathMapToNearestTarget(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(1, 0)]), Is.SameAs(wide));

        // A cached narrower map that holds none of the targets doesn't answer the search.
        WorldPlan narrow = WorldPlan.For(CreateEmptyState(map));
        Assert.That(narrow.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(1, 1)])!.IsSettled(new WorldPosition(19, 19)), Is.False);
        Assert.That(narrow.GetPathMapToNearestTarget(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [new WorldPosition(19, 19)])!.IsSettled(new WorldPosition(19, 19)), Is.True);
    }

    [Test]
    public void BlockedCellsFollowEachStateTest()
    {
        // Blocked cells are kept across states that share the map and the obstacle collections; the armies standing on
        // impassable cells and a changed collection must still be taken from each state.
        WorldMap map = TestHelpers.BuildMap([
            "~~~~."
        ]);
        ImmutableBitmap fog = CreateFullFog(map);
        WorldMovementCalculator.MovementProfile seaCreature = DefaultProfile with { IsWaterOnly = true };
        WorldStack stack = TestHelpers.SimpleStack(new WorldStackId("Stack"), new WorldPlayerId(1), new WorldPosition(3, 0), UnitGrid<WorldUnit>.Empty, movementPoints: 0);
        WorldRod rod = new(new WorldRodId("Rod"), new WorldPlayerId(1), new WorldPosition(1, 0));
        WorldState empty = CreateEmptyState(map);
        WorldState withStack = empty with { Stacks = empty.Stacks.Add(stack.Id, stack) };
        WorldState withRod = empty with { Rods = empty.Rods.Add(rod.Id, rod) };

        WorldPath? PathTo(WorldState state, int x) =>
            WorldPlan.For(state with { }).GetPath(new WorldPosition(0, 0), new WorldPosition(x, 0), fog, seaCreature, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables());

        // (3, 0) is next to land, so not deep water: impassable for a sea creature unless an army stands there.
        Assert.That(PathTo(empty, 3), Is.Null, "shallow water");
        // Upstream 0.20 (6fb75a73): a water-only army can no longer attack onto the coast, so the army doesn't open the
        // tile either; the cached blocked cells still have to follow the state (checked again below).
        Assert.That(PathTo(withStack, 3), Is.Null, "an army on shallow water is not a way onto the coast");
        Assert.That(PathTo(empty, 3), Is.Null, "shallow water again once the army left");
        Assert.That(PathTo(withRod, 1), Is.Null, "rod");
        Assert.That(PathTo(empty, 1), Is.Not.Null, "rod gone");
    }

    [Test]
    public void FortificationLayoutFollowsEachStateTest()
    {
        // Gallean Upgrade (engine speed): the tile index of fortifications is kept across states with the same IDs and
        // footprints. The fortification must still come from each state, and a moved or new footprint must rebuild it.
        WorldMap map = TestHelpers.SimpleMap(20, 10);
        WorldCapital capital = TestHelpers.SimpleCapital(new WorldFortificationId("Capital"), new WorldPlayerId(1), new WorldPosition(4, 4), UnitGrid<WorldUnit>.Empty);
        WorldCapital moved = TestHelpers.SimpleCapital(capital.Id, capital.OwnerId, new WorldPosition(13, 4), UnitGrid<WorldUnit>.Empty);
        WorldCapital captured = capital with { CapturedById = new WorldPlayerId(2) };
        WorldCapital other = TestHelpers.SimpleCapital(new WorldFortificationId("Other"), new WorldPlayerId(2), new WorldPosition(13, 4), UnitGrid<WorldUnit>.Empty);
        WorldState empty = CreateEmptyState(map);
        WorldState withCapital = empty with { Fortifications = empty.Fortifications.Add(capital.Id, capital) };
        WorldState withCaptured = empty with { Fortifications = empty.Fortifications.Add(captured.Id, captured) };
        WorldState withMoved = empty with { Fortifications = empty.Fortifications.Add(moved.Id, moved) };
        WorldState withBoth = withCapital with { Fortifications = withCapital.Fortifications.Add(other.Id, other) };
        WorldPosition west = capital.Entrance;
        WorldPosition east = moved.Entrance;

        Assert.That(WorldPlan.For(withCapital).GetFortificationAt(west), Is.SameAs(capital));
        Assert.That(WorldPlan.For(withCaptured).GetFortificationAt(west), Is.SameAs(captured), "same layout, object from the new state");
        Assert.That(WorldPlan.For(withMoved).GetFortificationAt(west), Is.Null, "moved footprint");
        Assert.That(WorldPlan.For(withMoved).GetFortificationAt(east), Is.SameAs(moved));
        Assert.That(WorldPlan.For(withBoth).GetFortificationAt(east), Is.SameAs(other), "new fortification");
        Assert.That(WorldPlan.For(empty).GetFortificationAt(west), Is.Null, "none");
    }

    [Test]
    public void BoundedMapFallbackTest()
    {
        WorldMap map = TestHelpers.SimpleMap(20, 1);
        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        ImmutableBitmap fog = CreateFullFog(map);

        WorldPathMap bounded = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), maxCost: 6));
        Assert.That(bounded.IsSettled(new WorldPosition(3, 0)), Is.True);
        Assert.That(bounded.IsSettled(new WorldPosition(4, 0)), Is.False);

        // A near target is answered from the bounded map, a far one runs the full search and replaces it.
        Assert.That(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(3, 0), fog, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables())?.Cost, Is.EqualTo(6));
        Assert.That(plan.GetPathMap(new WorldPosition(0, 0), fog, DefaultProfile, interceptingCells: null, new GlobalVariables()), Is.Not.SameAs(bounded));
        Assert.That(plan.GetPath(new WorldPosition(0, 0), new WorldPosition(19, 0), fog, DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables())?.Cost, Is.EqualTo(38));
        Assert.That(plan.GetPathMap(new WorldPosition(0, 0), fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), maxCost: 6)!.MaxCost, Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void MaxMovementCostTest()
    {
        WorldMap map = TestHelpers.BuildMap([
            ".+=^~"
        ]);
        GlobalVariables globals = new();
        int max = 0;

        foreach (UnitMoveAbility ability in (UnitMoveAbility[])[UnitMoveAbility.None, UnitMoveAbility.Water, UnitMoveAbility.Forest, UnitMoveAbility.Plain])
        {
            foreach (bool waterOnly in (bool[])[false, true])
            {
                foreach (bool leaderDead in (bool[])[false, true])
                {
                    WorldMovementCalculator.MovementProfile profile = DefaultProfile with { MoveAbility = ability, IsWaterOnly = waterOnly, IsLeaderDead = leaderDead };

                    for (int x = 0; x < map.Width; x++)
                    {
                        int cost = WorldMovementCalculator.GetMovementCost(map, new WorldPosition(x, 0), profile, globals);

                        if (cost != int.MaxValue)
                        {
                            max = Math.Max(max, cost);
                        }
                    }
                }
            }
        }

        Assert.That(WorldMovementCalculator.GetMaxMovementCost(globals), Is.EqualTo(max));
        // The vanilla costs (no Globals.json) keep the old bound of 12 (water with a dead leader).
        Assert.That(max, Is.EqualTo(12));
    }

    [Test]
    public void CityEntranceFreeTest()
    {
        WorldMap map = TestHelpers.SimpleMap(3, 1);

        WorldCity city = new(
            new WorldFortificationId("city"),
            new ScenarioTextId("Name"),
            new WorldCityDefinitionId(WorldRace.Human, 1),
            new WorldPlayerId(0),
            TestHelpers.NeutralSubrace.Id,
            FortificationCalculator.CreateFootprint(new WorldPosition(2, 0), 1),
            UnitGrid<WorldUnit>.Empty,
            WorldInventory.Empty,
            AiPriority: 3,
            RiotTurns: 0,
            GrowthTurn: 0);
        WorldState state = CreateEmptyState(map) with
        {
            Fortifications = ImmutableSortedDictionary<WorldFortificationId, WorldFortification>.Empty.Add(city.Id, city)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPath path = Assert.NotNull(plan.GetPath(new WorldPosition(1, 0), new WorldPosition(2, 0), CreateFullFog(map), DefaultProfile, WorldMovementLimit.Unlimited, interceptingCells: null, new GlobalVariables()));

        Assert.That(SerializePathMap(map, path), Is.EqualTo([
            ".SE"
        ]));
        Assert.That(path.Cost, Is.Zero);
    }

    [Test]
    public void InterceptingCellsTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 4);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(2, 0);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells: null, new GlobalVariables()));
        WorldPathMap interceptingPathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(4, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(path)), Is.EqualTo([
            "S***E",
            ".....",
            ".....",
            "....."
        ]));
        Assert.That(interceptingPathMap.TryGetPath(new WorldPosition(4, 0), WorldMovementLimit.Unlimited, out WorldPath? interceptingPath), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(interceptingPath)), Is.EqualTo([
            "S...E",
            "*...*",
            ".***.",
            "....."
        ]));
    }

    [Test]
    public void InterceptingCellsNoPathTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 2);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(2, 0);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(4, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.False);
        Assert.That(path, Is.Null);
    }

    [Test]
    public void InterceptingCellBesideEndTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 2);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(3, 0);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(2, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(path)), Is.EqualTo([
            "S*E..",
            "....."
        ]));
    }

    [Test]
    public void InterceptingCellEndTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 2);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(3, 0);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(3, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(path)), Is.EqualTo([
            "S**E.",
            "....."
        ]));
    }

    [Test]
    public void InterceptingCellBesideStartTest()
    {
        WorldMap map = TestHelpers.SimpleMap(4, 1);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(0, 0);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(1, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(3, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(path)), Is.EqualTo([
            ".S*E"
        ]));
    }

    [Test]
    public void InterceptingCellStackTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 2);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(3, 0);

        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints: 20, leadership: 6);
        WorldStack stack = TestHelpers.SimpleStack(
            new WorldStackId("stack"),
            new WorldPlayerId(0),
            new WorldPosition(3, 0),
            TestHelpers.SingleUnitGrid(new WorldUnitId("leader"), leader),
            movementPoints: 20);
        WorldState state = CreateEmptyState(map) with
        {
            Stacks = ImmutableSortedDictionary<WorldStackId, WorldStack>.Empty.Add(stack.Id, stack)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(3, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(path)), Is.EqualTo([
            "S**E.",
            "....."
        ]));
        Assert.That(pathMap.TryGetPath(new WorldPosition(4, 0), WorldMovementLimit.Unlimited, out WorldPath? pastPath), Is.False);
        Assert.That(pastPath, Is.Null);
    }

    [Test]
    public void InterceptingCellTwoStacksTest()
    {
        WorldMap map = TestHelpers.SimpleMap(5, 2);
        ImmutableBitmap.Builder interceptingCells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        interceptingCells.Set(3, 0);
        interceptingCells.Set(3, 1);

        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints: 20, leadership: 6);
        WorldStack stack = TestHelpers.SimpleStack(
            new WorldStackId("stack"),
            new WorldPlayerId(0),
            new WorldPosition(3, 0),
            TestHelpers.SingleUnitGrid(new WorldUnitId("leader"), leader),
            movementPoints: 20);
        WorldStack otherStack = TestHelpers.SimpleStack(
            new WorldStackId("other-stack"),
            new WorldPlayerId(0),
            new WorldPosition(3, 1),
            TestHelpers.SingleUnitGrid(new WorldUnitId("other-leader"), leader),
            movementPoints: 20);
        WorldState state = CreateEmptyState(map) with
        {
            Stacks = ImmutableSortedDictionary<WorldStackId, WorldStack>.Empty
                .Add(stack.Id, stack)
                .Add(otherStack.Id, otherStack)
        };

        WorldPlan plan = WorldPlan.For(state);
        WorldPathMap pathMap = Assert.NotNull(plan.GetPathMap(new WorldPosition(0, 0), CreateFullFog(map), DefaultProfile, interceptingCells.ToImmutable(), new GlobalVariables()));

        Assert.That(pathMap.TryGetPath(new WorldPosition(3, 0), WorldMovementLimit.Unlimited, out WorldPath? path), Is.True);
        Assert.That(SerializePathMap(map, Assert.NotNull(path)), Is.EqualTo([
            "S**E.",
            "....."
        ]));
        Assert.That(pathMap.TryGetPath(new WorldPosition(3, 1), WorldMovementLimit.Unlimited, out WorldPath? otherPath), Is.False);
        Assert.That(otherPath, Is.Null);
    }

    // Gallean Upgrade (AI speed, 0.20 merge): the target-stopped and bounded path maps take the intercepting cells too,
    // and a map searched with them is never served for a search without them (or the other way round).
    [Test]
    public void InterceptingCellsKeepTheirOwnCachedMapsTest()
    {
        WorldMap map = TestHelpers.SimpleMap(8, 5);
        ImmutableBitmap.Builder builder = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();
        builder.Set(4, 2);
        ImmutableBitmap interceptingCells = builder.ToImmutable();
        ImmutableBitmap fog = CreateFullFog(map);
        WorldPosition start = new(0, 2);
        WorldPosition target = new(7, 2);

        WorldPlan plan = WorldPlan.For(CreateEmptyState(map));
        WorldPathMap free = Assert.NotNull(plan.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [target]));
        WorldPathMap avoiding = Assert.NotNull(plan.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells, new GlobalVariables(), [target]));
        WorldPathMap nearest = Assert.NotNull(plan.GetPathMapToNearestTarget(start, fog, DefaultProfile, interceptingCells, new GlobalVariables(), [target]));
        WorldPathMap bounded = Assert.NotNull(plan.GetPathMap(start, fog, DefaultProfile, interceptingCells, new GlobalVariables(), maxCost: 100));
        WorldPathMap full = Assert.NotNull(WorldPlan.For(CreateEmptyState(map)).GetPathMap(start, fog, DefaultProfile, interceptingCells, new GlobalVariables()));

        Assert.That(avoiding, Is.Not.SameAs(free));
        Assert.That(plan.GetPathMapToTargets(start, fog, DefaultProfile, interceptingCells: null, new GlobalVariables(), [target]), Is.SameAs(free));
        Assert.That(free.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? freePath), Is.True);

        foreach (WorldPathMap pathMap in new[] { avoiding, nearest, bounded })
        {
            Assert.That(pathMap.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? path), Is.EqualTo(full.TryGetPath(target, WorldMovementLimit.Unlimited, out WorldPath? fullPath)));
            Assert.That(path?.Positions, Is.EqualTo(fullPath?.Positions));
            Assert.That(path?.Positions, Is.Not.EqualTo(freePath!.Positions), "the path goes around the intercepting army");
        }
    }
}
