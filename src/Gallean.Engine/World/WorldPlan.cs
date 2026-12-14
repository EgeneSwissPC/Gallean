using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Gallean.Common;

namespace Gallean.Engine;

public sealed class WorldPlan
{
    private readonly record struct InterceptingCellsKey(
        WorldStackId StackId,
        WorldMovementCalculator.MovementProfile Profile);

    private readonly record struct ObjectiveKey(
        IGameScenarioProvider Scenario,
        WorldPlayerId PlayerId);

    private readonly record struct PathMapKey(
        WorldPosition Start,
        ImmutableBitmap? FogOfWar,
        WorldMovementCalculator.MovementProfile Profile,
        ImmutableBitmap? InterceptingCells);

    private static readonly ConditionalWeakTable<WorldState, WorldPlan> Cache = [];

    // Obstacles and impassable cells only change when the map or the objects on it change, not when an army steps, so
    // they are kept across states (a new state, and so a new plan, comes with every step). Rebuilding them scanned every
    // cell of the map per step: ~10 ms on a 1024x1024 map, on the UI thread when the game works out where an army can go.
    private static readonly ConditionalWeakTable<WorldMap, StaticCells> StaticCellsCache = [];

    private readonly WorldState state;

    private readonly Lazy<Dictionary<WorldPosition, WorldBag>> bags;
    private readonly Dictionary<WorldMovementCalculator.MovementProfile, ImmutableBitmap> blockedCells;
    private readonly Lazy<Dictionary<WorldPlayerId, WorldCapital>> capitals;
    private readonly Lazy<HashSet<WorldPlayerId>> defeatedPlayers;
    private readonly Lazy<Dictionary<WorldPosition, WorldFortificationId>> fortifications;
    private readonly Dictionary<InterceptingCellsKey, ImmutableBitmap> interceptingCells;
    private readonly Lazy<Dictionary<WorldPosition, WorldLandmark>> landmarks;
    private readonly Lazy<ImmutableBitmap> obstacleCells;
    private readonly Dictionary<ObjectiveKey, ImmutableArray<WorldObjective>> objectives;
    private readonly Dictionary<PathMapKey, WorldPathMap?> pathMaps;
    private readonly Lazy<Dictionary<WorldPosition, WorldResourceNode>> resourceNodes;
    private readonly Lazy<Dictionary<WorldPosition, WorldRod>> rods;
    private readonly Lazy<Dictionary<WorldPosition, WorldSite>> sites;
    private readonly Lazy<Dictionary<WorldPosition, WorldStack>> stacks;
    private readonly Lazy<ImmutableBitmap> structureCells;
    private readonly Lazy<ImmutableBitmap> terminalCells;
    private readonly Lazy<Dictionary<WorldPosition, ImmutableArray<WorldTomb>>> tombs;
    private readonly Lazy<ImmutableBitmap> zeroCostEntrances;

    private WorldPlan(WorldState state)
    {
        this.state = state;

        bags = new Lazy<Dictionary<WorldPosition, WorldBag>>(BuildBags);
        blockedCells = [];
        capitals = new Lazy<Dictionary<WorldPlayerId, WorldCapital>>(BuildCapitals);
        defeatedPlayers = new Lazy<HashSet<WorldPlayerId>>(BuildDefeatedPlayers);
        fortifications = new Lazy<Dictionary<WorldPosition, WorldFortificationId>>(GetFortificationLayout);
        interceptingCells = [];
        landmarks = new Lazy<Dictionary<WorldPosition, WorldLandmark>>(BuildLandmarks);
        objectives = [];
        obstacleCells = new Lazy<ImmutableBitmap>(GetObstacleCells);
        pathMaps = [];
        resourceNodes = new Lazy<Dictionary<WorldPosition, WorldResourceNode>>(BuildResourceNodes);
        rods = new Lazy<Dictionary<WorldPosition, WorldRod>>(BuildRods);
        sites = new Lazy<Dictionary<WorldPosition, WorldSite>>(BuildSites);
        stacks = new Lazy<Dictionary<WorldPosition, WorldStack>>(BuildStacks);
        structureCells = new Lazy<ImmutableBitmap>(BuildStructureCells);
        terminalCells = new Lazy<ImmutableBitmap>(BuildTerminalCells);
        tombs = new Lazy<Dictionary<WorldPosition, ImmutableArray<WorldTomb>>>(BuildTombs);
        zeroCostEntrances = new Lazy<ImmutableBitmap>(GetZeroCostEntrances);
    }

    public static WorldPlan For(WorldState state)
    {
        return Cache.GetValue(state, static s => new WorldPlan(s));
    }

    public WorldStack? GetStackAt(WorldPosition position)
    {
        stacks.Value.TryGetValue(position, out WorldStack? stack);

        return stack;
    }

    public WorldFortification? GetFortificationAt(WorldPosition position)
    {
        WorldFortification? fortification = null;

        if (fortifications.Value.TryGetValue(position, out WorldFortificationId id))
        {
            state.Fortifications.TryGetValue(id, out fortification);
        }

        return fortification;
    }

    public WorldCapital? GetCapital(WorldPlayerId playerId)
    {
        capitals.Value.TryGetValue(playerId, out WorldCapital? capital);

        return capital;
    }

    public bool IsPlayerDefeated(WorldPlayerId playerId)
    {
        return defeatedPlayers.Value.Contains(playerId);
    }

