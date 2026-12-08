using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;

namespace ChargeAndSmash.Editor
{
    public class PrototypeBuilder
    {
        [MenuItem("Charge & Smash/Build Prototype Scene")]
        public static void BuildScene()
        {
            string scenePath = "Assets/Scenes/ChargeAndSmashPrototype.unity";
            Directory.CreateDirectory("Assets/Scenes");

            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Setup Camera with AudioListener
            GameObject camObj = new GameObject("Main Camera");
            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 4.5f;
            cam.backgroundColor = new Color(0.94f, 0.95f, 0.96f); // Light gray background #F0F2F5
            cam.clearFlags = CameraClearFlags.SolidColor;
            camObj.transform.position = new Vector3(0, 0, -10f);
            camObj.tag = "MainCamera";
            camObj.AddComponent<AudioListener>();

            // Load Sprites
            Sprite hammerSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/HammerSprite.png");
            Sprite rockSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/RockSprite.png");
            Sprite heartSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/HeartSprite.png");
            Sprite beltSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/BeltTrackSprite.png");
            Sprite targetCircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/TargetZoneCircleSprite.png");

            // Fallback Sprites if null
            if (hammerSprite == null || targetCircleSprite == null) AssetGenerator.GenerateAllSprites();
            hammerSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/HammerSprite.png");
            rockSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/RockSprite.png");
            heartSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/HeartSprite.png");
            beltSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/BeltTrackSprite.png");
            targetCircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/TargetZoneCircleSprite.png");

            Material spriteMat = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");

            // 2. Create Managers
            GameObject gmObj = new GameObject("GameManager");
            GameManager gm = gmObj.AddComponent<GameManager>();

            GameObject smObj = new GameObject("SoundManager");
            SoundManager sm = smObj.AddComponent<SoundManager>();

            // 3. Create Conveyor Belt System
            GameObject beltObj = new GameObject("ConveyorBelt");
            ConveyorBelt belt = beltObj.AddComponent<ConveyorBelt>();

            GameObject spawnPt = new GameObject("SpawnPoint");
            spawnPt.transform.SetParent(beltObj.transform);
            spawnPt.transform.position = new Vector3(7.5f, -0.6f, 0);

            GameObject hitPt = new GameObject("HitPoint");
            hitPt.transform.SetParent(beltObj.transform);
            hitPt.transform.position = new Vector3(-3.2f, -0.6f, 0);

            GameObject missPt = new GameObject("MissPoint");
            missPt.transform.SetParent(beltObj.transform);
            missPt.transform.position = new Vector3(-7.5f, -0.6f, 0);

            belt.spawnPoint = spawnPt.transform;
            belt.hitPoint = hitPt.transform;
            belt.missPoint = missPt.transform;

            // Belt Track Visual
            GameObject beltVisual = new GameObject("BeltTrackVisual");
            beltVisual.transform.SetParent(beltObj.transform);
            beltVisual.transform.position = new Vector3(0, -0.8f, 0);
            SpriteRenderer beltSr = beltVisual.AddComponent<SpriteRenderer>();
            beltSr.sprite = beltSprite;
            beltSr.drawMode = SpriteDrawMode.Tiled;
            beltSr.size = new Vector2(18f, 1.4f);
            beltSr.sortingOrder = 1;

            // Target Zone Circle ("Tâm Xanh" dưới cái búa)
            GameObject targetCircleObj = new GameObject("HitZoneTargetCircle");
            targetCircleObj.transform.SetParent(beltObj.transform);
            targetCircleObj.transform.position = hitPt.transform.position + new Vector3(0, -0.05f, 0);
            targetCircleObj.transform.localScale = new Vector3(1.6f, 1.6f, 1f);

            SpriteRenderer targetSr = targetCircleObj.AddComponent<SpriteRenderer>();
            targetSr.sprite = targetCircleSprite;
            targetSr.sortingOrder = 4; // Render above belt track (1), under items (5) and hammer (10)
            targetCircleObj.AddComponent<TargetPulse>();

            // 4. Create Item Prefab
            GameObject itemPrefabObj = new GameObject("ConveyorItemPrefab");
            ConveyorItem cItem = itemPrefabObj.AddComponent<ConveyorItem>();
            SpriteRenderer itemSr = itemPrefabObj.AddComponent<SpriteRenderer>();
            itemSr.sprite = rockSprite;
            itemSr.sortingOrder = 5;
            cItem.spriteRenderer = itemSr;
            itemPrefabObj.transform.localScale = new Vector3(1.6f, 1.6f, 1f);

            GameObject labelObj = new GameObject("BeatLabel");
            labelObj.transform.SetParent(itemPrefabObj.transform);
            labelObj.transform.localPosition = new Vector3(0, 0.7f, 0);
            TextMesh tm = labelObj.AddComponent<TextMesh>();
            tm.text = "0.8 beat";
            tm.characterSize = 0.15f;
            tm.fontSize = 24;
            tm.fontStyle = FontStyle.Bold;
            tm.color = Color.black;
            tm.anchor = TextAnchor.MiddleCenter;
            cItem.beatText = tm;

            string prefabPath = "Assets/Prefabs/ConveyorItemPrefab.prefab";
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(itemPrefabObj, prefabPath);
            Object.DestroyImmediate(itemPrefabObj);
            belt.itemPrefab = savedPrefab;

            // 5. Create Hammer System
            GameObject hammerPivotObj = new GameObject("HammerPivot");
            hammerPivotObj.transform.position = hitPt.transform.position + new Vector3(-0.6f, 1.1f, 0);
            HammerController hammer = hammerPivotObj.AddComponent<HammerController>();
            hammer.hammerPivot = hammerPivotObj.transform;

            // Hammer Visual Sprite
            GameObject hammerVisualObj = new GameObject("HammerVisual");
            hammerVisualObj.transform.SetParent(hammerPivotObj.transform);
            hammerVisualObj.transform.localPosition = new Vector3(0.9f, 0.9f, 0);
            hammerVisualObj.transform.localRotation = Quaternion.Euler(0, 0, -35f);
            hammerVisualObj.transform.localScale = new Vector3(2.2f, 2.2f, 1f);

            SpriteRenderer hammerSr = hammerVisualObj.AddComponent<SpriteRenderer>();
            hammerSr.sprite = hammerSprite;
            hammerSr.sortingOrder = 10;
            hammer.hammerRenderer = hammerSr;

            // Spark Particle System
            GameObject sparkObj = new GameObject("SparkParticles");
            sparkObj.transform.SetParent(hammerPivotObj.transform);
            sparkObj.transform.localPosition = new Vector3(1.2f, 1.2f, 0);
            ParticleSystem sparkPs = sparkObj.AddComponent<ParticleSystem>();
            ParticleSystemRenderer sparkPsr = sparkObj.GetComponent<ParticleSystemRenderer>();
            if (sparkPsr != null && spriteMat != null) sparkPsr.material = spriteMat;

            var mainSp = sparkPs.main;
            mainSp.startColor = new Color(0.3f, 0.75f, 1f);
            mainSp.startSize = 0.2f;
            mainSp.startSpeed = 3f;
            mainSp.duration = 0.5f;
            sparkPs.Stop();
            hammer.sparkParticles = sparkPs;

            // Debris Prefab for Smash
            GameObject debrisPrefabObj = new GameObject("DebrisParticlesPrefab");
            ParticleSystem debrisPs = debrisPrefabObj.AddComponent<ParticleSystem>();
            ParticleSystemRenderer debrisPsr = debrisPrefabObj.GetComponent<ParticleSystemRenderer>();
            if (debrisPsr != null && spriteMat != null) debrisPsr.material = spriteMat;

            var dMain = debrisPs.main;
            dMain.startSize = 0.25f;
            dMain.startSpeed = 5f;
            dMain.duration = 0.3f;
            dMain.loop = false;
            var dEmit = debrisPs.emission;
            dEmit.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 15) });

            string debrisPath = "Assets/Prefabs/DebrisParticlesPrefab.prefab";
            GameObject savedDebrisPrefab = PrefabUtility.SaveAsPrefabAsset(debrisPrefabObj, debrisPath);
            Object.DestroyImmediate(debrisPrefabObj);
            hammer.smashDebrisPrefab = savedDebrisPrefab.GetComponent<ParticleSystem>();

            // 6. Create Canvas & UI System
            GameObject canvasObj = new GameObject("Canvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObj.AddComponent<CanvasScaler>();
            canvasObj.AddComponent<GraphicRaycaster>();

            GameObject eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<UnityEngine.EventSystems.EventSystem>();

            System.Type inputModuleType = System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (inputModuleType != null)
            {
                eventSystem.AddComponent(inputModuleType);
            }
            else
            {
                eventSystem.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            GameOverUI uiMgr = canvasObj.AddComponent<GameOverUI>();

            // TOP BANNER
            GameObject topBanner = CreateUIPanel(canvasObj.transform, "TopBanner", new Vector2(0, 0.92f), new Vector2(1, 1f), new Color(0.88f, 0.9f, 0.92f));
            Text bannerText = CreateUIText(topBanner.transform, "BannerText", "GIỮ ĐỂ TÍCH LỰC · THẢ TRONG VÙNG PERFECT ĐỂ ĐẬP VỠ ĐÁ", 16, FontStyle.Bold, Color.black);
            bannerText.rectTransform.anchoredPosition = new Vector2(0, 0);

            Text bpmText = CreateUIText(topBanner.transform, "BpmText", "125 BPM", 16, FontStyle.Bold, new Color(0.3f, 0.3f, 0.3f));
            bpmText.rectTransform.anchorMin = new Vector2(0.88f, 0);
            bpmText.rectTransform.anchorMax = new Vector2(0.98f, 1);

            // HUD LEFT: TIME & HEARTS
            GameObject hudLeft = CreateUIPanel(canvasObj.transform, "HUDLeft", new Vector2(0.02f, 0.74f), new Vector2(0.25f, 0.9f), Color.clear);
            Text timeText = CreateUIText(hudLeft.transform, "TimeText", "TIME\n60", 22, FontStyle.Bold, Color.black);
            timeText.alignment = TextAnchor.UpperLeft;
            timeText.rectTransform.anchoredPosition = new Vector2(10, 0);
            uiMgr.timeHudText = timeText;

            GameObject heartsContainer = new GameObject("HeartsContainer");
            heartsContainer.transform.SetParent(hudLeft.transform, false);
            RectTransform heartsRt = heartsContainer.AddComponent<RectTransform>();
            heartsRt.anchorMin = new Vector2(0, 0);
            heartsRt.anchorMax = new Vector2(1, 0.4f);
            heartsRt.anchoredPosition = new Vector2(10, -5);

            uiMgr.heartObjects = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject hObj = new GameObject($"Heart_{i}");
                hObj.transform.SetParent(heartsContainer.transform, false);
                Image hImg = hObj.AddComponent<Image>();
                hImg.sprite = heartSprite;
                hImg.color = new Color(0.9f, 0.2f, 0.25f);
                RectTransform hRt = hObj.GetComponent<RectTransform>();
                hRt.sizeDelta = new Vector2(30, 30);
                hRt.anchoredPosition = new Vector2(i * 36, 0);
                uiMgr.heartObjects[i] = hObj;
            }

            // HUD RIGHT: SCORE & COMBO
            GameObject hudRight = CreateUIPanel(canvasObj.transform, "HUDRight", new Vector2(0.75f, 0.74f), new Vector2(0.98f, 0.9f), Color.clear);
            Text scoreText = CreateUIText(hudRight.transform, "ScoreText", "SCORE\n0", 24, FontStyle.Bold, Color.black);
            scoreText.alignment = TextAnchor.UpperRight;
            scoreText.rectTransform.anchoredPosition = new Vector2(-10, 0);
            uiMgr.scoreHudText = scoreText;

            Text comboText = CreateUIText(hudRight.transform, "ComboText", "", 20, FontStyle.Bold, new Color(1f, 0.5f, 0f));
            comboText.alignment = TextAnchor.UpperRight;
            comboText.rectTransform.anchoredPosition = new Vector2(-10, -30);
            uiMgr.comboHudText = comboText;

            // FLOATING FEEDBACK TEXT
            Text floatText = CreateUIText(canvasObj.transform, "FloatingFeedback", "PERFECT!", 44, FontStyle.Bold, new Color(1f, 0.84f, 0f));
            floatText.alignment = TextAnchor.MiddleCenter;
            floatText.rectTransform.anchoredPosition = new Vector2(0, 110);
            uiMgr.floatingFeedbackText = floatText;

            // BOTTOM ENERGY PANEL (Image 2)
            GameObject bottomPanel = CreateUIPanel(canvasObj.transform, "BottomEnergyPanel", new Vector2(0.12f, 0.02f), new Vector2(0.88f, 0.26f), Color.clear);
            EnergyBarUI energyUI = bottomPanel.AddComponent<EnergyBarUI>();

            Text nrgTitle = CreateUIText(bottomPanel.transform, "EnergyTitle", "NĂNG LƯỢNG", 18, FontStyle.Bold, Color.black);
            nrgTitle.alignment = TextAnchor.MiddleLeft;
            nrgTitle.rectTransform.anchorMin = new Vector2(0, 0.82f);
            nrgTitle.rectTransform.anchorMax = new Vector2(0.4f, 1f);

            Text beatReadout = CreateUIText(bottomPanel.transform, "BeatReadout", "0.0 / 0.8 beat", 18, FontStyle.Bold, Color.black);
            beatReadout.alignment = TextAnchor.MiddleRight;
            beatReadout.rectTransform.anchorMin = new Vector2(0.6f, 0.82f);
            beatReadout.rectTransform.anchorMax = new Vector2(1f, 1f);

            energyUI.energyTitleText = nrgTitle;
            energyUI.beatText = beatReadout;

            // Track Bar (Grey background bar)
            GameObject trackObj = CreateUIPanel(bottomPanel.transform, "EnergyTrack", new Vector2(0f, 0.54f), new Vector2(1f, 0.78f), new Color(0.85f, 0.87f, 0.89f));
            energyUI.barTrack = trackObj.GetComponent<RectTransform>();

            // Target Green Zone
            GameObject greenZoneObj = CreateUIPanel(trackObj.transform, "GreenZone", new Vector2(0.3f, 0f), new Vector2(0.5f, 1f), new Color(0.65f, 0.85f, 0.7f, 0.85f));
            energyUI.greenZone = greenZoneObj.GetComponent<RectTransform>();

            // Perfect Black Line
            GameObject blackLineObj = CreateUIPanel(greenZoneObj.transform, "PerfectLine", new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Color.black);
            RectTransform blackRt = blackLineObj.GetComponent<RectTransform>();
            blackRt.anchorMin = new Vector2(0.5f, 0f);
            blackRt.anchorMax = new Vector2(0.5f, 1f);
            blackRt.pivot = new Vector2(0.5f, 0.5f);
            blackRt.anchoredPosition = Vector2.zero;
            blackRt.sizeDelta = new Vector2(4f, 0f);
            energyUI.perfectBlackLine = blackRt;

            // Current Fill Blue Line
            GameObject fillObj = CreateUIPanel(trackObj.transform, "CurrentFill", new Vector2(0f, 0f), new Vector2(0f, 1f), new Color(0.25f, 0.55f, 0.92f, 0.8f));
            RectTransform fillRt = fillObj.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.pivot = new Vector2(0f, 0.5f);
            fillRt.anchoredPosition = Vector2.zero;
            energyUI.currentFill = fillRt;

            // Large Blue Button
            GameObject btnObj = CreateUIPanel(bottomPanel.transform, "BlueChargeButton", new Vector2(0f, 0f), new Vector2(1f, 0.48f), new Color(0.2f, 0.5f, 0.85f));
            energyUI.buttonText = CreateUIText(btnObj.transform, "BtnText", "GIỮ ĐỂ TÍCH LỰC\nTHẢ ĐÚNG PERFECT · QUÁ TAY = NỔ", 18, FontStyle.Bold, Color.white);
            energyUI.buttonText.alignment = TextAnchor.MiddleCenter;

            energyUI.SetupRectTransforms();

            // GAME OVER MODAL PANEL (Image 3)
            GameObject modalObj = CreateUIPanel(canvasObj.transform, "GameOverModal", new Vector2(0.22f, 0.16f), new Vector2(0.78f, 0.84f), Color.white);
            Image modalImg = modalObj.GetComponent<Image>();
            modalImg.color = new Color(0.98f, 0.98f, 0.98f);
            uiMgr.modalPanel = modalObj;

            Text modalTitle = CreateUIText(modalObj.transform, "ModalTitle", "Hết tim!", 36, FontStyle.Bold, Color.black);
            modalTitle.alignment = TextAnchor.MiddleCenter;
            modalTitle.rectTransform.anchorMin = new Vector2(0, 0.85f);
            modalTitle.rectTransform.anchorMax = new Vector2(1f, 0.98f);
            uiMgr.titleText = modalTitle;

            Text modalSubtitle = CreateUIText(modalObj.transform, "ModalSubTitle", "Chế độ 3 · Đập Đá", 18, FontStyle.Normal, new Color(0.4f, 0.4f, 0.4f));
            modalSubtitle.alignment = TextAnchor.MiddleCenter;
            modalSubtitle.rectTransform.anchorMin = new Vector2(0, 0.78f);
            modalSubtitle.rectTransform.anchorMax = new Vector2(1f, 0.85f);
            uiMgr.subtitleText = modalSubtitle;

            // Stats Grid
            Text goScore = CreateUIText(modalObj.transform, "GOScore", "1220", 38, FontStyle.Bold, Color.black);
            goScore.alignment = TextAnchor.MiddleCenter;
            goScore.rectTransform.anchorMin = new Vector2(0.1f, 0.52f);
            goScore.rectTransform.anchorMax = new Vector2(0.35f, 0.68f);
            CreateUIText(modalObj.transform, "GOScoreLabel", "ĐIỂM", 14, FontStyle.Bold, Color.gray).rectTransform.anchorMin = new Vector2(0.1f, 0.68f);
            uiMgr.scoreText = goScore;

            Text goCombo = CreateUIText(modalObj.transform, "GOCombo", "8", 38, FontStyle.Bold, Color.black);
            goCombo.alignment = TextAnchor.MiddleCenter;
            goCombo.rectTransform.anchorMin = new Vector2(0.4f, 0.52f);
            goCombo.rectTransform.anchorMax = new Vector2(0.6f, 0.68f);
            CreateUIText(modalObj.transform, "GOComboLabel", "COMBO", 14, FontStyle.Bold, Color.gray).rectTransform.anchorMin = new Vector2(0.4f, 0.68f);
            uiMgr.comboText = goCombo;

            Text goTime = CreateUIText(modalObj.transform, "GOTime", "42s", 38, FontStyle.Bold, Color.black);
            goTime.alignment = TextAnchor.MiddleCenter;
            goTime.rectTransform.anchorMin = new Vector2(0.65f, 0.52f);
            goTime.rectTransform.anchorMax = new Vector2(0.9f, 0.68f);
            CreateUIText(modalObj.transform, "GOTimeLabel", "CÒN LẠI", 14, FontStyle.Bold, Color.gray).rectTransform.anchorMin = new Vector2(0.65f, 0.68f);
            uiMgr.timeText = goTime;

            // Percentile Text
            Text percText = CreateUIText(modalObj.transform, "PercentileText", "Bạn đã vượt qua 51% người chơi", 18, FontStyle.Normal, Color.black);
            percText.alignment = TextAnchor.MiddleCenter;
            percText.rectTransform.anchorMin = new Vector2(0.1f, 0.38f);
            percText.rectTransform.anchorMax = new Vector2(0.9f, 0.48f);
            uiMgr.percentileText = percText;

            // Restart Button (Dark Pill)
            GameObject restartBtnObj = CreateUIPanel(modalObj.transform, "RestartButton", new Vector2(0.15f, 0.18f), new Vector2(0.85f, 0.32f), new Color(0.15f, 0.18f, 0.22f));
            Button rBtn = restartBtnObj.AddComponent<Button>();
            Text rText = CreateUIText(restartBtnObj.transform, "RText", "CHƠI LẠI", 22, FontStyle.Bold, Color.white);
            rText.alignment = TextAnchor.MiddleCenter;
            uiMgr.restartButton = rBtn;

            // Change Mode Button
            GameObject modeBtnObj = CreateUIPanel(modalObj.transform, "ChangeModeButton", new Vector2(0.2f, 0.05f), new Vector2(0.8f, 0.15f), Color.clear);
            Button mBtn = modeBtnObj.AddComponent<Button>();
            Text mText = CreateUIText(modeBtnObj.transform, "MText", "ĐỔI CHẾ ĐỘ", 18, FontStyle.Bold, new Color(0.25f, 0.28f, 0.32f));
            mText.alignment = TextAnchor.MiddleCenter;
            uiMgr.changeModeButton = mBtn;

            // Hide modal initially
            modalObj.SetActive(false);

            // Save Scene
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log($"Successfully built prototype scene at {scenePath}");
        }

        private static GameObject CreateUIPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Color color)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = obj.AddComponent<Image>();
            img.color = color;
            return obj;
        }

        private static Text CreateUIText(Transform parent, string name, string content, int fontSize, FontStyle style, Color color)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Text text = obj.AddComponent<Text>();
            text.text = content;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            return text;
        }
    }
}
