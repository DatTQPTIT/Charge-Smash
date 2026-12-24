using System;
using System.Collections.Generic;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL SIMULATOR (pure C#): bots play a level on the real director, with the real timing of the hammer.
    //  It gives the best possible score, predicted win / 3-star rates and object counts, used to set the star
    //  scores in ArcadeLevelData. These are predictions from bots, replace them with real play data when there is some.
    //  Menu: ChargeSmash > Levels > Simulate 20 Levels.
    // ======================================================================================
    public sealed class ArcadeBot
    {
        public string name;
        public float timing;     // standard deviation of the release moment (seconds)
        public float reaction;   // seconds between two actions
        public float weak;       // chance to let go before the mark
        public float hazardSlip; // chance to swing at a Pin No
        public float overload;   // chance to hold until 100 %
        public float plan;       // chance to look ahead instead of taking the next object
        public float tapsPerSecond;

        public static readonly ArcadeBot Perfect = new ArcadeBot { name = "perfect", timing = 0f, reaction = 0f, plan = 1f, tapsPerSecond = 7f };
        public static readonly ArcadeBot Skilled = new ArcadeBot { name = "skilled", timing = .10f, reaction = .18f, weak = .03f, hazardSlip = .05f, overload = .002f, plan = .85f, tapsPerSecond = 5.5f };
        public static readonly ArcadeBot Average = new ArcadeBot { name = "average", timing = .17f, reaction = .32f, weak = .07f, hazardSlip = .15f, overload = .008f, plan = .5f, tapsPerSecond = 4.5f };
        public static readonly ArcadeBot Beginner = new ArcadeBot { name = "beginner", timing = .24f, reaction = .5f, weak = .14f, hazardSlip = .3f, overload = .02f, plan = .15f, tapsPerSecond = 3.5f };
    }

    public sealed class ArcadeSimRun
    {
        public int score, mistakes, smashed, dodged, hazardHits, fevers, freezes, maxCombo, objects, waves;
        public float seconds;
        public int[] perType = new int[6], seen = new int[6];
        public bool objectivesDone;
        public int stars;
    }

    public static class ArcadeLevelSimulator
    {
        private const float Tau = .9f, Bpm = 120f, Travel = 4.6f, UnitsPerBeat = 10.9f / 4.6f, HalfWidth = 1.1f;
        private const float FreezeSpeed = .5f, FeverSpeed = 1.45f, LockSeconds = 2f, FreezeSeconds = 6f;

        private static double Gauss(Random r)
        {
            return Math.Sqrt(-2.0 * Math.Log(1.0 - r.NextDouble())) * Math.Cos(2.0 * Math.PI * r.NextDouble());
        }

        private static float NeedSeconds(ArcadeObjectType t)
        {
            float p = ArcadeSpecs.Get(t).powerReq;
            return ArcadeRc.ChargeTime(p, Tau) + ArcadeTiming.CycleSeconds(p);
        }

        private static float Value(ArcadeScheduled o)
        {
            if (o.type == ArcadeObjectType.Frenzy) return 2200f;
            if (o.type == ArcadeObjectType.Freeze) return 600f;
            return ArcadeSpecs.Get(o.type).baseScore;
        }

        // best chain of objects that can all be hit in time; returns the first one
        private static ArcadeScheduled Plan(List<ArcadeScheduled> list, double songBeat, double secPerBeat, float extra, bool lookAhead)
        {
            List<ArcadeScheduled> c = new List<ArcadeScheduled>();
            foreach (ArcadeScheduled o in list)
                if (!o.resolved && !ArcadeSpecs.Get(o.type).isHazard && (o.hitBeat - songBeat) * secPerBeat >= NeedSeconds(o.type) + extra - .12f) c.Add(o);
            if (c.Count == 0) return null;
            c.Sort((a, b) => a.hitBeat.CompareTo(b.hitBeat));
            if (!lookAhead) return c[0];
            int n = c.Count;
            float[] best = new float[n];
            for (int i = n - 1; i >= 0; i--)
            {
                float next = 0f;
                for (int j = i + 1; j < n; j++)
                    if ((c[j].hitBeat - c[i].hitBeat) * secPerBeat >= NeedSeconds(c[j].type) + extra) next = Math.Max(next, best[j]);
                best[i] = Value(c[i]) + next;
            }
            int k = 0;
            for (int i = 1; i < n; i++) if (best[i] > best[k]) k = i;
            return c[k];
        }

        public static ArcadeSimRun Play(ArcadeLevelDef d, ArcadeBot bot, int seed, float maxSeconds = 300f)
        {
            Random r = new Random(seed * 7919 + 17);
            ArcadeDirectorSettings s = new ArcadeDirectorSettings { bpm = Bpm, travelBeats = Travel, tau = Tau, seed = seed, paceFn = sec => ArcadeLevelTable.Pace(d, sec) };
            ArcadeLevelTable.Configure(s, d);
            ArcadeDirector dir = new ArcadeDirector(s);
            dir.RestartScheduleAt(0);
            ArcadeSimRun run = new ArcadeSimRun();
            const double dt = 1.0 / 60.0;
            double t = 0, song = 0, crotchet = 60.0 / Bpm;
            int phase = 0; // 0 idle, 1 charging, 2 hammer cycle, 3 locked
            double phaseAt = 0, readyAt = 0, landAt = 0, nextTap = 0;
            float held = 0, wanted = 0, stored = 0, noise = 0;
            bool willOverload = false;
            int combo = 0;
            ArcadeScheduled target = null;
            HashSet<int> seen = new HashSet<int>();
            float limit = d.timeLimitSeconds > 0f ? d.timeLimitSeconds : maxSeconds;
            bool wasFever = false;

            while (t < limit)
            {
                float scale = ArcadeLevelTable.Pace(d, t) * (dir.IsFreeze ? FreezeSpeed : 1f) * (dir.IsFever ? FeverSpeed : 1f);
                song += dt * scale / crotchet;
                t += dt;
                dir.Update(dt, song);
                dir.TakeRemoved();
                double secPerBeat = crotchet / scale;
                if (wasFever && !dir.IsFever) { phase = 0; readyAt = t + bot.reaction; }
                wasFever = dir.IsFever;

                for (int i = 0; i < dir.activeObjects.Count; i++)
                {
                    ArcadeScheduled o = dir.activeObjects[i];
                    if (!o.isFrenzyBonus && song >= o.spawnBeat && seen.Add(o.id)) { o.spawned = true; run.objects++; run.seen[(int)o.type]++; }
                    if (o.resolved || (song - o.hitBeat) * UnitsPerBeat <= HalfWidth) continue;
                    o.resolved = true;
                    if (ArcadeSpecs.Get(o.type).isHazard) { run.dodged++; run.score += 200; }
                }

                if (dir.IsFever)
                {
                    if (t < nextTap) continue;
                    nextTap = t + 1.0 / bot.tapsPerSecond;
                    ArcadeScheduled close = Closest(dir, song, 2.2f, true);
                    if (close != null) Hit(dir, close, run, ref combo);
                    continue;
                }

                switch (phase)
                {
                    case 0:
                        if (t < readyAt) break;
                        List<ArcadeScheduled> visible = dir.activeObjects.FindAll(o => song >= o.spawnBeat);
                        target = Plan(visible, song, secPerBeat, bot.reaction * .5f, r.NextDouble() < bot.plan);
                        if (target == null) break;
                        // a player who overlooks the warning swings at the Pin No that comes first
                        foreach (ArcadeScheduled h in visible)
                            if (!h.resolved && h.type == ArcadeObjectType.Hazard && h.hitBeat < target.hitBeat && (h.hitBeat - song) * secPerBeat > 1.1 && r.NextDouble() < bot.hazardSlip / 60.0) target = h;
                        float power = target.type == ArcadeObjectType.Hazard ? .3f : ArcadeSpecs.Get(target.type).powerReq;
                        wanted = power + .02f + (bot.timing > 0f ? .03f : 0f);
                        if (r.NextDouble() < bot.weak) wanted = power - .04f;
                        float lead = ArcadeRc.ChargeTime(wanted, Tau) + ArcadeTiming.CycleSeconds(wanted) + .05f + bot.reaction * .5f;
                        if ((target.hitBeat - song) * secPerBeat > lead) { if (wanted < power) readyAt = t + .3; break; }
                        willOverload = r.NextDouble() < bot.overload;
                        noise = (float)(Gauss(r) * bot.timing);
                        phase = 1; held = 0f;
                        break;
                    case 1:
                        held += (float)dt;
                        float energy = ArcadeRc.Voltage(held, Tau);
                        if (energy >= .99f)
                        {
                            phase = 3; phaseAt = t; combo = 0; run.mistakes++;
                            dir.PushBackUpcoming(song);
                            break;
                        }
                        if (willOverload || energy < wanted) break;
                        double arrive = (target.hitBeat - song) * secPerBeat;
                        if (arrive + noise > ArcadeTiming.CycleSeconds(energy)) break;
                        stored = energy;
                        landAt = t + ArcadeTiming.CycleSeconds(energy);
                        phase = 2;
                        break;
                    case 2:
                        if (t < landAt) break;
                        phase = 0;
                        readyAt = t + bot.reaction;
                        ArcadeScheduled hit = Closest(dir, song, HalfWidth, false);
                        if (hit == null) { combo = 0; run.mistakes++; break; }
                        ArcadeObjectSpec spec = ArcadeSpecs.Get(hit.type);
                        if (spec.isHazard) { hit.resolved = true; combo = 0; run.mistakes++; run.hazardHits++; phase = 3; phaseAt = t; break; }
                        if (stored + .0001f < spec.powerReq) { combo = 0; run.mistakes++; break; }
                        Hit(dir, hit, run, ref combo);
                        if (spec.isFrenzy) { run.fevers++; dir.TriggerFever(song); nextTap = t + bot.reaction; }
                        else if (spec.isFreeze) { run.freezes++; dir.TriggerFreeze(FreezeSeconds); }
                        break;
                    case 3:
                        if (t - phaseAt >= LockSeconds) { phase = 0; readyAt = t + bot.reaction; }
                        break;
                }
                if (combo > run.maxCombo) run.maxCombo = combo;
                if (d.GoalLevel && run.score >= d.ScoreGoal && d.ScoreGoal > 0) break;
            }
            run.seconds = (float)t;
            run.objectivesDone = ObjectivesDone(d, run);
            run.stars = Stars(d, run);
            return run;
        }

        public static bool ObjectivesDone(ArcadeLevelDef d, ArcadeSimRun run)
        {
            foreach (ArcadeObjective o in d.objectives)
            {
                int have = o.kind == ArcadeObjectiveKind.Dodge ? run.dodged : (o.kind == ArcadeObjectiveKind.Combo ? run.maxCombo : run.perType[(int)o.type]);
                if (have < o.count) return false;
            }
            return true;
        }

        public static int Stars(ArcadeLevelDef d, ArcadeSimRun run)
        {
            if (d.alwaysThreeStars) return 3;
            int s = d.GoalLevel ? (run.score >= d.ScoreGoal ? d.StarsForMistakes(run.mistakes) : 0) : d.StarsForScore(run.score);
            return s == 3 && !run.objectivesDone ? 2 : s;
        }

        private static ArcadeScheduled Closest(ArcadeDirector dir, double song, float reach, bool ignoreHazards)
        {
            ArcadeScheduled best = null;
            double bestD = reach;
            foreach (ArcadeScheduled o in dir.activeObjects)
            {
                if (o.resolved || song < o.spawnBeat) continue;
                if (ignoreHazards && o.type == ArcadeObjectType.Hazard) continue;
                double dist = Math.Abs(o.hitBeat - song) * UnitsPerBeat;
                if (dist > bestD) continue;
                best = o; bestD = dist;
            }
            return best;
        }

        private static void Hit(ArcadeDirector dir, ArcadeScheduled o, ArcadeSimRun run, ref int combo)
        {
            o.resolved = true;
            float mult = Math.Min(1f + combo * .1f, 4f);
            run.score += (int)Math.Round(ArcadeSpecs.Get(o.type).baseScore * mult);
            combo++;
            run.smashed++;
            if (!o.isFrenzyBonus) run.perType[(int)o.type]++;
            if (combo > run.maxCombo) run.maxCombo = combo;
        }
    }
}
