using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  CHARGE & SMASH  -  ARCADE ("ARCADE") MODE  -  "Controlled Randomness"
    //
    //  * 120 s session, no lives, no early game over, skipping an object is free.
    //  * Hold F: the capacitor charges along u(t) = 1 - e^(-t/tau), tau = 0.9 s.
    //    Release F: the energy moves into the hammer.  Press J: the hammer drops.
    //  * Combo multiplier up to x4.0.
    //  * Holding 100 % for more than 5.5 s overheats the capacitor: 1.2 s paralysis, combo reset,
    //    and the AI Director pushes the next objects back by 2.5 beats.
    //  * Objects: Tao 30 % / Bo 50 % / Gach 70 % / Pin Vang (FEVER 8 s) / Tu Bang (SLOW-MO 6 s) / Pin No (dodge it).
    //  * The schedule comes from ArcadeDirector: pattern library + golden invariant + dynamic intensity.
    // ======================================================================================
    public sealed partial class ArcadeGame : MonoBehaviour
    {
        // ---- scene references (copied from the 3D scene by the Arcade scene builder) ----
        [Header("Scene references")]
        public Transform hammerPivot;
        public Transform motorWheel;
        public Transform capacitorLamp;
        public Transform[] capacitorLeds;
        public ChargeSmash3DChargeElectricity chargeElectricity;
        public Transform[] beltSlats;
        [Tooltip("0 = Tao, 1 = Ong Bo, 2 = Khoi Gach. The other item types are built from primitives.")]
        public GameObject[] itemPrefabs;
        public GameObject fragmentPrefab;
        public GameObject overchargeEffectPrefab;
        public Transform spawnedItemsRoot;
        public GameObject editPreview;
        public Text scoreText;
        public Text comboText;
        public Text feedbackText;
        public GameObject gameOverPanel;
        public Text finalScoreText;

        // ---- session ----
        [Header("Session")]
        public float sessionSeconds = 120f;
        [Tooltip("Pause before the belt starts, in seconds.")]
        public float startDelaySeconds = .6f;

        // ---- rhythm ----
        [Header("Rhythm (doc 5.2: 120 BPM, T0 = 4.6 beats = 2.3 s)")]
        public float bpm = 120f;
        public float travelBeats = 4.6f;

        // ---- RC circuit ----
        [Header("RC circuit (doc 3: u(t) = U0 (1 - e^(-t/tau)), tau = 0.9 s)")]
        public float tau = .9f;
        [Tooltip("The voltage counts as 100 % from this level on (u(t) never reaches 1.0 exactly).")]
        [Range(.9f, .999f)] public float fullThreshold = .99f;
        [Tooltip("Seconds at 100 % before the capacitor blows (thermal overcharge).")]
        public float thermalSeconds = 5.5f;
        [Tooltip("Input lock after an explosion (thermal overcharge or hitting a Pin No).")]
        public float paralysisSeconds = 1.2f;
        public float transferSeconds = .3f;
        [Tooltip("Energy tolerance in percent points (0 = exact, as in the design doc).")]
        public int energyForgivenessPercent = 0;

        // ---- scoring ----
        [Header("Scoring (doc 1.1: multiplier up to x4.0)")]
        public float comboStep = .1f;
        public float multiplierMax = 4f;

        // ---- buffs ----
        [Header("Buffs")]
        public float feverSeconds = 8f;
        public float freezeSeconds = 6f;
        [Range(.1f, 1f)] public float freezeSpeed = .5f;
        [Tooltip("During fever a J press hits the closest object within this distance of the hammer.")]
        public float feverReach = 2.2f;

        // ---- AI director ----
        [Header("AI Director")]
        [Tooltip("-1 = a different schedule every session. Any other value gives a repeatable session.")]
        public int directorSeed = -1;
        public float overheatPushBackBeats = 2.5f;
        public bool showPatternName = true;

        // ---- hammer / feel ----
        [Header("Hammer & feel")]
        public float strikeHalfWidth = 1.1f;
        public float hammerRestAngle = -48f;
        public float hammerMaxRaiseAngle = 180f;
        public float hammerDropSeconds = .05f;
        public bool showEnergyTags = true;
        public bool feedbackSounds = true;
        public float shakeStrength = 1f;

        // automation hooks (tests / auto-pilot)
        [HideInInspector] public bool debugChargeHeld;
        [HideInInspector] public bool debugSmashQueued;

        // ---- layout of the 3D scene (same values as the level mode) ----
        private const float SpawnX = 8.1f;
        private const float HammerX = -2.8f;
        private const float ExitX = -4.4f;
        private const float ObjectY = -0.34f;
        private const float FeverRaiseAngle = 110f;
        private const float FeverSlamSeconds = .07f;
        private const float BatteryInnerBottom = 6f;
        private const float BatteryInnerHeight = 294f;

        public enum Phase { Idle, Charging, Transferring, Armed, Dropping, Locked }

        // ---- public read-only state (HUD, tests, auto-pilot) ----
        public Phase CurrentPhase => phase;
        public ArcadeDirector Director => director;
        public double SongBeat => songBeat;
        public float Energy => energy;
        public float HammerEnergy => hammerEnergy;
        public float SessionElapsed => (float)sessionElapsed;
        public bool IsGameOver => gameOver;
        public int Score => score;
        public int Combo => combo;
        public float UnitsPerBeat => (SpawnX - HammerX) / Mathf.Max(.5f, travelBeats);
        public float Multiplier => Mathf.Min(1f + combo * comboStep, multiplierMax);
        public ArcadeStats Stats => stats;

        public sealed class ArcadeStats
        {
            public int smashed, dodges, strategicSkips, skipped, weakHits, whiffs, hazardHits, overheats, fevers, freezes, feverHits, maxCombo;
            public int regularSpawned, bonusSpawned;
            public int minVisible = int.MaxValue, maxVisible;
            public double visibleTimeSum, visibleTime;
            public double AvgVisible => visibleTime > 0 ? visibleTimeSum / visibleTime : 0;
        }

        private sealed class MovingItem
        {
            public ArcadeScheduled sched;
            public ArcadeObjectSpec spec;
            public GameObject visual;
            public Text tag;
            public bool resolved, cracked, passed;
            public double born;
            public Vector3 baseScale = Vector3.one;
            public float zoom = 1f;
        }

        private sealed class Popup
        {
            public Text text;
            public double start;
            public Vector2 from;
        }

        private Phase phase = Phase.Idle;
        private ArcadeDirector director;
        private readonly List<MovingItem> items = new List<MovingItem>();
        private readonly List<Popup> popups = new List<Popup>();
        private readonly ArcadeStats stats = new ArcadeStats();

        private double startAt;
        private double sessionElapsed;
        private double songBeat;
        private double feedbackUntil, transferStart, dropStart, lockUntil, gameOverAt, reboundStart = -1, feverSlamStart = -1;
        private float heldSeconds, energy, hammerEnergy, fullTimer;
        private float dropFromAngle, overFlash, reboundStrength, shakeAmount, flashAlpha;
        private int score, combo, lastThresholdTier = -1, feverHitsThisFever;
        private bool gameOver, wasFever, wasFreeze, began, prevDebugCharge;
        private MovingItem pendingTarget;
        private double pendingBeatOffset = double.NaN;
        private Camera cam;
        private Vector3 cameraBasePosition;
        private Font hudFont;
        private Material templateMaterial;

        private AudioSource sfx, chargeHum;
        // all sound clips are synthesised by ArcadeAudio

        private Renderer zoneRenderer;
        private Color zoneBaseColor, zoneBaseEmission;
        private Vector3 zoneBaseScale = Vector3.one;

        // runtime HUD
        private RectTransform tagRoot, batteryFill, timeBarFill;
        private Image batteryFillImage, flashImage, feverTint, freezeTint;
        private Text batteryPercentText, batteryStateText, feverText, freezeText, timeText, timeLabel, patternText;
        private readonly List<Text> tickLabels = new List<Text>();

        private static readonly float[] Thresholds = { .30f, .50f, .70f };

        private double Crotchet => 60.0 / Mathf.Max(30f, bpm);
        private double Now => Time.timeAsDouble;
        private bool FeverActive => director != null && director.IsFever;
        private bool FreezeActive => director != null && director.IsFreeze;

        // ================================================================ lifecycle
        private void Start()
        {
            if (editPreview != null) editPreview.SetActive(false);
            Time.timeScale = 1f;

            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            chargeHum = gameObject.AddComponent<AudioSource>();
            // the charging buzz clip is assigned by ArcadeAudio once it has been synthesised
            chargeHum.loop = true;
            chargeHum.playOnAwake = false;
            chargeHum.volume = 0f;
            // (the old sine-wave beeps were removed: see ArcadeAudio)

            cam = Camera.main;
            if (cam != null) cameraBasePosition = cam.transform.position;
            GameObject zone = GameObject.Find("Hammer Strike Zone Circle");
            if (zone != null)
            {
                zoneRenderer = zone.GetComponent<Renderer>();
                zoneBaseScale = zone.transform.localScale * (strikeHalfWidth * 2f / 1.45f);
                zone.transform.localScale = zoneBaseScale;
                if (zoneRenderer != null)
                {
                    zoneBaseColor = zoneRenderer.material.GetColor("_BaseColor");
                    zoneBaseEmission = zoneRenderer.material.GetColor("_EmissionColor");
                }
            }
            if (itemPrefabs != null)
                foreach (GameObject prefab in itemPrefabs)
                {
                    if (prefab == null) continue;
                    Renderer r = prefab.GetComponentInChildren<Renderer>(true);
                    if (r != null && r.sharedMaterial != null) { templateMaterial = r.sharedMaterial; break; }
                }

            BuildHud();
            InitExtras();
            RestartRound();
            AfterStartExtras();
        }

        public void RestartRound()
        {
            ResetExtras();
            foreach (MovingItem item in items) DestroyItem(item);
            items.Clear();
            foreach (Popup p in popups) if (p.text != null) Destroy(p.text.gameObject);
            popups.Clear();
            pendingTarget = null;
            reboundStart = -1;
            feverSlamStart = -1;
            shakeAmount = 0f;
            flashAlpha = 0f;

            ArcadeDirectorSettings s = new ArcadeDirectorSettings
            {
                bpm = bpm,
                travelBeats = travelBeats,
                tau = tau,
                feverSeconds = feverSeconds,
                overheatPushBackBeats = overheatPushBackBeats,
                seed = directorSeed
            };
            director = new ArcadeDirector(s);
            // The first object appears at the start of the belt the moment the session starts.
            songBeat = -(travelBeats - (s.firstHitBeat + 2.0));
            sessionElapsed = 0;
            startAt = Now + (holdForMenu ? startDelaySeconds : IntroSeconds); // real runs get the ready / 3-2-1 intro
            began = false;

            phase = Phase.Idle;
            energy = hammerEnergy = heldSeconds = fullTimer = 0f;
            lockUntil = 0;
            score = 0;
            combo = 0;
            gameOver = false;
            wasFever = wasFreeze = false;
            overFlash = 0f;
            lastThresholdTier = -1;
            feverHitsThisFever = 0;
            ResetStats();

            if (chargeElectricity != null) chargeElectricity.Stop();
            if (gameOverPanel != null) gameOverPanel.SetActive(false);
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);
            if (freezeTint != null) freezeTint.color = new Color(.3f, .8f, 1f, 0f);
            if (freezeText != null) freezeText.text = "";
            UpdateHammerPose(Now);
            ShowFeedback("GIỮ F ĐỂ SẠC  •  THẢ F ĐỂ CHUYỂN ĐIỆN  •  BẤM J ĐỂ ĐẬP", new Color(1f, .87f, .49f), 3.0);
            UpdateHud();
        }

        private void ResetStats()
        {
            stats.smashed = stats.dodges = stats.strategicSkips = stats.skipped = stats.weakHits = stats.whiffs = 0;
            stats.hazardHits = stats.overheats = stats.fevers = stats.freezes = stats.feverHits = stats.maxCombo = 0;
            stats.regularSpawned = stats.bonusSpawned = 0;
            stats.minVisible = int.MaxValue;
            stats.maxVisible = 0;
            stats.visibleTimeSum = stats.visibleTime = 0;
        }

