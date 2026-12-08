using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.ThreeD
{
    // ---- Level JSON (exported by the Level Chart Tool) ----
    // Only chart[].type / hitBeat, bpm, offsetMs, travelTimeBeats, audioTrack, baseScore, comboBonus, comboCap
    // and the optional fever fields are used by the F/J mechanic. The rest is kept so old files still load.
    [System.Serializable] public class ChargeLevelNote { public int id; public string type; public float hitBeat; }
    [System.Serializable] public class ChargeLevelPhysics { public float overchargeMarginSec = .35f; public float overchargeLockBeats = 1.2f; }
    [System.Serializable] public class ChargeLevelScoring
    {
        public float baseScore = 100f; public float toleranceSec = .1f; public float minHitRatio = .7f;
        public float comboBonus = .1f; public float comboCap = 2f;
    }
    [System.Serializable] public class ChargeLevelData
    {
        public string levelId; public string levelName; public string difficulty; public string audioTrack;
        public float bpm = 100f; public float offsetMs; public int maxHearts = 3; public float travelTimeBeats = 3f;
        // Optional. feverStartBeat < 0 means: start the fever right after the last note.
        public float feverStartBeat = -1f; public float feverDurationSec = 5f;
        public ChargeLevelPhysics physicsConfig = new ChargeLevelPhysics();
        public ChargeLevelScoring scoringConfig = new ChargeLevelScoring();
        public List<ChargeLevelNote> chart = new List<ChargeLevelNote>();
    }

    // Gameplay: hold F to charge the battery, release F to move the energy into the hammer,
    // press J to drop the hammer. Soft / medium / hard items need 30 / 50 / 70 % energy.
    // Charging past 100 % locks the hammer for 2 s. Near the end of the level a fever starts:
    // mash J for a few seconds to smash everything on the belt.
    public sealed class ChargeSmash3DGame : MonoBehaviour
    {
        public float bpm = 100f;
        public int maxHearts = 3; // legacy, hearts no longer exist
        public Transform hammerPivot;
        public Transform motorWheel;
        public Transform capacitorLamp;
        public Transform[] capacitorLeds;
        public ChargeSmash3DChargeElectricity chargeElectricity;
        public Transform[] beltSlats;
        public GameObject[] itemPrefabs;
        public GameObject fragmentPrefab;
        public GameObject overchargeEffectPrefab;
        public Transform spawnedItemsRoot;
        public GameObject editPreview;

        [Header("Legacy HUD (old Charge Circle / Charge Bar mechanic) - hidden at runtime")]
        public Image chargeCircle;
        public RectTransform movingCircleRing;
        public Image timingPulseRing;
        public RectTransform barFill;
        public RectTransform perfectMarker;
        public RectTransform minMarker;
        public RectTransform overMarker;
        public Text[] hearts;
        public Text perfectLabel;
        public Image[] resultTabs;
        public Text[] resultLabels;
        public Text hintText;

        [Header("HUD still in use")]
        public Text scoreText;
        public Text comboText;
        public Text feedbackText;
        public GameObject gameOverPanel;
        public Text finalScoreText;

        // legacy tuning values kept so the scene keeps its serialized data
        public float toleranceSeconds = 0.1f;
        public float minHitRatio = 0.7f;
        public float overchargeMarginSeconds = 0.35f;
        public float overchargeLockBeats = 1.2f;

        [Header("Level (optional) - leave empty to keep the built-in demo pattern")]
        [Tooltip("Level JSON exported from the Level Chart Tool.")]
        public TextAsset levelJson;
        [Tooltip("Or a path inside a Resources folder without extension, e.g. Levels/level_01.")]
        public string levelResourcePath = "";

        [Header("Energy rules: F = charge, J = smash")]
        [Tooltip("Energy (0-1) the hammer needs to break a soft / medium / hard item.")]
        public float[] requiredEnergy = { .30f, .50f, .70f };
        [Tooltip("Points for breaking a soft / medium / hard item.")]
        public int[] itemScore = { 100, 250, 500 };
        [Tooltip("Beats of holding F to go from 0 to 100 %.")]
        public float chargeFullBeats = 2.2f;
        [Tooltip("Holding F longer than 100 % + this many seconds counts as overcharge.")]
        public float overchargeGraceSeconds = .2f;
        public float overchargeLockSeconds = 1.2f;
        [Tooltip("Seconds for the energy to move from the battery into the hammer.")]
        public float transferSeconds = .3f;
        [Tooltip("The hammer hits an item whose centre is within this distance of the strike zone.")]
        public float strikeHalfWidth = 1.1f;

        [Header("Assists & game feel")]
        [Tooltip("Extra beats an item needs to travel from the spawn point to the hammer (slows the belt). Added to the level's travelTimeBeats.")]
        public float extraTravelBeats = 1f;
        [Tooltip("Energy this many percent below the requirement still breaks the item.")]
        public int energyForgivenessPercent = 3;
        [Tooltip("Show the needed energy (30 / 50 / 70 %) above every item.")]
        public bool showEnergyTags = true;
        [Tooltip("Procedural sound cues: charge hum, ding at each threshold, impact, overcharge.")]
        public bool feedbackSounds = true;
        [Tooltip("Camera shake multiplier on impact. 0 turns it off.")]
        public float shakeStrength = 1f;

        [Header("Fever (end of level)")]
        public bool feverEnabled = true;
        [Tooltip("Seconds the player can mash J.")]
        public float feverSeconds = 5f;
        public float feverIntervalSeconds = .25f;
        public float feverSpeedMultiplier = 1.8f;
        public int feverScore = 50;
        [Tooltip("A fever tap hits the closest item within this distance of the hammer.")]
        public float feverReach = 2.2f;

        [Header("Demo pattern (only when no level JSON is assigned)")]
        public int demoItemCount = 18;
        public float demoSpacingBeats = 2f;

        public const float DefaultHammerRestAngle = -48f;
        public const float DefaultHammerMaxRaiseAngle = 180f;
        [Header("Hammer Motion")]
        public float hammerRestAngle = DefaultHammerRestAngle;
        public float hammerMaxRaiseAngle = DefaultHammerMaxRaiseAngle;
        [Tooltip("Seconds for the hammer to fall after J. Gravity-like (quadratic) fall.")]
        public float hammerDropSeconds = .05f;

        // Automation hooks (used by tests / MCP, ignored in normal play)
        [HideInInspector] public bool debugChargeHeld;
        [HideInInspector] public bool debugSmashQueued;
        [HideInInspector] public double debugClockSkew;

        private const float SpawnX = 8.1f;
        private const float HammerX = -2.8f;
        private const float ExitX = -4.4f;
        // Root bottoms align with the conveyor's upper surface at y = -0.344.
        private const float ObjectY = -0.34f;
        private const float FeverRaiseAngle = 110f;
        private const float FeverSlamSeconds = .07f;

        // battery HUD geometry (reference canvas 1600 x 900)
        private const float BatteryInnerBottom = 6f;
        private const float BatteryInnerHeight = 294f;

        private enum Phase { Idle, Charging, Transferring, Armed, Dropping, Locked }
        private Phase phase = Phase.Idle;

        private readonly List<MovingItem> items = new List<MovingItem>();
        private double startDsp;
        private double feedbackUntilDsp;
        private double chargeStartDsp;
        private double transferStartDsp;
        private double dropStartDsp;
        private double lockUntilDsp;
        private double gameOverDsp;
        private double feverStartDsp;
        private double feverTapEndDsp;
        private double feverNextSpawnDsp;
        private double feverSlamStartDsp = -1;
        private int nextSpawnIndex;
        private int score;
        private int combo;
        private int feverHits;
        private int feverSpawned;
        private float energy;        // battery charge while holding F, 0-1
        private float hammerEnergy;  // energy stored in the hammer, 0-1
        private float dropFromAngle;
        private float overFlash;
        private bool gameOver;
        private bool feverStarted;
        private bool feverActive;
        private bool feverDone;
        private bool prevDebugCharge;
        private MovingItem pendingTarget;
        private double reboundStartDsp = -1;
        private float reboundStrength;
        private float shakeAmount;
        private float flashAlpha;
        private int lastThresholdTier = -1;
        private Camera cam;
        private Vector3 cameraBasePosition;
        private AudioSource chargeHum;
        private AudioClip humClip, weakClip, overClip, whiffClip;
        private readonly AudioClip[] dingClips = new AudioClip[3];
        private readonly AudioClip[] impactClips = new AudioClip[3];
        private Renderer zoneRenderer;
        private Color zoneBaseColor;
        private Color zoneBaseEmission;
        private Vector3 zoneBaseScale = Vector3.one;
        private RectTransform tagRoot;
        private Image flashImage;
        private Font hudFont;
        private readonly List<Popup> popups = new List<Popup>();
        private System.Random feverRng;
        private AudioSource sfx;
        private AudioClip hitClip;

        // Level state. travelBeats = beats an item needs from the spawn point to the hammer.
        private float travelBeats = 3f;
        private float baseScore = 100f;
        private float comboBonus = .1f;
        private float comboCap = 2f;
        private float levelFeverStartBeat = -1f;
        private ChargeLevelData level;
        private readonly List<int> chartKinds = new List<int>();
        private readonly List<float> chartHitBeats = new List<float>();

        // Runtime-built HUD
        private RectTransform batteryFill;
        private Image batteryFillImage;
        private Text batteryPercentText;
        private Text batteryStateText;
        private readonly List<Text> tickLabels = new List<Text>();
        private Text feverText;
        private Image feverTint;

        private static readonly string[] KindNames = { "QUẢ CAM", "ỐNG BƠ", "GẠCH" };
        private static readonly int[] DemoKinds = { 0, 1, 0, 2, 0, 1, 2, 0, 1, 0, 0, 2, 1, 0, 2, 1, 0, 1 };

        private sealed class MovingItem
        {
            public int index;
            public int kind;
            public double spawnDsp;
            public float speedMul = 1f;
            public bool fever;
            public bool cracked;
            public Text tag;
            public GameObject visual;
            public bool resolved;
        }

        private sealed class Popup
        {
            public Text text;
            public double start;
            public Vector2 from;
        }

        private double BeatSeconds => 60.0 / Mathf.Max(30f, bpm);
        private double Now => AudioSettings.dspTime + debugClockSkew;
        private double TravelSeconds => travelBeats * BeatSeconds;

        // ---- chart access: demo pattern (no JSON) or the loaded level ----
        private bool HasLevel => level != null;
        private int KindOf(int index)
        {
            if (!HasLevel) return DemoKinds[Mathf.Abs(index) % DemoKinds.Length];
            return index >= 0 && index < chartKinds.Count ? chartKinds[index] : 0;
        }
        private double SpawnBeatOf(int index) => HasLevel ? chartHitBeats[index] - travelBeats : index * (double)demoSpacingBeats;
        private bool HasMoreSpawns => HasLevel ? nextSpawnIndex < chartKinds.Count : nextSpawnIndex < demoItemCount;
        private double FeverStartBeat
        {
            get
            {
                if (HasLevel)
                    return levelFeverStartBeat >= 0f ? levelFeverStartBeat : chartHitBeats[chartHitBeats.Count - 1] + .5f;
                return (demoItemCount - 1) * (double)demoSpacingBeats + travelBeats + .5f;
            }
        }

        private void Start()
        {
            if (editPreview != null) editPreview.SetActive(false);
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            hitClip = MakeTone("Impact", 110f, 0.12f, 0.2f);
            humClip = MakeLoopTone("Charge hum", 220f, .5f, .5f);
            chargeHum = gameObject.AddComponent<AudioSource>();
            chargeHum.clip = humClip;
            chargeHum.loop = true;
            chargeHum.playOnAwake = false;
            chargeHum.volume = 0f;
            dingClips[0] = MakeTone("Ding 30", 880f, .16f, .3f);
            dingClips[1] = MakeTone("Ding 50", 1108f, .16f, .3f);
            dingClips[2] = MakeTone("Ding 70", 1318f, .2f, .3f);
            impactClips[0] = MakeTone("Impact soft", 190f, .10f, .3f);
            impactClips[1] = MakeTone("Impact medium", 140f, .13f, .34f);
            impactClips[2] = MakeTone("Impact hard", 90f, .2f, .42f);
            weakClip = MakeTone("Weak hit", 65f, .08f, .25f);
            overClip = MakeTone("Overcharge", 95f, .4f, .32f);
            whiffClip = MakeTone("Whiff", 420f, .06f, .08f);
            cam = Camera.main;
            if (cam != null) cameraBasePosition = cam.transform.position;
            GameObject zone = GameObject.Find("Hammer Strike Zone Circle");
            if (zone != null)
            {
                zoneRenderer = zone.GetComponent<Renderer>();
                // the ring mesh is 1.45 wide: scale it to the real hit zone
                zoneBaseScale = zone.transform.localScale * (strikeHalfWidth * 2f / 1.45f);
                zone.transform.localScale = zoneBaseScale;
                if (zoneRenderer != null)
                {
                    zoneBaseColor = zoneRenderer.material.GetColor("_BaseColor");
                    zoneBaseEmission = zoneRenderer.material.GetColor("_EmissionColor");
                }
            }
            travelBeats = 3f + extraTravelBeats;
            LoadLevel();
            BuildHud();
            RestartRound();
        }

        // Parses the Level JSON and applies bpm / T0 / scoring / fever to the game.
        private void LoadLevel()
        {
            level = null;
            chartKinds.Clear();
            chartHitBeats.Clear();
            TextAsset source = levelJson;
            if (source == null && !string.IsNullOrEmpty(levelResourcePath)) source = Resources.Load<TextAsset>(levelResourcePath);
            if (source == null) return;

            ChargeLevelData data;
            try { data = JsonUtility.FromJson<ChargeLevelData>(source.text); }
            catch (System.Exception e) { Debug.LogError("[ChargeSmash] Level JSON is invalid: " + e.Message); return; }
            if (data == null || data.chart == null || data.chart.Count == 0)
            {
                Debug.LogError("[ChargeSmash] Level JSON has no chart. Falling back to the demo pattern.");
                return;
            }

            data.chart.Sort((a, b) => a.hitBeat.CompareTo(b.hitBeat));
            foreach (ChargeLevelNote note in data.chart)
            {
                int kind;
                switch ((note.type ?? "").ToLowerInvariant())
                {
                    case "soft": kind = 0; break;
                    case "medium": kind = 1; break;
                    case "hard": kind = 2; break;
                    default:
                        Debug.LogWarning($"[ChargeSmash] Note #{note.id}: unknown type '{note.type}', using soft.");
                        kind = 0; break;
                }
                chartKinds.Add(kind);
                chartHitBeats.Add(note.hitBeat);
            }

            level = data;
            bpm = Mathf.Max(30f, data.bpm);
            travelBeats = Mathf.Clamp(data.travelTimeBeats + extraTravelBeats, 2f, 8f);
            levelFeverStartBeat = data.feverStartBeat;
            if (data.feverDurationSec > 0f) feverSeconds = data.feverDurationSec;
            if (data.scoringConfig != null)
            {
                baseScore = data.scoringConfig.baseScore;
                comboBonus = data.scoringConfig.comboBonus;
                comboCap = data.scoringConfig.comboCap;
            }
            Debug.Log($"[ChargeSmash] Loaded level '{data.levelId}' ({data.levelName}): {chartKinds.Count} items, {bpm} BPM, travel {travelBeats} beats (no music).");
        }

        // ---------------------------------------------------------------- HUD (built at runtime)
        private void BuildHud()
        {
            Canvas canvas = scoreText != null ? scoreText.canvas : Object.FindFirstObjectByType<Canvas>();
            if (canvas == null) return;
            canvas = canvas.rootCanvas;
            Font font = scoreText != null ? scoreText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // The old Charge Circle / Charge Bar / hearts HUD does not exist in the F/J mechanic.
            string[] legacy =
            {
                "Three Hearts", "Result Scale", "Current Object Timing", "Long Charge Bar Back",
                "Charge Bar Track", "Perfect Label", "Charge Circle - fixed 0 and T2 rings", "Charge Label"
            };
            foreach (string name in legacy)
            {
                Transform t = canvas.transform.Find(name);
                if (t != null) t.gameObject.SetActive(false);
            }
            Transform old = canvas.transform.Find("Battery HUD");
            if (old != null) Destroy(old.gameObject);
            old = canvas.transform.Find("Fever HUD");
            if (old != null) Destroy(old.gameObject);

            // ---- vertical battery ----
            RectTransform root = MakeRect(canvas.transform, "Battery HUD", new Vector2(0, 0), new Vector2(0, 0), new Vector2(95f, 410f), new Vector2(150f, 400f));
            Color rim = new Color(.86f, .9f, .92f);
            MakeImage(root, "Terminal", new Vector2(55f, 306f), new Vector2(40f, 16f), rim);
            MakeImage(root, "Border", new Vector2(12f, 0f), new Vector2(126f, 306f), rim);
            MakeImage(root, "Inside", new Vector2(15f, 3f), new Vector2(120f, 300f), new Color(.06f, .08f, .1f));
            RectTransform fill = MakeImage(root, "Fill", new Vector2(18f, BatteryInnerBottom), new Vector2(114f, 0f), new Color(.25f, .88f, .38f));
            batteryFill = fill;
            batteryFillImage = fill.GetComponent<Image>();
            tickLabels.Clear();
            for (int i = 0; i < 3; i++)
            {
                float y = BatteryInnerBottom + RequiredOf(i) * BatteryInnerHeight;
                MakeImage(root, "Tick " + (i + 1), new Vector2(15f, y - 1.5f), new Vector2(120f, 3f), new Color(1f, 1f, 1f, .9f));
                Text label = MakeText(root, "Tick label " + (i + 1), new Vector2(21f, y + 2f), new Vector2(116f, 22f), 17, TextAnchor.LowerLeft, Color.white, font, true);
                label.text = $"{Mathf.RoundToInt(RequiredOf(i) * 100f)}% {KindNames[i]}";
                tickLabels.Add(label);
            }
            batteryPercentText = MakeText(root, "Percent", new Vector2(0f, 328f), new Vector2(150f, 46f), 38, TextAnchor.MiddleCenter, Color.white, font, true);
            batteryStateText = MakeText(root, "State", new Vector2(-55f, 372f), new Vector2(260f, 26f), 17, TextAnchor.MiddleCenter, new Color(1f, .87f, .49f), font, true);

            // ---- fever banner ----
            RectTransform feverRoot = MakeRect(canvas.transform, "Fever HUD", new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            feverRoot.offsetMin = Vector2.zero;
            feverRoot.offsetMax = Vector2.zero;
            RectTransform tint = MakeImage(feverRoot, "Fever Tint", Vector2.zero, Vector2.zero, new Color(1f, .45f, .1f, 0f));
            tint.anchorMin = Vector2.zero;
            tint.anchorMax = Vector2.one;
            tint.offsetMin = Vector2.zero;
            tint.offsetMax = Vector2.zero;
            feverTint = tint.GetComponent<Image>();
            feverTint.raycastTarget = false;
            feverText = MakeText(feverRoot, "Fever Text", Vector2.zero, new Vector2(900f, 90f), 56, TextAnchor.MiddleCenter, new Color(1f, .62f, .15f), font, true);
            RectTransform ft = feverText.rectTransform;
            ft.anchorMin = ft.anchorMax = new Vector2(.5f, 1f);
            ft.pivot = new Vector2(.5f, 1f);
            ft.anchoredPosition = new Vector2(0f, -215f);
            feverText.text = "";
            feverRoot.gameObject.SetActive(false);

            // ---- item tags / score popups and the impact flash ----
            hudFont = font;
            RectTransform tags = MakeRect(canvas.transform, "Item Tags", new Vector2(0, 0), new Vector2(1, 1), Vector2.zero, Vector2.zero);
            tags.offsetMin = Vector2.zero;
            tags.offsetMax = Vector2.zero;
            tagRoot = tags;
            RectTransform flash = MakeImage(canvas.transform, "Impact Flash", Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0f));
            flash.anchorMin = Vector2.zero;
            flash.anchorMax = Vector2.one;
            flash.pivot = new Vector2(.5f, .5f);
            flash.offsetMin = Vector2.zero;
            flash.offsetMax = Vector2.zero;
            flashImage = flash.GetComponent<Image>();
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

        private static RectTransform MakeImage(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = MakeRect(parent, name, new Vector2(0, 0), new Vector2(0, 0), pos, size);
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rt;
        }

        private static Text MakeText(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, TextAnchor anchor, Color color, Font font, bool outline)
        {
            RectTransform rt = MakeRect(parent, name, new Vector2(0, 0), new Vector2(0, 0), pos, size);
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

        private float RequiredOf(int kind)
        {
            if (requiredEnergy == null || requiredEnergy.Length == 0) return .3f + .2f * kind;
            return requiredEnergy[Mathf.Clamp(kind, 0, requiredEnergy.Length - 1)];
        }

        private int ScoreOf(int kind)
        {
            if (itemScore == null || itemScore.Length == 0) return 100;
            return itemScore[Mathf.Clamp(kind, 0, itemScore.Length - 1)];
        }

        private static int Percent(float value) => Mathf.FloorToInt(value * 100f + .0001f);

        // ---------------------------------------------------------------- round control
        public void RestartRound()
        {
            foreach (MovingItem item in items)
            {
                if (item.visual != null) Destroy(item.visual);
                if (item.tag != null) Destroy(item.tag.gameObject);
            }
            items.Clear();
            foreach (Popup p in popups) if (p.text != null) Destroy(p.text.gameObject);
            popups.Clear();
            pendingTarget = null;
            reboundStartDsp = -1;
            shakeAmount = 0f;
            flashAlpha = 0f;
            // No music: beat 0 of the chart starts a moment after the round begins.
            startDsp = Now + (HasLevel ? 0.5 : 0.15);
            phase = Phase.Idle;
            energy = 0f;
            hammerEnergy = 0f;
            lockUntilDsp = 0;
            nextSpawnIndex = 0;
            score = 0;
            combo = 0;
            feverStarted = false;
            feverActive = false;
            feverDone = false;
            feverHits = 0;
            feverSpawned = 0;
            feverSlamStartDsp = -1;
            gameOver = false;
            overFlash = 0f;
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (gameOverPanel != null) gameOverPanel.SetActive(false);
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);
            UpdateHammerPose(Now);
            ShowFeedback("GIỮ F ĐỂ SẠC  •  THẢ F ĐỂ CHUYỂN ĐIỆN  •  BẤM J ĐỂ ĐẬP", new Color(1f, .87f, .49f), 3.0);
            UpdateHud();
        }

        private void Update()
        {
            double now = Now;
            if (gameOver)
            {
                UpdateHammerPose(now);
                if (now > gameOverDsp + .7 && AnyRestartPressed()) RestartRound();
                prevDebugCharge = debugChargeHeld;
                return;
            }

            if (now < startDsp) { prevDebugCharge = debugChargeHeld; return; }
            double elapsedBeats = (now - startDsp) / BeatSeconds;

            while (HasMoreSpawns && elapsedBeats >= SpawnBeatOf(nextSpawnIndex))
            {
                int index = nextSpawnIndex++;
                Spawn(index, KindOf(index), startDsp + SpawnBeatOf(index) * BeatSeconds, 1f, false);
            }
            if (feverEnabled && !feverStarted && elapsedBeats >= FeverStartBeat) BeginFever(now);
            if (feverActive) UpdateFever(now);

            UpdateItems(now);
            UpdateInput(now);
            UpdatePhase(now);
            UpdateVisuals(now);
            CheckLevelComplete();
            prevDebugCharge = debugChargeHeld;
        }

        private void CheckLevelComplete()
        {
            if (gameOver || HasMoreSpawns || items.Count > 0) return;
            if (feverEnabled && !feverDone) return;
            gameOver = true;
            gameOverDsp = Now;
            phase = Phase.Idle;
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (chargeHum != null) chargeHum.Stop();
            string fever = feverEnabled && feverHits > 0 ? $"\nFEVER: {feverHits} ĐỒ" : "";
            if (finalScoreText != null) finalScoreText.text = $"HOÀN THÀNH!\nĐIỂM: {score:N0}{fever}\nBẤM F / J HOẶC CLICK ĐỂ CHƠI LẠI";
            if (feedbackText != null) feedbackText.text = "";
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);
            if (gameOverPanel != null) gameOverPanel.SetActive(true);
        }

        // ---------------------------------------------------------------- items
        private MovingItem Spawn(int index, int kind, double spawnDsp, float speedMul, bool fever)
        {
            if (itemPrefabs == null || itemPrefabs.Length <= kind || itemPrefabs[kind] == null) return null;
            GameObject go = Instantiate(itemPrefabs[kind], new Vector3(SpawnX, ObjectY, 0), Quaternion.identity, spawnedItemsRoot);
            go.name = $"{(fever ? "Fever item" : "Item")} {index + 1} - {(kind == 0 ? "Soft" : kind == 1 ? "Medium" : "Hard")}";
            MovingItem item = new MovingItem { index = index, kind = kind, spawnDsp = spawnDsp, speedMul = speedMul, fever = fever, visual = go };
            if (!fever && showEnergyTags && tagRoot != null)
            {
                Text tag = MakeText(tagRoot, "Tag", Vector2.zero, new Vector2(120f, 40f), 28, TextAnchor.MiddleCenter, Color.white, hudFont, true);
                RectTransform tr = tag.rectTransform;
                tr.anchorMin = tr.anchorMax = new Vector2(.5f, .5f);
                tr.pivot = new Vector2(.5f, .5f);
                tag.text = Mathf.RoundToInt(RequiredOf(kind) * 100f) + "%";
                item.tag = tag;
            }
            items.Add(item);
            return item;
        }

        private float ItemX(MovingItem item, double now)
        {
            float speed = (SpawnX - HammerX) / (float)TravelSeconds * item.speedMul;
            return SpawnX - speed * (float)(now - item.spawnDsp);
        }

        private void UpdateItems(double now)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                MovingItem item = items[i];
                float x = ItemX(item, now);
                if (item.visual != null) item.visual.transform.position = new Vector3(x, ObjectY, 0);
                // Items nobody smashed simply leave the belt. There is no penalty for skipping one.
                if (x < ExitX || item.resolved)
                {
                    if (item.visual != null) Destroy(item.visual);
                    if (item.tag != null) Destroy(item.tag.gameObject);
                    items.RemoveAt(i);
                }
            }
        }

        private MovingItem FindClosestItem(double now, float reach, bool feverOnlyAllowed)
        {
            MovingItem best = null;
            float bestDistance = reach;
            foreach (MovingItem item in items)
            {
                if (item.resolved || item.visual == null) continue;
                float distance = Mathf.Abs(ItemX(item, now) - HammerX);
                if (distance > bestDistance) continue;
                best = item;
                bestDistance = distance;
            }
            return best;
        }

        // ---------------------------------------------------------------- input
        private void UpdateInput(double now)
        {
            bool charge = ChargePressedThisFrame();
            bool smash = SmashPressedThisFrame();

            if (feverActive)
            {
                if (smash) FeverSmash(now);
                return;
            }

            switch (phase)
            {
                case Phase.Idle:
                    if (charge) StartCharge(now);
                    else if (smash) ShowFeedback("CHƯA CÓ ĐIỆN  •  GIỮ F ĐỂ SẠC", new Color(1f, .65f, .27f), .8);
                    break;
                case Phase.Transferring:
                case Phase.Armed:
                    if (smash) StartDrop(now);
                    break;
            }
        }

        private void StartCharge(double now)
        {
            phase = Phase.Charging;
            chargeStartDsp = now;
            energy = 0f;
            hammerEnergy = 0f;
            lastThresholdTier = -1;
        }

        private void UpdatePhase(double now)
        {
            if (feverActive) return;
            switch (phase)
            {
                case Phase.Charging:
                {
                    double full = chargeFullBeats * BeatSeconds;
                    double held = now - chargeStartDsp;
                    energy = Mathf.Clamp01((float)(held / full));
                    for (int tier = 0; tier < 3; tier++)
                    {
                        if (tier <= lastThresholdTier) continue;
                        if (Percent(energy) + energyForgivenessPercent < Mathf.RoundToInt(RequiredOf(tier) * 100f)) continue;
                        lastThresholdTier = tier;
                        Play(dingClips[tier], 1f);
                    }
                    if (held > full + overchargeGraceSeconds) Overcharge(now);
                    else if (!ChargeHeld()) ReleaseCharge(now);
                    break;
                }
                case Phase.Transferring:
                    if (now - transferStartDsp >= transferSeconds)
                    {
                        phase = Phase.Armed;
                        hammerEnergy = energy;
                    }
                    break;
                case Phase.Dropping:
                    if (now - dropStartDsp >= hammerDropSeconds) Impact(now);
                    break;
                case Phase.Locked:
                    if (now >= lockUntilDsp)
                    {
                        phase = Phase.Idle;
                        energy = 0f;
                    }
                    break;
            }
        }

        private void ReleaseCharge(double now)
        {
            if (energy < .03f)
            {
                // a tap on F: nothing worth moving into the hammer
                phase = Phase.Idle;
                energy = 0f;
                return;
            }
            hammerEnergy = energy;
            phase = Phase.Transferring;
            transferStartDsp = now;
            ShowFeedback($"BÚA {Percent(hammerEnergy)}%  •  BẤM J ĐỂ ĐẬP", new Color(.68f, 1f, .46f), 1.6);
        }

        private void Overcharge(double now)
        {
            phase = Phase.Locked;
            lockUntilDsp = now + overchargeLockSeconds;
            hammerEnergy = 0f;
            energy = 1f;
            combo = 0;
            overFlash = .7f;
            Play(overClip, 1f);
            AddShake(.14f);
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (overchargeEffectPrefab != null)
            {
                GameObject effect = Instantiate(overchargeEffectPrefab, Vector3.zero, Quaternion.identity);
                Destroy(effect, .7f);
            }
            ShowFeedback($"QUÁ TẢI!  BÚA BỊ KHÓA {overchargeLockSeconds:0}s", new Color(1f, .35f, .31f), overchargeLockSeconds);
            UpdateHud();
        }

        private void StartDrop(double now)
        {
            dropFromAngle = HammerAngleNow(now);
            dropStartDsp = now;
            phase = Phase.Dropping;
            // The target is chosen the moment J is pressed, so what you see under the hammer is what you hit.
            pendingTarget = FindClosestItem(now, strikeHalfWidth, false);
            if (chargeElectricity != null) chargeElectricity.Stop();
        }

        // The hammer landed: decide what happened to the item under it.
        private void Impact(double now)
        {
            float stored = hammerEnergy;
            hammerEnergy = 0f;
            energy = 0f;
            phase = Phase.Idle;
            MovingItem target = pendingTarget;
            pendingTarget = null;
            if (target != null && (target.resolved || target.visual == null)) target = null;
            reboundStartDsp = now;
            if (target == null)
            {
                Play(whiffClip, 1f);
                reboundStrength = .35f;
                combo = 0;
                ShowFeedback("TRƯỢT", new Color(1f, .65f, .27f), .9);
                UpdateHud();
                return;
            }

            int have = Percent(stored);
            int need = Mathf.RoundToInt(RequiredOf(target.kind) * 100f);
            if (have + energyForgivenessPercent < need)
            {
                Play(weakClip, 1f);
                reboundStrength = .5f;
                AddShake(.05f);
                Crack(target);
                ShowFeedback($"KHÔNG ĐỦ LỰC  {have}% < {need}%", new Color(1f, .65f, .27f), 1.3);
                UpdateHud();
                return;
            }

            int earned = Mathf.RoundToInt(ScoreOf(target.kind) * (baseScore / 100f) * ComboMultiplier());
            score += earned;
            combo++;
            int tier = Mathf.Clamp(target.kind, 0, 2);
            Vector3 hitPos = target.visual != null ? target.visual.transform.position : new Vector3(HammerX, ObjectY, 0f);
            Play(impactClips[tier], 1f);
            reboundStrength = 1f + tier * .3f;
            AddShake(.09f + tier * .09f);
            flashAlpha = Mathf.Max(flashAlpha, .12f + tier * .1f);
            SpawnPopup($"+{earned}", hitPos, tier);
            Smash(target);
            ShowFeedback($"{KindNames[Mathf.Clamp(target.kind, 0, 2)]}  +{earned}", new Color(.68f, 1f, .46f), 1.0);
            UpdateHud();
        }

        private float ComboMultiplier() => Mathf.Min(1f + combo * comboBonus, comboCap);

        // ---------------------------------------------------------------- fever
        private void BeginFever(double now)
        {
            feverStarted = true;
            feverActive = true;
            feverStartDsp = now;
            feverNextSpawnDsp = now;
            float travelFever = (float)TravelSeconds / Mathf.Max(.2f, feverSpeedMultiplier);
            feverTapEndDsp = now + travelFever + feverSeconds;
            feverRng = new System.Random(20261125);
            feverHits = 0;
            feverSpawned = 0;
            phase = Phase.Idle;
            energy = 0f;
            hammerEnergy = 0f;
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(true);
            ShowFeedback("FEVER!  GÕ J LIÊN TỤC!", new Color(1f, .62f, .15f), 2.0);
        }

        private void UpdateFever(double now)
        {
            double spawnEnd = feverStartDsp + feverSeconds;
            while (now >= feverNextSpawnDsp && feverNextSpawnDsp < spawnEnd)
            {
                int kind = feverRng.Next(0, 3);
                Spawn(1000 + feverSpawned++, kind, feverNextSpawnDsp, Mathf.Max(.2f, feverSpeedMultiplier), true);
                feverNextSpawnDsp += Mathf.Max(.08f, feverIntervalSeconds);
            }
            if (now >= feverTapEndDsp + .35 && now >= spawnEnd)
            {
                bool anyFever = false;
                foreach (MovingItem item in items) if (item.fever) { anyFever = true; break; }
                if (!anyFever)
                {
                    feverActive = false;
                    feverDone = true;
                    feverSlamStartDsp = -1;
                    if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);
                    ShowFeedback($"FEVER XONG!  {feverHits} ĐỒ", new Color(1f, .62f, .15f), 2.0);
                }
            }
        }

        // In fever every J press slams the hammer and breaks the closest item, whatever its type.
        private void FeverSmash(double now)
        {
            feverSlamStartDsp = now;
            if (sfx != null && hitClip != null) sfx.PlayOneShot(hitClip, .6f);
            MovingItem target = FindClosestItem(now, feverReach, true);
            if (target == null) return;
            score += feverScore;
            feverHits++;
            Smash(target);
            if (feedbackText != null)
            {
                feedbackText.text = $"+{feverScore}";
                feedbackText.color = new Color(1f, .83f, .4f);
            }
            feedbackUntilDsp = now + .35;
            UpdateHud();
        }

        // ---------------------------------------------------------------- item feedback
        private void Crack(MovingItem item)
        {
            if (item.cracked || item.visual == null) return;
            item.cracked = true;
            Transform cracks = item.visual.transform.Find("Crack Lines");
            if (cracks != null) cracks.gameObject.SetActive(true);
            Renderer[] renderers = item.visual.GetComponentsInChildren<Renderer>();
            foreach (Renderer renderer in renderers)
                if (renderer.material.HasProperty("_BaseColor"))
                    renderer.material.color *= .7f;
        }

        private void Smash(MovingItem item)
        {
            item.resolved = true;
            if (item.visual == null) return;
            Renderer[] renderers = item.visual.GetComponentsInChildren<Renderer>();
            Color tint = renderers.Length > 0 ? renderers[0].material.color : Color.gray;
            int pieces = item.fever ? 4 : 5 + Mathf.Clamp(item.kind, 0, 2) * 4;
            for (int i = 0; i < pieces; i++)
            {
                GameObject chunk = fragmentPrefab != null ? Instantiate(fragmentPrefab) : GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "Smash fragment";
                chunk.transform.position = item.visual.transform.position + new Vector3(Random.Range(-.2f, .2f), .3f, 0);
                chunk.transform.localScale = Vector3.one * Random.Range(.12f, .24f);
                Renderer r = chunk.GetComponentInChildren<Renderer>();
                if (r != null) r.material.color = tint;
                Rigidbody body = chunk.AddComponent<Rigidbody>();
                body.AddForce(new Vector3(Random.Range(-2f, 2f), Random.Range(2f, 5f), Random.Range(-1f, 1f)), ForceMode.Impulse);
                Destroy(chunk, .8f);
            }
            Destroy(item.visual);
            item.visual = null;
        }

        private void ShowFeedback(string message, Color tint, double seconds)
        {
            if (feedbackText != null)
            {
                feedbackText.text = message;
                feedbackText.color = tint;
            }
            feedbackUntilDsp = Now + seconds;
        }

        private void UpdateHud()
        {
            if (scoreText != null) scoreText.text = $"SCORE  {score:N0}";
            if (comboText != null) comboText.text = $"COMBO {combo}   ×{ComboMultiplier():0.0}";
        }

        // ---------------------------------------------------------------- hammer
        private float HammerAngleForEnergy(float value)
        {
            // Upright at 50 %, almost horizontal behind the pivot at 85 %.
            value = Mathf.Clamp01(value);
            if (value <= .5f)
                return Mathf.Lerp(hammerRestAngle, 90f, value * 2f);
            if (value <= .85f)
                return Mathf.Lerp(90f, 170f, (value - .5f) / .35f);
            return Mathf.Lerp(170f, hammerMaxRaiseAngle, (value - .85f) / .15f);
        }

        private float HammerAngleNow(double now)
        {
            if (feverSlamStartDsp >= 0)
            {
                float p = Mathf.Clamp01((float)((now - feverSlamStartDsp) / FeverSlamSeconds));
                if (p >= 1f) feverSlamStartDsp = -1;
                return Mathf.Lerp(FeverRaiseAngle, hammerRestAngle, p * p);
            }
            if (feverActive) return hammerRestAngle;
            switch (phase)
            {
                case Phase.Transferring:
                {
                    float p = Mathf.Clamp01((float)((now - transferStartDsp) / Mathf.Max(.05f, transferSeconds)));
                    float ease = 1f - Mathf.Pow(1f - p, 3f);
                    return Mathf.Lerp(hammerRestAngle, HammerAngleForEnergy(hammerEnergy), ease);
                }
                case Phase.Armed:
                    // charged hammer trembles slightly while it waits for J
                    return HammerAngleForEnergy(hammerEnergy) + Mathf.Sin((float)now * 38f) * 1.1f * Mathf.Clamp01(hammerEnergy + .2f);
                case Phase.Dropping:
                {
                    // free fall: distance grows with t^2, so the hammer is slow at first and slams at the end
                    float p = Mathf.Clamp01((float)((now - dropStartDsp) / Mathf.Max(.03f, hammerDropSeconds)));
                    return Mathf.Lerp(dropFromAngle, hammerRestAngle, p * p);
                }
                case Phase.Locked:
                    return hammerRestAngle + Mathf.Sin((float)now * 30f) * 2f;
                default:
                {
                    float q = (float)((now - reboundStartDsp) / .16);
                    if (reboundStartDsp >= 0 && q >= 0f && q < 1f)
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

        // ---------------------------------------------------------------- visuals
        private float DisplayedEnergy(double now)
        {
            switch (phase)
            {
                case Phase.Charging:
                    return energy;
                case Phase.Transferring:
                {
                    // the battery drains while the energy flows into the hammer
                    float p = Mathf.Clamp01((float)((now - transferStartDsp) / Mathf.Max(.05f, transferSeconds)));
                    return Mathf.Lerp(hammerEnergy, 0f, Mathf.SmoothStep(0f, 1f, p));
                }
                case Phase.Locked:
                {
                    double lockStart = lockUntilDsp - overchargeLockSeconds;
                    return Mathf.Lerp(1f, 0f, Mathf.Clamp01((float)((now - lockStart) / .35)));
                }
                default:
                    return 0f;
            }
        }

        private void UpdateVisuals(double now)
        {
            if (now > feedbackUntilDsp && feedbackText != null) feedbackText.text = "";
            float shown = DisplayedEnergy(now);
            overFlash = Mathf.Max(0f, overFlash - Time.deltaTime);
            UpdateBatteryHud(now, shown);
            UpdateFeverHud(now);
            UpdateFeel(now);
            UpdateHammerPose(now);

            bool flowing = phase == Phase.Charging || phase == Phase.Transferring;
            if (motorWheel != null)
                motorWheel.Rotate(0, 0, Time.deltaTime * (flowing ? 400f : 80f), Space.Self);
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
                // electricity runs battery -> hammer while energy is moving and while the hammer stays charged
                bool on = (phase == Phase.Transferring || phase == Phase.Armed) && !gameOver;
                chargeElectricity.SetCharge(on, Mathf.Max(.45f, hammerEnergy), System.Math.Max(0.0, now - transferStartDsp));
            }
            if (beltSlats != null)
            {
                foreach (Transform slat in beltSlats)
                {
                    if (slat == null) continue;
                    float x = slat.localPosition.x - Time.deltaTime * 2f;
                    if (x < -5.2f) x += 14f;
                    slat.localPosition = new Vector3(x, slat.localPosition.y, slat.localPosition.z);
                }
            }
        }

        private void UpdateBatteryHud(double now, float shown)
        {
            if (batteryFill == null) return;
            batteryFill.sizeDelta = new Vector2(batteryFill.sizeDelta.x, BatteryInnerHeight * Mathf.Clamp01(shown));

            Color green = new Color(.25f, .88f, .38f);
            Color color = green;
            if (phase == Phase.Locked || overFlash > 0f)
                color = Mathf.FloorToInt((float)now * 12f) % 2 == 0 ? new Color(1f, .2f, .17f) : new Color(.55f, .1f, .1f);
            else if (phase == Phase.Charging && shown > .85f)
            {
                // warn: the battery is almost full, release F now
                color = Color.Lerp(green, new Color(1f, .55f, .15f), (shown - .85f) / .15f);
                if (shown > .95f && Mathf.FloorToInt((float)now * 14f) % 2 == 0) color = new Color(1f, .25f, .2f);
            }
            batteryFillImage.color = color;

            float reference = phase == Phase.Armed || phase == Phase.Transferring ? hammerEnergy : shown;
            for (int i = 0; i < tickLabels.Count; i++)
            {
                bool enough = Percent(reference) + energyForgivenessPercent >= Mathf.RoundToInt(RequiredOf(i) * 100f);
                tickLabels[i].color = enough && reference > 0f ? Color.white : new Color(1f, 1f, 1f, .62f);
            }

            string percent, state;
            Color stateColor = new Color(1f, .87f, .49f);
            switch (phase)
            {
                case Phase.Charging:
                    percent = Percent(energy) + "%";
                    state = "THẢ F ĐỂ CHUYỂN ĐIỆN";
                    break;
                case Phase.Transferring:
                    percent = Percent(hammerEnergy) + "%";
                    state = "ĐIỆN ĐANG CHẠY SANG BÚA";
                    break;
                case Phase.Armed:
                    percent = Percent(hammerEnergy) + "%";
                    state = "BÚA SẴN SÀNG  •  BẤM J";
                    stateColor = new Color(.68f, 1f, .46f);
                    break;
                case Phase.Dropping:
                    percent = Percent(hammerEnergy) + "%";
                    state = "";
                    break;
                case Phase.Locked:
                    percent = "QUÁ TẢI";
                    state = $"BÚA BỊ KHÓA {System.Math.Max(0.0, lockUntilDsp - now):0.0}s";
                    stateColor = new Color(1f, .35f, .31f);
                    break;
                default:
                    percent = feverActive ? "" : "0%";
                    state = feverActive ? "" : "GIỮ F ĐỂ SẠC";
                    break;
            }
            batteryPercentText.text = percent;
            batteryPercentText.color = phase == Phase.Locked ? stateColor : Color.white;
            batteryStateText.text = state;
            batteryStateText.color = stateColor;
        }

        private void UpdateFeverHud(double now)
        {
            if (feverText == null) return;
            if (!feverActive)
            {
                if (feverTint != null) feverTint.color = new Color(1f, .45f, .1f, 0f);
                return;
            }
            double remain = feverTapEndDsp - now;
            feverText.text = now < feverStartDsp + (feverTapEndDsp - feverStartDsp - feverSeconds)
                ? "FEVER!  GÕ J!"
                : $"FEVER!  GÕ J!   {Mathf.Max(0f, (float)remain):0.0}s   x{feverHits}";
            float pulse = 1f + .06f * Mathf.Sin((float)now * 16f);
            feverText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
            if (feverTint != null)
                feverTint.color = new Color(1f, .45f, .1f, .07f + .05f * Mathf.Sin((float)now * 9f));
        }

        // ---------------------------------------------------------------- game feel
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
            Text text = MakeText(tagRoot, "Popup", Vector2.zero, new Vector2(240f, 70f), 40 + tier * 10, TextAnchor.MiddleCenter, colors[Mathf.Clamp(tier, 0, 2)], hudFont, true);
            RectTransform rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.pivot = new Vector2(.5f, .5f);
            rt.anchoredPosition = from;
            text.text = message;
            popups.Add(new Popup { text = text, start = Now, from = from });
        }

        private void UpdateFeel(double now)
        {
            // energy tags above the items: green once the hammer (or the battery) has enough
            float reference = phase == Phase.Charging ? energy
                : (phase == Phase.Transferring || phase == Phase.Armed || phase == Phase.Dropping) ? hammerEnergy : 0f;
            foreach (MovingItem item in items)
            {
                if (item.tag == null) continue;
                bool show = showEnergyTags && !feverActive && !item.resolved && item.visual != null;
                if (item.tag.gameObject.activeSelf != show) item.tag.gameObject.SetActive(show);
                if (!show) continue;
                float x = ItemX(item, now);
                Vector2 pos;
                if (WorldToHud(new Vector3(x, ObjectY + 1.35f, 0f), out pos)) item.tag.rectTransform.anchoredPosition = pos;
                bool enough = Percent(reference) + energyForgivenessPercent >= Mathf.RoundToInt(RequiredOf(item.kind) * 100f);
                item.tag.color = enough && reference > 0f ? new Color(.55f, 1f, .45f) : new Color(1f, 1f, 1f, .8f);
                float s = Mathf.Abs(x - HammerX) <= strikeHalfWidth ? 1.25f : 1f;
                item.tag.rectTransform.localScale = new Vector3(s, s, 1f);
            }

            // score popups float up and fade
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

            // impact flash
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.deltaTime * 2.5f);
            if (flashImage != null) flashImage.color = new Color(1f, 1f, 1f, flashAlpha);

            // the strike-zone ring lights up as an item gets close and turns green while it is inside
            if (zoneRenderer != null)
            {
                float closest = float.MaxValue;
                foreach (MovingItem item in items)
                {
                    if (item.resolved || item.visual == null || item.fever) continue;
                    closest = Mathf.Min(closest, Mathf.Abs(ItemX(item, now) - HammerX));
                }
                float glow = 0f;
                if (closest <= strikeHalfWidth) glow = 1f;
                else if (closest < strikeHalfWidth + 2f) glow = .3f * (1f - (closest - strikeHalfWidth) / 2f);
                if (feverActive) glow = 0f;
                float pulse = glow >= 1f ? .85f + .15f * Mathf.Sin((float)now * 24f) : 1f;
                Material m = zoneRenderer.material;
                m.SetColor("_BaseColor", Color.Lerp(zoneBaseColor, new Color(.55f, 1f, .45f, 1f), glow));
                m.SetColor("_EmissionColor", Color.Lerp(zoneBaseEmission, new Color(.5f, 2.6f, .5f), glow) * pulse);
                zoneRenderer.transform.localScale = zoneBaseScale * (1f + .1f * glow);
            }

            // charge hum climbs in pitch with the battery level
            if (chargeHum != null)
            {
                bool humOn = feedbackSounds && phase == Phase.Charging;
                if (humOn && !chargeHum.isPlaying) chargeHum.Play();
                chargeHum.volume = Mathf.MoveTowards(chargeHum.volume, humOn ? .12f : 0f, Time.deltaTime * 5f);
                chargeHum.pitch = .8f + energy * 1.5f;
                if (!humOn && chargeHum.volume <= 0f && chargeHum.isPlaying) chargeHum.Stop();
            }
        }

        // ---------------------------------------------------------------- input helpers (F = charge, J = smash)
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
