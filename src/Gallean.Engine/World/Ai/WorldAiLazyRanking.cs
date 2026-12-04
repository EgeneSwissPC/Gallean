namespace Gallean.Engine;

// Gallean Upgrade (AI speed): ranks scored candidates whose final check is costly (an auto-resolved battle per move
// target since upstream 996c763c) without running that check on every candidate. The result is exactly
//     candidates.Where(passes).OrderByDescending(first).ThenByDescending(score)   (stable, LINQ)
// because a candidate that passes keeps its score and one that fails is dropped: filtering a stably sorted list gives
// the same sequence as sorting the filtered list. `passes` runs only as the caller consumes the sequence, in rank order,
// so a caller that stops at the first usable target checks one or a few candidates instead of all of them.
internal static class WorldAiLazyRanking
{
    public static IEnumerable<TItem> Rank<TItem>(
        IReadOnlyList<TItem> candidates,
        Func<TItem, int> score,
        Func<TItem, bool>? first,
        Func<TItem, bool> passes)
    {
        IEnumerable<TItem> ordered = first is null
            ? candidates.OrderByDescending(score)
            : candidates.OrderByDescending(first).ThenByDescending(score);

        foreach (TItem candidate in ordered)
        {
            if (passes(candidate))
            {
                yield return candidate;
            }
        }
    }
}
