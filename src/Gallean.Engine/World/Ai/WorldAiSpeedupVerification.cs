namespace Gallean.Engine;

// Gallean Upgrade (AI speed): debug switch for the exact speed-ups of the avoid-battles planning (docs/ai-remaining-work.md).
// When set (tests, or env GALLEAN_AI_VERIFY_AVOID_SPEEDUP=1 for whole games), every shortcut is also computed the
// original way and a difference throws: the dilated intercepting bitmap (PathMapCalculator), the min-heap against
// PriorityQueue, the step-cost table and the shared impassable cells (WorldPlan.MapCells) against the cell scans, the
// per-state scenario target sets (WorldAiScenario) against a fresh build, and the threat estimate's bounded reach of a
// human army (WorldAiEstimator.EnumerateReach) against a full-map search.
internal static class WorldAiSpeedupVerification
{
    private static long checks;

    internal static bool Enabled { get; set; } =
        Environment.GetEnvironmentVariable("GALLEAN_AI_VERIFY_AVOID_SPEEDUP") == "1";

    internal static long Checks => Interlocked.Read(ref checks);

    internal static void Check(bool same, string what)
    {
        Interlocked.Increment(ref checks);

        if (!same)
        {
            throw new InvalidOperationException($"AI speed-up verification failed: {what}");
        }
    }
}
