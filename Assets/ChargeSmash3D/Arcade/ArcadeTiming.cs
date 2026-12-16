using System;

namespace ChargeAndSmash.ThreeD.Arcade
{
    /// <summary>
    /// Timing of the one-button hammer cycle (Space only) and of the belt pace.
    /// Hold Space = charge. Release = the capacitor empties into the hammer (hammer rises), a short hold at the top,
    /// then the hammer falls by itself. Pure C# so the AI director can use the same numbers as the game.
    /// </summary>
    public static class ArcadeTiming
    {
        /// <summary>Hammer rise time for the lowest / highest charge (seconds).</summary>
        public const float RiseMin = .30f, RiseMax = .70f;
        /// <summary>Short pause at the top before the hammer falls.</summary>
        public const float HoldSeconds = .12f;
        /// <summary>The fall is always the same length, so the impact is easy to predict.</summary>
        public const float DropSeconds = .15f;

        public static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }

        public static float RiseSeconds(float energy) { return RiseMin + (RiseMax - RiseMin) * Clamp01(energy); }

        /// <summary>Seconds from releasing Space to the hammer hitting the belt.</summary>
        public static float CycleSeconds(float energy) { return RiseSeconds(energy) + HoldSeconds + DropSeconds; }

        // ---- belt pace: slow at first so the player can read the capacitor, then it speeds up ----
        public const float PaceStart = .62f, PaceMid = 1.0f, PaceEnd = 1.18f;
        public const float IntroSeconds = 10f, MidSeconds = 70f, EndSeconds = 120f;

        /// <summary>Belt speed multiplier at a given session time (seconds).</summary>
        public static float Pace(double sec)
        {
            if (sec <= IntroSeconds) return PaceStart;
            if (sec <= MidSeconds)
            {
                float t = (float)((sec - IntroSeconds) / (MidSeconds - IntroSeconds));
                t = t * t * (3f - 2f * t);
                return PaceStart + (PaceMid - PaceStart) * t;
            }
            float u = (float)Math.Min(1.0, (sec - MidSeconds) / (EndSeconds - MidSeconds));
            return PaceMid + (PaceEnd - PaceMid) * u;
        }
    }
}
