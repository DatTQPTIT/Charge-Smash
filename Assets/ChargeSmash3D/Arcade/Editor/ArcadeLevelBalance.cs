using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ChargeAndSmash.ThreeD.Arcade;
using UnityEditor;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.ArcadeEditor
{
    // Menu: ChargeSmash > Levels > Simulate 20 Levels
    // Bots play every level 200 times on the real director. Use it after changing a number in ArcadeLevelData:
    // it prints the best possible score, the predicted win rates and what the star scores should be.
    public static class ArcadeLevelBalance
    {
        // timed levels: 1 star = this share of the best possible score, 2 stars = +15 points, 3 stars = +30 points
        private static readonly float[] FirstStar = { .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .30f, .35f, .30f, .35f, .35f, .35f, .40f };

        [MenuItem("ChargeSmash/Levels/Simulate 20 Levels")]
        public static void Run() { Debug.Log(Report(200)); }

        public static string Report(int runs)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            StringBuilder sb = new StringBuilder("[Levels] bots, " + runs + " runs each. Columns: level | best score | suggested star scores | win % beginner / average / skilled | 3-star % average | mistakes average\n");
            foreach (ArcadeLevelDef d in ArcadeLevelTable.Build())
            {
                float limit = d.timeLimitSeconds;
                if (limit <= 0f) d.timeLimitSeconds = 75f; // goal levels: 65 % of the best score in 75 s
                double best = 0;
                for (int i = 1; i <= runs; i++) best += ArcadeLevelSimulator.Play(d, ArcadeBot.Perfect, i).score;
                best /= runs;
                d.timeLimitSeconds = limit;
                float k = FirstStar[Mathf.Clamp(d.number - 1, 0, FirstStar.Length - 1)];
                string stars = d.alwaysThreeStars ? "-" : d.GoalLevel ? Round(best * .65) : Round(best * k) + " / " + Round(best * (k + .15)) + " / " + Round(best * (k + .30));
                int[] win = new int[3];
                int three = 0, mistakes = 0;
                ArcadeBot[] bots = { ArcadeBot.Beginner, ArcadeBot.Average, ArcadeBot.Skilled };
                for (int b = 0; b < 3; b++)
                    for (int i = 1; i <= runs; i++)
                    {
                        ArcadeSimRun r = ArcadeLevelSimulator.Play(d, bots[b], i + 1000);
                        if (r.stars > 0) win[b]++;
                        if (b != 1) continue;
                        if (r.stars == 3) three++;
                        mistakes += r.mistakes;
                    }
                sb.AppendLine($"{d.number,2} {d.title} | {best.ToString("0", inv)} | {stars} | {win[0] * 100 / runs} / {win[1] * 100 / runs} / {win[2] * 100 / runs} | {three * 100 / runs} | {(mistakes / (float)runs).ToString("0.0", inv)}");
            }
            return sb.ToString();
        }

        private static string Round(double v) { return (System.Math.Round(v / 500.0) * 500.0).ToString("0", CultureInfo.InvariantCulture); }
    }
}