    public ImmutableArray<WorldObjective> GetObjectives(IGameScenarioProvider scenario, WorldPlayerId playerId)
    {
        ObjectiveKey key = new(scenario, playerId);

        if (!objectives.TryGetValue(key, out ImmutableArray<WorldObjective> result))
        {
            result = ObjectiveCalculator.GetObjectives(scenario, state, playerId);

            objectives.Add(key, result);
        }

        return result;
    }

    public WorldResourceNode? GetResourceNodeAt(WorldPosition position)
    {
        resourceNodes.Value.TryGetValue(position, out WorldResourceNode? resourceNode);

        return resourceNode;
    }

    public WorldPlayerId? GetLandOwner(WorldPosition position)
    {
        WorldMapCell cell = state.Map.GetCellAt(position);

        foreach (WorldPlayer player in state.Players.Values)
        {
            if (WorldHelpers.IsRacePlayable(player.Race) && WorldHelpers.GetNativeTerrain(player.Race) == cell.Terrain)
            {
                return player.Id;
            }
        }

        return null;
    }

    public WorldRod? GetRodAt(WorldPosition position)
    {
        rods.Value.TryGetValue(position, out WorldRod? rod);

        return rod;
    }

    public WorldSite? GetSiteAt(WorldPosition position)
    {
        sites.Value.TryGetValue(position, out WorldSite? site);

        return site;
    }

    public WorldSite? GetSiteEntranceAt(WorldPosition position)
    {
        return state.Sites.Values.FirstOrDefault(site => site.IsEntranceAt(position));
    }

    public WorldLandmark? GetLandmarkAt(WorldPosition position)
    {
        landmarks.Value.TryGetValue(position, out WorldLandmark? landmark);

        return landmark;
    }

    public bool HasStructureAt(WorldPosition position)
    {
        return structureCells.Value.Get(position.X, position.Y);
    }

    public bool IsObstacleAt(WorldPosition position)
    {
        return obstacleCells.Value.Get(position.X, position.Y);
    }

    private StaticCells GetStaticCells()
    {
        lock (StaticCellsCache)
        {
            if (!StaticCellsCache.TryGetValue(state.Map, out StaticCells? cells) || !cells.Matches(state))
            {
                cells = new StaticCells(state);
                StaticCellsCache.AddOrUpdate(state.Map, cells);
            }

            return cells;
        }
    }

    // Keyed by the map and the object collections the obstacles come from; a state that shares all of them shares these.
    // Gallean Upgrade (engine speed): a state with new collections but the same positions and footprints (a garrison
    // or a node owner changed, which happens on almost every step) shares them too, where the original rebuilt the
    // map-wide bitmaps for it (~15 % of AI turn time on 1024 maps). The obstacles only come from those positions.
    private sealed class StaticCells(WorldState state)
    {
        private object resourceNodes = state.ResourceNodes;
        private object rods = state.Rods;
        private object fortifications = state.Fortifications;
        private object sites = state.Sites;
        private object landmarks = state.Landmarks;
        private readonly int[] layout = GetLayout(state);
        private readonly Dictionary<WorldMovementCalculator.MovementProfile, ImmutableBitmap> impassable = [];

        public ImmutableBitmap? Obstacles { get; set; }

        public ImmutableBitmap? ZeroCostEntrances { get; set; }

        public bool Matches(WorldState other)
        {
            if (ReferenceEquals(resourceNodes, other.ResourceNodes) &&
                ReferenceEquals(rods, other.Rods) &&
                ReferenceEquals(fortifications, other.Fortifications) &&
                ReferenceEquals(sites, other.Sites) &&
                ReferenceEquals(landmarks, other.Landmarks))
            {
                return true;
            }

            if (!GetLayout(other).AsSpan().SequenceEqual(layout))
            {
                return false;
            }

            resourceNodes = other.ResourceNodes;
            rods = other.Rods;
            fortifications = other.Fortifications;
            sites = other.Sites;
            landmarks = other.Landmarks;

            return true;
        }

        // Everything the cached bitmaps read: node and rod positions, fortification footprints and entrances, whether a
        // fortification can be entered (upstream 0.20: a captured or undefended one that can't be entered is a solid
        // obstacle), site and landmark footprints.
        private static int[] GetLayout(WorldState state)
        {
            List<int> layout = [];

            foreach (WorldResourceNode node in state.ResourceNodes.Values)
            {
                layout.Add(node.Position.X);
                layout.Add(node.Position.Y);
            }

            layout.Add(-1);

            foreach (WorldRod rod in state.Rods.Values)
            {
                layout.Add(rod.Position.X);
                layout.Add(rod.Position.Y);
            }

            layout.Add(-1);

            foreach (WorldFortification fortification in state.Fortifications.Values)
            {
                layout.Add(FortificationCalculator.CanEnter(fortification) || FortificationCalculator.IsDefended(fortification) ? 1 : 0);
                layout.Add(fortification.Entrance.X);
                layout.Add(fortification.Entrance.Y);
                AddFootprint(fortification.Footprint);
            }

            layout.Add(-1);

            foreach (WorldSite site in state.Sites.Values)
            {
                AddFootprint(site.Footprint);
            }

            layout.Add(-1);

            foreach (WorldLandmark landmark in state.Landmarks.Values)
            {
                AddFootprint(landmark.Footprint);
            }

            return [.. layout];

            void AddFootprint(WorldFootprint footprint)
            {
                layout.Add(footprint.TopLeft.X);
                layout.Add(footprint.TopLeft.Y);
                layout.Add(footprint.Width);
                layout.Add(footprint.Height);
            }
        }

