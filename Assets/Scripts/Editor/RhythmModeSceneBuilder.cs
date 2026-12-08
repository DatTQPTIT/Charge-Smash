using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;

namespace ChargeAndSmash.RhythmMode.Editor
{
    public class RhythmModeSceneBuilder
    {
        [MenuItem("Charge & Smash/Build Beat Rhythm Mode Scene")]
        public static void BuildScene()
        {
            string scenePath = "Assets/Scenes/ChargeAndSmash_BeatRhythmMode.unity";
            Directory.CreateDirectory("Assets/Scenes");

            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Setup Camera with AudioListener
            GameObject camObj = new GameObject("Main Camera");
            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 4.5f;
            cam.backgroundColor = new Color(0.93f, 0.94f, 0.96f); // Clean light modern studio background
            cam.clearFlags = CameraClearFlags.SolidColor;
            camObj.transform.position = new Vector3(0, 0, -10f);
            camObj.tag = "MainCamera";
            camObj.AddComponent<AudioListener>();

            // 2. Load Sprites
            Sprite hammerSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/HammerSprite.png");
            Sprite rockSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/RockSprite.png");
            Sprite crackedRockSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/CrackedRockSprite.png");
            Sprite chargeRingSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/ChargeRingSprite.png");
            Sprite heartSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/HeartSprite.png");
            Sprite beltSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/BeltTrackSprite.png");
            Sprite targetCircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/TargetZoneCircleSprite.png");

            Material spriteMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");

            // 3. Create Managers
            GameObject gmObj = new GameObject("RhythmGameManager");
            RhythmGameManager gm = gmObj.AddComponent<RhythmGameManager>();
            gm.bpm = 100f; // 0.6s per beat

            GameObject smObj = new GameObject("RhythmSoundManager");
            RhythmSoundManager sm = smObj.AddComponent<RhythmSoundManager>();

            // 4. Create Conveyor System
            GameObject conveyorObj = new GameObject("RhythmConveyor");
            RhythmConveyor conveyor = conveyorObj.AddComponent<RhythmConveyor>();

            GameObject spawnPt = new GameObject("SpawnPoint");
            spawnPt.transform.SetParent(conveyorObj.transform);
            spawnPt.transform.position = new Vector3(7.5f, -0.6f, 0);

            GameObject hitPt = new GameObject("HitPoint");
            hitPt.transform.SetParent(conveyorObj.transform);
            hitPt.transform.position = new Vector3(-2.5f, -0.6f, 0);

            GameObject missPt = new GameObject("MissPoint");
            missPt.transform.SetParent(conveyorObj.transform);
            missPt.transform.position = new Vector3(-8.0f, -0.6f, 0);

            conveyor.spawnPoint = spawnPt.transform;
            conveyor.hitPoint = hitPt.transform;
            conveyor.missPoint = missPt.transform;
            conveyor.normalRockSprite = rockSprite;
            conveyor.crackedRockSprite = crackedRockSprite;
            conveyor.chargeRingSprite = chargeRingSprite;
            conveyor.spawnIntervalBeats = 4.0f;

            // Belt Track Visual
            GameObject beltVisual = new GameObject("BeltTrackVisual");
            beltVisual.transform.SetParent(conveyorObj.transform);
            beltVisual.transform.position = new Vector3(0, -0.8f, 0);
            SpriteRenderer beltSr = beltVisual.AddComponent<SpriteRenderer>();
            beltSr.sprite = beltSprite;
            beltSr.drawMode = SpriteDrawMode.Tiled;
            beltSr.size = new Vector2(18f, 1.4f);
            beltSr.sortingOrder = 1;
            conveyor.beltTrackRenderer = beltSr;

            // Hit Point Anvil Target Marker
            GameObject anvilObj = new GameObject("HitPointAnvilMarker");
            anvilObj.transform.SetParent(conveyorObj.transform);
            anvilObj.transform.position = hitPt.transform.position + new Vector3(0, -0.05f, 0);
            anvilObj.transform.localScale = new Vector3(1.4f, 1.4f, 1f);
            SpriteRenderer anvilSr = anvilObj.AddComponent<SpriteRenderer>();
            anvilSr.sprite = targetCircleSprite;
            anvilSr.sortingOrder = 2;

            // 5. Create Rock Template & Prefab
            GameObject rockPrefabObj = new GameObject("RhythmRockPrefab");
            rockPrefabObj.transform.position = spawnPt.transform.position;
            RhythmItem rItem = rockPrefabObj.AddComponent<RhythmItem>();

            SpriteRenderer rockSr = rockPrefabObj.AddComponent<SpriteRenderer>();
            rockSr.sprite = rockSprite;
            rockSr.sortingOrder = 5;
            rItem.rockRenderer = rockSr;

            // Rock Label Text (e.g. SẮT 0.8b)
            GameObject labelObj = new GameObject("RockLabel");
            labelObj.transform.SetParent(rockPrefabObj.transform);
            labelObj.transform.localPosition = new Vector3(0, 1.0f, 0);
            TextMesh tm = labelObj.AddComponent<TextMesh>();
            tm.fontSize = 24;
            tm.characterSize = 0.08f;
            tm.alignment = TextAlignment.Center;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(0.15f, 0.18f, 0.22f);
            rItem.labelText = tm;

            // Charge Circle Child
            GameObject circleChild = new GameObject("ChargeCircle");
            circleChild.transform.SetParent(rockPrefabObj.transform);
            circleChild.transform.localPosition = Vector3.zero;
            SpriteRenderer circleSr = circleChild.AddComponent<SpriteRenderer>();
            circleSr.sprite = chargeRingSprite;
            circleSr.sortingOrder = 6;
            rItem.chargeCircleObj = circleChild;
            rItem.chargeCircleRenderer = circleSr;

            Directory.CreateDirectory("Assets/Prefabs");
            string prefabPath = "Assets/Prefabs/RhythmRockPrefab.prefab";
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(rockPrefabObj, prefabPath);
            GameObject.DestroyImmediate(rockPrefabObj);
            conveyor.rockPrefab = savedPrefab;

            // 6. Create Hammer System
            GameObject hammerObj = new GameObject("RhythmHammer");
            hammerObj.transform.position = new Vector3(-2.5f, 0.6f, 0);
            RhythmHammer hammer = hammerObj.AddComponent<RhythmHammer>();

            GameObject pivotObj = new GameObject("HammerPivot");
            pivotObj.transform.SetParent(hammerObj.transform);
            pivotObj.transform.localPosition = Vector3.zero;
            hammer.hammerPivot = pivotObj.transform;

            GameObject visualObj = new GameObject("HammerVisual");
            visualObj.transform.SetParent(pivotObj.transform);
            visualObj.transform.localPosition = new Vector3(0.5f, 0.5f, 0);
            SpriteRenderer hammerSr = visualObj.AddComponent<SpriteRenderer>();
            hammerSr.sprite = hammerSprite;
            hammerSr.sortingOrder = 10;
            hammer.hammerRenderer = hammerSr;

            // Spark Particles
            GameObject sparksObj = new GameObject("SparkParticles");
            sparksObj.transform.SetParent(pivotObj.transform);
            sparksObj.transform.localPosition = new Vector3(0.8f, 0.8f, 0);
            ParticleSystem ps = sparksObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 0.25f;
            main.startSpeed = 3f;
            main.startSize = 0.08f;
            main.startColor = new Color(1.0f, 0.85f, 0.2f);
            var emission = ps.emission;
            emission.rateOverTime = 30;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;
            ParticleSystemRenderer psr = sparksObj.GetComponent<ParticleSystemRenderer>();
            psr.material = spriteMat;
            hammer.sparkParticles = ps;
            ps.Stop();

            // Debris Particle Prefab
            GameObject debrisObj = new GameObject("SmashDebrisPrefab");
            ParticleSystem debrisPs = debrisObj.AddComponent<ParticleSystem>();
            var dMain = debrisPs.main;
            dMain.startLifetime = 0.45f;
            dMain.startSpeed = 6f;
            dMain.startSize = 0.12f;
            dMain.startColor = new Color(0.9f, 0.9f, 0.95f);
            var dEmission = debrisPs.emission;
            dEmission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 25) });
            ParticleSystemRenderer dPsr = debrisObj.GetComponent<ParticleSystemRenderer>();
            dPsr.material = spriteMat;
            string debrisPrefabPath = "Assets/Prefabs/RhythmDebrisPrefab.prefab";
            GameObject savedDebrisPrefab = PrefabUtility.SaveAsPrefabAsset(debrisObj, debrisPrefabPath);
            GameObject.DestroyImmediate(debrisObj);
            hammer.smashDebrisPrefab = savedDebrisPrefab.GetComponent<ParticleSystem>();

            // 7. Create Canvas & UI
            GameObject canvasObj = new GameObject("Canvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            // EventSystem
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            System.Type inputModuleType = System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (inputModuleType != null)
            {
                esObj.AddComponent(inputModuleType);
            }
            else
            {
                esObj.AddComponent<StandaloneInputModule>();
            }

            // RhythmFeedbackUI Component
            RhythmFeedbackUI feedbackUI = canvasObj.AddComponent<RhythmFeedbackUI>();

            Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (defaultFont == null) defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // UI Root Container
            GameObject uiRoot = new GameObject("UIRoot");
            uiRoot.transform.SetParent(canvasObj.transform, false);
            RectTransform uiRootRt = uiRoot.AddComponent<RectTransform>();
            uiRootRt.anchorMin = Vector2.zero;
            uiRootRt.anchorMax = Vector2.one;
            uiRootRt.offsetMin = Vector2.zero;
            uiRootRt.offsetMax = Vector2.zero;

            // --- Top HUD Bar ---
            GameObject topBar = new GameObject("TopHUD");
            topBar.transform.SetParent(uiRoot.transform, false);
            RectTransform topBarRt = topBar.AddComponent<RectTransform>();
            topBarRt.anchorMin = new Vector2(0, 1);
            topBarRt.anchorMax = new Vector2(1, 1);
            topBarRt.pivot = new Vector2(0.5f, 1);
            topBarRt.anchoredPosition = new Vector2(0, -20);
            topBarRt.sizeDelta = new Vector2(0, 90);

            // Lives Panel (3 Hearts)
            GameObject livesPanel = new GameObject("LivesPanel");
            livesPanel.transform.SetParent(topBar.transform, false);
            RectTransform livesRt = livesPanel.AddComponent<RectTransform>();
            livesRt.anchorMin = new Vector2(0, 0.5f);
            livesRt.anchorMax = new Vector2(0, 0.5f);
            livesRt.pivot = new Vector2(0, 0.5f);
            livesRt.anchoredPosition = new Vector2(60, 0);
            livesRt.sizeDelta = new Vector2(220, 60);

            HorizontalLayoutGroup hlg = livesPanel.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 15;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            GameObject[] hearts = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject hObj = new GameObject($"Heart_{i}");
                hObj.transform.SetParent(livesPanel.transform, false);
                RectTransform hRt = hObj.AddComponent<RectTransform>();
                hRt.sizeDelta = new Vector2(44, 44);
                Image hImg = hObj.AddComponent<Image>();
                hImg.sprite = heartSprite;
                hearts[i] = hObj;
            }
            feedbackUI.heartObjects = hearts;

            // Score & Combo HUD
            GameObject scoreObj = new GameObject("ScoreText");
            scoreObj.transform.SetParent(topBar.transform, false);
            RectTransform scoreRt = scoreObj.AddComponent<RectTransform>();
            scoreRt.anchorMin = new Vector2(0.5f, 0.5f);
            scoreRt.anchorMax = new Vector2(0.5f, 0.5f);
            scoreRt.anchoredPosition = new Vector2(0, 10);
            scoreRt.sizeDelta = new Vector2(400, 50);
            Text scoreTxt = scoreObj.AddComponent<Text>();
            scoreTxt.font = defaultFont;
            scoreTxt.fontSize = 34;
            scoreTxt.fontStyle = FontStyle.Bold;
            scoreTxt.alignment = TextAnchor.MiddleCenter;
            scoreTxt.color = new Color(0.18f, 0.2f, 0.24f);
            scoreTxt.text = "SCORE: 0";
            feedbackUI.scoreText = scoreTxt;

            GameObject comboObj = new GameObject("ComboText");
            comboObj.transform.SetParent(topBar.transform, false);
            RectTransform comboRt = comboObj.AddComponent<RectTransform>();
            comboRt.anchorMin = new Vector2(0.5f, 0.5f);
            comboRt.anchorMax = new Vector2(0.5f, 0.5f);
            comboRt.anchoredPosition = new Vector2(0, -25);
            comboRt.sizeDelta = new Vector2(300, 40);
            Text comboTxt = comboObj.AddComponent<Text>();
            comboTxt.font = defaultFont;
            comboTxt.fontSize = 24;
            comboTxt.fontStyle = FontStyle.Bold;
            comboTxt.alignment = TextAnchor.MiddleCenter;
            comboTxt.color = new Color(0.0f, 0.65f, 1.0f);
            comboTxt.text = "";
            feedbackUI.comboText = comboTxt;

            // Time Survived Text
            GameObject timeObj = new GameObject("TimeText");
            timeObj.transform.SetParent(topBar.transform, false);
            RectTransform timeRt = timeObj.AddComponent<RectTransform>();
            timeRt.anchorMin = new Vector2(1, 0.5f);
            timeRt.anchorMax = new Vector2(1, 0.5f);
            timeRt.pivot = new Vector2(1, 0.5f);
            timeRt.anchoredPosition = new Vector2(-60, 0);
            timeRt.sizeDelta = new Vector2(200, 40);
            Text timeTxt = timeObj.AddComponent<Text>();
            timeTxt.font = defaultFont;
            timeTxt.fontSize = 26;
            timeTxt.alignment = TextAnchor.MiddleRight;
            timeTxt.color = new Color(0.3f, 0.35f, 0.4f);
            timeTxt.text = "TIME: 0s";
            feedbackUI.timeText = timeTxt;

            // --- Charge Bar UI ---
            GameObject barRoot = new GameObject("ChargeBarRoot");
            barRoot.transform.SetParent(uiRoot.transform, false);
            RectTransform barRootRt = barRoot.AddComponent<RectTransform>();
            barRootRt.anchorMin = new Vector2(0.5f, 0.5f);
            barRootRt.anchorMax = new Vector2(0.5f, 0.5f);
            barRootRt.anchoredPosition = new Vector2(0, 230);
            barRootRt.sizeDelta = new Vector2(460, 100);

            RhythmChargeBarUI chargeBarUI = barRoot.AddComponent<RhythmChargeBarUI>();

            // Bar Label
            GameObject barLabelObj = new GameObject("BarTargetLabel");
            barLabelObj.transform.SetParent(barRoot.transform, false);
            RectTransform blRt = barLabelObj.AddComponent<RectTransform>();
            blRt.anchorMin = new Vector2(0.5f, 1);
            blRt.anchorMax = new Vector2(0.5f, 1);
            blRt.pivot = new Vector2(0.5f, 1);
            blRt.anchoredPosition = new Vector2(0, 0);
            blRt.sizeDelta = new Vector2(400, 30);
            Text blTxt = barLabelObj.AddComponent<Text>();
            blTxt.font = defaultFont;
            blTxt.fontSize = 20;
            blTxt.fontStyle = FontStyle.Bold;
            blTxt.alignment = TextAnchor.MiddleCenter;
            blTxt.color = new Color(0.2f, 0.25f, 0.3f);
            blTxt.text = "MỤC TIÊU: SẮT (T1 = 0.8b)";
            chargeBarUI.rockTargetLabel = blTxt;

            // Bar Background Frame
            GameObject barBgObj = new GameObject("BarBackground");
            barBgObj.transform.SetParent(barRoot.transform, false);
            RectTransform barBgRt = barBgObj.AddComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(0.5f, 0);
            barBgRt.anchorMax = new Vector2(0.5f, 0);
            barBgRt.pivot = new Vector2(0.5f, 0);
            barBgRt.anchoredPosition = new Vector2(0, 10);
            barBgRt.sizeDelta = new Vector2(420, 36);
            Image barBgImg = barBgObj.AddComponent<Image>();
            barBgImg.color = new Color(0.14f, 0.16f, 0.2f, 0.95f);
            chargeBarUI.barBackground = barBgRt;
            chargeBarUI.barBackgroundImage = barBgImg;

            // Current Fill (Left Pivot 0, 0.5)
            GameObject fillObj = new GameObject("CurrentFill");
            fillObj.transform.SetParent(barBgObj.transform, false);
            RectTransform fillRt = fillObj.AddComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0, 0.5f);
            fillRt.anchorMax = new Vector2(0, 0.5f);
            fillRt.pivot = new Vector2(0, 0.5f);
            fillRt.anchoredPosition = Vector2.zero;
            fillRt.sizeDelta = new Vector2(0, 36);
            Image fillImg = fillObj.AddComponent<Image>();
            fillImg.color = new Color(0.0f, 0.85f, 1.0f, 1.0f);
            chargeBarUI.currentFillRect = fillRt;
            chargeBarUI.currentFillImage = fillImg;

            // Perfect Zone Rect
            GameObject pZoneObj = new GameObject("PerfectZone");
            pZoneObj.transform.SetParent(barBgObj.transform, false);
            RectTransform pzRt = pZoneObj.AddComponent<RectTransform>();
            pzRt.anchorMin = new Vector2(0, 0.5f);
            pzRt.anchorMax = new Vector2(0, 0.5f);
            pzRt.pivot = new Vector2(0.5f, 0.5f);
            pzRt.anchoredPosition = new Vector2(100, 0);
            pzRt.sizeDelta = new Vector2(40, 36);
            Image pzImg = pZoneObj.AddComponent<Image>();
            pzImg.color = new Color(0.05f, 0.88f, 0.45f, 0.85f); // Bright neon green
            chargeBarUI.perfectZoneRect = pzRt;

            // Perfect Center Line
            GameObject pLineObj = new GameObject("PerfectLine");
            pLineObj.transform.SetParent(barBgObj.transform, false);
            RectTransform plRt = pLineObj.AddComponent<RectTransform>();
            plRt.anchorMin = new Vector2(0, 0.5f);
            plRt.anchorMax = new Vector2(0, 0.5f);
            plRt.pivot = new Vector2(0.5f, 0.5f);
            plRt.anchoredPosition = new Vector2(100, 0);
            plRt.sizeDelta = new Vector2(3, 36);
            Image plImg = pLineObj.AddComponent<Image>();
            plImg.color = new Color(0.05f, 0.05f, 0.05f, 1.0f);
            chargeBarUI.perfectLineRect = plRt;

            // --- Floating Feedback Text ---
            GameObject floatObj = new GameObject("FloatingFeedbackText");
            floatObj.transform.SetParent(uiRoot.transform, false);
            RectTransform floatRt = floatObj.AddComponent<RectTransform>();
            floatRt.anchorMin = new Vector2(0.5f, 0.5f);
            floatRt.anchorMax = new Vector2(0.5f, 0.5f);
            floatRt.anchoredPosition = new Vector2(0, 110);
            floatRt.sizeDelta = new Vector2(600, 90);
            Text floatTxt = floatObj.AddComponent<Text>();
            floatTxt.font = defaultFont;
            floatTxt.fontSize = 54;
            floatTxt.fontStyle = FontStyle.Bold;
            floatTxt.alignment = TextAnchor.MiddleCenter;
            floatTxt.color = Color.white;
            floatTxt.text = "PERFECT";
            Outline outline = floatObj.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, 0.7f);
            outline.effectDistance = new Vector2(2, -2);
            feedbackUI.floatingText = floatTxt;

            // --- Touch & Mouse Hold Button ---
            GameObject btnObj = new GameObject("HoldButton");
            btnObj.transform.SetParent(uiRoot.transform, false);
            RectTransform btnRt = btnObj.AddComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(0.5f, 0);
            btnRt.anchorMax = new Vector2(0.5f, 0);
            btnRt.pivot = new Vector2(0.5f, 0);
            btnRt.anchoredPosition = new Vector2(0, 40);
            btnRt.sizeDelta = new Vector2(360, 76);
            Image btnImg = btnObj.AddComponent<Image>();
            btnImg.color = new Color(0.12f, 0.55f, 0.95f, 1.0f);
            Button btn = btnObj.AddComponent<Button>();
            feedbackUI.holdButton = btn;

            // Thêm EventTrigger cho HoldButton
            EventTrigger trigger = btnObj.AddComponent<EventTrigger>();
            var entryDown = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            entryDown.callback.AddListener((data) => feedbackUI.OnPointerDown((PointerEventData)data));
            trigger.triggers.Add(entryDown);

            var entryUp = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            entryUp.callback.AddListener((data) => feedbackUI.OnPointerUp((PointerEventData)data));
            trigger.triggers.Add(entryUp);

            GameObject btnLblObj = new GameObject("ButtonLabel");
            btnLblObj.transform.SetParent(btnObj.transform, false);
            RectTransform blrRt = btnLblObj.AddComponent<RectTransform>();
            blrRt.anchorMin = Vector2.zero;
            blrRt.anchorMax = Vector2.one;
            blrRt.offsetMin = Vector2.zero;
            blrRt.offsetMax = Vector2.zero;
            Text btnTxt = btnLblObj.AddComponent<Text>();
            btnTxt.font = defaultFont;
            btnTxt.fontSize = 24;
            btnTxt.fontStyle = FontStyle.Bold;
            btnTxt.alignment = TextAnchor.MiddleCenter;
            btnTxt.color = Color.white;
            btnTxt.text = "GIỮ [SPACE] ĐỂ TÍCH LỰC";
            feedbackUI.holdButtonLabel = btnTxt;

            // --- Game Over Modal ---
            GameObject modalPanel = new GameObject("GameOverModal");
            modalPanel.transform.SetParent(uiRoot.transform, false);
            RectTransform modalRt = modalPanel.AddComponent<RectTransform>();
            modalRt.anchorMin = Vector2.zero;
            modalRt.anchorMax = Vector2.one;
            modalRt.offsetMin = Vector2.zero;
            modalRt.offsetMax = Vector2.zero;
            Image modalBg = modalPanel.AddComponent<Image>();
            modalBg.color = new Color(0.08f, 0.1f, 0.15f, 0.88f);

            GameObject cardObj = new GameObject("ModalCard");
            cardObj.transform.SetParent(modalPanel.transform, false);
            RectTransform cardRt = cardObj.AddComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(480, 400);
            Image cardBg = cardObj.AddComponent<Image>();
            cardBg.color = new Color(0.96f, 0.97f, 0.98f);

            // Modal Title
            GameObject titleObj = new GameObject("TitleText");
            titleObj.transform.SetParent(cardObj.transform, false);
            RectTransform titleRt = titleObj.AddComponent<RectTransform>();
            titleRt.anchoredPosition = new Vector2(0, 140);
            titleRt.sizeDelta = new Vector2(400, 50);
            Text titleTxt = titleObj.AddComponent<Text>();
            titleTxt.font = defaultFont;
            titleTxt.fontSize = 36;
            titleTxt.fontStyle = FontStyle.Bold;
            titleTxt.alignment = TextAnchor.MiddleCenter;
            titleTxt.color = new Color(0.9f, 0.2f, 0.25f);
            titleTxt.text = "HẾT TIM!";

            // Stats
            GameObject fsObj = new GameObject("FinalScore");
            fsObj.transform.SetParent(cardObj.transform, false);
            RectTransform fsRt = fsObj.AddComponent<RectTransform>();
            fsRt.anchoredPosition = new Vector2(0, 70);
            fsRt.sizeDelta = new Vector2(400, 40);
            Text fsTxt = fsObj.AddComponent<Text>();
            fsTxt.font = defaultFont;
            fsTxt.fontSize = 28;
            fsTxt.fontStyle = FontStyle.Bold;
            fsTxt.alignment = TextAnchor.MiddleCenter;
            fsTxt.color = new Color(0.15f, 0.2f, 0.25f);
            fsTxt.text = "ĐIỂM: 0";
            feedbackUI.finalScoreText = fsTxt;

            GameObject fcObj = new GameObject("FinalCombo");
            fcObj.transform.SetParent(cardObj.transform, false);
            RectTransform fcRt = fcObj.AddComponent<RectTransform>();
            fcRt.anchoredPosition = new Vector2(0, 20);
            fcRt.sizeDelta = new Vector2(400, 35);
            Text fcTxt = fcObj.AddComponent<Text>();
            fcTxt.font = defaultFont;
            fcTxt.fontSize = 22;
            fcTxt.alignment = TextAnchor.MiddleCenter;
            fcTxt.color = new Color(0.3f, 0.35f, 0.4f);
            fcTxt.text = "MAX COMBO: x0";
            feedbackUI.finalComboText = fcTxt;

            GameObject ftObj = new GameObject("FinalTime");
            ftObj.transform.SetParent(cardObj.transform, false);
            RectTransform ftRt = ftObj.AddComponent<RectTransform>();
            ftRt.anchoredPosition = new Vector2(0, -20);
            ftRt.sizeDelta = new Vector2(400, 35);
            Text ftTxt = ftObj.AddComponent<Text>();
            ftTxt.font = defaultFont;
            ftTxt.fontSize = 22;
            ftTxt.alignment = TextAnchor.MiddleCenter;
            ftTxt.color = new Color(0.3f, 0.35f, 0.4f);
            ftTxt.text = "THỜI GIAN: 0s";
            feedbackUI.finalTimeText = ftTxt;

            // Restart Button
            GameObject rBtnObj = new GameObject("RestartBtn");
            rBtnObj.transform.SetParent(cardObj.transform, false);
            RectTransform rBtnRt = rBtnObj.AddComponent<RectTransform>();
            rBtnRt.anchoredPosition = new Vector2(0, -85);
            rBtnRt.sizeDelta = new Vector2(260, 52);
            Image rBtnImg = rBtnObj.AddComponent<Image>();
            rBtnImg.color = new Color(0.12f, 0.65f, 0.35f);
            Button rBtn = rBtnObj.AddComponent<Button>();
            feedbackUI.restartButton = rBtn;

            GameObject rLbl = new GameObject("RestartLabel");
            rLbl.transform.SetParent(rBtnObj.transform, false);
            RectTransform rLblRt = rLbl.AddComponent<RectTransform>();
            rLblRt.anchorMin = Vector2.zero;
            rLblRt.anchorMax = Vector2.one;
            rLblRt.offsetMin = Vector2.zero;
            rLblRt.offsetMax = Vector2.zero;
            Text rTxt = rLbl.AddComponent<Text>();
            rTxt.font = defaultFont;
            rTxt.fontSize = 20;
            rTxt.fontStyle = FontStyle.Bold;
            rTxt.alignment = TextAnchor.MiddleCenter;
            rTxt.color = Color.white;
            rTxt.text = "CHƠI LẠI";

            // Change Mode Button
            GameObject cmBtnObj = new GameObject("ChangeModeBtn");
            cmBtnObj.transform.SetParent(cardObj.transform, false);
            RectTransform cmBtnRt = cmBtnObj.AddComponent<RectTransform>();
            cmBtnRt.anchoredPosition = new Vector2(0, -145);
            cmBtnRt.sizeDelta = new Vector2(260, 46);
            Image cmBtnImg = cmBtnObj.AddComponent<Image>();
            cmBtnImg.color = new Color(0.45f, 0.5f, 0.58f);
            Button cmBtn = cmBtnObj.AddComponent<Button>();
            feedbackUI.changeModeButton = cmBtn;

            GameObject cmLbl = new GameObject("ChangeModeLabel");
            cmLbl.transform.SetParent(cmBtnObj.transform, false);
            RectTransform cmLblRt = cmLbl.AddComponent<RectTransform>();
            cmLblRt.anchorMin = Vector2.zero;
            cmLblRt.anchorMax = Vector2.one;
            cmLblRt.offsetMin = Vector2.zero;
            cmLblRt.offsetMax = Vector2.zero;
            Text cmTxt = cmLbl.AddComponent<Text>();
            cmTxt.font = defaultFont;
            cmTxt.fontSize = 18;
            cmTxt.fontStyle = FontStyle.Bold;
            cmTxt.alignment = TextAnchor.MiddleCenter;
            cmTxt.color = Color.white;
            cmTxt.text = "ĐỔI CHẾ ĐỘ (PROTOTYPE)";

            feedbackUI.gameOverPanel = modalPanel;

            // Hide modal and floating text by default (shown only at runtime)
            modalPanel.SetActive(false);
            floatObj.SetActive(false);

            // Save Scene
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"<color=#00FF88>Successfully built Beat Rhythm Mode Scene at: {scenePath}</color>");
        }
    }
}
