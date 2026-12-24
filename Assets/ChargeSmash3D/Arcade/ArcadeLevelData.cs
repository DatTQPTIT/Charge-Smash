using System;
using System.Collections.Generic;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL DATA (pure C#, no UnityEngine: the game, the difficulty formula and the simulator share it)
    //
    //  20 levels = 4 phases x 5 levels. Every 5th level is the peak of its phase, the level after it is a rest.
    //  Same numbers as the Google Sheet "Charge & Smash" (tabs "Tiến trình 20 level" and "Quy ước độ khó").
    //
    //  Pattern strings:  Q = hoa quả 30 %, L = lon 50 %, D = đá quý 70 %, B = Tụ Băng, V = Pin Vàng, N = Pin Nổ.
    //    "Q L D"     every gap is raised automatically so each object can be charged and hit in time (x spacing)
    //    "Q D:1.5"   :number = a fixed gap in beats. Tight on purpose: the player has to choose one of the two.
    // ======================================================================================
    public enum ArcadeTutorialKind { None, Basics, NewCan, NewGem, Combined, ObjectiveOnly, NewFreeze, NewFever, NewHazard, FirstTimer }

    public enum ArcadeObjectiveKind { Smash, Dodge, Combo }

    public sealed class ArcadeObjective
    {
        public ArcadeObjectiveKind kind;
        public ArcadeObjectType type;
        public int count;
        public ArcadeObjective(ArcadeObjectType type, int count) { kind = ArcadeObjectiveKind.Smash; this.type = type; this.count = count; }
        public static ArcadeObjective Dodge(int count) { return new ArcadeObjective(ArcadeObjectType.Hazard, count) { kind = ArcadeObjectiveKind.Dodge }; }
        public static ArcadeObjective Combo(int count) { return new ArcadeObjective(ArcadeObjectType.Soft, count) { kind = ArcadeObjectiveKind.Combo }; }
    }

    public sealed class ArcadeLevelDef
    {
        public int number;
        public string title;
        public int phase;                       // 1..4
        public int[] starScores = { 0, 0, 0 };  // timed: score for 1 / 2 / 3 stars. Untimed: [0] = the score that ends the level
        public int[] starMistakes = { 6, 3 };   // untimed: more than [0] mistakes = 1 star, more than [1] = 2 stars, otherwise 3 stars
        public bool alwaysThreeStars;           // level 1: free play, 3 stars whatever the score
        public bool showTimer;                  // the countdown is on screen (timed level)
        public float timeLimitSeconds;          // 0 = no time limit: the level ends when starScores[0] is reached, it cannot be lost
        public ArcadeObjectType[] allowedTypes;
        public List<ArcadeObjective> objectives = new List<ArcadeObjective>(); // needed for the 3rd star, never for the win
        public bool[] marks = { true, true, true }; // which of the 30 / 50 / 70 % marks the capacitor shows
        public ArcadeTutorialKind tutorial;
        public float practiceSeconds;
        public float practiceGapSeconds = 5f;
        public float paceStart = .5f, paceEnd = .5f, paceRampSeconds = 90f;
        public float spacing = 1f;              // safe gaps are multiplied by this (1 = just enough time, 1.4 = relaxed)
        public string[] waves = new string[0];  // regular patterns, picked at random (never the same twice in a row)
        public string special;                  // pattern with a special object, comes back every specialEvery seconds
        public string special2;                 // alternates with special when set
        public float specialFirst = 8f, specialEvery = 22f;
        public int forcedFruitVariant = -1;     // 0 = apples only (level 1)

        /// <summary>Has a countdown and can be lost.</summary>
        public bool Timed { get { return showTimer && timeLimitSeconds > 0f; } }
        /// <summary>Ends as soon as the score goal is reached.</summary>
        public bool GoalLevel { get { return timeLimitSeconds <= 0f; } }
        public float PaceAverage { get { return (paceStart + paceEnd) * .5f; } }
        public int ScoreGoal { get { return starScores[0]; } }

        public int StarsForScore(int score)
        {
            int s = 0;
            for (int i = 0; i < 3; i++) if (score >= starScores[i]) s = i + 1;
            return s;
        }

        public int StarsForMistakes(int mistakes) { return mistakes <= starMistakes[1] ? 3 : (mistakes <= starMistakes[0] ? 2 : 1); }
    }

    public static class ArcadeLevelTable
    {
        public static readonly string[] PhaseNames = { "GIỚI THIỆU", "ĐÁNH ĐỔI & HỖ TRỢ", "CẠM BẪY", "LÀM CHỦ" };

        private static ArcadeObjective Smash(ArcadeObjectType t, int n) { return new ArcadeObjective(t, n); }

        public static List<ArcadeLevelDef> Build()
        {
            const ArcadeObjectType Q = ArcadeObjectType.Soft, L = ArcadeObjectType.Medium, D = ArcadeObjectType.Hard;
            const ArcadeObjectType V = ArcadeObjectType.Frenzy, B = ArcadeObjectType.Freeze, N = ArcadeObjectType.Hazard;
            List<ArcadeLevelDef> all = new List<ArcadeLevelDef>();
            all.Add(new ArcadeLevelDef // 1
            {
                title = "NẠP & XẢ", tutorial = ArcadeTutorialKind.Basics, starScores = new[] { 0, 0, 0 },
                allowedTypes = new[] { Q }, marks = new[] { true, false, false },
                waves = new[] { "Q", "Q Q" },
                paceStart = .45f, paceEnd = .45f, spacing = 1.6f,
                timeLimitSeconds = 60f,
                alwaysThreeStars = true, forcedFruitVariant = 0
            });
            all.Add(new ArcadeLevelDef // 2
            {
                title = "HOA QUẢ 30%", tutorial = ArcadeTutorialKind.None, starScores = new[] { 7500, 7500, 7500 },
                allowedTypes = new[] { Q }, marks = new[] { true, false, false },
                waves = new[] { "Q", "Q Q" },
                paceStart = .5f, paceEnd = .52f, spacing = 1.45f
            });
            all.Add(new ArcadeLevelDef // 3
            {
                title = "LON 50%", tutorial = ArcadeTutorialKind.NewCan, starScores = new[] { 13500, 13500, 13500 },
                allowedTypes = new[] { L }, marks = new[] { false, true, false },
                waves = new[] { "L", "L L" },
                paceStart = .52f, paceEnd = .55f, spacing = 1.4f,
                practiceSeconds = 10f
            });
            all.Add(new ArcadeLevelDef // 4
            {
                title = "ĐÁ QUÝ 70%", tutorial = ArcadeTutorialKind.NewGem, starScores = new[] { 22000, 22000, 22000 },
                allowedTypes = new[] { D }, marks = new[] { false, false, true },
                waves = new[] { "D", "D D" },
                paceStart = .52f, paceEnd = .56f, spacing = 1.3f,
                practiceSeconds = 10f
            });
            all.Add(new ArcadeLevelDef // 5
            {
                title = "ĐỦ BỘ BA", tutorial = ArcadeTutorialKind.Combined, starScores = new[] { 17500, 17500, 17500 },
                allowedTypes = new[] { Q, L, D }, marks = new[] { true, true, true },
                waves = new[] { "Q L", "L D", "Q D", "Q L D" },
                paceStart = .52f, paceEnd = .56f, spacing = 1.3f,
                practiceSeconds = 8f
            });
            all.Add(new ArcadeLevelDef // 6
            {
                title = "NHIỆM VỤ PHỤ", tutorial = ArcadeTutorialKind.ObjectiveOnly, starScores = new[] { 17000, 17000, 17000 },
                allowedTypes = new[] { Q, L, D }, marks = new[] { true, true, true },
                waves = new[] { "Q L Q", "L Q", "L L D", "Q D" },
                paceStart = .54f, paceEnd = .58f, spacing = 1.25f,
                objectives = { Smash(L, 8) }
            });
            all.Add(new ArcadeLevelDef // 7
            {
                title = "THẢ QUẢ BẮT ĐÁ", tutorial = ArcadeTutorialKind.None, starScores = new[] { 17500, 17500, 17500 },
                allowedTypes = new[] { Q, L, D }, marks = new[] { true, true, true },
                waves = new[] { "Q D:1.5", "Q L", "L D", "Q L D" },
                paceStart = .54f, paceEnd = .6f, spacing = 1.3f,
                objectives = { Smash(D, 6) }
            });
            all.Add(new ArcadeLevelDef // 8
            {
                title = "TỤ BĂNG", tutorial = ArcadeTutorialKind.NewFreeze, starScores = new[] { 19000, 19000, 19000 },
                allowedTypes = new[] { Q, L, D, B }, marks = new[] { true, true, true },
                waves = new[] { "Q L", "L D", "Q D:1.5", "Q L D" },
                paceStart = .58f, paceEnd = .66f, spacing = 1.12f,
                special = "B D D", specialFirst = 7f, specialEvery = 22f,
                objectives = { Smash(B, 2) }
            });
            all.Add(new ArcadeLevelDef // 9
            {
                title = "PIN VÀNG", tutorial = ArcadeTutorialKind.NewFever, starScores = new[] { 34500, 34500, 34500 },
                allowedTypes = new[] { Q, L, D, V }, marks = new[] { true, true, true },
                waves = new[] { "Q L", "L D", "L D:1.6", "Q Q" },
                paceStart = .62f, paceEnd = .7f, spacing = 1f,
                special = "V", specialFirst = 10f, specialEvery = 28f,
                objectives = { Smash(V, 2) }
            });
            all.Add(new ArcadeLevelDef // 10
            {
                title = "CHẠY ĐUA THỜI GIAN", tutorial = ArcadeTutorialKind.FirstTimer, starScores = new[] { 14500, 22000, 29500 },
                allowedTypes = new[] { Q, L, D, B, V }, marks = new[] { true, true, true },
                waves = new[] { "Q L D", "Q D:1.5", "L D:1.6", "L L" },
                paceStart = .64f, paceEnd = .74f, spacing = 1.15f,
                timeLimitSeconds = 90f, showTimer = true,
                special = "B D D", special2 = "V", specialFirst = 12f, specialEvery = 26f,
                objectives = { Smash(D, 8), Smash(L, 8) }
            });
            all.Add(new ArcadeLevelDef // 11
            {
                title = "PIN NỔ", tutorial = ArcadeTutorialKind.NewHazard, starScores = new[] { 17000, 17000, 17000 },
                allowedTypes = new[] { Q, L, D, N }, marks = new[] { true, true, true },
                waves = new[] { "Q L", "L D", "N Q", "N L" },
                paceStart = .56f, paceEnd = .62f, spacing = 1.2f,
                objectives = { ArcadeObjective.Dodge(4) }
            });
            all.Add(new ArcadeLevelDef // 12
            {
                title = "NHỊN TAY", tutorial = ArcadeTutorialKind.None, starScores = new[] { 11000, 16500, 22000 },
                allowedTypes = new[] { Q, L, D, N }, marks = new[] { true, true, true },
                waves = new[] { "Q N L", "L N D", "Q L", "Q D:1.5" },
                paceStart = .56f, paceEnd = .64f, spacing = 1.3f,
                timeLimitSeconds = 90f, showTimer = true,
                objectives = { ArcadeObjective.Dodge(8) }
            });
            all.Add(new ArcadeLevelDef // 13
            {
                title = "MỒI NHỬ", tutorial = ArcadeTutorialKind.None, starScores = new[] { 22500, 33500, 44500 },
                allowedTypes = new[] { Q, L, D, V, N }, marks = new[] { true, true, true },
                waves = new[] { "Q N L", "L D:1.6", "Q L D", "N D" },
                paceStart = .66f, paceEnd = .76f, spacing = 1f,
                timeLimitSeconds = 90f, showTimer = true,
                special = "N V:1.5", specialFirst = 12f, specialEvery = 28f,
                objectives = { Smash(V, 2), ArcadeObjective.Dodge(6) }
            });
            all.Add(new ArcadeLevelDef // 14
            {
                title = "BĂNG CỨU NGUY", tutorial = ArcadeTutorialKind.None, starScores = new[] { 13500, 20000, 26500 },
                allowedTypes = new[] { Q, L, D, B, N }, marks = new[] { true, true, true },
                waves = new[] { "L D", "N D", "Q D:1.5", "L D:1.6" },
                paceStart = .66f, paceEnd = .76f, spacing = 1.08f,
                timeLimitSeconds = 90f, showTimer = true,
                special = "N B:1.5 D D", specialFirst = 10f, specialEvery = 22f,
                objectives = { Smash(B, 3), Smash(D, 12) }
            });
            all.Add(new ArcadeLevelDef // 15
            {
                title = "BẪY KẸP", tutorial = ArcadeTutorialKind.None, starScores = new[] { 28000, 40000, 52000 },
                allowedTypes = new[] { Q, L, D, B, V, N }, marks = new[] { true, true, true },
                waves = new[] { "L N D", "Q D:1.4", "L D:1.5", "N Q N L" },
                paceStart = .7f, paceEnd = .84f, spacing = 1.08f,
                timeLimitSeconds = 100f, showTimer = true,
                special = "N V:1.5", special2 = "N B:1.5 D D", specialFirst = 12f, specialEvery = 26f,
                objectives = { ArcadeObjective.Dodge(10), ArcadeObjective.Combo(15) }
            });
            all.Add(new ArcadeLevelDef // 16
            {
                title = "XẢ HƠI", tutorial = ArcadeTutorialKind.None, starScores = new[] { 18000, 27000, 36000 },
                allowedTypes = new[] { Q, L, D, B, V }, marks = new[] { true, true, true },
                waves = new[] { "Q L D", "L L", "Q Q L", "Q D:1.5" },
                paceStart = .66f, paceEnd = .76f, spacing = 1.1f,
                timeLimitSeconds = 90f, showTimer = true,
                special = "V", special2 = "B D D", specialFirst = 8f, specialEvery = 20f,
                objectives = { Smash(L, 8), ArcadeObjective.Combo(20) }
            });
            all.Add(new ArcadeLevelDef // 17
            {
                title = "BĂNG CHUYỀN NHANH", tutorial = ArcadeTutorialKind.None, starScores = new[] { 15500, 22000, 28500 },
                allowedTypes = new[] { Q, L, D, B }, marks = new[] { true, true, true },
                waves = new[] { "Q L D", "L D:1.5", "Q D:1.4", "D D" },
                paceStart = .78f, paceEnd = .88f, spacing = 1.14f,
                timeLimitSeconds = 90f, showTimer = true,
                special = "B D D", specialFirst = 14f, specialEvery = 28f,
                objectives = { Smash(D, 12), ArcadeObjective.Combo(12) }
            });
            all.Add(new ArcadeLevelDef // 18
            {
                title = "TAY NHANH MẮT TINH", tutorial = ArcadeTutorialKind.None, starScores = new[] { 27000, 38500, 50000 },
                allowedTypes = new[] { Q, L, D, B, V, N }, marks = new[] { true, true, true },
                waves = new[] { "Q N D", "L D:1.5", "N L D", "Q Q:1.4 L:1.6" },
                paceStart = .76f, paceEnd = .88f, spacing = 1.14f,
                timeLimitSeconds = 100f, showTimer = true,
                special = "V", special2 = "N B:1.5 D D", specialFirst = 14f, specialEvery = 26f,
                objectives = { ArcadeObjective.Dodge(8), Smash(L, 8) }
            });
            all.Add(new ArcadeLevelDef // 19
            {
                title = "BÃO ĐIỂM", tutorial = ArcadeTutorialKind.None, starScores = new[] { 30500, 44000, 57000 },
                allowedTypes = new[] { Q, L, D, B, V, N }, marks = new[] { true, true, true },
                waves = new[] { "Q D:1.4", "L D:1.5", "N D D", "L N D", "Q Q:1.4 D:1.6" },
                paceStart = .8f, paceEnd = .94f, spacing = 1.18f,
                timeLimitSeconds = 110f, showTimer = true,
                special = "N V:1.5", special2 = "B D D", specialFirst = 16f, specialEvery = 28f,
                objectives = { Smash(D, 16), ArcadeObjective.Dodge(7), ArcadeObjective.Combo(15) }
            });
            all.Add(new ArcadeLevelDef // 20
            {
                title = "BẬC THẦY XẢ TỤ", tutorial = ArcadeTutorialKind.None, starScores = new[] { 45500, 62500, 79500 },
                allowedTypes = new[] { Q, L, D, B, V, N }, marks = new[] { true, true, true },
                waves = new[] { "N D D", "L D:1.5", "Q D:1.4", "L N D", "Q N Q:1.6 D:1.5" },
                paceStart = .86f, paceEnd = 1f, spacing = 1f,
                timeLimitSeconds = 120f, showTimer = true,
                special = "N V:1.5", special2 = "N B:1.5 D D", specialFirst = 18f, specialEvery = 30f,
                objectives = { Smash(D, 16), ArcadeObjective.Dodge(12), ArcadeObjective.Combo(15) }
            });
            for (int i = 0; i < all.Count; i++) { all[i].number = i + 1; all[i].phase = i / 5 + 1; }
            return all;
        }

        // ---------------------------------------------------------------- pattern strings
        private static ArcadeObjectType TypeOf(char c)
        {
            switch (c)
            {
                case 'Q': return ArcadeObjectType.Soft;
                case 'L': return ArcadeObjectType.Medium;
                case 'D': return ArcadeObjectType.Hard;
                case 'V': return ArcadeObjectType.Frenzy;
                case 'B': return ArcadeObjectType.Freeze;
                case 'N': return ArcadeObjectType.Hazard;
                default: throw new ArgumentException("Unknown object letter in a level pattern: " + c);
            }
        }

        public static ArcadePattern Parse(string text)
        {
            ArcadePattern p = new ArcadePattern { name = text };
            foreach (string token in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                float gap = 0f;
                int colon = token.IndexOf(':');
                if (colon > 0) gap = float.Parse(token.Substring(colon + 1), System.Globalization.CultureInfo.InvariantCulture);
                p.items.Add(new ArcadePatternItem(TypeOf(token[0]), gap > 0f ? gap : 1.4f) { fixedGap = gap > 0f });
                if (gap > 0f) p.intentionalTradeoff = true;
            }
            return p;
        }

        /// <summary>Fills the director settings of one level (used by the game and by the simulator).</summary>
        public static void Configure(ArcadeDirectorSettings s, ArcadeLevelDef d)
        {
            s.allowedTypes = d.allowedTypes;
            s.spacing = d.spacing;
            s.levelWaves = new List<ArcadePattern>();
            foreach (string w in d.waves) s.levelWaves.Add(Parse(w));
            s.levelSpecials = new List<ArcadePattern>();
            if (!string.IsNullOrEmpty(d.special)) s.levelSpecials.Add(Parse(d.special));
            if (!string.IsNullOrEmpty(d.special2)) s.levelSpecials.Add(Parse(d.special2));
            s.specialFirst = d.specialFirst;
            s.specialEvery = d.specialEvery;
        }

        public static float Pace(ArcadeLevelDef d, double sec)
        {
            float t = ArcadeTiming.Clamp01((float)(sec / Math.Max(1f, d.paceRampSeconds)));
            t = t * t * (3f - 2f * t);
            return d.paceStart + (d.paceEnd - d.paceStart) * t;
        }
    }
}