        public ImmutableBitmap GetObstaclesAndImpassable(WorldMovementCalculator.MovementProfile profile, Func<ImmutableBitmap> build)
        {
            lock (impassable)
            {
                if (!impassable.TryGetValue(profile, out ImmutableBitmap? cells))
                {
                    cells = build();
                    impassable.Add(profile, cells);
                }

                return cells;
            }
        }
    }

    public WorldBag? GetBagAt(WorldPosition position)
    {
        bags.Value.TryGetValue(position, out WorldBag? bag);

        return bag;
    }

    public ImmutableArray<WorldTomb> GetTombsAt(WorldPosition position)
    {
        if (tombs.Value.TryGetValue(position, out ImmutableArray<WorldTomb> result))
        {
            return result;
        }
        else
        {
            return [];
        }
    }

    internal bool CanPlaceStackAt(WorldPosition position, WorldMovementCalculator.MovementProfile profile)
    {
        return state.Map.IsValidPosition(position) &&
               GetStackAt(position) is null &&
               GetBagAt(position) is null &&
               GetRodAt(position) is null &&
               !HasStructureAt(position) &&
               WorldMovementCalculator.IsPassable(state.Map, position, profile);
    }

    internal bool CanPlaceRodAt(WorldPosition position)
    {
        if (!state.Map.IsValidPosition(position))
        {
            return false;
        }

        WorldMapCell cell = state.Map.GetCellAt(position);

        return cell.Terrain != WorldMapTerrain.Water &&
               cell.Feature is not (WorldMapFeature.Mountain or WorldMapFeature.Forest or WorldMapFeature.Road) &&
               !HasStructureAt(position) &&
               GetStackAt(position) is null &&
               GetBagAt(position) is null &&
               !IsNextToCity(position);
    }

    internal int GetStepCost(
        WorldPosition from,
        WorldPosition to,
        WorldMovementCalculator.MovementProfile profile,
        GlobalVariables globals)
    {
        int cost = WorldMovementCalculator.GetMovementCost(state.Map, to, profile, globals);

        if (cost >= int.MaxValue)
        {
            return int.MaxValue;
        }

        ImmutableBitmap entrances = zeroCostEntrances.Value;

        if (entrances.Get(from.X, from.Y) || entrances.Get(to.X, to.Y))
        {
            return 0;
        }

        return cost;
    }

    // Gallean Upgrade (AI speed): the largest cost of one step on this map for the profile (zero-cost entrances only
    // lower a step). WorldPathMap.GetReachablePositions(mp) only returns cells whose last step begins below mp, so
    // every such cell costs at most mp - 1 + GetMaxStepCost: a search bounded there gives the same reachable cells.
    internal int GetMaxStepCost(WorldMovementCalculator.MovementProfile profile, GlobalVariables globals)
    {
        return MapCells.For(state.Map).GetMaxStepCost(profile, globals.MovementCosts);
    }

    // Gallean Upgrade (AI speed): GetStepCost for a whole search, with the cell costs taken from a per-map-layout table
    // (MapCells) instead of WorldMovementCalculator.GetMovementCost per step. Same costs; searches only ask for valid cells.
    // Movement costs that don't fit the byte table (a mod's Globals.json with a cost of 255 or more) use GetStepCost.
    private Func<WorldPosition, WorldPosition, int> CreateStepCost(WorldMovementCalculator.MovementProfile profile, GlobalVariables globals)
    {
        if (globals.MovementCosts.MaxFiniteCost >= MapCells.Impassable)
        {
            return (from, to) => GetStepCost(from, to, profile, globals);
        }

        byte[] costs = MapCells.For(state.Map).GetCosts(profile, globals.MovementCosts);
        ImmutableBitmap entrances = zeroCostEntrances.Value;
        int width = state.Map.Width;

        if (WorldAiSpeedupVerification.Enabled)
        {
            return (from, to) =>
            {
                int cost = GetTableStepCost(from, to, costs, entrances, width);
                WorldAiSpeedupVerification.Check(cost == GetStepCost(from, to, profile, globals), $"step cost {from} -> {to}");

                return cost;
            };
        }

        return (from, to) => GetTableStepCost(from, to, costs, entrances, width);
    }

    private static int GetTableStepCost(WorldPosition from, WorldPosition to, byte[] costs, ImmutableBitmap entrances, int width)
    {
        byte cost = costs[to.Y * width + to.X];

        if (cost == MapCells.Impassable)
        {
            return int.MaxValue;
        }

        if (entrances.Get(from.X, from.Y) || entrances.Get(to.X, to.Y))
        {
            return 0;
        }

        return cost;
    }

    private Dictionary<WorldPosition, WorldStack> BuildStacks()
    {
        Dictionary<WorldPosition, WorldStack> result = [with(state.Stacks.Count)];

        foreach (WorldStack stack in state.Stacks.Values)
        {
            result.Add(stack.Position, stack);
        }

        return result;
    }

    // Gallean Upgrade (engine speed): which fortification covers which tile only depends on the fortifications' IDs
    // and footprints, which never change during a game, while the collection itself changes on almost every step
    // (garrisons, unit modifiers). The tile index is kept across states with the same layout instead of being rebuilt
    // for every state (~7 % of AI turn time on 1024 maps); the fortification itself is still taken from each state.
    private static readonly ConditionalWeakTable<WorldMap, FortificationLayout> FortificationLayoutCache = [];

