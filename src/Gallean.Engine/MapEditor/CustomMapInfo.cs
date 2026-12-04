namespace Gallean.Engine;

// Gallean Upgrade (map editor): a saved editor map as the map list shows it (CustomMapStore.List).
// PlayerCount: the playable races (the neutrals not counted).
public sealed record CustomMapInfo(string Id, string Name, int MapSize, int PlayerCount);