private void Update()
        {
            double now = Now;

            // Main menu / tutorial: the machine idles behind the menu. In tutorial practice pages the player may charge and smash for real.
            if (holdForMenu)
            {
                startAt = now + startDelaySeconds;
                if (practiceMode)
                {
                    UpdateInput(now);
                    UpdatePhase(now, Time.deltaTime);
                }
                UpdateVisuals(now);
                prevDebugCharge = debugChargeHeld;
                return;
            }

            if (gameOver)
            {
                UpdateHammerPose(now);
                UpdateFeel(now);
                if (EscapePressed()) { ReturnToMenu(); return; }
                if (resultView == null && now > gameOverAt + .7 && AnyRestartPressed()) RestartRound(); // the result popup has its own buttons
                prevDebugCharge = debugChargeHeld;
                return;
            }

            if (EscapePressed()) { ReturnToMenu(); return; }

            if (now < startAt)
            {
                UpdateVisuals(now);
                prevDebugCharge = debugChargeHeld;
                return;
            }
            if (!began) ArcadeTracking.BeginRun(this);
            began = true;

            float dt = Time.deltaTime;
            sessionElapsed += dt;
            if (sessionElapsed >= sessionSeconds)
            {
                sessionElapsed = sessionSeconds;
                EndSession(now);
                return;
            }

            // Slow-mo slows the belt (and the schedule), fever speeds it up. Charging, the clock and the buff timers keep real time.
            songBeat += dt * BeltScale / Crotchet;
            director.Update(dt, songBeat);
            DrainDirectorRemovals();
            SpawnDueItems();
            TrackBuffEdges();

            UpdateItems(now);
            UpdateInput(now);
            UpdatePhase(now, dt);
            UpdateVisuals(now);
            SampleTelemetry(dt);
            prevDebugCharge = debugChargeHeld;
        }

        private void OnDestroy()
        {
            // Rời scene giữa ván -> quit_level. (Tắt app thì SDK đã tự gửi quit_app trước đó.)
            if (began && !gameOver) ArcadeTracking.EndRun(this, "quit_level");
        }

        // ================================================================ session end
        private void EndSession(double now)
        {
            gameOver = true;
            gameOverAt = now;
            PlaySfx(ArcadeAudio.Id.GameOver);
            phase = Phase.Idle;
            foreach (MovingItem item in items) DestroyItem(item);
            items.Clear();
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (chargeHum != null) chargeHum.Stop();
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);

            UpdateTimeHud(); // the clock reads 0:00 behind the result popup
            if (stats.minVisible == int.MaxValue) stats.minVisible = 0;
            int total = stats.regularSpawned;
            string result =
                $"HẾT GIỜ!\nĐIỂM: {score:N0}\nCOMBO CAO NHẤT: {stats.maxCombo}\n" +
                $"ĐẬP VỠ: {stats.smashed}   NÉ PIN NỔ: {stats.dodges}   BỎ QUA CHIẾN THUẬT: {stats.strategicSkips}\n" +
                $"FEVER: {stats.fevers} lần ({stats.feverHits} quả vàng)   SLOW-MO: {stats.freezes} lần   QUÁ NHIỆT: {stats.overheats}\n" +
                $"MẬT ĐỘ: {total} vật   đồng thời min {stats.minVisible} / max {stats.maxVisible} / TB {stats.AvgVisible:0.0}\n" +
                "BẤM F / J HOẶC CLICK ĐỂ CHƠI LẠI";
            if (finalScoreText != null) finalScoreText.text = result + "   |   ESC: MENU";
            if (feedbackText != null) feedbackText.text = "";
            if (gameOverPanel != null) gameOverPanel.SetActive(false); // the old text panel is replaced by the ArcadeResult popup
            int previousHigh = PlayerPrefs.GetInt("ChargeSmash_Arcade_HighScore", 0);
            bool newHigh = score > 0 && score > previousHigh;
            ArcadeTracking.EndRun(this, "complete");
            if (newHigh && PlayerPrefs.GetInt("ChargeSmash_Arcade_HighScore", 0) < score)
            {
                PlayerPrefs.SetInt("ChargeSmash_Arcade_HighScore", score); // safety net if tracking was not active
                PlayerPrefs.Save();
            }
            ShowResult(previousHigh, newHigh);
            Debug.Log($"[Arcade] Session finished. Score {score}, max combo {stats.maxCombo}, objects {total} (+{stats.bonusSpawned} fever), visible min/max/avg {stats.minVisible}/{stats.maxVisible}/{stats.AvgVisible:0.0}, smashed {stats.smashed}, dodges {stats.dodges}, strategic skips {stats.strategicSkips}, fevers {stats.fevers}, freezes {stats.freezes}, overheats {stats.overheats}, hazard hits {stats.hazardHits}.");
        }

        // ================================================================ schedule -> belt
        private void DrainDirectorRemovals()
        {
            List<ArcadeScheduled> removed = director.TakeRemoved();
            if (removed.Count == 0) return;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (!removed.Contains(items[i].sched)) continue;
                DestroyItem(items[i]);
                items.RemoveAt(i);
            }
        }

        private void SpawnDueItems()
        {
            for (int i = 0; i < director.activeObjects.Count; i++)
            {
                ArcadeScheduled s = director.activeObjects[i];
                if (s.spawned || s.resolved || songBeat < s.spawnBeat) continue;
                s.spawned = true;
                SpawnItem(s);
            }
        }

        private void SpawnItem(ArcadeScheduled s)
        {
            ArcadeObjectSpec spec = ArcadeSpecs.Get(s.type);
            GameObject go = null;
            bool usePrefab = !s.isFrenzyBonus && (int)s.type <= 2 && itemPrefabs != null && itemPrefabs.Length > (int)s.type && itemPrefabs[(int)s.type] != null;
            if (usePrefab) go = Instantiate(itemPrefabs[(int)s.type], new Vector3(SpawnX, ObjectY, 0), Quaternion.identity, spawnedItemsRoot);
            else
            {
                go = BuildProceduralItem(s.type, s.isFrenzyBonus);
                go.transform.SetParent(spawnedItemsRoot, false);
                go.transform.position = new Vector3(SpawnX, ObjectY, 0);
            }
            go.name = $"{(s.isFrenzyBonus ? "Fever gold" : "Item")} {s.id} - {spec.type}";

            MovingItem item = new MovingItem { sched = s, spec = spec, visual = go };
            item.born = Now;
            item.baseScale = go.transform.localScale;
            if (!s.isFrenzyBonus && showEnergyTags && tagRoot != null)
            {
                Text tag = MakeText(tagRoot, "Tag", Vector2.zero, new Vector2(140f, 64f), 26, TextAnchor.MiddleCenter, Color.white, hudFont, true);
                RectTransform tr = tag.rectTransform;
                tr.anchorMin = tr.anchorMax = new Vector2(.5f, .5f);
                tr.pivot = new Vector2(.5f, .5f);
                tag.text = TagText(spec);
                item.tag = tag;
            }
            items.Add(item);
            if (s.isFrenzyBonus) stats.bonusSpawned++; else stats.regularSpawned++;
            ArcadeTracking.OnSpawn(s, spec);
        }

        private static string TagText(ArcadeObjectSpec spec)
        {
            int pct = Mathf.RoundToInt(spec.powerReq * 100f);
            if (spec.isHazard) return spec.label;
            if (spec.isFrenzy || spec.isFreeze) return spec.label + "\n" + pct + "%";
            return spec.label;
        }

        private float ItemX(MovingItem item) => HammerX + (float)(item.sched.hitBeat - songBeat) * UnitsPerBeat;