    private Dictionary<WorldPosition, WorldFortificationId> GetFortificationLayout()
    {
        lock (FortificationLayoutCache)
        {
            if (!FortificationLayoutCache.TryGetValue(state.Map, out FortificationLayout? layout) || !layout.Matches(state))
            {
                layout = new FortificationLayout(state);
                FortificationLayoutCache.AddOrUpdate(state.Map, layout);
            }

            return layout.Tiles;
        }
    }

    private sealed class FortificationLayout
    {
        private readonly (WorldFortificationId Id, WorldFootprint Footprint)[] fortifications;

        public FortificationLayout(WorldState state)
        {
            fortifications = [.. state.Fortifications.Values.Select(fortification => (fortification.Id, fortification.Footprint))];
            Tiles = [];

            foreach (WorldFortification fortification in state.Fortifications.Values)
            {
                foreach (WorldPosition tile in fortification.Footprint.EnumerateTiles())
                {
                    Tiles[tile] = fortification.Id;
                }
            }

            foreach (WorldFortification fortification in state.Fortifications.Values)
            {
                Tiles[fortification.Entrance] = fortification.Id;
            }
        }

        public Dictionary<WorldPosition, WorldFortificationId> Tiles { get; }

        public bool Matches(WorldState state)
        {
            if (state.Fortifications.Count != fortifications.Length)
            {
                return false;
            }

            int index = 0;

            foreach (WorldFortification fortification in state.Fortifications.Values)
            {
                (WorldFortificationId id, WorldFootprint footprint) = fortifications[index++];

                if (fortification.Id != id || fortification.Footprint != footprint)
                {
                    return false;
                }
            }

            return true;
        }
    }

    private Dictionary<WorldPosition, WorldResourceNode> BuildResourceNodes()
    {
        Dictionary<WorldPosition, WorldResourceNode> result = [with(state.ResourceNodes.Count)];

        foreach (WorldResourceNode resourceNode in state.ResourceNodes.Values)
        {
            result.Add(resourceNode.Position, resourceNode);
        }

        return result;
    }

    private Dictionary<WorldPosition, WorldRod> BuildRods()
    {
        Dictionary<WorldPosition, WorldRod> result = [with(state.Rods.Count)];

        foreach (WorldRod rod in state.Rods.Values)
        {
            result.Add(rod.Position, rod);
        }

        return result;
    }

    private Dictionary<WorldPosition, WorldSite> BuildSites()
    {
        Dictionary<WorldPosition, WorldSite> result = [];

        foreach (WorldSite site in state.Sites.Values)
        {
            foreach (WorldPosition tile in site.Footprint.EnumerateTiles())
            {
                result[tile] = site;
            }
        }

        foreach (WorldSite site in state.Sites.Values)
        {
            result[site.Entrance] = site;
        }

        return result;
    }

    private Dictionary<WorldPosition, WorldLandmark> BuildLandmarks()
    {
        Dictionary<WorldPosition, WorldLandmark> result = [];

        foreach (WorldLandmark landmark in state.Landmarks.Values)
        {
            foreach (WorldPosition tile in landmark.Footprint.EnumerateTiles())
            {
                result[tile] = landmark;
            }
        }

        return result;
    }

    private ImmutableBitmap BuildStructureCells()
    {
        ImmutableBitmap.Builder structures = ImmutableBitmap.Create(state.Map.Width, state.Map.Height).ToBuilder();

        foreach (WorldResourceNode resourceNode in state.ResourceNodes.Values)
        {
            structures.Set(resourceNode.Position.X, resourceNode.Position.Y);
        }

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            SetFootprint(structures, fortification.Footprint);
        }

        foreach (WorldSite site in state.Sites.Values)
        {
            SetFootprint(structures, site.Footprint);
        }

        foreach (WorldLandmark landmark in state.Landmarks.Values)
        {
            SetFootprint(structures, landmark.Footprint);
        }

