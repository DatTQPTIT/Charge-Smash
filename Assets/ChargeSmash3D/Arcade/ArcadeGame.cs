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
    //  * Hold SPACE: the capacitor charges along u(t) = 1 - e^(-t/tau), tau = 0.9 s.
    //    Release SPACE: the energy moves into the hammer, which rises, holds a moment and drops by itself.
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
        public float paralysisSeconds = 2f;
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
        private const float BeltLeftX = -3.7f; // the belt ends here (see ChargeSmash3DLabBuilder.BeltLeft)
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
            public int variant;
            public bool falling, binned, knocked;
            public Vector3 fallVel, fallSpin;
            public float knockT, knockArc;
            public Vector3 knockStart, knockEnd;
            public Vector2 knockHud;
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
            InitItems();
            InitCapacitor();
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
            ResetCapacitor();
            ResetItemFx();
            ShowFeedback("GIỮ SPACE ĐỂ SẠC TỤ  •  THẢ RA ĐỂ BÚA TỰ ĐẬP", new Color(1f, .87f, .49f), 3.0);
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
            if (!(levelMode && beltFrozen)) sessionElapsed += dt;
            if (levelMode) LevelTick(now, dt);
            else if (sessionElapsed >= sessionSeconds)
            {
                sessionElapsed = sessionSeconds;
                EndSession(now);
                return;
            }
            if (gameOver) return; // a level can be won inside LevelTick

            // Slow-mo slows the belt (and the schedule), fever speeds it up. Charging, the clock and the buff timers keep real time.
            if (!(levelMode && beltFrozen))
            {
                songBeat += dt * BeltScale / Crotchet;
                director.Update(dt, songBeat);
            }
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
                "BẤM SPACE HOẶC CLICK ĐỂ CHƠI LẠI";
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



        private static string TagText(ArcadeObjectSpec spec)
        {
            int pct = Mathf.RoundToInt(spec.powerReq * 100f);
            if (spec.isHazard) return spec.label;
            if (spec.isFrenzy || spec.isFreeze) return spec.label + "\n" + pct + "%";
            return spec.label;
        }

        private float ItemX(MovingItem item) => HammerX + (float)(item.sched.hitBeat - songBeat) * UnitsPerBeat;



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
                LevelImpact("dodge", ArcadeObjectType.Hazard, spec.baseScore, 0f);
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
                if (item.resolved || item.knocked || item.visual == null) continue;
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
            ShowFeedback("FEVER FRENZY!  BẤM SPACE LIÊN TỤC!", new Color(1f, .62f, .15f), 2.0);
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
            // Space is the only key: press = start charging (or slam during fever), hold = keep charging, release = discharge into the hammer
            if (!ChargePressedThisFrame()) return;
            bool demoPress = debugChargeHeld && !prevDebugCharge; // the tutorial charging by itself
            if (levelMode && levelInputLocked && !demoPress) return;
            if (FeverActive) { FeverSmash(now); return; }
            if (phase == Phase.Idle) StartCharge(); // not while the hammer is rising, holding or falling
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
                    if (!(levelMode && levelChargeFrozen)) heldSeconds += dt;
                    energy = ArcadeRc.Voltage(heldSeconds, tau);


                    // thermal overcharge: sitting at 100 % for too long blows the capacitor (levels: touching 100 % is enough)
                    if (energy >= fullThreshold)
                    {
                        fullTimer += dt;
                        if (fullTimer > (LevelInstantOverload ? 0f : thermalSeconds)) { ThermalOvercharge(now); break; }
                    }
                    else fullTimer = 0f;

                    if (!ChargeHeld() && !(levelMode && levelChargeFrozen)) ReleaseCharge(now);
                    break;
                }
                case Phase.Transferring:
                    if (now - transferStart >= riseDuration) phase = Phase.Armed;
                    break;
                case Phase.Armed: // short pause at the top, then the hammer comes down by itself
                    if (now - transferStart >= riseDuration + ArcadeTiming.HoldSeconds && !(levelMode && levelHoldHammer)) StartDrop(now);
                    break;
                case Phase.Dropping:
                    if (now - dropStart >= ArcadeTiming.DropSeconds) Impact(now);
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
            riseDuration = ArcadeTiming.RiseSeconds(hammerEnergy);
        }

        // Doc 3.3: 5.5 s at 100 % -> the capacitor explodes.
        private void ThermalOvercharge(double now)
        {
            ArcadeTracking.ChargeOverload(heldSeconds, paralysisSeconds, thermalSeconds);
            Paralyze(now);
            LevelImpact("overload", ArcadeObjectType.Soft, 0, 1f);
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
            pendingTarget = null; // the target is chosen when the hammer lands (see Impact)
            if (chargeElectricity != null) chargeElectricity.Stop();
        }

        private void Impact(double now)
        {
            float stored = hammerEnergy;
            hammerEnergy = 0f;
            energy = 0f;
            phase = Phase.Idle;
            MovingItem target = FindClosestItem(strikeHalfWidth, false); // whatever is under the hammer at the moment it lands
            pendingBeatOffset = target != null ? target.sched.hitBeat - songBeat : double.NaN;
            pendingTarget = null;
            reboundStart = now;

            if (target == null)
            {
                PlaySfx(ArcadeAudio.Id.Whiff);
                reboundStrength = .35f;
                ArcadeTracking.ComboLost(combo);
                combo = 0;
                stats.whiffs++;
                LevelImpact("whiff", ArcadeObjectType.Soft, 0, stored);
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
                LevelImpact("hazard", ArcadeObjectType.Hazard, 0, stored);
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
                PlayFailSfx(spec.type);
                reboundStrength = .5f;
                AddShake(.05f);
                Crack(target);
                ArcadeTracking.ComboLost(combo);
                combo = 0;
                stats.weakHits++;
                LevelImpact("weak", spec.type, 0, stored);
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
            LevelImpact("smash", spec.type, earned, stored);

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

        // ---- flat signs on the special objects (two-sided)
        private static Mesh boltMesh, triangleMesh;

        private static Mesh FlatMesh(string name, Vector3[] v, int[] front)
        {
            int n = v.Length;
            Vector3[] verts = new Vector3[n * 2], normals = new Vector3[n * 2];
            int[] tris = new int[front.Length * 2];
            for (int i = 0; i < n; i++) { verts[i] = verts[i + n] = v[i]; normals[i] = Vector3.back; normals[i + n] = Vector3.forward; }
            for (int i = 0; i < front.Length; i += 3)
            {
                tris[i] = front[i]; tris[i + 1] = front[i + 1]; tris[i + 2] = front[i + 2];
                tris[front.Length + i] = front[i] + n; tris[front.Length + i + 1] = front[i + 2] + n; tris[front.Length + i + 2] = front[i + 1] + n;
            }
            Mesh m = new Mesh { name = name, vertices = verts, normals = normals, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BoltMesh()
        {
            if (boltMesh == null)
                boltMesh = FlatMesh("Bolt", new[] { new Vector3(.13f, .5f), new Vector3(.06f, -.07f), new Vector3(-.2f, -.07f), new Vector3(-.13f, -.5f), new Vector3(-.06f, .07f), new Vector3(.2f, .07f) },
                    new[] { 0, 1, 2, 3, 4, 5 });
            return boltMesh;
        }

        private static Mesh TriangleMesh()
        {
            if (triangleMesh == null)
                triangleMesh = FlatMesh("Warning triangle", new[] { new Vector3(0f, .5f), new Vector3(.56f, -.46f), new Vector3(-.56f, -.46f) }, new[] { 0, 1, 2 });
            return triangleMesh;
        }

        private static void FlatPart(Transform parent, string name, Mesh mesh, Vector3 pos, float yaw, float size, Material material)
        {
            GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = new Vector3(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * size;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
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
                    Color gold = new Color(1f, .74f, .08f);
                    Material body = MakeMaterial(gold, gold * (frenzyBonus ? .32f : .16f), .72f, .3f);
                    Material dark = MakeMaterial(new Color(.1f, .09f, .09f), Color.black, .5f, .3f);
                    Material metal = MakeMaterial(new Color(.8f, .8f, .82f), Color.black, .8f, .7f);
                    Part(t, PrimitiveType.Cylinder, "Battery body", new Vector3(0, .45f * k, 0), new Vector3(.62f * k, .4f * k, .62f * k), Vector3.zero, body);
                    Part(t, PrimitiveType.Cylinder, "Bottom cap", new Vector3(0, .05f * k, 0), new Vector3(.65f * k, .05f * k, .65f * k), Vector3.zero, dark);
                    Part(t, PrimitiveType.Cylinder, "Top cap", new Vector3(0, .82f * k, 0), new Vector3(.65f * k, .06f * k, .65f * k), Vector3.zero, dark);
                    Part(t, PrimitiveType.Cylinder, "Terminal", new Vector3(0, .93f * k, 0), new Vector3(.24f * k, .06f * k, .24f * k), Vector3.zero, metal);
                    Material bolt = MakeMaterial(new Color(1f, 1f, .85f), new Color(1.1f, 1.05f, .7f));
                    FlatPart(t, "Bolt front", BoltMesh(), new Vector3(0, .43f * k, -.33f * k), 0f, .56f * k, bolt);
                    FlatPart(t, "Bolt back", BoltMesh(), new Vector3(0, .43f * k, .33f * k), 180f, .56f * k, bolt);
                    break;
                }
                case ArcadeObjectType.Freeze:
                {
                    Material ice = MakeMaterial(new Color(.16f, .55f, .85f), new Color(.02f, .12f, .2f), .85f, .15f);
                    Material rim = MakeMaterial(new Color(.75f, .82f, .88f), Color.black, .75f, .7f);
                    Material frost = MakeMaterial(new Color(.86f, .97f, 1f), new Color(.12f, .24f, .28f), .6f, 0f);
                    Material crystal = MakeMaterial(new Color(.62f, .9f, 1f), new Color(.1f, .35f, .45f), .95f, 0f);
                    Part(t, PrimitiveType.Cylinder, "Capacitor body", new Vector3(0, .42f, 0), new Vector3(.6f, .38f, .6f), Vector3.zero, ice);
                    Part(t, PrimitiveType.Cylinder, "Rim bottom", new Vector3(0, .05f, 0), new Vector3(.65f, .045f, .65f), Vector3.zero, rim);
                    Part(t, PrimitiveType.Cylinder, "Rim top", new Vector3(0, .79f, 0), new Vector3(.65f, .045f, .65f), Vector3.zero, rim);
                    // snow on the lid, icicles hanging from it, a snowflake on the front
                    Part(t, PrimitiveType.Sphere, "Snow", new Vector3(0, .84f, 0), new Vector3(.66f, .2f, .66f), Vector3.zero, frost);
                    float[] drop = { -.22f, -.08f, .07f, .21f };
                    for (int i = 0; i < drop.Length; i++)
                        Part(t, PrimitiveType.Capsule, "Icicle", new Vector3(drop[i], .72f - (i % 2) * .03f, -.24f), new Vector3(.075f, .11f + (i % 2) * .04f, .075f), Vector3.zero, frost);
                    for (int i = 0; i < 3; i++)
                        Part(t, PrimitiveType.Cube, "Snowflake", new Vector3(0, .37f, -.315f), new Vector3(.045f, .34f, .02f), new Vector3(0, 0, i * 60f), frost);
                    Part(t, PrimitiveType.Cube, "Crystal 1", new Vector3(.02f, 1f, 0), new Vector3(.17f, .3f, .17f), new Vector3(0, 45f, 6f), crystal);
                    Part(t, PrimitiveType.Cube, "Crystal 2", new Vector3(-.17f, .95f, 0), new Vector3(.12f, .22f, .12f), new Vector3(0, 30f, 28f), crystal);
                    Part(t, PrimitiveType.Cube, "Crystal 3", new Vector3(.19f, .95f, 0), new Vector3(.12f, .2f, .12f), new Vector3(0, 60f, -26f), crystal);
                    break;
                }
                case ArcadeObjectType.Hazard:
                {
                    // a swollen, leaking battery with a warning sign and a sparking terminal
                    Material shell = MakeMaterial(new Color(.62f, .05f, .05f), new Color(.12f, 0f, 0f), .6f, .25f);
                    Material dark = MakeMaterial(new Color(.07f, .06f, .07f), Color.black, .45f, .3f);
                    Material sign = MakeMaterial(new Color(1f, .74f, .05f), new Color(.35f, .22f, 0f), .3f, 0f);
                    Material hot = MakeMaterial(new Color(1f, .45f, .1f), new Color(2.2f, .7f, .1f));
                    Material acid = MakeMaterial(new Color(.55f, .85f, .15f), new Color(.2f, .45f, .02f), .9f, 0f);
                    Part(t, PrimitiveType.Cylinder, "Battery body", new Vector3(0, .44f, 0), new Vector3(.6f, .4f, .6f), Vector3.zero, shell);
                    Part(t, PrimitiveType.Sphere, "Swelling", new Vector3(0, .45f, 0), new Vector3(.82f, .62f, .78f), Vector3.zero, shell);
                    Part(t, PrimitiveType.Cylinder, "Bottom cap", new Vector3(0, .05f, 0), new Vector3(.64f, .05f, .64f), Vector3.zero, dark);
                    Part(t, PrimitiveType.Cylinder, "Top cap", new Vector3(0, .83f, 0), new Vector3(.64f, .05f, .64f), Vector3.zero, dark);
                    Part(t, PrimitiveType.Cylinder, "Terminal", new Vector3(0, .92f, 0), new Vector3(.22f, .05f, .22f), Vector3.zero, dark);
                    FlatPart(t, "Sign edge", TriangleMesh(), new Vector3(0, .45f, -.405f), 0f, .54f, dark);
                    FlatPart(t, "Warning sign", TriangleMesh(), new Vector3(0, .44f, -.415f), 0f, .43f, sign);
                    Part(t, PrimitiveType.Cube, "Mark", new Vector3(0, .46f, -.425f), new Vector3(.05f, .15f, .01f), Vector3.zero, dark);
                    Part(t, PrimitiveType.Cube, "Mark dot", new Vector3(0, .335f, -.425f), new Vector3(.05f, .045f, .01f), Vector3.zero, dark);
                    Part(t, PrimitiveType.Sphere, "Spark core", new Vector3(0, 1.0f, 0), Vector3.one * .15f, Vector3.zero, hot);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = (i * 36f + 18f) * Mathf.Deg2Rad;
                        Part(t, PrimitiveType.Cube, "Spark", new Vector3(Mathf.Cos(a) * .17f, 1.0f + Mathf.Sin(a) * .17f, 0), new Vector3(.035f, .15f, .035f), new Vector3(0, 0, a * Mathf.Rad2Deg - 90f), hot);
                    }
                    Part(t, PrimitiveType.Capsule, "Leak", new Vector3(.25f, .7f, -.24f), new Vector3(.08f, .1f, .06f), new Vector3(0, 0, 8f), acid);
                    Part(t, PrimitiveType.Sphere, "Puddle", new Vector3(.2f, .015f, -.3f), new Vector3(.42f, .03f, .22f), Vector3.zero, acid);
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
            ArcadeSpaceKeyHud.Ensure(this); // on-screen SPACE key: always visible, animates when Space is pressed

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

            // (the old battery HUD is gone: the big 3D capacitor on the workbench shows the charge)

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
            SetAnchors(freezeText.rectTransform, new Vector2(.5f, 1), new Vector2(0, -212));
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
                if (praise != null && levelMode && levelHud != null)
                {
                    // the banner already says CHÍNH XÁC: change its words instead of drawing a second text over it
                    levelHud.SetHeadline(praise);
                    if (juice != null) juice.ComboMilestone(combo, Multiplier, "");
                }
                else if (praise != null && juice != null) { juice.ComboMilestone(combo, Multiplier, praise); MilestoneSfx(combo); }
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
            if (levelMode && levelHud != null)
            {
                levelHud.ShowFeedback(message, tint, (float)seconds);
                if (feedbackText != null) feedbackText.text = "";
                feedbackUntil = Now + seconds;
                return;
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
                    float p = Mathf.Clamp01((float)((now - transferStart) / Mathf.Max(.05f, riseDuration)));
                    float ease = 1f - Mathf.Pow(1f - p, 3f);
                    return Mathf.Lerp(hammerRestAngle, HammerAngleForEnergy(hammerEnergy), ease);
                }
                case Phase.Armed:
                    return HammerAngleForEnergy(hammerEnergy) + Mathf.Sin((float)now * 38f) * 1.1f * Mathf.Clamp01(hammerEnergy + .2f);
                case Phase.Dropping:
                {
                    float p = Mathf.Clamp01((float)((now - dropStart) / ArcadeTiming.DropSeconds));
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
                    float p = Mathf.Clamp01((float)((now - transferStart) / Mathf.Max(.05f, riseDuration)));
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
            UpdateCapacitor(now, shown);
            if (chargeElectricity != null)
            {
                bool on = (phase == Phase.Transferring || phase == Phase.Armed) && !gameOver;
                chargeElectricity.SetCharge(on, Mathf.Max(.45f, hammerEnergy), System.Math.Max(0.0, now - transferStart));
            }
            if (beltSlats != null && (began || holdForMenu))
            {
                // the belt idles slowly behind the menu
                float slatScale = holdForMenu ? .3f : (levelMode && beltFrozen ? 0f : beltScale);
                float slatSpeed = UnitsPerBeat * slatScale / (float)Crotchet; // same speed as the objects lying on the belt
                float loop = beltSlats.Length * .5f;
                foreach (Transform slat in beltSlats)
                {
                    if (slat == null) continue;
                    float x = slat.localPosition.x - Time.deltaTime * slatSpeed;
                    if (x < BeltLeftX) x += loop;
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
                    feverText.text = levelMode
                        ? $"FEVER  {Mathf.Max(0f, director.feverTimer):0.0}s"
                        : $"FEVER FRENZY!  BẤM SPACE!   {Mathf.Max(0f, director.feverTimer):0.0}s   x{feverHitsThisFever}";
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
            Vector3 basePos = cameraBasePosition + CameraFocusOffset();
            if (shakeAmount > .002f)
            {
                cam.transform.position = basePos + new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * shakeAmount;
                shakeAmount *= Mathf.Exp(-Time.deltaTime * 14f);
            }
            else
            {
                shakeAmount = 0f;
                cam.transform.position = basePos;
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
                if (WorldToHud(new Vector3(x, ObjectY + 1.15f + .35f * CategoryScale(item.spec.type), 0f), out pos)) item.tag.rectTransform.anchoredPosition = pos;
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

            UpdateHammerStain(now);
        }

        // ================================================================ input helpers (F = charge, J = smash)
        private bool ChargeHeld()
        {
#if ENABLE_INPUT_SYSTEM
            bool real = Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
            bool real = Input.GetKey(KeyCode.Space);
#endif
            if (levelMode && levelInputLocked) return debugChargeHeld; // tutorial demo: the real key is ignored
            return real || debugChargeHeld;
        }

        private bool ChargePressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            bool real = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
            bool real = Input.GetKeyDown(KeyCode.Space);
#endif
            return real || (debugChargeHeld && !prevDebugCharge);
        }

        // Space is the only game key. (Kept for the auto-pilot hooks: a queued smash counts as a Space press.)
        private bool SmashPressedThisFrame()
        {
            if (debugSmashQueued)
            {
                debugSmashQueued = false;
                return true;
            }
            return false;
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