private void UpdateItems(double now)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                MovingItem item = items[i];
                float x = ItemX(item);
                if (item.visual != null)
                {
                    item.visual.transform.position = new Vector3(x, ObjectY, 0);
                    // pop-in when it appears on the belt, and a small swell while it sits in the strike zone
                    float pop = EaseOutBack(Mathf.Clamp01((float)((now - item.born) / .35)));
                    bool inZone = !item.passed && !item.resolved && Mathf.Abs(x - HammerX) <= strikeHalfWidth;
                    item.zoom = Mathf.MoveTowards(item.zoom, inZone ? 1.07f : 1f, Time.deltaTime * 1.2f);
                    float k = pop * item.zoom;
                    if (item.spec.isHazard)
                    {
                        // the bomb breathes: a clear "do not touch" cue
                        float p = 1f + .06f * Mathf.Sin((float)now * 11f);
                        item.visual.transform.localScale = item.baseScale * (p * k);
                    }
                    else
                    {
                        item.visual.transform.localScale = item.baseScale * k;
                        if (item.sched.isFrenzyBonus || item.spec.isFrenzy)
                            item.visual.transform.Rotate(0f, Time.deltaTime * 120f, 0f, Space.World);
                    }
                }

                if (!item.resolved && !item.passed && x < HammerX - strikeHalfWidth)
                {
                    item.passed = true;
                    OnPassedHammer(item);
                }

                if (x < ExitX || item.resolved)
                {
                    item.sched.resolved = true;
                    DestroyItem(item);
                    items.RemoveAt(i);
                }
            }
        }

        private void DestroyItem(MovingItem item)
        {
            if (item.visual != null) Destroy(item.visual);
            if (item.tag != null) Destroy(item.tag.gameObject);
            item.visual = null;
            item.tag = null;
        }

        // An object left the strike zone without being hit.
        private void OnPassedHammer(MovingItem item)
        {
            ArcadeObjectSpec spec = item.spec;
            if (spec.isHazard)
            {
                // dodging a Pin No is rewarded with a flat bonus and never touches the combo
                score += spec.baseScore;
                stats.dodges++;
                ArcadeTracking.ObjectPassed(item.sched, spec, "hazard_dodged", director.GetIntensity(), spec.baseScore);
                PlaySfx(ArcadeAudio.Id.Dodge);
                SpawnPopup($"NÉ ĐƯỢC! +{spec.baseScore}", new Vector3(HammerX, ObjectY, 0f), 1);
                ShowFeedback($"NÉ PIN NỔ!  +{spec.baseScore}", new Color(.75f, .55f, 1f), 1.0);
                UpdateHud();
                return;
            }
            if (item.sched.isFrenzyBonus) return;

            // Skipping costs nothing: no lives, no combo reset.
            stats.skipped++;
            ArcadeScheduled big = null;
            if (!(spec.isFrenzy || spec.isFreeze || spec.powerReq >= .6f || FeverActive) &&
                (phase == Phase.Charging || phase == Phase.Transferring || phase == Phase.Armed))
                big = director.FindNextBigger(item.sched.hitBeat, spec.powerReq);
            if (big == null)
            {
                ArcadeTracking.ObjectPassed(item.sched, spec, phase == Phase.Locked ? "under_penalty" : "player_ignored", director.GetIntensity(), 0);
                return;
            }

            stats.strategicSkips++;
            ArcadeTracking.ObjectPassed(item.sched, spec, "tactical_skip", director.GetIntensity(), 0);
            float reference = phase == Phase.Charging ? energy : hammerEnergy;
            float need = ArcadeSpecs.Get(big.type).powerReq;
            string text = reference + .0005f >= need
                ? "BỎ QUA CHIẾN THUẬT! ĐÃ SẴN SÀNG ĐẬP VẬT LỚN."
                : "BỎ QUA CHIẾN THUẬT! ĐANG NẠP CHO VẬT LỚN.";
            PlaySfx(ArcadeAudio.Id.Skip);
            // (no on-screen message for a tactical skip)
        }

        private MovingItem FindClosestItem(float reach, bool ignoreHazards)
        {
            MovingItem best = null;
            float bestDistance = reach;
            foreach (MovingItem item in items)
            {
                if (item.resolved || item.visual == null) continue;
                if (ignoreHazards && item.spec.isHazard) continue;
                float distance = Mathf.Abs(ItemX(item) - HammerX);
                if (distance > bestDistance) continue;
                best = item;
                bestDistance = distance;
            }
            return best;
        }

        // ================================================================ buffs
        private void TrackBuffEdges()
        {
            bool fever = FeverActive;
            if (wasFever && !fever) OnFeverEnded();
            wasFever = fever;

            bool freeze = FreezeActive;
            if (wasFreeze && !freeze)
            {
                ArcadeTracking.FreezeEnd(freezeSeconds);
                ShowFeedback("SLOW-MO KẾT THÚC", new Color(.6f, .9f, 1f), 1.2);
            }
            wasFreeze = freeze;
        }

        private void BeginFever(double now)
        {
            director.TriggerFever(songBeat);
            DrainDirectorRemovals();
            wasFever = true;
            feverHitsThisFever = 0;
            stats.fevers++;
            ArcadeTracking.FeverStart(feverSeconds);
            phase = Phase.Idle;
            energy = 0f;
            hammerEnergy = 1f; // the hammer is always fully charged during fever
            heldSeconds = fullTimer = 0f;
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(true);
            PlaySfx(ArcadeAudio.Id.FeverStart);
            AddShake(.12f);
            flashAlpha = Mathf.Max(flashAlpha, .3f);
            ShowFeedback("FEVER FRENZY!  GÕ J LIÊN TỤC!", new Color(1f, .62f, .15f), 2.0);
        }

        private void OnFeverEnded()
        {
            ArcadeTracking.FeverEnd(feverSeconds, feverHitsThisFever);
            PlaySfx(ArcadeAudio.Id.FeverEnd);
            hammerEnergy = 0f;
            energy = 0f;
            phase = Phase.Idle;
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);
            ShowFeedback($"FEVER XONG!  {feverHitsThisFever} QUẢ VÀNG", new Color(1f, .62f, .15f), 2.0);
        }

        private void BeginFreeze()
        {
            director.TriggerFreeze(freezeSeconds);
            wasFreeze = true;
            stats.freezes++;
            ArcadeTracking.FreezeStart(freezeSeconds);
            PlaySfx(ArcadeAudio.Id.FreezeStart);
            flashAlpha = Mathf.Max(flashAlpha, .2f);
            ShowFeedback($"TỤ BĂNG!  SLOW-MO {freezeSeconds:0}s", new Color(.45f, .9f, 1f), 1.8);
        }

        // ================================================================ input & phases
        private void UpdateInput(double now)
        {
            bool charge = ChargePressedThisFrame();
            bool smash = SmashPressedThisFrame();

            if (FeverActive)
            {
                if (smash) FeverSmash(now);
                return;
            }

            switch (phase)
            {
                case Phase.Idle:
                    if (charge) StartCharge();
                    else if (smash)
                    {
                        MovingItem near = FindClosestItem(strikeHalfWidth, false);
                        ArcadeTracking.Smash(near != null ? near.sched : null, near != null ? near.spec : null, 0f, "no_power_miss",
                            near != null ? near.sched.hitBeat - songBeat : double.NaN, combo, 0, false);
                        ShowFeedback("CHƯA CÓ ĐIỆN  •  GIỮ F ĐỂ SẠC", new Color(1f, .65f, .27f), .8);
                    }
                    break;
                case Phase.Transferring:
                case Phase.Armed:
                    if (smash) StartDrop(now);
                    break;
            }
        }

        private void StartCharge()
        {
            phase = Phase.Charging;
            ArcadeTracking.ChargeStart();
            heldSeconds = 0f;
            fullTimer = 0f;
            energy = 0f;
            hammerEnergy = 0f;
            lastThresholdTier = -1;
        }

        private void UpdatePhase(double now, float dt)
        {
            if (FeverActive) return;
            switch (phase)
            {
                case Phase.Charging:
                {
                    heldSeconds += dt;
                    energy = ArcadeRc.Voltage(heldSeconds, tau);
                    for (int tier = 0; tier < 3; tier++)
                    {
                        if (tier <= lastThresholdTier) continue;
                        if (Percent(energy) + energyForgivenessPercent < Mathf.RoundToInt(Thresholds[tier] * 100f)) continue;
                        lastThresholdTier = tier;
                        PlayTickSfx(tier);
                    }

                    // thermal overcharge: sitting at 100 % for too long blows the capacitor
                    if (energy >= fullThreshold)
                    {
                        fullTimer += dt;
                        if (fullTimer > thermalSeconds) { ThermalOvercharge(now); break; }
                    }
                    else fullTimer = 0f;

                    if (!ChargeHeld()) ReleaseCharge(now);
                    break;
                }
                case Phase.Transferring:
                    if (now - transferStart >= transferSeconds) phase = Phase.Armed;
                    break;
                case Phase.Dropping:
                    if (now - dropStart >= hammerDropSeconds) Impact(now);
                    break;
                case Phase.Locked:
                    if (now >= lockUntil)
                    {
                        phase = Phase.Idle;
                        energy = 0f;
                        fullTimer = 0f;
                    }
                    break;
            }
        }

        private void ReleaseCharge(double now)
        {
            ArcadeTracking.ChargeRelease(heldSeconds, energy);
            if (energy < .03f)
            {
                phase = Phase.Idle; // a tap on F: nothing worth moving into the hammer
                energy = 0f;
                fullTimer = 0f;
                return;
            }
            hammerEnergy = energy;
            fullTimer = 0f;
            phase = Phase.Transferring;
            PlayTransferSfx(energy);
            transferStart = now;
            ShowFeedback($"BÚA {Percent(hammerEnergy)}%  •  BẤM J ĐỂ ĐẬP", new Color(.68f, 1f, .46f), 1.6);
        }

        // Doc 3.3: 5.5 s at 100 % -> the capacitor explodes.
        private void ThermalOvercharge(double now)
        {
            ArcadeTracking.ChargeOverload(heldSeconds, paralysisSeconds, thermalSeconds);
            Paralyze(now);
            stats.overheats++;
            director.PushBackUpcoming(songBeat);
            ShowFeedback($"QUÁ NHIỆT!  NỔ TỤ  •  TÊ LIỆT {paralysisSeconds:0.0}s", new Color(1f, .35f, .31f), paralysisSeconds + .4);
        }

        // Shared by the thermal overcharge and by smashing a Pin No: lose the energy, lose the combo, lose the input for a moment.
        private void Paralyze(double now)
        {
            phase = Phase.Locked;
            lockUntil = now + paralysisSeconds;
            hammerEnergy = 0f;
            energy = 1f;
            ArcadeTracking.ComboLost(combo);
            combo = 0;
            overFlash = .7f;
            pendingTarget = null;
            if (!suppressOverloadSfx) PlaySfx(ArcadeAudio.Id.Overload);
            AddShake(.16f);
            OnExplosionFx(capacitorLamp != null ? capacitorLamp.position : new Vector3(HammerX, ObjectY, 0f), false);
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (overchargeEffectPrefab != null)
            {
                GameObject effect = Instantiate(overchargeEffectPrefab, Vector3.zero, Quaternion.identity);
                Destroy(effect, .7f);
            }
            UpdateHud();
        }

        private void StartDrop(double now)
        {
            dropFromAngle = HammerAngleNow(now);
            dropStart = now;
            PlaySfx(ArcadeAudio.Id.Swing, .5f);
            phase = Phase.Dropping;
            // The target is chosen the moment J is pressed: what is under the hammer is what you hit.
            pendingTarget = FindClosestItem(strikeHalfWidth, false);
            pendingBeatOffset = pendingTarget != null ? pendingTarget.sched.hitBeat - songBeat : double.NaN;
            if (chargeElectricity != null) chargeElectricity.Stop();
        }

        private void Impact(double now)
        {
            float stored = hammerEnergy;
            hammerEnergy = 0f;
            energy = 0f;
            phase = Phase.Idle;
            MovingItem target = pendingTarget;
            pendingTarget = null;
            if (target != null && (target.resolved || target.visual == null)) target = null;
            reboundStart = now;

            if (target == null)
            {
                PlaySfx(ArcadeAudio.Id.Whiff);
                reboundStrength = .35f;
                ArcadeTracking.ComboLost(combo);
                combo = 0;
                stats.whiffs++;
                ArcadeTracking.Smash(null, null, stored, "empty_miss", double.NaN, combo, 0, false);
                ShowFeedback("TRƯỢT", new Color(1f, .65f, .27f), .9);
                UpdateHud();
                return;
            }

            ArcadeObjectSpec spec = target.spec;

            // Pin No: you were not supposed to touch it.
            if (spec.isHazard)
            {
                Vector3 pos = target.visual != null ? target.visual.transform.position : new Vector3(HammerX, ObjectY, 0f);
                Smash(target);
                suppressOverloadSfx = true; // the bomb has its own explosion sound
                Paralyze(now);
                suppressOverloadSfx = false;
                stats.hazardHits++;
                ArcadeTracking.Smash(target.sched, spec, stored, "hazard_hit", pendingBeatOffset, combo, 0, false);
                PlaySfx(ArcadeAudio.Id.Explosion);
                OnExplosionFx(pos, true);
                SpawnPopup("NỔ!", pos, 2);
                ShowFeedback($"ĐẬP TRÚNG PIN NỔ!  NỔ TỤ  •  TÊ LIỆT {paralysisSeconds:0.0}s", new Color(1f, .35f, .31f), paralysisSeconds + .4);
                return;
            }

            int have = Percent(stored);
            int need = Mathf.RoundToInt(spec.powerReq * 100f);
            if (have + energyForgivenessPercent < need)
            {
                PlaySfx(ArcadeAudio.Id.Weak);
                reboundStrength = .5f;
                AddShake(.05f);
                Crack(target);
                ArcadeTracking.ComboLost(combo);
                combo = 0;
                stats.weakHits++;
                OnWeakFx(target.visual != null ? target.visual.transform.position : new Vector3(HammerX, ObjectY, 0f));
                ArcadeTracking.Smash(target.sched, spec, stored, "weak_underkill", pendingBeatOffset, combo, 0, false);
                ShowFeedback($"KHÔNG ĐỦ LỰC  {have}% < {need}%", new Color(1f, .65f, .27f), 1.3);
                UpdateHud();
                return;
            }

            int earned = Mathf.RoundToInt(spec.baseScore * Multiplier);
            score += earned;
            combo++;
            if (combo > stats.maxCombo) stats.maxCombo = combo;
            stats.smashed++;
            ArcadeTracking.Smash(target.sched, spec, stored, ArcadeTracking.SuccessResult(stored, spec.powerReq), pendingBeatOffset, combo, earned, false);
            int tier = Mathf.Clamp((int)spec.type, 0, 2);
            Vector3 hitPos = target.visual != null ? target.visual.transform.position : new Vector3(HammerX, ObjectY, 0f);
            PlayHitSfx(spec.type);
            reboundStrength = 1f + tier * .3f;
            AddShake(.09f + tier * .09f);
            flashAlpha = Mathf.Max(flashAlpha, .12f + tier * .1f);
            SpawnPopup($"+{earned}", hitPos, tier);
            OnSmashSuccessFx(hitPos, tier);
            Smash(target);
            ShowFeedback($"{spec.name}  +{earned}", new Color(.68f, 1f, .46f), 1.0);
            UpdateHud();

            if (spec.isFrenzy) BeginFever(now);
            else if (spec.isFreeze) BeginFreeze();
        }

        // During fever every J press slams the hammer (always 100 % charged) and breaks the closest golden object.
        private void FeverSmash(double now)
        {
            feverSlamStart = now;
            PlaySfx(ArcadeAudio.Id.Swing, .55f);
            MovingItem target = FindClosestItem(feverReach, true);
            if (target == null) return;

            int earned = Mathf.RoundToInt(target.spec.baseScore * Multiplier);
            score += earned;
            combo++;
            if (combo > stats.maxCombo) stats.maxCombo = combo;
            stats.smashed++;
            stats.feverHits++;
            feverHitsThisFever++;
            FeverZapSfx(feverHitsThisFever);
            ArcadeTracking.Smash(target.sched, target.spec, 1f, "perfect_smash", target.sched.hitBeat - songBeat, combo, earned, true);
            Vector3 pos = target.visual != null ? target.visual.transform.position : new Vector3(HammerX, ObjectY, 0f);
            SpawnPopup($"+{earned}", pos, 1);
            OnFeverHitFx(pos);
            Smash(target);
            AddShake(.05f);
            if (feedbackText != null)
            {
                feedbackText.text = $"+{earned}";
                feedbackText.color = new Color(1f, .83f, .4f);
            }
            feedbackUntil = now + .35;
            UpdateHud();
        }

        // ================================================================ item feedback
        private void Crack(MovingItem item)
        {
            if (item.cracked || item.visual == null) return;
            item.cracked = true;
            Transform cracks = item.visual.transform.Find("Crack Lines");
            if (cracks != null) cracks.gameObject.SetActive(true);
            foreach (Renderer renderer in item.visual.GetComponentsInChildren<Renderer>())
                if (renderer.material.HasProperty("_BaseColor"))
                    renderer.material.color *= .7f;
        }

        private void Smash(MovingItem item)
        {
            item.resolved = true;
            if (item.visual == null) return;
            Renderer[] renderers = item.visual.GetComponentsInChildren<Renderer>();
            Color tint = renderers.Length > 0 ? renderers[0].material.color : Color.gray;
            int pieces = item.sched.isFrenzyBonus ? 4 : 5 + Mathf.Clamp((int)item.spec.type, 0, 2) * 4;
            for (int i = 0; i < pieces; i++)
            {
                GameObject chunk = fragmentPrefab != null ? Instantiate(fragmentPrefab) : GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "Smash fragment";
                chunk.transform.position = item.visual.transform.position + new Vector3(Random.Range(-.2f, .2f), .3f, 0);
                chunk.transform.localScale = Vector3.one * Random.Range(.12f, .24f);
                Renderer r = chunk.GetComponentInChildren<Renderer>();
                if (r != null) r.material.color = tint;
                Rigidbody body = chunk.GetComponent<Rigidbody>();
                if (body == null) body = chunk.AddComponent<Rigidbody>();
                body.AddForce(new Vector3(Random.Range(-2f, 2f), Random.Range(2f, 5f), Random.Range(-1f, 1f)), ForceMode.Impulse);
                Destroy(chunk, .8f);
            }
            Destroy(item.visual);
            item.visual = null;
            if (item.tag != null) item.tag.gameObject.SetActive(false);
        }

        // ================================================================ procedural item models
        private Material MakeMaterial(Color color, Color emission, float smooth = .55f, float metal = .25f)
        {
            Material m = templateMaterial != null ? new Material(templateMaterial) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
            return m;
        }

        private static GameObject Part(Transform parent, PrimitiveType shape, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = name;
            Collider c = part.GetComponent<Collider>();
            if (c != null) Destroy(c);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = pos;
            part.transform.localScale = scale;
            part.transform.localEulerAngles = euler;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }

        private GameObject BuildProceduralItem(ArcadeObjectType type, bool frenzyBonus)
        {
            GameObject root = new GameObject("Arcade item");
            Transform t = root.transform;
            switch (type)
            {
                case ArcadeObjectType.Soft: // only used for the golden fever objects
                case ArcadeObjectType.Frenzy:
                {
                    float k = frenzyBonus ? .78f : 1f;
                    Color gold = new Color(1f, .78f, .1f);
                    Color glow = frenzyBonus ? new Color(1.6f, 1.05f, .1f) : new Color(1.1f, .7f, 0f);
                    Material body = MakeMaterial(gold, glow, .7f, .6f);
                    Material dark = MakeMaterial(new Color(.12f, .1f, .08f), Color.black);
                    Part(t, PrimitiveType.Cylinder, "Battery body", new Vector3(0, .45f * k, 0), new Vector3(.62f * k, .42f * k, .62f * k), Vector3.zero, body);
                    Part(t, PrimitiveType.Cylinder, "Battery band", new Vector3(0, .45f * k, 0), new Vector3(.645f * k, .07f * k, .645f * k), Vector3.zero, dark);
                    Part(t, PrimitiveType.Cylinder, "Terminal", new Vector3(0, .91f * k, 0), new Vector3(.26f * k, .06f * k, .26f * k), Vector3.zero, MakeMaterial(new Color(.85f, .85f, .88f), Color.black, .8f, .9f));
                    Material bolt = MakeMaterial(new Color(1f, 1f, .75f), new Color(2f, 2f, 1f));
                    foreach (float z in new[] { -.32f * k, .32f * k })
                    {
                        Part(t, PrimitiveType.Cube, "Bolt top", new Vector3(.04f * k, .58f * k, z), new Vector3(.1f * k, .26f * k, .03f * k), new Vector3(0, 0, 22f), bolt);
                        Part(t, PrimitiveType.Cube, "Bolt bottom", new Vector3(-.04f * k, .33f * k, z), new Vector3(.1f * k, .26f * k, .03f * k), new Vector3(0, 0, 22f), bolt);
                    }
                    break;
                }
                case ArcadeObjectType.Freeze:
                {
                    Material ice = MakeMaterial(new Color(.45f, .9f, 1f), new Color(.2f, .8f, 1.1f), .85f, .1f);
                    Material rim = MakeMaterial(new Color(.15f, .35f, .6f), Color.black, .6f, .5f);
                    Material crystal = MakeMaterial(new Color(.8f, 1f, 1f), new Color(.6f, 1.4f, 1.6f), .9f, .0f);
                    Part(t, PrimitiveType.Cylinder, "Capacitor body", new Vector3(0, .42f, 0), new Vector3(.6f, .38f, .6f), Vector3.zero, ice);
                    Part(t, PrimitiveType.Cylinder, "Rim bottom", new Vector3(0, .06f, 0), new Vector3(.66f, .05f, .66f), Vector3.zero, rim);
                    Part(t, PrimitiveType.Cylinder, "Rim top", new Vector3(0, .8f, 0), new Vector3(.66f, .05f, .66f), Vector3.zero, rim);
                    Part(t, PrimitiveType.Cube, "Crystal 1", new Vector3(0, .98f, 0), new Vector3(.24f, .24f, .24f), new Vector3(45f, 45f, 0), crystal);
                    Part(t, PrimitiveType.Cube, "Crystal 2", new Vector3(-.2f, .9f, 0), new Vector3(.15f, .15f, .15f), new Vector3(30f, 20f, 40f), crystal);
                    Part(t, PrimitiveType.Cube, "Crystal 3", new Vector3(.2f, .9f, 0), new Vector3(.15f, .15f, .15f), new Vector3(20f, 60f, 10f), crystal);
                    break;
                }
                case ArcadeObjectType.Hazard:
                {
                    Material shell = MakeMaterial(new Color(.22f, .07f, .32f), new Color(.45f, .0f, .7f), .6f, .4f);
                    Material spike = MakeMaterial(new Color(.9f, .15f, .2f), new Color(1.6f, .1f, .15f));
                    Part(t, PrimitiveType.Sphere, "Bomb shell", new Vector3(0, .44f, 0), Vector3.one * .78f, Vector3.zero, shell);
                    Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back, new Vector3(1, 1, 0).normalized, new Vector3(-1, 1, 0).normalized };
                    foreach (Vector3 d in dirs)
                    {
                        GameObject s = Part(t, PrimitiveType.Capsule, "Spike", new Vector3(0, .44f, 0) + d * .42f, new Vector3(.12f, .16f, .12f), Vector3.zero, spike);
                        s.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d);
                    }
                    Part(t, PrimitiveType.Sphere, "Fuse", new Vector3(0, .9f, 0), Vector3.one * .15f, Vector3.zero, spike);
                    break;
                }
            }
            return root;
        }

        // ================================================================ HUD
        private void BuildHud()
        {
            Canvas canvas = scoreText != null ? scoreText.canvas : Object.FindFirstObjectByType<Canvas>();
            if (canvas == null) return;
            canvas = canvas.rootCanvas;
            Font font = scoreText != null ? scoreText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hudFont = font;

            string[] legacy =
            {
                "Three Hearts", "Result Scale", "Current Object Timing", "Long Charge Bar Back",
                "Charge Bar Track", "Perfect Label", "Charge Circle - fixed 0 and T2 rings", "Charge Label"
            };
            foreach (string legacyName in legacy)
            {
                Transform legacyObject = canvas.transform.Find(legacyName);
                if (legacyObject != null) legacyObject.gameObject.SetActive(false);
            }
            foreach (string oldName in new[] { "Battery HUD", "Fever HUD", "Freeze HUD", "Arcade Time Card", "Arcade Time Bar", "Arcade Pattern", "Item Tags", "Impact Flash" })
            {
                Transform old = canvas.transform.Find(oldName);
                if (old != null) Destroy(old.gameObject);
            }
            tickLabels.Clear();
            tickMarks.Clear();

            // ---- vertical battery with 30 / 50 / 70 % marks ----
            RectTransform root = MakeRect(canvas.transform, "Battery HUD", Vector2.zero, Vector2.zero, new Vector2(95f, 410f), new Vector2(150f, 400f));
            Color rim = new Color(.86f, .9f, .92f);
            MakeImage(root, "Terminal", new Vector2(55f, 306f), new Vector2(40f, 16f), rim);
            MakeImage(root, "Border", new Vector2(12f, 0f), new Vector2(126f, 306f), rim);
            MakeImage(root, "Inside", new Vector2(15f, 3f), new Vector2(120f, 300f), new Color(.06f, .08f, .1f));
            RectTransform fill = MakeImage(root, "Fill", new Vector2(18f, BatteryInnerBottom), new Vector2(114f, 0f), new Color(.25f, .88f, .38f));
            batteryFill = fill;
            batteryFillImage = fill.GetComponent<Image>();
            string[] names = { "TÁO", "BƠ", "GẠCH" };
            for (int i = 0; i < 3; i++)
            {
                float y = BatteryInnerBottom + Thresholds[i] * BatteryInnerHeight;
                tickMarks.Add(MakeImage(root, "Tick " + (i + 1), new Vector2(15f, y - 1.5f), new Vector2(120f, 3f), new Color(1f, 1f, 1f, .9f)));
                Text label = MakeText(root, "Tick label " + (i + 1), new Vector2(21f, y + 2f), new Vector2(116f, 22f), 17, TextAnchor.LowerLeft, Color.white, font, true);
                label.text = $"{Mathf.RoundToInt(Thresholds[i] * 100f)}% {names[i]}";
                tickLabels.Add(label);
            }
            batteryPercentText = MakeText(root, "Percent", new Vector2(0f, 328f), new Vector2(150f, 46f), 38, TextAnchor.MiddleCenter, Color.white, font, true);
            batteryStateText = MakeText(root, "State", new Vector2(-55f, 372f), new Vector2(260f, 26f), 17, TextAnchor.MiddleCenter, new Color(1f, .87f, .49f), font, true);

            // ---- time card + full-width time progress bar ----
            RectTransform bar = MakeRectEx(canvas.transform, "Arcade Time Bar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), Vector2.zero, new Vector2(0, 12));
            Image barImage = bar.gameObject.AddComponent<Image>();
            barImage.color = new Color(0f, 0f, 0f, .55f);
            barImage.raycastTarget = false;
            RectTransform barFill = MakeRectEx(bar, "Fill", Vector2.zero, Vector2.one, new Vector2(0, .5f), Vector2.zero, Vector2.zero);
            barFill.offsetMin = Vector2.zero;
            barFill.offsetMax = Vector2.zero;
            Image barFillImage = barFill.gameObject.AddComponent<Image>();
            barFillImage.color = new Color(1f, .72f, .2f);
            barFillImage.raycastTarget = false;
            timeBarFill = barFill;

            RectTransform card = MakeRectEx(canvas.transform, "Arcade Time Card", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -20), new Vector2(250, 96));
            Image border = card.gameObject.AddComponent<Image>();
            border.color = new Color(1f, .72f, .2f);
            border.raycastTarget = false;
            RectTransform inner = MakeRectEx(card, "Inner", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            inner.offsetMin = new Vector2(3, 3);
            inner.offsetMax = new Vector2(-3, -3);
            Image innerImage = inner.gameObject.AddComponent<Image>();
            innerImage.color = new Color(.05f, .08f, .12f, .92f);
            innerImage.raycastTarget = false;
            timeLabel = MakeText(inner, "Label", Vector2.zero, new Vector2(244, 24), 18, TextAnchor.MiddleCenter, new Color(1f, .87f, .49f), font, true);
            SetAnchors(timeLabel.rectTransform, new Vector2(.5f, 1), new Vector2(0, -8));
            timeLabel.text = "ARCADE  •  THỜI GIAN";
            timeText = MakeText(inner, "Time", Vector2.zero, new Vector2(244, 60), 52, TextAnchor.MiddleCenter, Color.white, font, true);
            SetAnchors(timeText.rectTransform, new Vector2(.5f, .5f), new Vector2(0, -12));

            patternText = MakeText(canvas.transform, "Arcade Pattern", Vector2.zero, new Vector2(900, 28), 18, TextAnchor.MiddleCenter, new Color(.8f, .9f, 1f, .9f), font, true);
            SetAnchors(patternText.rectTransform, new Vector2(.5f, 1), new Vector2(0, -124));

            // ---- fever banner + orange tint ----
            RectTransform feverRoot = MakeRectEx(canvas.transform, "Fever HUD", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            feverRoot.offsetMin = Vector2.zero;
            feverRoot.offsetMax = Vector2.zero;
            RectTransform tint = MakeRectEx(feverRoot, "Fever Tint", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            tint.offsetMin = Vector2.zero;
            tint.offsetMax = Vector2.zero;
            feverTint = tint.gameObject.AddComponent<Image>();
            feverTint.color = new Color(1f, .45f, .1f, 0f);
            feverTint.raycastTarget = false;
            feverText = MakeText(feverRoot, "Fever Text", Vector2.zero, new Vector2(1000f, 90f), 56, TextAnchor.MiddleCenter, new Color(1f, .62f, .15f), font, true);
            SetAnchors(feverText.rectTransform, new Vector2(.5f, 1), new Vector2(0, -215));
            feverText.text = "";
            feverRoot.gameObject.SetActive(false);

            // ---- slow-mo banner + ice tint ----
            RectTransform freezeRoot = MakeRectEx(canvas.transform, "Freeze HUD", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            freezeRoot.offsetMin = Vector2.zero;
            freezeRoot.offsetMax = Vector2.zero;
            RectTransform ftint = MakeRectEx(freezeRoot, "Freeze Tint", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            ftint.offsetMin = Vector2.zero;
            ftint.offsetMax = Vector2.zero;
            freezeTint = ftint.gameObject.AddComponent<Image>();
            freezeTint.color = new Color(.3f, .8f, 1f, 0f);
            freezeTint.raycastTarget = false;
            freezeText = MakeText(freezeRoot, "Freeze Text", Vector2.zero, new Vector2(900f, 60f), 40, TextAnchor.MiddleCenter, new Color(.55f, .92f, 1f), font, true);
            SetAnchors(freezeText.rectTransform, new Vector2(.5f, 1), new Vector2(0, -290));
            freezeText.text = "";

            // ---- item tags, popups, impact flash ----
            RectTransform tags = MakeRectEx(canvas.transform, "Item Tags", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            tags.offsetMin = Vector2.zero;
            tags.offsetMax = Vector2.zero;
            tagRoot = tags;
            RectTransform flash = MakeRectEx(canvas.transform, "Impact Flash", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            flash.offsetMin = Vector2.zero;
            flash.offsetMax = Vector2.zero;
            flashImage = flash.gameObject.AddComponent<Image>();
            flashImage.color = new Color(1f, 1f, 1f, 0f);
            flashImage.raycastTarget = false;
        }

        private static void SetAnchors(RectTransform rt, Vector2 anchor, Vector2 pos)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
        }

        private static RectTransform MakeRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMin == anchorMax ? new Vector2(0f, 0f) : new Vector2(.5f, .5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static RectTransform MakeRectEx(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            RectTransform rt = MakeRect(parent, name, anchorMin, anchorMax, pos, size);
            rt.pivot = pivot;
            return rt;
        }

        private static RectTransform MakeImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = MakeRect(parent, name, Vector2.zero, Vector2.zero, pos, size);
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rt;
        }

        private static Text MakeText(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, TextAnchor anchor, Color color, Font font, bool outline)
        {
            RectTransform rt = MakeRect(parent, name, Vector2.zero, Vector2.zero, pos, size);
            Text text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = anchor;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            if (outline)
            {
                Outline o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, .85f);
                o.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return text;
        }

        private static int Percent(float value) => Mathf.FloorToInt(value * 100f + .0001f);

        private int DisplayPercent(float value) => value >= fullThreshold ? 100 : Percent(value);

private void UpdateHud()
        {
            // the score text is animated (counts up) in UpdateExtras
            if (comboText != null) comboText.text = $"COMBO {combo}   ×{Multiplier:0.0}" + (Multiplier >= multiplierMax - .001f ? "  MAX" : "");
            if (combo > lastComboForPulse)
            {
                comboPulse = 1f;
                string praise = PraiseFor(combo);
                if (praise != null && juice != null) { juice.ComboMilestone(combo, Multiplier, praise); MilestoneSfx(combo); }
            }
            lastComboForPulse = combo;
        }

private void ShowFeedback(string message, Color tint, double seconds)
        {
            // no percentages in the messages unless the player turned them on (or the tutorial needs them)
            if (!PercentVisible && !string.IsNullOrEmpty(message) && message.Contains("%"))
            {
                if (message.Contains("<")) message = "KHÔNG ĐỦ LỰC  •  SẠC LÂU HƠN!";
                else if (message.Contains("J")) message = "BÚA SẴN SÀNG  •  BẤM J ĐỂ ĐẬP";
            }
            if (feedbackText != null)
            {
                feedbackText.text = message;
                feedbackText.color = tint;
            }
            feedbackUntil = Now + seconds;
        }

        // ================================================================ hammer
        private float HammerAngleForEnergy(float value)
        {
            value = Mathf.Clamp01(value);
            if (value <= .5f) return Mathf.Lerp(hammerRestAngle, 90f, value * 2f);
            if (value <= .85f) return Mathf.Lerp(90f, 170f, (value - .5f) / .35f);
            return Mathf.Lerp(170f, hammerMaxRaiseAngle, (value - .85f) / .15f);
        }

        private float HammerAngleNow(double now)
        {
            if (feverSlamStart >= 0)
            {
                float p = Mathf.Clamp01((float)((now - feverSlamStart) / FeverSlamSeconds));
                if (p >= 1f) feverSlamStart = -1;
                return Mathf.Lerp(FeverRaiseAngle, hammerRestAngle, p * p);
            }
            if (FeverActive) return hammerRestAngle;
            switch (phase)
            {
                case Phase.Transferring:
                {
                    float p = Mathf.Clamp01((float)((now - transferStart) / Mathf.Max(.05f, transferSeconds)));
                    float ease = 1f - Mathf.Pow(1f - p, 3f);
                    return Mathf.Lerp(hammerRestAngle, HammerAngleForEnergy(hammerEnergy), ease);
                }
                case Phase.Armed:
                    return HammerAngleForEnergy(hammerEnergy) + Mathf.Sin((float)now * 38f) * 1.1f * Mathf.Clamp01(hammerEnergy + .2f);
                case Phase.Dropping:
                {
                    float p = Mathf.Clamp01((float)((now - dropStart) / Mathf.Max(.03f, hammerDropSeconds)));
                    return Mathf.Lerp(dropFromAngle, hammerRestAngle, p * p);
                }
                case Phase.Locked:
                    return hammerRestAngle + Mathf.Sin((float)now * 30f) * 2f;
                default:
                {
                    float q = (float)((now - reboundStart) / .16);
                    if (reboundStart >= 0 && q >= 0f && q < 1f)
                        return hammerRestAngle + 16f * reboundStrength * Mathf.Sin(q * Mathf.PI) * (1f - q);
                    return hammerRestAngle;
                }
            }
        }

        private void UpdateHammerPose(double now)
        {
            if (hammerPivot == null) return;
            hammerPivot.localRotation = Quaternion.Euler(0, 0, HammerAngleNow(now));
        }

        // ================================================================ visuals
        private float DisplayedEnergy(double now)
        {
            if (FeverActive) return 1f;
            switch (phase)
            {
                case Phase.Charging:
                    return energy;
                case Phase.Transferring:
                {
                    float p = Mathf.Clamp01((float)((now - transferStart) / Mathf.Max(.05f, transferSeconds)));
                    return Mathf.Lerp(hammerEnergy, 0f, Mathf.SmoothStep(0f, 1f, p));
                }
                case Phase.Locked:
                {
                    double lockStart = lockUntil - paralysisSeconds;
                    return Mathf.Lerp(1f, 0f, Mathf.Clamp01((float)((now - lockStart) / .35)));
                }
                default:
                    return 0f;
            }
        }

private void UpdateVisuals(double now)
        {
            if (now > feedbackUntil && feedbackText != null) feedbackText.text = "";
            float shown = DisplayedEnergy(now);
            overFlash = Mathf.Max(0f, overFlash - Time.deltaTime);
            UpdateBatteryHud(now, shown);
            UpdateTimeHud();
            UpdateBuffHud(now);
            UpdateFeel(now);
            UpdateHammerPose(now);

            bool flowing = phase == Phase.Charging || phase == Phase.Transferring;
            float beltScale = BeltScale;
            if (motorWheel != null)
                motorWheel.Rotate(0, 0, Time.deltaTime * (flowing ? 400f : 80f) * beltScale, Space.Self);
            if (capacitorLamp != null)
            {
                float scale = .08f + shown * .82f;
                capacitorLamp.localScale = new Vector3(capacitorLamp.localScale.x, scale, capacitorLamp.localScale.z);
            }
            if (capacitorLeds != null)
                for (int i = 0; i < capacitorLeds.Length; i++)
                    if (capacitorLeds[i] != null)
                        capacitorLeds[i].gameObject.SetActive(shown > .01f && shown >= (i + 1f) / capacitorLeds.Length - .001f);
            if (chargeElectricity != null)
            {
                bool on = (phase == Phase.Transferring || phase == Phase.Armed) && !gameOver;
                chargeElectricity.SetCharge(on, Mathf.Max(.45f, hammerEnergy), System.Math.Max(0.0, now - transferStart));
            }
            if (beltSlats != null && (began || holdForMenu))
            {
                // the belt idles slowly behind the menu
                float slatScale = holdForMenu ? .3f : beltScale;
                foreach (Transform slat in beltSlats)
                {
                    if (slat == null) continue;
                    float x = slat.localPosition.x - Time.deltaTime * 2f * slatScale;
                    if (x < -5.2f) x += 14f;
                    slat.localPosition = new Vector3(x, slat.localPosition.y, slat.localPosition.z);
                }
            }
        }

        private void UpdateTimeHud()
        {
            if (timeText == null) return;
            float remaining = Mathf.Max(0f, sessionSeconds - (float)sessionElapsed);
            int secs = Mathf.CeilToInt(remaining);
            timeText.text = $"{secs / 60}:{secs % 60:00}";
            bool urgent = remaining <= 10f && began;
            timeText.color = urgent ? (Mathf.FloorToInt(Time.time * 4f) % 2 == 0 ? new Color(1f, .3f, .25f) : Color.white) : Color.white;
            if (timeBarFill != null)
            {
                float done = Mathf.Clamp01((float)(sessionElapsed / sessionSeconds));
                timeBarFill.anchorMax = new Vector2(done, 1f);
                timeBarFill.GetComponent<Image>().color = urgent ? new Color(1f, .3f, .25f) : Color.Lerp(new Color(1f, .72f, .2f), new Color(1f, .45f, .15f), done);
            }
            if (patternText != null)
            {
                patternText.gameObject.SetActive(false); // the intensity / pattern debug line is hidden
                if (director != null)
                    patternText.text = $"CƯỜNG ĐỘ {director.GetIntensity():0.00}   •   {StripSymbols(director.currentPatternName)}";
            }
        }

        private void UpdateBuffHud(double now)
        {
            if (feverText != null && feverTint != null)
            {
                if (!FeverActive)
                {
                    feverTint.color = new Color(1f, .45f, .1f, 0f);
                }
                else
                {
                    feverText.text = $"FEVER FRENZY!  GÕ J!   {Mathf.Max(0f, director.feverTimer):0.0}s   x{feverHitsThisFever}";
                    float pulse = 1f + .06f * Mathf.Sin((float)now * 16f);
                    feverText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
                    feverTint.color = new Color(1f, .45f, .1f, .07f + .05f * Mathf.Sin((float)now * 9f));
                }
            }
            if (freezeText != null && freezeTint != null)
            {
                if (FreezeActive)
                {
                    freezeText.text = $"SLOW-MO  {director.freezeTimer:0.0}s";
                    freezeTint.color = new Color(.3f, .8f, 1f, .07f + .03f * Mathf.Sin((float)now * 5f));
                }
                else
                {
                    freezeText.text = "";
                    freezeTint.color = new Color(.3f, .8f, 1f, 0f);
                }
            }
        }

        private void UpdateBatteryHud(double now, float shown)
        {
            if (batteryFill == null) return;
            ApplyPercentVisibility();
            batteryFill.sizeDelta = new Vector2(batteryFill.sizeDelta.x, BatteryInnerHeight * Mathf.Clamp01(shown));

            Color green = new Color(.25f, .88f, .38f);
            Color color = green;
            bool thermalWarning = phase == Phase.Charging && fullTimer > 0f;
            if (FeverActive) color = new Color(1f, .75f, .15f);
            else if (phase == Phase.Locked || overFlash > 0f)
                color = Mathf.FloorToInt((float)now * 12f) % 2 == 0 ? new Color(1f, .2f, .17f) : new Color(.55f, .1f, .1f);
            else if (thermalWarning)
            {
                // the closer to the explosion, the faster the flashing
                float danger = Mathf.Clamp01(fullTimer / thermalSeconds);
                float rate = Mathf.Lerp(3f, 16f, danger);
                color = Mathf.FloorToInt((float)now * rate) % 2 == 0 ? new Color(1f, .55f, .15f) : new Color(1f, .2f, .17f);
            }
            batteryFillImage.color = color;

            float reference = phase == Phase.Armed || phase == Phase.Transferring ? hammerEnergy : shown;
            for (int i = 0; i < tickLabels.Count; i++)
            {
                bool enough = Percent(reference) + energyForgivenessPercent >= Mathf.RoundToInt(Thresholds[i] * 100f);
                tickLabels[i].color = enough && reference > 0f ? Color.white : new Color(1f, 1f, 1f, .62f);
                if (i < tickMarks.Count && tickMarks[i] != null)
                {
                    Image mark = tickMarks[i].GetComponent<Image>();
                    if (mark != null) mark.color = enough && reference > 0f ? new Color(1f, .95f, .45f, 1f) : new Color(1f, 1f, 1f, .9f);
                }
            }

            string percent, state;
            Color stateColor = new Color(1f, .87f, .49f);
            if (FeverActive)
            {
                percent = "100%";
                state = "FEVER: BÚA LUÔN ĐẦY";
                stateColor = new Color(1f, .75f, .15f);
            }
            else
            {
                switch (phase)
                {
                    case Phase.Charging:
                        percent = DisplayPercent(energy) + "%";
                        state = thermalWarning ? $"QUÁ NHIỆT SAU {Mathf.Max(0f, thermalSeconds - fullTimer):0.0}s - THẢ F!" : "THẢ F ĐỂ CHUYỂN ĐIỆN";
                        if (thermalWarning) stateColor = new Color(1f, .4f, .3f);
                        break;
                    case Phase.Transferring:
                        percent = DisplayPercent(hammerEnergy) + "%";
                        state = "ĐIỆN ĐANG CHẠY SANG BÚA";
                        break;
                    case Phase.Armed:
                        percent = DisplayPercent(hammerEnergy) + "%";
                        state = "BÚA SẴN SÀNG  •  BẤM J";
                        stateColor = new Color(.68f, 1f, .46f);
                        break;
                    case Phase.Dropping:
                        percent = DisplayPercent(hammerEnergy) + "%";
                        state = "";
                        break;
                    case Phase.Locked:
                        percent = "NỔ TỤ";
                        state = $"TÊ LIỆT {System.Math.Max(0.0, lockUntil - now):0.0}s";
                        stateColor = new Color(1f, .35f, .31f);
                        break;
                    default:
                        percent = "0%";
                        state = "GIỮ F ĐỂ SẠC";
                        break;
                }
            }
            batteryPercentText.text = percent;
            batteryPercentText.color = phase == Phase.Locked ? stateColor : Color.white;
            batteryStateText.text = state;
            batteryStateText.color = stateColor;
        }

        private static string StripSymbols(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (char.IsSurrogate(c) || c == '️') continue;
                if (c >= '☀' && c <= '➿') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // ================================================================ telemetry (doc 5.2)
private void SampleTelemetry(float dt)
        {
            if (sessionElapsed < travelBeats * Crotchet) return; // skip the start-up ramp
            // objects travelling towards the hammer (doc 5.2: the "object train" the player sees coming)
            int visible = 0;
            foreach (MovingItem item in items)
                if (item.visual != null && ItemX(item) >= HammerX) visible++;
            stats.minVisible = Mathf.Min(stats.minVisible, visible);
            stats.maxVisible = Mathf.Max(stats.maxVisible, visible);
            stats.visibleTimeSum += visible * dt;
            stats.visibleTime += dt;
        }

        // ================================================================ game feel
        private void Play(AudioClip clip, float volume)
        {
            if (feedbackSounds && sfx != null && clip != null) sfx.PlayOneShot(clip, volume);
        }

        private void AddShake(float amount)
        {
            shakeAmount = Mathf.Max(shakeAmount, amount * shakeStrength);
        }

        private void LateUpdate()
        {
            if (cam == null) return;
            if (shakeAmount > .002f)
            {
                cam.transform.position = cameraBasePosition + new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * shakeAmount;
                shakeAmount *= Mathf.Exp(-Time.deltaTime * 14f);
            }
            else
            {
                shakeAmount = 0f;
                cam.transform.position = cameraBasePosition;
            }
        }

        private bool WorldToHud(Vector3 world, out Vector2 local)
        {
            local = Vector2.zero;
            if (cam == null || tagRoot == null) return false;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z < 0f) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(tagRoot, screen, null, out local);
        }

        private void SpawnPopup(string message, Vector3 world, int tier)
        {
            if (tagRoot == null) return;
            Vector2 from;
            if (!WorldToHud(world + Vector3.up * .9f, out from)) return;
            Color[] colors = { new Color(.68f, 1f, .46f), new Color(1f, .83f, .4f), new Color(1f, .6f, .2f) };
            Text text = MakeText(tagRoot, "Popup", Vector2.zero, new Vector2(300f, 70f), 40 + tier * 10, TextAnchor.MiddleCenter, colors[Mathf.Clamp(tier, 0, 2)], hudFont, true);
            RectTransform rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.pivot = new Vector2(.5f, .5f);
            rt.anchoredPosition = from;
            text.text = message;
            popups.Add(new Popup { text = text, start = Now, from = from });
        }

        private void UpdateFeel(double now)
        {
            UpdateExtras(now);
            float reference = FeverActive ? 1f
                : phase == Phase.Charging ? energy
                : (phase == Phase.Transferring || phase == Phase.Armed || phase == Phase.Dropping) ? hammerEnergy : 0f;

            foreach (MovingItem item in items)
            {
                if (item.tag == null) continue;
                bool show = PercentVisible && showEnergyTags && !FeverActive && !item.resolved && item.visual != null && !item.passed;
                if (item.tag.gameObject.activeSelf != show) item.tag.gameObject.SetActive(show);
                if (!show) continue;
                float x = ItemX(item);
                Vector2 pos;
                if (WorldToHud(new Vector3(x, ObjectY + 1.4f, 0f), out pos)) item.tag.rectTransform.anchoredPosition = pos;
                if (item.spec.isHazard)
                    item.tag.color = new Color(.85f, .55f, 1f);
                else
                {
                    bool enough = Percent(reference) + energyForgivenessPercent >= Mathf.RoundToInt(item.spec.powerReq * 100f);
                    item.tag.color = enough && reference > 0f ? new Color(.55f, 1f, .45f) : new Color(1f, 1f, 1f, .85f);
                }
                float s = Mathf.Abs(x - HammerX) <= strikeHalfWidth ? 1.25f : 1f;
                item.tag.rectTransform.localScale = new Vector3(s, s, 1f);
            }

            for (int i = popups.Count - 1; i >= 0; i--)
            {
                Popup p = popups[i];
                float t = (float)((now - p.start) / .8);
                if (p.text == null || t >= 1f)
                {
                    if (p.text != null) Destroy(p.text.gameObject);
                    popups.RemoveAt(i);
                    continue;
                }
                float rise = 1f - (1f - t) * (1f - t);
                p.text.rectTransform.anchoredPosition = p.from + new Vector2(0f, 90f * rise);
                float pop = 1f + .45f * Mathf.Clamp01(1f - t * 6f);
                p.text.rectTransform.localScale = new Vector3(pop, pop, 1f);
                Color c = p.text.color;
                c.a = 1f - t * t;
                p.text.color = c;
            }

            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.deltaTime * 2.5f);
            if (flashImage != null) flashImage.color = new Color(1f, 1f, 1f, flashAlpha);

            if (zoneRenderer != null)
            {
                float closest = float.MaxValue;
                foreach (MovingItem item in items)
                {
                    if (item.resolved || item.visual == null || item.sched.isFrenzyBonus) continue;
                    closest = Mathf.Min(closest, Mathf.Abs(ItemX(item) - HammerX));
                }
                float glow = 0f;
                if (closest <= strikeHalfWidth) glow = 1f;
                else if (closest < strikeHalfWidth + 2f) glow = .3f * (1f - (closest - strikeHalfWidth) / 2f);
                if (FeverActive) glow = 0f;
                zoneRenderer.enabled = !FeverActive; // no yellow ring in fever: the player can smash anywhere
                float pulse = glow >= 1f ? .85f + .15f * Mathf.Sin((float)now * 24f) : 1f;
                Material m = zoneRenderer.material;
                m.SetColor("_BaseColor", Color.Lerp(zoneBaseColor, new Color(.55f, 1f, .45f, 1f), glow));
                m.SetColor("_EmissionColor", Color.Lerp(zoneBaseEmission, new Color(.5f, 2.6f, .5f), glow) * pulse);
                zoneRenderer.transform.localScale = zoneBaseScale * (1f + .1f * glow);
            }

            if (chargeHum != null)
            {
                bool humOn = feedbackSounds && phase == Phase.Charging && !gameOver;
                if (humOn && !chargeHum.isPlaying) chargeHum.Play();
                chargeHum.volume = Mathf.MoveTowards(chargeHum.volume, humOn ? .12f * ArcadeAudio.SfxScale : 0f, Time.deltaTime * 5f);
                chargeHum.pitch = .8f + energy * 1.5f;
                if (!humOn && chargeHum.volume <= 0f && chargeHum.isPlaying) chargeHum.Stop();
            }
        }

        // ================================================================ input helpers (F = charge, J = smash)
        private bool ChargeHeld()
        {
#if ENABLE_INPUT_SYSTEM
            bool real = Keyboard.current != null && Keyboard.current.fKey.isPressed;
#else
            bool real = Input.GetKey(KeyCode.F);
#endif
            return real || debugChargeHeld;
        }

        private bool ChargePressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            bool real = Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
#else
            bool real = Input.GetKeyDown(KeyCode.F);
#endif
            return real || (debugChargeHeld && !prevDebugCharge);
        }

        private bool SmashPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            bool real = Keyboard.current != null && Keyboard.current.jKey.wasPressedThisFrame;
#else
            bool real = Input.GetKeyDown(KeyCode.J);
#endif
            if (debugSmashQueued)
            {
                debugSmashQueued = false;
                real = true;
            }
            return real;
        }

        private static bool AnyRestartPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
                   (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) ||
                   (Keyboard.current != null && (Keyboard.current.fKey.wasPressedThisFrame || Keyboard.current.jKey.wasPressedThisFrame ||
                                                  Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame));
#else
            return Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.J) ||
                   Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) ||
                   Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began;
#endif
        }

        // ================================================================ procedural audio
        private static AudioClip MakeLoopTone(string name, float frequency, float seconds, float volume)
        {
            const int sampleRate = 22050;
            int count = Mathf.RoundToInt(seconds * sampleRate);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
                data[i] = (Mathf.Sin(i * 2f * Mathf.PI * frequency / sampleRate) + .35f * Mathf.Sin(i * 4f * Mathf.PI * frequency / sampleRate)) * volume * .6f;
            AudioClip clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeTone(string name, float frequency, float seconds, float volume)
        {
            const int sampleRate = 22050;
            int count = Mathf.CeilToInt(seconds * sampleRate);
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float fade = 1f - (float)i / count;
                data[i] = Mathf.Sin(i * 2f * Mathf.PI * frequency / sampleRate) * fade * volume;
            }
            AudioClip clip = AudioClip.Create(name, count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
