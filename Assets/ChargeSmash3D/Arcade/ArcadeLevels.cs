using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL MODE - data
    //  Every level re-uses the Arcade mechanics (hold Space = charge, release = the hammer smashes by itself).
    //  * Level 1: the tutorial, then one minute of free play with fruit. No clock on screen, always 3 stars.
    //  * Levels 2-4: one kind of object each (fruit / cans / gems) against a countdown (timeLimitSeconds).
    //    Stars come from the score when time is up: starScores = { 1 star, 2 stars, 3 stars }.
    //    No star at all = Lose, at least 1 star = Win. The next level unlocks after a win.
    //  * No special objects (Pin No, freeze, fever) in these levels: the director only schedules allowedTypes.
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
        public int scoreTarget;                 // = the score of the first star (shown as the goal)
        public int[] starScores = { 0, 0, 0 }; // score needed for 1 / 2 / 3 stars
        public bool alwaysThreeStars;           // level 1: free play, 3 stars whatever the score
        public bool showTimer = true;           // false: no clock on screen (level 1)
        public float parSeconds;                // (unused)
        public float timeLimitSeconds;          // play time of the level (0 = no limit); the level ends when it runs out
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

        private static void Build()
        {
            const ArcadeObjectType Soft = ArcadeObjectType.Soft, Medium = ArcadeObjectType.Medium, Hard = ArcadeObjectType.Hard;
            all = new List<ArcadeLevelDef>();

            // Star scores = 35 % / 60 % / 85 % of the best score a flawless run could reach in that time
            // (every scheduled object smashed, combo never broken), measured on the director's schedule.
            all.Add(new ArcadeLevelDef
            {
                number = 1, title = "NẠP & XẢ", scoreTarget = 0, starScores = new[] { 0, 0, 0 }, alwaysThreeStars = true, showTimer = false,
                timeLimitSeconds = 60f, allowedTypes = new[] { Soft },
                marks = new[] { true, false, false }, tutorial = ArcadeTutorialKind.Basics,
                practiceSeconds = 0f, paceStart = .45f, paceEnd = .45f,
                forcedFruitVariant = 0
            });
            all.Add(new ArcadeLevelDef
            {
                number = 2, title = "HOA QUẢ 30%", scoreTarget = 3900, starScores = new[] { 3900, 6800, 9600 },
                timeLimitSeconds = 90f, allowedTypes = new[] { Soft },
                marks = new[] { true, false, false }, tutorial = ArcadeTutorialKind.None,
                practiceSeconds = 0f, paceStart = .55f, paceEnd = .55f
            });
            all.Add(new ArcadeLevelDef
            {
                number = 3, title = "LON 50%", scoreTarget = 11700, starScores = new[] { 11700, 20000, 28400 },
                timeLimitSeconds = 90f, allowedTypes = new[] { Medium },
                marks = new[] { false, true, false }, tutorial = ArcadeTutorialKind.NewCan,
                practiceSeconds = 10f, practiceGapSeconds = 5f, paceStart = .6f, paceEnd = .6f
            });
            all.Add(new ArcadeLevelDef
            {
                number = 4, title = "ĐÁ QUÝ 70%", scoreTarget = 24000, starScores = new[] { 24000, 41100, 58300 },
                timeLimitSeconds = 90f, allowedTypes = new[] { Hard },
                marks = new[] { false, false, true }, tutorial = ArcadeTutorialKind.NewGem,
                practiceSeconds = 10f, practiceGapSeconds = 5f, paceStart = .65f, paceEnd = .65f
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
