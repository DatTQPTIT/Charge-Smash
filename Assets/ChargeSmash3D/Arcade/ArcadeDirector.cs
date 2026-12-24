using System;
using System.Collections.Generic;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ARCADE MODE "CONTROLLED RANDOMNESS"  -  AI Director (port of the design doc, section 6)
    //  Pure C#, no UnityEngine dependency, so it can be simulated and unit-tested headless.
    // ======================================================================================

    public enum ArcadeObjectType
    {
        Soft,    // Qua Tao    30 %
        Medium,  // Ong Bo     50 %
        Hard,    // Khoi Gach  70 %
        Frenzy,  // Pin Vang   30 %  -> FEVER FRENZY 8 s
        Freeze,  // Tu Bang    50 %  -> SLOW-MO 6 s
        Hazard   // Pin No      0 %  -> dodge it (+200), hit it = capacitor blows, 1.2 s paralysis
    }

    /// <summary>Static data of one object type (doc, section 3.2).</summary>
    public sealed class ArcadeObjectSpec
    {
        public ArcadeObjectType type;
        public string name;      // shown on the HUD
        public float powerReq;   // 0..1 energy needed to break it
        public string label;     // tag above the object
        public int baseScore;    // points before the multiplier (Hazard: bonus for dodging)
        public bool isFrenzy, isFreeze, isHazard;
    }

    public static class ArcadeSpecs
    {
        private static readonly ArcadeObjectSpec[] all =
        {
            new ArcadeObjectSpec { type = ArcadeObjectType.Soft,   name = "HOA QUẢ",   powerReq = .30f, label = "30%",  baseScore = 120 },
            new ArcadeObjectSpec { type = ArcadeObjectType.Medium, name = "LON",    powerReq = .50f, label = "50%",  baseScore = 300 },
            new ArcadeObjectSpec { type = ArcadeObjectType.Hard,   name = "ĐÁ QUÝ", powerReq = .70f, label = "70%",  baseScore = 650 },
            new ArcadeObjectSpec { type = ArcadeObjectType.Frenzy, name = "PIN VÀNG",  powerReq = .30f, label = "FEVER", baseScore = 300, isFrenzy = true },
            new ArcadeObjectSpec { type = ArcadeObjectType.Freeze, name = "TỤ BĂNG",   powerReq = .50f, label = "SLOW",  baseScore = 250, isFreeze = true },
            new ArcadeObjectSpec { type = ArcadeObjectType.Hazard, name = "PIN NỔ",    powerReq = 0f,   label = "NÉ RA", baseScore = 200, isHazard = true }
        };

        public static ArcadeObjectSpec Get(ArcadeObjectType type) => all[(int)type];
        public static int Count => all.Length;
    }

    /// <summary>RC-circuit maths of lesson 1:  u(t) = U0 (1 - e^(-t/tau)).</summary>
    public static class ArcadeRc
    {
        public static float Voltage(float heldSeconds, float tau) => 1f - (float)Math.Exp(-Math.Max(0f, heldSeconds) / Math.Max(.01f, tau));

        /// <summary>t = -tau * ln(1 - Utarget/U0). Utarget must be below 1.</summary>
        public static float ChargeTime(float target, float tau) => -tau * (float)Math.Log(1.0 - Math.Min(.9999f, Math.Max(0f, target)));
    }

    /// <summary>Golden invariant (pillar A):  dBeat = B(i) - B(i-1)  >=  HoldTime(object i) + Buffer.</summary>
    public static class ArcadeInvariant
    {
        /// <summary>Minimum safe distance in beats BEFORE an object of this type (doc: 1.1 / 1.7 / 2.6).</summary>
public static float MinSafeGapBeats(ArcadeObjectType type, float tau, float bpm, float pace = 1f)
        {
            ArcadeObjectSpec spec = ArcadeSpecs.Get(type);
            if (spec.isHazard) return 0f; // nothing to charge: you only have to keep your hands off
            // charge time + (rise + hold + drop) of the hammer + a small buffer, converted to beats at the current belt pace
            float seconds = ArcadeRc.ChargeTime(spec.powerReq, tau) + ArcadeTiming.CycleSeconds(spec.powerReq) + .35f;
            return seconds / (60f / bpm) * pace;
        }
    }

    /// <summary>One object placed on the belt by the director.</summary>
    public sealed class ArcadeScheduled
    {
        public int id;
        public ArcadeObjectType type;
        public double spawnBeat;       // beat at which it appears on the belt
        public double hitBeat;         // beat at which it reaches the hammer
        public bool isFrenzyBonus;     // golden bonus object of the fever stream
        public bool resolved;          // doc: _state === 'resolved'
        public bool spawned;           // a visual exists for it (set by the game)
        public string pattern;         // pattern that created it
    }

    public sealed class ArcadePatternItem
    {
        public ArcadeObjectType type;
        public float gap;              // beats after the previous object
        public bool fixedGap;          // level patterns: keep this gap even if it is too tight (a decision for the player)
        public ArcadePatternItem(ArcadeObjectType type, float gap) { this.type = type; this.gap = gap; }
    }

    public sealed class ArcadePattern
    {
        public string name;
        public float minIntensity;
        public float maxIntensity;     // 0 = no upper limit (same as the doc's "!p.maxIntensity")
        public bool intentionalTradeoff; // breaks the golden invariant on purpose (a decision for the player)
        public List<ArcadePatternItem> items = new List<ArcadePatternItem>();
    }

    public sealed class ArcadeDirectorSettings
    {
        public float bpm = 120f;
        public float travelBeats = 4.6f;         // T0
        public float tau = .9f;
        public float firstHitBeat = 1.5f;        // doc: lastHitBeat = 1.5
        public float minGapBeats = 1.4f;         // doc: Math.max(1.4, gap)
        public float lookAheadBeats = 8f;
        public float feverSeconds = 8f;
        public float feverFirstOffsetBeats = .4f;
        public float feverObjectGapBeats = .65f;
        public int feverBurstCount = 8;
        public float feverRestBeats = 1.8f;
        public float overheatPushBackBeats = 2.5f;
        public float cleanupBeats = 1.2f;
        public int seed = -1;                    // -1 = random every session
        public float CrotchetSeconds => 60f / bpm;

        // ---- level mode (see ArcadeLevels) ----
        /// <summary>Only these object types are scheduled (null = every type, the endless Arcade).</summary>
        public ArcadeObjectType[] allowedTypes;
        /// <summary>True = the director schedules nothing by itself (tutorial steps place objects with AddManual).</summary>
        public bool manualSpawn;
        /// <summary>&gt; 0: one object every N real seconds (tutorial practice), instead of the pattern library.</summary>
        public float fixedGapSeconds;
        /// <summary>Added to the intensity curve (harder levels start further up the curve).</summary>
        public float intensityBias;
        /// <summary>Belt pace at a given session time. Null = ArcadeTiming.Pace.</summary>
        public Func<double, float> paceFn;
        /// <summary>Level patterns (ArcadeLevelDef.waves). Null = the endless Arcade pattern library.</summary>
        public List<ArcadePattern> levelWaves;
        /// <summary>Patterns with a special object: the first one after specialFirst seconds, then one every specialEvery seconds.</summary>
        public List<ArcadePattern> levelSpecials;
        public float specialFirst = 8f, specialEvery = 22f;
        /// <summary>Levels: safe gaps are multiplied by this (1 = just enough time).</summary>
        public float spacing = 1f;
        public float PaceAt(double sec) => paceFn != null ? paceFn(sec) : ArcadeTiming.Pace(sec);
    }

    public sealed class ArcadeDirector
    {
        public readonly ArcadeDirectorSettings settings;
        public readonly List<ArcadePattern> patterns = new List<ArcadePattern>();
        public readonly List<ArcadeScheduled> activeObjects = new List<ArcadeScheduled>();

        public double elapsedSec;
        public float feverTimer;
        public float freezeTimer;
        public double lastHitBeat;
        public string currentPatternName = "Khởi động";
        public int totalScheduled;     // regular objects
        public int totalFrenzyBonus;   // golden fever objects

        private int nextObjId = 1000;
        private Random rng;
        private int lastWave = -1, specialIndex;
        private double nextSpecialSec;
        private double curBeat;
        private readonly List<ArcadeScheduled> removed = new List<ArcadeScheduled>();

        public bool IsFever => feverTimer > 0f;
        public bool IsFreeze => freezeTimer > 0f;

        public ArcadeDirector(ArcadeDirectorSettings settings = null)
        {
            this.settings = settings ?? new ArcadeDirectorSettings();
            BuildPatterns();
            Reset();
        }

        public void Reset()
        {
            elapsedSec = 0;
            feverTimer = 0;
            freezeTimer = 0;
            lastHitBeat = settings.firstHitBeat;
            activeObjects.Clear();
            removed.Clear();
            currentPatternName = "Khởi động";
            totalScheduled = 0;
            totalFrenzyBonus = 0;
            nextObjId = 1000;
            rng = settings.seed >= 0 ? new Random(settings.seed) : new Random();
            lastWave = -1;
            specialIndex = 0;
            nextSpecialSec = settings.specialFirst;
        }

        // ---------------------------------------------------------------- pattern library (doc, section 4.1)
        private static ArcadePattern P(string name, float min, float max, bool tradeoff, params ArcadePatternItem[] items)
        {
            ArcadePattern p = new ArcadePattern { name = name, minIntensity = min, maxIntensity = max, intentionalTradeoff = tradeoff };
            p.items.AddRange(items);
            return p;
        }

        private static ArcadePatternItem I(ArcadeObjectType t, float gap) => new ArcadePatternItem(t, gap);

        private void BuildPatterns()
        {
            const ArcadeObjectType Soft = ArcadeObjectType.Soft, Medium = ArcadeObjectType.Medium, Hard = ArcadeObjectType.Hard;
            const ArcadeObjectType Frenzy = ArcadeObjectType.Frenzy, Freeze = ArcadeObjectType.Freeze, Hazard = ArcadeObjectType.Hazard;
            patterns.Clear();

            // Soft = hoa qua 30 %, Medium = lon 50 %, Hard = da quy 70 %.
            // Patterns that are NOT a trade-off get their gaps raised automatically (see SpawnNextWave) so that every
            // object can be charged, swung and landed in time. Trade-off patterns keep tight gaps on purpose:
            // the player cannot hit everything and has to choose which object is worth it.

            // ---- Phase 1 (first ~12 s): slow belt, one object at a time, learn how the capacitor works ----
            patterns.Add(P("Làm quen: một quả", 0f, .16f, false, I(Soft, 2.0f)));
            patterns.Add(P("Làm quen: hai quả", 0f, .16f, false, I(Soft, 3.2f), I(Soft, 3.2f)));
            patterns.Add(P("Làm quen: quả rồi lon", .05f, .30f, false, I(Soft, 3.2f), I(Medium, 3.4f)));

            // ---- Phase 2 (~12 - 40 s): all three kinds, still room for every object ----
            patterns.Add(P("Nhịp 3 cấp (Quả → Lon → Đá quý)", .12f, .45f, false, I(Soft, 2.4f), I(Medium, 2.6f), I(Hard, 3.0f)));
            patterns.Add(P("Song lon", .12f, .45f, false, I(Medium, 2.6f), I(Medium, 2.6f)));
            patterns.Add(P("Tam tấu rộn rã", .12f, .45f, false, I(Soft, 2.2f), I(Medium, 2.4f), I(Soft, 2.2f)));
            patterns.Add(P("Đá quý lẻ", .14f, .45f, false, I(Hard, 3.0f)));

            // ---- Phase 3 (~40 - 80 s): trade-offs and traps, the belt keeps getting faster ----
            patterns.Add(P("💡 ĐÁNH ĐỔI: Thả quả bắt đá", .30f, 0f, true, I(Soft, 2.4f), I(Hard, 1.5f)));
            patterns.Add(P("💡 ĐÁNH ĐỔI: Nhịn lon ăn đá", .30f, 0f, true, I(Medium, 2.4f), I(Hard, 1.6f)));
            patterns.Add(P("💡 ĐÁNH ĐỔI: Hai quả sát nhau", .30f, 0f, true, I(Soft, 2.4f), I(Soft, 1.5f), I(Medium, 1.9f)));
            patterns.Add(P("⚠️ BẪY CÁM DỖ: Pin Nổ che Pin Vàng", .30f, 0f, false, I(Hazard, 2.4f), I(Frenzy, 1.5f)));
            patterns.Add(P("❄️ TỤ BĂNG CỨU NGUY (Slow-mo 6s)", .25f, 0f, true, I(Freeze, 2.4f), I(Hard, 2.0f)));

            // ---- Phase 4 (~80 - 120 s): score storm ----
            patterns.Add(P("🔥 CAO TRÀO: Tam tấu cân não", .60f, 0f, true, I(Soft, 2.2f), I(Hard, 1.4f), I(Frenzy, 2.2f)));
            patterns.Add(P("🔥 CAO TRÀO: Bẫy kẹp", .60f, 0f, false, I(Medium, 2.2f), I(Hazard, 1.8f), I(Hard, 1.8f)));
            patterns.Add(P("🔥 CAO TRÀO: Song đá quý", .60f, 0f, false, I(Hard, 2.6f), I(Hard, 2.8f)));
            patterns.Add(P("⚡ TỨ TẤU TỐC ĐỘ", .75f, 0f, true, I(Soft, 2.0f), I(Soft, 1.8f), I(Medium, 2.2f), I(Hard, 2.8f)));
        }


        /// <summary>I(t) in [0,1]: 0.1 → 0.35 (0-25 s), 0.35 → 0.70 (25-75 s), 0.70 → 1.0 (75-120 s).</summary>
        public double GetIntensity()
        {
            if (settings.intensityBias != 0f) return Math.Min(1.0, Math.Max(0.0, BaseIntensity() + settings.intensityBias));
            return BaseIntensity();
        }

        private double BaseIntensity()
        {
            if (elapsedSec < 12) return .04 + (elapsedSec / 12) * .08;
            if (elapsedSec < 40) return .12 + ((elapsedSec - 12) / 28) * .28;
            if (elapsedSec < 80) return .40 + ((elapsedSec - 40) / 40) * .30;
            return .70 + Math.Min(.30, ((elapsedSec - 80) / 40) * .30);
        }

        // ---------------------------------------------------------------- main loop
        /// <param name="dtSec">real seconds since the last call (drives intensity, fever and freeze timers)</param>
        /// <param name="songBeat">current (possibly slow-mo scaled) song position in beats</param>
        public void Update(double dtSec, double songBeat)
        {
            elapsedSec += dtSec;
            curBeat = songBeat;

            if (feverTimer > 0f)
            {
                feverTimer -= (float)dtSec;
                if (feverTimer <= 0f)
                {
                    feverTimer = 0f;
                    // clear the left-over golden objects so nothing piles up after the fever
                    RemoveWhere(o => o.isFrenzyBonus && !o.resolved);
                    lastHitBeat = songBeat + settings.feverRestBeats;
                }
            }
            if (freezeTimer > 0f) freezeTimer = Math.Max(0f, freezeTimer - (float)dtSec);

            // always keep the next 8 beats scheduled
            int guard = 0;
            while (!settings.manualSpawn && lastHitBeat < songBeat + settings.lookAheadBeats && guard++ < 64)
            {
                if (feverTimer > 0f) SpawnFrenzyObject();
                else if (settings.fixedGapSeconds > 0f) SpawnFixedGap();
                else SpawnNextWave();
            }

            // forget what has long gone past the hammer
            RemoveWhere(o => o.resolved || songBeat > o.hitBeat + settings.cleanupBeats, true);
        }

        private bool Allowed(ArcadeObjectType t)
        {
            if (settings.allowedTypes == null) return true;
            return Array.IndexOf(settings.allowedTypes, t) >= 0;
        }

        private bool PatternAllowed(ArcadePattern p)
        {
            if (settings.allowedTypes == null) return true;
            foreach (ArcadePatternItem it in p.items) if (!Allowed(it.type)) return false;
            return true;
        }

        private ArcadeObjectType RandomAllowed()
        {
            ArcadeObjectType[] a = settings.allowedTypes;
            if (a == null || a.Length == 0) return ArcadeObjectType.Soft;
            return a[rng.Next(a.Length)];
        }

        /// <summary>Tutorial practice: one object every fixedGapSeconds of real time.</summary>
        private void SpawnFixedGap()
        {
            double nowPace = settings.PaceAt(elapsedSec);
            double gap = settings.fixedGapSeconds * nowPace / settings.CrotchetSeconds;
            AddScheduled(RandomAllowed(), lastHitBeat + Math.Max(settings.minGapBeats, gap), "Luyện tập");
        }

        /// <summary>Places one object by hand (tutorial). hitBeat = the beat at which it reaches the hammer.</summary>
        public ArcadeScheduled AddManual(ArcadeObjectType type, double hitBeat)
        {
            ArcadeScheduled s = AddScheduled(type, hitBeat, "Hướng dẫn");
            s.spawnBeat = Math.Min(s.spawnBeat, curBeat); // visible at once
            return s;
        }

        private ArcadeScheduled AddScheduled(ArcadeObjectType type, double hitBeat, string pattern)
        {
            ArcadeScheduled s = new ArcadeScheduled
            {
                id = ++nextObjId,
                type = type,
                spawnBeat = hitBeat - settings.travelBeats,
                hitBeat = hitBeat,
                pattern = pattern
            };
            activeObjects.Add(s);
            totalScheduled++;
            lastHitBeat = Math.Max(lastHitBeat, hitBeat);
            return s;
        }

        /// <summary>Removes every object that has not been resolved yet (tutorial step changes).</summary>
        public void ClearPending()
        {
            RemoveWhere(o => !o.resolved);
            lastHitBeat = curBeat;
        }

        /// <summary>Restarts the schedule from the given beat (after a tutorial pause).</summary>
        public void RestartScheduleAt(double songBeat)
        {
            curBeat = songBeat;
            // the next object enters at the far end of the belt, not half-way along it
            lastHitBeat = Math.Max(lastHitBeat, songBeat + settings.travelBeats - settings.minGapBeats);
        }

        // ---------------------------------------------------------------- level patterns
        /// <summary>One pattern of the current level. Specials are on a clock, so every run of a level gets the same number of them.</summary>
        private void SpawnLevelWave()
        {
            double pace = settings.PaceAt(elapsedSec);
            double arrivalSec = elapsedSec + Math.Max(0.0, (lastHitBeat - curBeat) * settings.CrotchetSeconds / pace);
            ArcadePattern pat;
            if (settings.levelSpecials != null && settings.levelSpecials.Count > 0 && arrivalSec >= nextSpecialSec)
            {
                pat = settings.levelSpecials[specialIndex % settings.levelSpecials.Count];
                specialIndex++;
                nextSpecialSec = arrivalSec + settings.specialEvery;
            }
            else
            {
                int n = settings.levelWaves.Count;
                int i = rng.Next(n);
                if (n > 1 && i == lastWave) i = (i + 1 + rng.Next(n - 1)) % n;
                lastWave = i;
                pat = settings.levelWaves[i];
            }
            currentPatternName = pat.name;

            float carried = 0f; // beats since the last object that has to be hit
            foreach (ArcadePatternItem it in pat.items)
            {
                float gap = Math.Max(settings.minGapBeats, it.gap);
                if (ArcadeSpecs.Get(it.type).isHazard) carried += gap;
                else
                {
                    if (!it.fixedGap)
                    {
                        double secondsAhead = Math.Max(0.0, (lastHitBeat + gap - curBeat) * settings.CrotchetSeconds / pace);
                        float safe = ArcadeInvariant.MinSafeGapBeats(it.type, settings.tau, settings.bpm, settings.PaceAt(elapsedSec + secondsAhead));
                        gap = Math.Max(gap, safe * settings.spacing - carried);
                    }
                    carried = 0f;
                }
                AddScheduled(it.type, lastHitBeat + gap, pat.name);
            }
        }

        private void SpawnNextWave()
        {
            if (settings.levelWaves != null && settings.levelWaves.Count > 0) { SpawnLevelWave(); return; }
            double intensity = GetIntensity();
            List<ArcadePattern> valid = patterns.FindAll(p => PatternAllowed(p) && p.minIntensity <= intensity && (p.maxIntensity <= 0f || p.maxIntensity >= intensity));
            ArcadePattern pat;
            if (valid.Count > 0) pat = valid[rng.Next(valid.Count)];
            else if (settings.allowedTypes != null)
            {
                // nothing in the library fits this level: a short safe pattern made from the allowed types
                pat = new ArcadePattern { name = "Level: ngẫu nhiên" };
                int n = 1 + rng.Next(2);
                for (int i = 0; i < n; i++) pat.items.Add(new ArcadePatternItem(RandomAllowed(), 2.2f + (float)rng.NextDouble() * .9f));
            }
            else pat = patterns[0];
            currentPatternName = pat.name;

            float carried = 0f; // beats since the last object that has to be hit (a Pin No is only dodged)
            foreach (ArcadePatternItem it in pat.items)
            {
                float gap = Math.Max(settings.minGapBeats, it.gap);
                ArcadeObjectSpec spec = ArcadeSpecs.Get(it.type);
                if (spec.isHazard) carried += gap;
                else
                {
                    if (!pat.intentionalTradeoff)
                    {
                        // safe pattern: leave enough time to charge, swing and land before this object arrives
                        double nowPace = settings.PaceAt(elapsedSec);
                        double secondsAhead = Math.Max(0.0, (lastHitBeat + gap - curBeat) * settings.CrotchetSeconds / nowPace);
                        float pace = settings.PaceAt(elapsedSec + secondsAhead);
                        float safe = ArcadeInvariant.MinSafeGapBeats(it.type, settings.tau, settings.bpm, pace);
                        gap = Math.Max(gap, safe - carried);
                    }
                    carried = 0f;
                }
                double hitBeat = lastHitBeat + gap;
                activeObjects.Add(new ArcadeScheduled
                {
                    id = ++nextObjId,
                    type = it.type,
                    spawnBeat = hitBeat - settings.travelBeats,
                    hitBeat = hitBeat,
                    pattern = pat.name
                });
                totalScheduled++;
                lastHitBeat = hitBeat;
            }
        }


        private void SpawnFrenzyObject()
        {
            double hitBeat = lastHitBeat + settings.feverObjectGapBeats;
            activeObjects.Add(new ArcadeScheduled
            {
                id = ++nextObjId,
                type = ArcadeObjectType.Soft,
                isFrenzyBonus = true,
                spawnBeat = hitBeat - settings.travelBeats,
                hitBeat = hitBeat,
                pattern = "FEVER FRENZY"
            });
            totalFrenzyBonus++;
            lastHitBeat = hitBeat;
        }

        // ---------------------------------------------------------------- buffs
        /// <summary>Instant fever stream (doc, section 5.1): wipe far objects, then fill the belt with golden ones.</summary>
        public void TriggerFever(double songBeat)
        {
            feverTimer = settings.feverSeconds;
            RemoveWhere(o => !o.resolved && o.hitBeat > songBeat);       // far pending objects disappear
            lastHitBeat = songBeat + settings.feverFirstOffsetBeats;
            for (int i = 0; i < settings.feverBurstCount; i++) SpawnFrenzyObject();
        }

        public void TriggerFreeze(float seconds = 6f) { freezeTimer = seconds; }

        /// <summary>
        /// Thermal overcharge recovery (doc, section 3.3): everything that is not on the belt yet is pushed back
        /// so the player gets a fair recovery window.
        /// </summary>
        public void PushBackUpcoming(double songBeat)
        {
            float push = settings.overheatPushBackBeats;
            foreach (ArcadeScheduled o in activeObjects)
            {
                if (o.resolved || o.spawned || o.spawnBeat <= songBeat) continue;
                o.spawnBeat += push;
                o.hitBeat += push;
            }
            lastHitBeat += push;
        }

        // ---------------------------------------------------------------- helpers
        private void RemoveWhere(Predicate<ArcadeScheduled> match, bool silent = false)
        {
            for (int i = activeObjects.Count - 1; i >= 0; i--)
            {
                ArcadeScheduled o = activeObjects[i];
                if (!match(o)) continue;
                activeObjects.RemoveAt(i);
                if (!silent) removed.Add(o);
            }
        }

        /// <summary>Objects the director deleted on purpose (fever wipe). The game destroys their visuals.</summary>
        public List<ArcadeScheduled> TakeRemoved()
        {
            List<ArcadeScheduled> copy = new List<ArcadeScheduled>(removed);
            removed.Clear();
            return copy;
        }

        public ArcadeScheduled FindNextBigger(double afterHitBeat, float powerReq)
        {
            ArcadeScheduled best = null;
            foreach (ArcadeScheduled o in activeObjects)
            {
                if (o.resolved || o.hitBeat <= afterHitBeat) continue;
                ArcadeObjectSpec s = ArcadeSpecs.Get(o.type);
                if (s.isHazard || s.powerReq <= powerReq + .001f) continue;
                if (best == null || o.hitBeat < best.hitBeat) best = o;
            }
            return best;
        }

        // ---------------------------------------------------------------- validation / simulation
        public sealed class ValidationLine
        {
            public string pattern;
            public int step;
            public float gap, required;
            public bool allowed;
            public override string ToString() => $"{pattern} [bước {step + 1}] khoảng cách {gap:0.0} beat < yêu cầu {required:0.00} beat" + (allowed ? "  (ĐÁNH ĐỔI có chủ ý)" : "  (VI PHẠM)");
        }

        /// <summary>Lists every step that is closer than the golden invariant allows.</summary>
public List<ValidationLine> ValidateInvariant()
        {
            const float tolerance = .05f; // the doc rounds its minimums (2.15 + 0.45 = 2.6)
            List<ValidationLine> lines = new List<ValidationLine>();
            foreach (ArcadePattern p in patterns)
            {
                float carried = 0f; // beats since the last object that has to be hit (a Pin No is only dodged, so it does not reset the clock)
                for (int i = 0; i < p.items.Count; i++)
                {
                    float gap = Math.Max(settings.minGapBeats, p.items[i].gap);
                    ArcadeObjectType type = p.items[i].type;
                    if (ArcadeSpecs.Get(type).isHazard) { carried += gap; continue; }
                    gap += carried;
                    carried = 0f;
                    // slow-mo halves belt speed, so the same beat gap after a Tu Bang is twice as long in real time
                    if (i > 0 && p.items[i - 1].type == ArcadeObjectType.Freeze) gap *= 2f;
                    float required = ArcadeInvariant.MinSafeGapBeats(type, settings.tau, settings.bpm);
                    if (gap + tolerance >= required) continue;
                    lines.Add(new ValidationLine { pattern = p.name, step = i, gap = gap, required = required, allowed = p.intentionalTradeoff });
                }
            }
            return lines;
        }

        public sealed class SimulationResult
        {
            public int totalObjects, minVisible, maxVisible;
            public double avgVisible;
            public int[] perType = new int[6];
            public readonly Dictionary<string, int> perPattern = new Dictionary<string, int>();
        }

        /// <summary>Plays the schedule for a whole session with a bot that never triggers fever (doc, section 5.2 telemetry).</summary>
public static SimulationResult Simulate(int seed, float sessionSeconds = 120f, float fps = 60f)
        {
            ArcadeDirectorSettings s = new ArcadeDirectorSettings { seed = seed };
            ArcadeDirector d = new ArcadeDirector(s);
            SimulationResult r = new SimulationResult { minVisible = int.MaxValue };
            double dt = 1.0 / fps;
            double songBeat = -(s.travelBeats - (s.firstHitBeat + 2.0)); // same lead-in as the game: first object appears at the belt start
            double visibleSum = 0, time = 0;
            HashSet<int> counted = new HashSet<int>();
            while (time < sessionSeconds)
            {
                d.Update(dt, songBeat);
                int visible = 0;
                foreach (ArcadeScheduled o in d.activeObjects)
                {
                    // on the belt = between the spawn point and the hammer (doc 5.2: T0 = 4.6 beats)
                    if (songBeat >= o.spawnBeat && songBeat <= o.hitBeat)
                    {
                        visible++;
                        if (counted.Add(o.id))
                        {
                            r.totalObjects++;
                            r.perType[(int)o.type]++;
                            int c;
                            r.perPattern.TryGetValue(o.pattern, out c);
                            r.perPattern[o.pattern] = c + 1;
                        }
                    }
                }
                if (time > s.travelBeats * s.CrotchetSeconds) // ignore the start-up ramp
                {
                    r.minVisible = Math.Min(r.minVisible, visible);
                    r.maxVisible = Math.Max(r.maxVisible, visible);
                    visibleSum += visible * dt;
                }
                songBeat += dt / s.CrotchetSeconds;
                time += dt;
            }
            double measured = sessionSeconds - s.travelBeats * s.CrotchetSeconds;
            r.avgVisible = visibleSum / Math.Max(.001, measured);
            if (r.minVisible == int.MaxValue) r.minVisible = 0;
            return r;
        }
    }
}
