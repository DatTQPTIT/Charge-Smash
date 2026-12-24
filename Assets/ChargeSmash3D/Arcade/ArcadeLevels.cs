using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL MODE - access to the level table and the saved progress.
    //  The 20 levels themselves (patterns, speed, star scores, objectives) are in ArcadeLevelData.cs.
    // ======================================================================================
    public static class ArcadeLevels
    {
        private const string StarsKey = "ChargeSmash_V2_Level{0}_Stars";
        private const string TimeKey = "ChargeSmash_V2_Level{0}_BestTime";
        private const string ScoreKey = "ChargeSmash_V2_Level{0}_BestScore";

        private static List<ArcadeLevelDef> all;

        public static IReadOnlyList<ArcadeLevelDef> All
        {
            get
            {
                if (all == null) Build();
                return all;
            }
        }

        public static int Count => All.Count;

        public static ArcadeLevelDef Get(int number)
        {
            IReadOnlyList<ArcadeLevelDef> list = All;
            return list[Mathf.Clamp(number - 1, 0, list.Count - 1)];
        }

        private static void Build() { all = ArcadeLevelTable.Build(); }

        // ---------------------------------------------------------------- progress (PlayerPrefs)
        public static int Stars(int number) => PlayerPrefs.GetInt(string.Format(StarsKey, number), 0);
        public static float BestTime(int number) => PlayerPrefs.GetFloat(string.Format(TimeKey, number), 0f);
        public static int BestScore(int number) => PlayerPrefs.GetInt(string.Format(ScoreKey, number), 0);
        public static bool Unlocked(int number) => number <= 1 || Stars(number - 1) > 0;

        /// <summary>The first level that has not been won yet (or the last one).</summary>
        public static int NextToPlay()
        {
            for (int i = 1; i <= Count; i++) if (Stars(i) == 0) return i;
            return Count;
        }

        public static void Save(int number, int stars, float seconds, int score)
        {
            if (stars > Stars(number)) PlayerPrefs.SetInt(string.Format(StarsKey, number), stars);
            float best = BestTime(number);
            if (stars > 0 && (best <= 0f || seconds < best)) PlayerPrefs.SetFloat(string.Format(TimeKey, number), seconds);
            if (score > BestScore(number)) PlayerPrefs.SetInt(string.Format(ScoreKey, number), score);
            PlayerPrefs.Save();
        }

        public static void ResetProgress()
        {
            for (int i = 1; i <= Count; i++)
            {
                PlayerPrefs.DeleteKey(string.Format(StarsKey, i));
                PlayerPrefs.DeleteKey(string.Format(TimeKey, i));
                PlayerPrefs.DeleteKey(string.Format(ScoreKey, i));
            }
            PlayerPrefs.Save();
        }

        public static string TimeText(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 60:00}:{s % 60:00}";
        }

        public static string ObjectName(ArcadeObjectType type, bool apples)
        {
            switch (type)
            {
                case ArcadeObjectType.Soft: return apples ? "QUẢ TÁO" : "HOA QUẢ";
                case ArcadeObjectType.Medium: return "LON";
                case ArcadeObjectType.Hard: return "ĐÁ QUÝ";
                default: return ArcadeSpecs.Get(type).name;
            }
        }

        /// <summary>"Đập 8 lon", "Né 4 Pin Nổ", "Đạt combo 15".</summary>
        public static string ObjectiveText(ArcadeObjective o, bool apples)
        {
            switch (o.kind)
            {
                case ArcadeObjectiveKind.Dodge: return $"Né {o.count} Pin Nổ";
                case ArcadeObjectiveKind.Combo: return $"Đạt combo {o.count}";
            }
            switch (o.type)
            {
                case ArcadeObjectType.Frenzy: return $"Đập {o.count} Pin Vàng";
                case ArcadeObjectType.Freeze: return $"Đập {o.count} Tụ Băng";
                default: return $"Đập {o.count} {ObjectName(o.type, apples).ToLowerInvariant()}";
            }
        }
    }
}
