using System.Collections.Immutable;
using System.Numerics;
using Gallean.Common;

namespace Gallean.Engine;

internal static class FogOfWarCalculator
{
    public static ImmutableArray<WorldPosition> Diff(ImmutableBitmap before, ImmutableBitmap after)
    {
        ImmutableArray<WorldPosition>.Builder revealed = ImmutableArray.CreateBuilder<WorldPosition>();

        if (ReferenceEquals(before, after))
        {
            return revealed.ToImmutable();
        }

        // Word by word: on a 1024x1024 map this runs on every army step, and almost every word is unchanged.
        ReadOnlySpan<ulong> beforeWords = before.GetWords();
        ReadOnlySpan<ulong> afterWords = after.GetWords();

        for (int wordIndex = 0; wordIndex < afterWords.Length; wordIndex++)
        {
            ulong added = afterWords[wordIndex] & ~beforeWords[wordIndex];

            while (added != 0)
            {
                int index = (wordIndex * 64) + BitOperations.TrailingZeroCount(added);
                revealed.Add(new WorldPosition(index % after.Width, index / after.Width));
                added &= added - 1;
            }
        }

        return revealed.ToImmutable();
    }

    public static ImmutableBitmap UpdatePlayer(WorldState state, WorldPlayerId playerId, IEngineContext context)
    {
        ImmutableBitmap fog = state.Players[playerId].FogOfWar;

        foreach (WorldStack stack in state.Stacks.Values)
        {
            if (stack.OwnerId == playerId)
            {
                fog = UpdateStack(fog, stack, context);
            }
        }

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            if (FortificationCalculator.GetOwner(fortification) == playerId)
            {
                fog = UpdateFortification(fog, fortification, context);
            }
        }

        return RevealOwnLand(fog, state, playerId);
    }

    /// <summary>
    /// Gallean Upgrade: on large maps a playable race always sees its own land. Runs wherever the whole vision of a
    /// player is rebuilt (game start, after a fog conceal) and at turn start, after the land has spread.
    /// </summary>
    public static ImmutableBitmap RevealOwnLand(ImmutableBitmap fog, WorldState state, WorldPlayerId playerId)
    {
        if (!OwnLandVisionCalculator.AppliesTo(state.Map))
        {
            return fog;
        }

        ImmutableBitmap.Builder builder = fog.ToBuilder();
        OwnLandVisionCalculator.Reveal(builder, state, playerId);

        return builder.ToImmutable();
    }

    public static ImmutableBitmap UpdateStack(ImmutableBitmap fog, WorldStack stack, IEngineContext context)
    {
        ImmutableBitmap.Builder builder = fog.ToBuilder();
        StackStats stats = context.UnitStats.GetWorldStackStats(stack);

        RevealAroundPosition(builder, stack.Position, stats.VisionRadius);

        return builder.ToImmutable();
    }

    public static ImmutableBitmap UpdateFortification(ImmutableBitmap fog, WorldFortification fortification, IEngineContext context)
    {
        ImmutableBitmap.Builder builder = fog.ToBuilder();
        int visionRadius = FortificationCalculator.GetVisionRadius(fortification, context);

        foreach (WorldPosition tile in fortification.Footprint.EnumerateTiles())
        {
            RevealAroundPosition(builder, tile, visionRadius);
        }

        return builder.ToImmutable();
    }

    private static void RevealAroundPosition(ImmutableBitmap.Builder builder, WorldPosition center, int radius)
    {
        int minY = Math.Max(0, center.Y - radius);
        int maxY = Math.Min(builder.Height - 1, center.Y + radius);
        int minX = Math.Max(0, center.X - radius);
        int maxX = Math.Min(builder.Width - 1, center.X + radius);

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                builder.Set(x, y);
            }
        }
    }
}
