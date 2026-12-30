using UnityEngine;

namespace WhosWatching
{
    // Presentation only. All deadlines use the same server clock as gameplay.
    public static class MatchHud
    {
        public static int Seconds(double deadline, double now) =>
            Mathf.Max(0, Mathf.CeilToInt((float)(deadline - now)));

        public static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        public static string Zone(int index, double deadline, double now) =>
            index < 0 ? "WAITING FOR ZONE" : $"ZONE {index + 1}   /   {Seconds(deadline, now)}s";

        public static string Lifetime(ArenaCrate crate, double now) =>
            crate.Available && crate.ExpiresAt > 0 ? $"{Seconds(crate.ExpiresAt, now)}s" : "";

        public static string Deliveries(int count) => count == 1 ? "1 crate delivered" : $"{count} crates delivered";

        public static string Snatch(double wait, bool success, float progress, bool eligible)
        {
            if (wait > 0)
                return (success ? "STOLEN" : "INTERRUPTED") + $"   /   R in {Mathf.CeilToInt((float)wait*10)/10f:F1}s";
            if (progress > 0) return $"SNATCHING   {Mathf.RoundToInt(progress * 100)}%";
            return eligible ? "HOLD [R] TO SNATCH" : "";
        }
    }
}
