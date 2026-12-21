using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL MODE - data
    //  Every level re-uses the Arcade mechanics (hold Space = charge, release = the hammer smashes by itself).
    //  * Main win condition: reach the score target. There is no countdown: the clock only measures play time,
    //    shown on the result screen. (timeLimitSeconds is there for harder levels later; 0 = no limit.)
    //  * Stars: 1 = score target, 2 = + every object goal, 3 = + finished within parSeconds.
    //  * Touching 100 % blows the capacitor at once (no grace time), see ArcadeGame.LevelInstantOverload.
    //  Tune the numbers here; nothing else has to change.
    // ======================================================================================
    public enum ArcadeTutorialKind { None, Basics, NewCan, NewGem, Combined, ObjectiveOnly }

    public sealed class ArcadeObjective
    {
        public ArcadeObjectType type;
        public int count;
        public ArcadeObjective(ArcadeObjectType type, int count) { this.type = type; this.count = count; }
    }

    public sealed class ArcadeLevelDef
    {
        public int number;
        public string title;
        public int scoreTarget;
        public float parSeconds;                // 3rd star: win within this play time
        public float timeLimitSeconds;          // 0 = no limit (every level for now)
        public ArcadeObjectType[] allowedTypes;
        public List<ArcadeObjective> objectives = new List<ArcadeObjective>();
        public bool[] marks = { true, true, true }; // which of the 30 / 50 / 70 % marks the capacitor shows
        public ArcadeTutorialKind tutorial;
        public float practiceSeconds;           // free practice before the objective is revealed (tutorial levels)
        public float practiceGapSeconds = 5f;   // one object every N seconds while practising
        public float paceStart = .5f, paceEnd = .8f, paceRampSeconds = 90f;
        public float intensityBias;
        public int forcedFruitVariant = -1;     // 0 = apples only (level 1)
    }

    public static class ArcadeLevels
    {
        private const string StarsKey = "ChargeSmash_Level{0}_Stars";
        private const string TimeKey = "ChargeSmash_Level{0}_BestTime";
        private const string ScoreKey = "ChargeSmash_Level{0}_BestScore";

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

        private static void Build()
        {
            const ArcadeObjectType Soft = ArcadeObjectType.Soft, Medium = ArcadeObjectType.Medium, Hard = ArcadeObjectType.Hard;
            all = new List<ArcadeLevelDef>();

            // Score targets are set so that reaching them always takes at least the object goal in the single-kind levels
            // (perfect combo all the way). In the mixed levels the goal is a real choice: the score can also come from other objects.
            all.Add(new ArcadeLevelDef
            {
                number = 1, title = "NẠP & XẢ", scoreTarget = 2300, parSeconds = 75f,
                allowedTypes = new[] { Soft }, objectives = { new ArcadeObjective(Soft, 12) },
                marks = new[] { true, false, false }, tutorial = ArcadeTutorialKind.Basics,
                practiceSeconds = 30f, practiceGapSeconds = 5f, paceStart = .45f, paceEnd = .6f, paceRampSeconds = 90f,
                forcedFruitVariant = 0
            });
            all.Add(new ArcadeLevelDef
            {
                number = 2, title = "LON 50%", scoreTarget = 4400, parSeconds = 70f,
                allowedTypes = new[] { Medium }, objectives = { new ArcadeObjective(Medium, 10) },
                marks = new[] { false, true, false }, tutorial = ArcadeTutorialKind.NewCan,
                practiceSeconds = 10f, practiceGapSeconds = 5f, paceStart = .5f, paceEnd = .65f, paceRampSeconds = 90f
            });
            all.Add(new ArcadeLevelDef
            {
                number = 3, title = "ĐÁ QUÝ 70%", scoreTarget = 7100, parSeconds = 75f,
                allowedTypes = new[] { Hard }, objectives = { new ArcadeObjective(Hard, 8) },
                marks = new[] { false, false, true }, tutorial = ArcadeTutorialKind.NewGem,
                practiceSeconds = 10f, practiceGapSeconds = 5f, paceStart = .5f, paceEnd = .65f, paceRampSeconds = 90f
            });
            all.Add(new ArcadeLevelDef
            {
                number = 4, title = "KẾT HỢP", scoreTarget = 6500, parSeconds = 90f,
                allowedTypes = new[] { Soft, Medium, Hard },
                objectives = { new ArcadeObjective(Soft, 5), new ArcadeObjective(Medium, 4), new ArcadeObjective(Hard, 3) },
                marks = new[] { true, true, true }, tutorial = ArcadeTutorialKind.Combined,
                practiceSeconds = 10f, practiceGapSeconds = 5f, paceStart = .55f, paceEnd = .75f, paceRampSeconds = 100f
            });
            all.Add(new ArcadeLevelDef
            {
                number = 5, title = "THỬ THÁCH", scoreTarget = 9000, parSeconds = 95f,
                allowedTypes = new[] { Soft, Medium, Hard }, objectives = { new ArcadeObjective(Hard, 8) },
                marks = new[] { true, true, true }, tutorial = ArcadeTutorialKind.ObjectiveOnly,
                paceStart = .6f, paceEnd = .8f, paceRampSeconds = 100f, intensityBias = .1f
            });
            all.Add(new ArcadeLevelDef
            {
                number = 6, title = "LON & ĐÁ QUÝ", scoreTarget = 12000, parSeconds = 110f,
                allowedTypes = new[] { Soft, Medium, Hard },
                objectives = { new ArcadeObjective(Medium, 8), new ArcadeObjective(Hard, 6) },
                marks = new[] { true, true, true }, tutorial = ArcadeTutorialKind.ObjectiveOnly,
                paceStart = .65f, paceEnd = .9f, paceRampSeconds = 110f, intensityBias = .25f
            });
        }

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
    }
}
