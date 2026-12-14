using Avalonia;
using Avalonia.Media;
using Gallean.Common;
using SkiaSharp;

namespace Gallean.Client;

internal sealed record WorldRenderContent(
    IReadOnlyList<WorldRenderContent.GroundLayer> GroundLayers,
    WorldRenderContent.WaterLayer? Water,
    SpriteAtlas CoastAtlas,
    SpriteAtlas BorderAtlas,
    SpriteAtlas RoadAtlas,
    WorldRenderContent.TerrainExpansionLayer? TerrainExpansion,
    SpriteAtlas ObjectAtlas,
    IReadOnlyList<int> ObjectSpriteDepths,
    IReadOnlyList<WorldRenderContent.DirectSprite> DirectSprites,
    IReadOnlyList<WorldRenderContent.MountainCloudSprite> MountainClouds,
    IReadOnlyList<WorldRenderContent.StackSprite> Stacks,
    WorldRenderContent.FogLayer? Fog,
    IReadOnlyList<WorldRenderContent.MapGridLayer> MapGrid,
    WorldRenderContent.ReachLayer? Reach,
    IReadOnlyList<WorldRenderContent.HighlightLayer> Highlights,
    SKPath MapClip,
    SKImage MinimapImage,
    IReadOnlyList<WorldRenderContent.HitTarget> HitTargets,
    WorldReachShaderProgram ReachShaderProgram,
    WorldHighlightShaderProgram HighlightShaderProgram,
    WorldMountainCloudShaderProgram MountainCloudShaderProgram,
    WorldBattleTransitionShaderProgram BattleTransitionShaderProgram)
{
    // The object atlas and the object direct sprites hold every map object, fogged or not (so revealing tiles keeps
    // them): the renderer and the minimap skip the sprites whose footprint this hides. ObjectSpriteFootprints holds the
    // footprint of each ObjectAtlas sprite, like ObjectSpriteDepths its depth.
    public WorldObjectFog ObjectFog { get; init; } = WorldObjectFog.AllVisible;

    public IReadOnlyList<WorldFootprint> ObjectSpriteFootprints { get; init; } = [];

    public sealed record GroundLayer(TileMeshChunks Mesh, SKShader TerrainShader);

    public sealed record TerrainExpansionLayer(
        IReadOnlyList<GroundLayer> GroundLayers,
        SpriteAtlas CoastAtlas,
        SpriteAtlas BorderAtlas,
        SKPath Clip,
        SKVertices Mask,
        Rect Bounds,
        TimeSpan Fade,
        TimeSpan Duration);

    public sealed record WaterLayer(TileMeshChunks Mesh, WaterShaderProgram ShaderProgram, IReadOnlyList<SKShader> Albedo);

    // The fog's alpha mask in square chunks; MapEdgeMesh is the part of the band outside the map a chunk on the edge covers.
    public sealed record FogLayer(IReadOnlyList<FogChunk> Chunks);

    public sealed record FogChunk(SKVertices Mesh, SKVertices? MapEdgeMesh, SKShader Shader);

    public sealed record MapGridLayer(TileMeshChunks Mesh, SKShader Shader);

    public sealed record ReachLayer(SKVertices? InteriorMesh, SKVertices EdgeMesh, SKShader Tiles);

    public sealed record HighlightLayer(IReadOnlyList<DirectSprite> Sprites, Color Color, Rect Bounds);

    public sealed record HitTarget(WorldPosition Position, Rect Bounds, ImmutableBitmap Mask);

    public sealed record StackSprite(WorldRenderState.Stack Stack, Rect Bounds);

    public sealed record MountainCloudSprite(int Depth, Rect Bounds, SKShader Mask, float Phase, float Strength)
    {
        // The footprint of the mountain, for the fog test at draw time.
        public WorldFootprint? FogFootprint { get; init; }
    }

    public closed record DirectSprite(Point Anchor, int Depth, Rect Bounds, double Opacity)
    {
        // The footprint of the map object the sprite belongs to, for the fog test at draw time; null draws it always
        // (stacks and city shields are filtered by the composer).
        public WorldFootprint? FogFootprint { get; init; }

        public bool IsShown(WorldObjectFog fog)
        {
            return FogFootprint is not { } footprint || fog.IsVisible(footprint);
        }

        public sealed record Animation(AssetAnimationKey Key, Point Anchor, int Depth, Rect Bounds, double Opacity)
            : DirectSprite(Anchor, Depth, Bounds, Opacity);

        public sealed record Sprite(AssetSpriteKey Key, Point Anchor, int Depth, Rect Bounds, double Opacity)
            : DirectSprite(Anchor, Depth, Bounds, Opacity);

        // Gallean Upgrade (docs/mine-level-art.md): a mana source being upgraded, drawn with its growth effect
        // (rune ring, ghost of the next level, pulse, sparkles) by ResourceGrowthRenderer. Anchor = the tile centre.
        public sealed record ResourceGrowth(AssetAnimationKey Key, ResourceNodeArt.Growth Growth, int Seed, Point Anchor, int Depth, Rect Bounds)
            : DirectSprite(Anchor, Depth, Bounds, Opacity: 1.0);
    }
}