        return structures.ToImmutable();
    }

    private static void SetFootprint(ImmutableBitmap.Builder cells, WorldFootprint footprint)
    {
        foreach (WorldPosition tile in footprint.EnumerateTiles())
        {
            cells.Set(tile.X, tile.Y);
        }
    }

    private ImmutableBitmap GetZeroCostEntrances()
    {
        StaticCells cells = GetStaticCells();

        lock (cells)
        {
            cells.ZeroCostEntrances ??= BuildZeroCostEntrances();

            return cells.ZeroCostEntrances;
        }
    }

    private ImmutableBitmap BuildZeroCostEntrances()
    {
        ImmutableBitmap.Builder entrances = ImmutableBitmap.Create(state.Map.Width, state.Map.Height).ToBuilder();

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            entrances.Set(fortification.Entrance.X, fortification.Entrance.Y);
        }

        foreach (WorldSite site in state.Sites.Values)
        {
            entrances.Set(site.Entrance.X, site.Entrance.Y);
        }

        return entrances.ToImmutable();
    }

    private ImmutableBitmap BuildTerminalCells()
    {
        ImmutableBitmap.Builder terminals = ImmutableBitmap.Create(state.Map.Width, state.Map.Height).ToBuilder();

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            terminals.Set(fortification.Entrance.X, fortification.Entrance.Y);
        }

        foreach (WorldSite site in state.Sites.Values)
        {
            terminals.Set(site.Entrance.X, site.Entrance.Y);
        }

        foreach (WorldStack stack in state.Stacks.Values)
        {
            terminals.Set(stack.Position.X, stack.Position.Y);
        }

        foreach (WorldBag bag in state.Bags.Values)
        {
            terminals.Set(bag.Position.X, bag.Position.Y);
        }

        foreach (WorldRod rod in state.Rods.Values)
        {
            terminals.Set(rod.Position.X, rod.Position.Y);
        }

        return terminals.ToImmutable();
    }

    private Dictionary<WorldPosition, WorldBag> BuildBags()
    {
        Dictionary<WorldPosition, WorldBag> result = [with(state.Bags.Count)];

        foreach (WorldBag bag in state.Bags.Values)
        {
            result.Add(bag.Position, bag);
        }

        return result;
    }

    private Dictionary<WorldPosition, ImmutableArray<WorldTomb>> BuildTombs()
    {
        Dictionary<WorldPosition, ImmutableArray<WorldTomb>.Builder> builders = [];

        foreach (WorldTomb tomb in state.Tombs.Values)
        {
            if (!builders.TryGetValue(tomb.Position, out ImmutableArray<WorldTomb>.Builder? builder))
            {
                builder = ImmutableArray.CreateBuilder<WorldTomb>();
                builders.Add(tomb.Position, builder);
            }

            builder.Add(tomb);
        }

        Dictionary<WorldPosition, ImmutableArray<WorldTomb>> result = [with(builders.Count)];

        foreach ((WorldPosition position, ImmutableArray<WorldTomb>.Builder builder) in builders)
        {
            result.Add(position, builder.ToImmutable());
        }

        return result;
    }

    private Dictionary<WorldPlayerId, WorldCapital> BuildCapitals()
    {
        Dictionary<WorldPlayerId, WorldCapital> result = [];

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            if (fortification is WorldCapital { CapturedById: null } capital)
            {
                result.TryAdd(capital.OwnerId, capital);
            }
        }

        return result;
    }

    private HashSet<WorldPlayerId> BuildDefeatedPlayers()
    {
        HashSet<WorldPlayerId> result = [];

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            if (fortification is WorldCapital { CapturedById: not null } capital)
            {
                result.Add(capital.OwnerId);
            }
        }

        result.ExceptWith(capitals.Value.Keys);

        return result;
    }

    internal WorldPath? GetPath(
        WorldPosition start,
        WorldPosition end,
        ImmutableBitmap? fogOfWar,
        WorldMovementCalculator.MovementProfile profile,
        WorldMovementLimit limit,
        ImmutableBitmap? interceptingCells,
        GlobalVariables globals)
    {
        // A bounded map from an earlier GetPathMap call answers targets within its bound without a full search.
        // Gallean Upgrade (walk speed): otherwise the search stops once the target is settled (same path as a full
        // search, see GetPathMapToTargets). A full search covered the whole explored map: on a 1024 map late in a game
        // that was ~150 ms and 16 MB of arrays for every step of a walk (the move command and the selected path both
        // ask for the path on every step).
        WorldPathMap? pathMap = GetPathMapToTargets(start, fogOfWar, profile, interceptingCells, globals, [end]);

        if (pathMap is null)
        {
            return null;
        }

        return pathMap.TryGetPath(end, limit, out WorldPath? path) ? path : null;
    }

    // maxCost limits the search to cells that cost at most maxCost to reach (see PathMapCalculator.Calculate); the
    // returned map may still cover more when an unbounded or wider map is already cached.
    internal WorldPathMap? GetPathMap(
        WorldPosition start,
        ImmutableBitmap? fogOfWar,
        WorldMovementCalculator.MovementProfile profile,
        ImmutableBitmap? interceptingCells,
        GlobalVariables globals,
        int maxCost = int.MaxValue)
    {
        PathMapKey key = new(start, fogOfWar, profile, interceptingCells);

        if (!pathMaps.TryGetValue(key, out WorldPathMap? pathMap) || (pathMap is not null && pathMap.MaxCost < maxCost))
        {
            pathMap = PathMapCalculator.Calculate(
                state.Map,
                start,
                fogOfWar,
                GetBlockedCells(profile),
                terminalCells.Value,
                interceptingCells,
                CreateStepCost(profile, globals),
                maxCost);

            pathMaps[key] = pathMap;
        }

        return pathMap;
    }

    // Gallean Upgrade (AI speed): GetPathMap without the cache (neither read nor written), for the verify switch.
    internal WorldPathMap? CalculatePathMapUncached(
        WorldPosition start,
        ImmutableBitmap? fogOfWar,
        WorldMovementCalculator.MovementProfile profile,
        ImmutableBitmap? interceptingCells,
        GlobalVariables globals)
    {
        return PathMapCalculator.Calculate(
            state.Map,
            start,
            fogOfWar,
            GetBlockedCells(profile),
            terminalCells.Value,
            interceptingCells,
            CreateStepCost(profile, globals));
    }

    // Gallean Upgrade (AI speed): like GetPathMap, but the search stops once every target is settled, which gives the
    // same paths to them as a full search. A cached map that already settles all targets is reused; the new map only
    // replaces a cached one that covers less. interceptingCells is part of the cache key, as in GetPathMap.
    internal WorldPathMap? GetPathMapToTargets(
        WorldPosition start,
        ImmutableBitmap? fogOfWar,
        WorldMovementCalculator.MovementProfile profile,
        ImmutableBitmap? interceptingCells,
        GlobalVariables globals,
        IReadOnlyCollection<WorldPosition> targets)
    {
        PathMapKey key = new(start, fogOfWar, profile, interceptingCells);

        if (pathMaps.TryGetValue(key, out WorldPathMap? cached) && (cached is null || targets.All(cached.IsSettled)))
        {
            return cached;
        }

        HashSet<int> stopTargets = [];
        foreach (WorldPosition target in targets)
        {
            stopTargets.Add(target.Y * state.Map.Width + target.X);
        }

        WorldPathMap? pathMap = PathMapCalculator.Calculate(
            state.Map,
            start,
            fogOfWar,
            GetBlockedCells(profile),
            terminalCells.Value,
            interceptingCells,
            CreateStepCost(profile, globals),
            int.MaxValue,
            stopTargets);

        if (cached is null || pathMap is null || pathMap.MaxCost > cached.MaxCost)
        {
            pathMaps[key] = pathMap;
        }

        return pathMap;
    }

    // Gallean Upgrade (AI speed): a map that is complete up to the cost of the cheapest target: the search stops once the
    // first target is settled, after the cells of the same cost. Every target as cheap as the cheapest one is in it with
    // the path a full search finds, so "the cheapest target" (ties in any order) is answered as on a full map. Without
    // targets the map holds only the cells that cost nothing to reach (null when the start is blocked, as always).
    internal WorldPathMap? GetPathMapToNearestTarget(
        WorldPosition start,
        ImmutableBitmap? fogOfWar,
        WorldMovementCalculator.MovementProfile profile,
        ImmutableBitmap? interceptingCells,
        GlobalVariables globals,
        IReadOnlyCollection<WorldPosition> targets)
    {
        PathMapKey key = new(start, fogOfWar, profile, interceptingCells);

        if (pathMaps.TryGetValue(key, out WorldPathMap? cached) && (cached is null || targets.Any(cached.IsSettled)))
        {
            return cached;
        }

        if (targets.Count == 0)
        {
            return GetPathMap(start, fogOfWar, profile, interceptingCells, globals, maxCost: 0);
        }

        HashSet<int> stopTargets = [];
        foreach (WorldPosition target in targets)
        {
            stopTargets.Add(target.Y * state.Map.Width + target.X);
        }

        WorldPathMap? pathMap = PathMapCalculator.Calculate(
            state.Map,
            start,
            fogOfWar,
            GetBlockedCells(profile),
            terminalCells.Value,
            interceptingCells,
            CreateStepCost(profile, globals),
            int.MaxValue,
            stopTargets,
            stopAtFirstTarget: true);

        if (cached is null || pathMap is null || pathMap.MaxCost > cached.MaxCost)
        {
            pathMaps[key] = pathMap;
        }

        return pathMap;
    }

    internal ImmutableBitmap GetInterceptingCells(
        WorldStack stack,
        WorldMovementCalculator.MovementProfile profile,
        IGameDefinitionProvider definitions)
    {
        InterceptingCellsKey key = new(stack.Id, profile);

        if (!interceptingCells.TryGetValue(key, out ImmutableBitmap? cells))
        {
            cells = BuildInterceptingCells(stack, profile, definitions);
            interceptingCells.Add(key, cells);
        }

        return cells;
    }

    private bool IsNextToCity(WorldPosition position)
    {
        foreach (WorldPosition tile in ScenarioLocationCalculator.EnumerateTiles(position, 1, state.Map))
        {
            if (GetFortificationAt(tile) is WorldCity or WorldCapital)
            {
                return true;
            }
        }

        return false;
    }

    private ImmutableBitmap GetBlockedCells(WorldMovementCalculator.MovementProfile profile)
    {
        if (!blockedCells.TryGetValue(profile, out ImmutableBitmap? cells))
        {
            cells = BuildBlockedCells(profile);
            blockedCells.Add(profile, cells);
        }

        return cells;
    }

    private ImmutableBitmap BuildInterceptingCells(
        WorldStack stack,
        WorldMovementCalculator.MovementProfile profile,
        IGameDefinitionProvider definitions)
    {
        ImmutableBitmap.Builder cells = ImmutableBitmap.Create(state.Map.Width, state.Map.Height).ToBuilder();

        foreach (WorldStack other in state.Stacks.Values)
        {
            if (PathTraversalCalculator.IsIntercepting(state, this, stack, profile, other, definitions))
            {
                cells.Set(other.Position.X, other.Position.Y);
            }
        }

        return cells.ToImmutable();
    }

    private ImmutableBitmap BuildObstacleCells()
    {
        ImmutableBitmap.Builder cells = ImmutableBitmap.Create(state.Map.Width, state.Map.Height).ToBuilder();

        foreach (WorldResourceNode resourceNode in state.ResourceNodes.Values)
        {
            cells.Set(resourceNode.Position.X, resourceNode.Position.Y);
        }

        foreach (WorldRod rod in state.Rods.Values)
        {
            cells.Set(rod.Position.X, rod.Position.Y);
        }

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            if (FortificationCalculator.CanEnter(fortification) || FortificationCalculator.IsDefended(fortification))
            {
                BlockFootprint(cells, fortification.Footprint, fortification.Entrance);
            }
            else
            {
                SetFootprint(cells, fortification.Footprint);
            }
        }

        foreach (WorldSite site in state.Sites.Values)
        {
            BlockFootprint(cells, site.Footprint, site.Entrance);
        }

        foreach (WorldLandmark landmark in state.Landmarks.Values)
        {
            foreach (WorldPosition tile in landmark.Footprint.EnumerateTiles())
            {
                cells.Set(tile.X, tile.Y);
            }
        }

        cells.UnionWith(MapCells.For(state.Map).Mountains);

        if (WorldAiSpeedupVerification.Enabled)
        {
            for (int y = 0; y < state.Map.Height; y++)
            {
                for (int x = 0; x < state.Map.Width; x++)
                {
                    if (state.Map.GetCellAt(new WorldPosition(x, y)).Feature == WorldMapFeature.Mountain)
                    {
                        WorldAiSpeedupVerification.Check(cells.Get(x, y), $"mountain at {x},{y}");
                    }
                }
            }
        }

        return cells.ToImmutable();
    }

    private ImmutableBitmap GetObstacleCells()
    {
        StaticCells cells = GetStaticCells();

        lock (cells)
        {
            cells.Obstacles ??= BuildObstacleCells();

            return cells.Obstacles;
        }
    }

    // Obstacles plus impassable cells (kept across states), then per state: a passable cell with an army on it is open
    // even when it is an obstacle (an army in a captured capital), and so is a rod for a rod planter (upstream 0.20). An
    // impassable cell stays closed even with an army on it (a water-only army can't attack onto the coast).
    private ImmutableBitmap BuildBlockedCells(WorldMovementCalculator.MovementProfile profile)
    {
        ImmutableBitmap obstacles = obstacleCells.Value;
        ImmutableBitmap blocked = GetStaticCells().GetObstaclesAndImpassable(profile, () => BuildObstaclesAndImpassable(obstacles, profile));
        ImmutableBitmap.Builder cells = blocked.ToBuilder();

        foreach (WorldStack stack in state.Stacks.Values)
        {
            WorldPosition position = stack.Position;

            if (WorldMovementCalculator.IsPassable(state.Map, position, profile))
            {
                cells.Clear(position.X, position.Y);
            }
        }

        if (profile.IsRodPlanter)
        {
            foreach (WorldRod rod in state.Rods.Values)
            {
                WorldPosition position = rod.Position;

                if (WorldMovementCalculator.IsPassable(state.Map, position, profile))
                {
                    cells.Clear(position.X, position.Y);
                }
            }
        }

        return cells.ToImmutable();
    }

    private ImmutableBitmap BuildObstaclesAndImpassable(ImmutableBitmap obstacles, WorldMovementCalculator.MovementProfile profile)
    {
        ImmutableBitmap.Builder cells = obstacles.ToBuilder();

        cells.UnionWith(MapCells.For(state.Map).GetImpassable(profile));

        ImmutableBitmap result = cells.ToImmutable();

        if (WorldAiSpeedupVerification.Enabled)
        {
            ImmutableBitmap.Builder scanned = obstacles.ToBuilder();

            for (int y = 0; y < state.Map.Height; y++)
            {
                for (int x = 0; x < state.Map.Width; x++)
                {
                    if (!WorldMovementCalculator.IsPassable(state.Map, new WorldPosition(x, y), profile))
                    {
                        scanned.Set(x, y);
                    }
                }
            }

            WorldAiSpeedupVerification.Check(scanned.ToImmutable().Equals(result), "obstacles and impassable cells");
        }

        return result;
    }

    // Gallean Upgrade (AI speed): the bitmaps that only read the map's movement layout (mountains, impassable cells per
    // movement profile). StaticCells is rebuilt whenever a fortification's layout changes (a garrison empties or fills a
    // city on almost every AI turn on big maps), and every turn start makes a new map (land spread changes terrain
    // owners), so these were rebuilt by scanning all cells of a 1024 map per profile several times per turn (~10 % of
    // AI time on War of the Ring). They only read each cell's "is water" and feature (WorldMovementCalculator
    // .GetMovementCost, IsDeepWater), so maps with the same such layout share them: the layout of a new map is compared
    // byte for byte with the earlier maps' (a hash only picks the candidates), which gives the same bits as the scans.
    private sealed class MapCells
    {
        private static readonly ConditionalWeakTable<WorldMap, MapCells> Cache = [];
        private static readonly Dictionary<(int Width, int Height, int Hash), List<WeakReference<MapCells>>> ByLayout = [];

        private readonly WorldMap map;
        private readonly byte[] layout;
        private readonly Lazy<ImmutableBitmap> mountains;
        private readonly Dictionary<WorldMovementCalculator.MovementProfile, ImmutableBitmap> impassable = [];
        // Keyed by the movement costs too: they come from the globals (a mod's Globals.json), and maps of every game in the
        // process share these tables.
        private readonly Dictionary<(WorldMovementCalculator.MovementProfile, WorldMovementCosts), byte[]> costs = [];
        private readonly Dictionary<(WorldMovementCalculator.MovementProfile, WorldMovementCosts), int> maxStepCosts = [];

        public const byte Impassable = byte.MaxValue;

        private MapCells(WorldMap map, byte[] layout)
        {
            this.map = map;
            this.layout = layout;
            mountains = new Lazy<ImmutableBitmap>(() => BuildMountains(map));
        }

        public ImmutableBitmap Mountains => mountains.Value;

        public static MapCells For(WorldMap map)
        {
            lock (ByLayout)
            {
                if (Cache.TryGetValue(map, out MapCells? cells))
                {
                    return cells;
                }

                byte[] layout = GetLayout(map);
                (int, int, int) key = (map.Width, map.Height, GetHash(layout));

                if (!ByLayout.TryGetValue(key, out List<WeakReference<MapCells>>? candidates))
                {
                    candidates = [];
                    ByLayout.Add(key, candidates);
                }

                candidates.RemoveAll(reference => !reference.TryGetTarget(out _));

                foreach (WeakReference<MapCells> reference in candidates)
                {
                    if (reference.TryGetTarget(out MapCells? candidate) && candidate.layout.AsSpan().SequenceEqual(layout))
                    {
                        Cache.AddOrUpdate(map, candidate);

                        return candidate;
                    }
                }

                cells = new MapCells(map, layout);
                candidates.Add(new WeakReference<MapCells>(cells));
                Cache.AddOrUpdate(map, cells);

                return cells;
            }
        }

        public ImmutableBitmap GetImpassable(WorldMovementCalculator.MovementProfile profile)
        {
            lock (impassable)
            {
                if (!impassable.TryGetValue(profile, out ImmutableBitmap? cells))
                {
                    cells = BuildImpassable(map, profile);
                    impassable.Add(profile, cells);
                }

                return cells;
            }
        }

        // WorldMovementCalculator.GetMovementCost of every cell (all costs are below 255), Impassable for int.MaxValue.
        public byte[] GetCosts(WorldMovementCalculator.MovementProfile profile, WorldMovementCosts movementCosts)
        {
            lock (costs)
            {
                if (!costs.TryGetValue((profile, movementCosts), out byte[]? cells))
                {
                    cells = new byte[map.Width * map.Height];

                    for (int y = 0; y < map.Height; y++)
                    {
                        for (int x = 0; x < map.Width; x++)
                        {
                            int cost = WorldMovementCalculator.GetMovementCost(map, new WorldPosition(x, y), profile, movementCosts);

                            cells[y * map.Width + x] = cost == int.MaxValue
                                ? Impassable
                                : cost < Impassable ? (byte)cost : throw new InvalidOperationException($"Movement cost {cost} does not fit the cost table.");
                        }
                    }

                    costs.Add((profile, movementCosts), cells);
                }

                return cells;
            }
        }

        // Gallean Upgrade (AI speed): the largest finite cost in GetCosts(profile), 0 when every cell is impassable.
        public int GetMaxStepCost(WorldMovementCalculator.MovementProfile profile, WorldMovementCosts movementCosts)
        {
            if (movementCosts.MaxFiniteCost >= Impassable)
            {
                // No byte table for such costs (see CreateStepCost): every finite cost is a possible step.
                return movementCosts.MaxFiniteCost;
            }

            byte[] cells = GetCosts(profile, movementCosts);

            lock (maxStepCosts)
            {
                if (!maxStepCosts.TryGetValue((profile, movementCosts), out int result))
                {
                    result = 0;

                    foreach (byte cost in cells)
                    {
                        if (cost != Impassable && cost > result)
                        {
                            result = cost;
                        }
                    }

                    maxStepCosts.Add((profile, movementCosts), result);
                }

                return result;
            }
        }

        // Per cell: bit 0 = water terrain, bits 1-2 = feature. Everything GetMovementCost reads from the map.
        private static byte[] GetLayout(WorldMap map)
        {
            byte[] layout = new byte[map.Cells.Length];
            ReadOnlySpan<WorldMapCell> cells = map.Cells.AsSpan();

            for (int i = 0; i < cells.Length; i++)
            {
                WorldMapCell cell = cells[i];
                layout[i] = (byte)((cell.Terrain == WorldMapTerrain.Water ? 1 : 0) | ((int)cell.Feature << 1));
            }

            return layout;
        }

        private static int GetHash(byte[] layout)
        {
            HashCode hash = new();
            hash.AddBytes(layout);

            return hash.ToHashCode();
        }

        private static ImmutableBitmap BuildMountains(WorldMap map)
        {
            ImmutableBitmap.Builder cells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();

            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    WorldMapCell cell = map.GetCellAt(new WorldPosition(x, y));

                    if (cell.Feature == WorldMapFeature.Mountain)
                    {
                        cells.Set(x, y);
                    }
                }
            }

            return cells.ToImmutable();
        }

        private static ImmutableBitmap BuildImpassable(WorldMap map, WorldMovementCalculator.MovementProfile profile)
        {
            ImmutableBitmap.Builder cells = ImmutableBitmap.Create(map.Width, map.Height).ToBuilder();

            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    WorldPosition position = new(x, y);

                    if (!WorldMovementCalculator.IsPassable(map, position, profile))
                    {
                        cells.Set(x, y);
                    }
                }
            }

            return cells.ToImmutable();
        }
    }

    private static void BlockFootprint(ImmutableBitmap.Builder cells, WorldFootprint footprint, WorldPosition entrance)
    {
        foreach (WorldPosition tile in footprint.EnumerateTiles())
        {
            if (tile != entrance)
            {
                cells.Set(tile.X, tile.Y);
            }
        }
    }
}
