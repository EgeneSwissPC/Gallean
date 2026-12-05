using Avalonia.Media;
using Gallean.Common;
using Gallean.Engine;
using SkiaSharp;

namespace Gallean.Client;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): the land ownership layer. One entry per tile: the index + 1 of
// the player owning the land (the engine's rule, WorldPlan.GetLandOwner: a playable race owns the tiles of its native
// terrain), 0 for nobody and for tiles the player hasn't explored, so the layer shows nothing the fog hides.
internal sealed record WorldMapOwnership(int Width, int Height, byte[] Owners, IReadOnlyList<WorldPlayerId> Players)
{
    // Alpha of the tint over the map image.
    public const byte TintAlpha = 150;

    public WorldPlayerId? GetOwner(int x, int y)
    {
        byte owner = Owners[y * Width + x];

        return owner == 0 ? null : Players[owner - 1];
    }

    // explored = null means no fog (every tile counts as explored).
    public static WorldMapOwnership Build(WorldState state, ImmutableBitmap? explored)
    {
        WorldMap map = state.Map;
        WorldPlan plan = WorldPlan.For(state);
        Dictionary<WorldMapTerrain, byte> ownerByTerrain = [];
        List<WorldPlayerId> players = [];
        byte[] owners = new byte[map.Width * map.Height];
        ReadOnlySpan<ulong> words = explored is null ? default : explored.GetWords();

        for (int index = 0; index < owners.Length; index++)
        {
            if (explored is not null && (words[index >> 6] & (1UL << index)) == 0)
            {
                continue;
            }

            WorldMapTerrain terrain = map.Cells[index].Terrain;

            // The engine's rule depends only on the terrain: ask it once per terrain.
            if (!ownerByTerrain.TryGetValue(terrain, out byte owner))
            {
                owner = 0;

                if (plan.GetLandOwner(new WorldPosition(index % map.Width, index / map.Width)) is { } ownerId)
                {
                    int known = players.IndexOf(ownerId);

                    if (known < 0)
                    {
                        players.Add(ownerId);
                        known = players.Count - 1;
                    }

                    owner = (byte)(known + 1);
                }

                ownerByTerrain[terrain] = owner;
            }

            owners[index] = owner;
        }

        return new WorldMapOwnership(map.Width, map.Height, owners, players);
    }

    // One pixel per tile in the owner's colour; drawn through the map's diamond transform.
    public SKImage ToImage(WorldState state)
    {
        SKColor[] palette = new SKColor[Players.Count + 1];
        palette[0] = SKColors.Transparent;

        for (int index = 0; index < Players.Count; index++)
        {
            Color color = GetRaceColor(state.Players[Players[index]].Race);
            palette[index + 1] = new SKColor(color.R, color.G, color.B, TintAlpha);
        }

        SKImageInfo info = new(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        byte[] pixels = new byte[Owners.Length * 4];

        for (int index = 0; index < Owners.Length; index++)
        {
            SKColor color = palette[Owners[index]];
            int offset = index * 4;
            pixels[offset] = color.Red;
            pixels[offset + 1] = color.Green;
            pixels[offset + 2] = color.Blue;
            pixels[offset + 3] = color.Alpha;
        }

        return SKImage.FromPixelCopy(info, pixels, Width * 4);
    }

    internal static Color GetRaceColor(WorldRace race)
    {
        return race switch
        {
            WorldRace.Human => Theme.World.Race.HumanColor,
            WorldRace.Undead => Theme.World.Race.UndeadColor,
            WorldRace.Heretic => Theme.World.Race.HereticColor,
            WorldRace.Dwarf => Theme.World.Race.DwarfColor,
            WorldRace.Elf => Theme.World.Race.ElfColor,
            _ => Theme.World.Race.NeutralColor
        };
    }
}
