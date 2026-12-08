using System.Collections.Generic;
using System.IO;
using ChargeAndSmash.ThreeD;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Editor
{
    public static class ChargeSmash3DSceneBuilder
    {
        private const string Folder = "Assets/ChargeSmash3D";
        private const string ScenePath = Folder + "/ChargeSmash3D_Playable.unity";
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        private static Font font;

        [MenuItem("Charge & Smash/Build 3D Playable Scene")]
        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            Directory.CreateDirectory(Folder + "/Materials");
            Directory.CreateDirectory(Folder + "/Prefabs");
            AssetDatabase.Refresh();
            Materials.Clear();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 32);
            Sprite outerRing = BuildRingSprite("Charge_Circle_Rings", new float[] { .47f, .159f }, .005f, .003f);
            Sprite movingRing = BuildRingSprite("Charge_Circle_Moving", new float[] { .47f }, .018f, .003f);
            int rendererIndex = Ensure3DRenderer();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupCameraAndLight(rendererIndex);
            ChargeSmash3DArt.BuildWorkshop();

            GameObject gameplay = new GameObject("Charge & Smash - Gameplay");
            ChargeSmash3DGame game = gameplay.AddComponent<ChargeSmash3DGame>();
            game.bpm = 100f;
            game.hammerMaxRaiseAngle = ChargeSmash3DGame.DefaultHammerMaxRaiseAngle;
            game.maxHearts = 3;
            game.spawnedItemsRoot = new GameObject("Spawned Items").transform;
            game.spawnedItemsRoot.SetParent(gameplay.transform);
            Transform machine = ChargeSmash3DArt.BuildMachine();
            game.hammerPivot = machine.Find("Hammer Pivot - Animated");
            game.motorWheel = machine.Find("Motor Wheel Rotation");
            game.chargeElectricity = machine.GetComponentInChildren<ChargeSmash3DChargeElectricity>();
            game.capacitorLamp = machine.Find("Capacitor/Capacitor Charge Light");
            game.capacitorLeds = new Transform[5];
            for (int i = 0; i < game.capacitorLeds.Length; i++)
                game.capacitorLeds[i] = machine.Find("Capacitor/Charge LED " + i);
            game.beltSlats = ChargeSmash3DArt.BuildBelt();
            game.itemPrefabs = ChargeSmash3DArt.BuildItemPrefabs();
            game.fragmentPrefab = ChargeSmash3DArt.BuildFragmentPrefab();
            game.overchargeEffectPrefab = ChargeSmash3DArt.BuildElectricPrefab();
            game.editPreview = BuildPreview(game.itemPrefabs);
            BuildHud(game, outerRing, movingRing);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AddToBuildSettings();
            Selection.activeGameObject = gameplay;
            Debug.Log("Charge & Smash 3D playable scene built: " + ScenePath);
        }

        private static void SetupCameraAndLight(int rendererIndex)
        {
            GameObject cameraGo = new GameObject("Main Camera");
            Camera camera = cameraGo.AddComponent<Camera>();
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0, 5.3f, -20);
            cameraGo.transform.LookAt(new Vector3(0, 1.05f, 0));
            camera.orthographic = true;
            camera.orthographicSize = 5.1f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.16f, .12f, .11f);
            cameraGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData cameraData = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            cameraData.SetRenderer(rendererIndex);

            GameObject lightGo = new GameObject("Warm Key Light");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, .83f, .62f);
            light.intensity = 1.6f;
            lightGo.transform.rotation = Quaternion.Euler(42, -28, 0);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = .55f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.5f, .43f, .37f);
        }

        private static void BuildWorkshop()
        {
            GameObject room = new GameObject("Workshop - 3D low poly set");
            Part("Rear Wall", PrimitiveType.Cube, room.transform, new Vector3(0, 1.5f, 3.4f), new Vector3(20, 10, .35f), "Wall", new Color(.31f, .19f, .13f));
            Part("Table Top", PrimitiveType.Cube, room.transform, new Vector3(0, -1.05f, .3f), new Vector3(20, .34f, 3.5f), "Wood", new Color(.58f, .31f, .13f));
            Part("Table Front", PrimitiveType.Cube, room.transform, new Vector3(0, -2.55f, -1.25f), new Vector3(20, 2.6f, .3f), "Wood Dark", new Color(.33f, .17f, .09f));
            Part("Table Edge", PrimitiveType.Cube, room.transform, new Vector3(0, -1.16f, -1.43f), new Vector3(20, .22f, .4f), "Wood Trim", new Color(.72f, .39f, .16f));
            for (int i = 0; i < 3; i++)
                Part("Back Shelf " + i, PrimitiveType.Cube, room.transform, new Vector3(2.8f, 2.0f + i * 1.35f, 2.8f), new Vector3(12, .14f, .7f), "Shelf", new Color(.4f, .22f, .13f));
            for (int i = 0; i < 5; i++)
                Part("Shelf Jar " + i, PrimitiveType.Cylinder, room.transform, new Vector3(-1.5f + i * 2.3f, 2.55f, 2.5f), new Vector3(.25f, .36f + i % 2 * .13f, .25f), "Shelf Props", new Color(.38f, .3f, .23f));
            Part("Window Frame", PrimitiveType.Cube, room.transform, new Vector3(-8.4f, 3.1f, 3f), new Vector3(2, 3, .15f), "Window", new Color(.3f, .48f, .55f));
            Part("Window Cross", PrimitiveType.Cube, room.transform, new Vector3(-8.4f, 3.1f, 2.85f), new Vector3(.1f, 3, .16f), "Wood Dark", new Color(.33f, .17f, .09f));
            Part("Window Sill", PrimitiveType.Cube, room.transform, new Vector3(-8.4f, 1.65f, 2.82f), new Vector3(2.4f, .18f, .2f), "Wood Trim", new Color(.72f, .39f, .16f));
        }

        private static Transform BuildMachine()
        {
            GameObject machine = new GameObject("Battery - Capacitor - Motor - Hammer");
            Transform root = machine.transform;
            Part("Battery Body", PrimitiveType.Cube, root, new Vector3(-8.1f, -.46f, -.1f), new Vector3(1.15f, 1.25f, .85f), "Battery Blue", new Color(.1f, .28f, .43f));
            Part("Battery Terminal +", PrimitiveType.Cylinder, root, new Vector3(-8.38f, .25f, -.1f), new Vector3(.15f, .08f, .15f), "Metal", new Color(.55f, .57f, .57f));
            Part("Battery Terminal -", PrimitiveType.Cylinder, root, new Vector3(-7.82f, .25f, -.1f), new Vector3(.15f, .08f, .15f), "Metal", new Color(.55f, .57f, .57f));
            Part("Battery Glow", PrimitiveType.Cube, root, new Vector3(-8.1f, -.5f, -.55f), new Vector3(.65f, .18f, .06f), "Electric Blue", new Color(.11f, .75f, 1f));
            Part("Battery to Capacitor Cable", PrimitiveType.Cylinder, root, new Vector3(-7.32f, -.43f, .04f), new Vector3(.08f, .48f, .08f), "Cable", new Color(.91f, .49f, .08f)).transform.rotation = Quaternion.Euler(0, 0, 90);
            Part("Capacitor Glass", PrimitiveType.Cylinder, root, new Vector3(-6.72f, -.34f, -.1f), new Vector3(.31f, .57f, .31f), "Glass Amber", new Color(.76f, .47f, .13f));
            Part("Capacitor Top", PrimitiveType.Cylinder, root, new Vector3(-6.72f, .27f, -.1f), new Vector3(.37f, .065f, .37f), "Metal", new Color(.55f, .57f, .57f));
            Part("Capacitor Bottom", PrimitiveType.Cylinder, root, new Vector3(-6.72f, -.94f, -.1f), new Vector3(.37f, .065f, .37f), "Metal", new Color(.55f, .57f, .57f));
            Part("Capacitor Charge Light", PrimitiveType.Cube, root, new Vector3(-6.72f, -.35f, -.46f), new Vector3(.24f, .2f, .05f), "Energy", new Color(1f, .67f, .08f));
            Part("Capacitor to Motor Cable", PrimitiveType.Cylinder, root, new Vector3(-5.87f, -.44f, .04f), new Vector3(.075f, .49f, .075f), "Cable", new Color(.91f, .49f, .08f)).transform.rotation = Quaternion.Euler(0, 0, 90);
            Part("Motor Base", PrimitiveType.Cube, root, new Vector3(-5.1f, -.79f, -.05f), new Vector3(1.5f, .5f, 1f), "Motor Blue", new Color(.16f, .26f, .31f));
            Part("Motor Wheel", PrimitiveType.Cylinder, root, new Vector3(-5.1f, -.2f, -.55f), new Vector3(.57f, .15f, .57f), "Metal", new Color(.4f, .45f, .46f)).transform.rotation = Quaternion.Euler(90, 0, 0);
            Part("Motor Axle", PrimitiveType.Cylinder, root, new Vector3(-5.1f, -.2f, -.73f), new Vector3(.17f, .18f, .17f), "Wood Trim", new Color(.72f, .39f, .16f)).transform.rotation = Quaternion.Euler(90, 0, 0);
            Part("Hammer Stand", PrimitiveType.Cube, root, new Vector3(-4.35f, .39f, .12f), new Vector3(.38f, 2.4f, .65f), "Motor Blue", new Color(.16f, .26f, .31f));
            GameObject pivot = new GameObject("Hammer Pivot - Animated");
            pivot.transform.SetParent(root);
            pivot.transform.position = new Vector3(-4.35f, 1.5f, -.3f);
            Part("Hammer Arm", PrimitiveType.Cube, pivot.transform, new Vector3(.83f, 0, 0), new Vector3(1.9f, .31f, .4f), "Steel", new Color(.35f, .39f, .42f), true);
            Part("Hammer Head", PrimitiveType.Cube, pivot.transform, new Vector3(1.65f, 0, 0), new Vector3(.78f, .9f, .68f), "Steel", new Color(.37f, .4f, .43f), true);
            Part("Hammer Red Cap", PrimitiveType.Cube, pivot.transform, new Vector3(1.65f, .47f, 0), new Vector3(.7f, .12f, .6f), "Hammer Red", new Color(.9f, .25f, .16f), true);
            pivot.transform.rotation = Quaternion.Euler(0, 0, ChargeSmash3DGame.DefaultHammerRestAngle);
            return pivot.transform;
        }

        private static Transform[] BuildBelt()
        {
            GameObject belt = new GameObject("Conveyor Belt - moving from right to left");
            Transform root = belt.transform;
            Part("Belt Black Track", PrimitiveType.Cube, root, new Vector3(2.55f, -.69f, 0), new Vector3(12.5f, .46f, 1.28f), "Belt", new Color(.12f, .13f, .14f));
            Part("Belt Front Rail", PrimitiveType.Cube, root, new Vector3(2.55f, -.82f, -.73f), new Vector3(12.7f, .18f, .14f), "Steel", new Color(.35f, .39f, .42f));
            Part("Belt Rear Rail", PrimitiveType.Cube, root, new Vector3(2.55f, -.82f, .73f), new Vector3(12.7f, .18f, .14f), "Steel", new Color(.35f, .39f, .42f));
            for (int i = 0; i < 12; i++)
            {
                GameObject wheel = Part("Conveyor Roller " + i, PrimitiveType.Cylinder, root, new Vector3(-3.05f + i * 1.02f, -.92f, -.82f), new Vector3(.22f, .075f, .22f), "Metal", new Color(.55f, .57f, .57f));
                wheel.transform.rotation = Quaternion.Euler(90, 0, 0);
            }
            List<Transform> slats = new List<Transform>();
            for (int i = 0; i < 24; i++)
            {
                GameObject slat = Part("Moving Belt Slat " + i, PrimitiveType.Cube, root, new Vector3(-5.7f + i * .5f, -.43f, 0), new Vector3(.065f, .025f, 1.22f), "Belt Slat", new Color(.22f, .23f, .24f));
                slats.Add(slat.transform);
            }
            return slats.ToArray();
        }

        private static GameObject[] BuildItemPrefabs()
        {
            GameObject[] result = new GameObject[3];
            string[] names = { "Soft Apple", "Medium Can", "Hard Brick" };
            for (int kind = 0; kind < 3; kind++)
            {
                GameObject root = new GameObject(names[kind]);
                if (kind == 0)
                {
                    Part("Apple", PrimitiveType.Sphere, root.transform, new Vector3(0, .48f, 0), new Vector3(.79f, .79f, .75f), "Apple Red", new Color(.83f, .08f, .06f), true);
                    Part("Stem", PrimitiveType.Cylinder, root.transform, new Vector3(0, .92f, 0), new Vector3(.045f, .14f, .045f), "Wood Dark", new Color(.33f, .17f, .09f), true);
                    Part("Leaf", PrimitiveType.Sphere, root.transform, new Vector3(.18f, .99f, 0), new Vector3(.36f, .11f, .19f), "Leaf", new Color(.13f, .46f, .15f), true);
                }
                else if (kind == 1)
                {
                    Part("Tin Can", PrimitiveType.Cylinder, root.transform, new Vector3(0, .49f, 0), new Vector3(.39f, .46f, .39f), "Metal", new Color(.55f, .57f, .57f), true);
                    Part("Can Top", PrimitiveType.Cylinder, root.transform, new Vector3(0, .94f, 0), new Vector3(.42f, .035f, .42f), "Steel", new Color(.35f, .39f, .42f), true);
                    Part("Can Bottom", PrimitiveType.Cylinder, root.transform, new Vector3(0, .04f, 0), new Vector3(.42f, .035f, .42f), "Steel", new Color(.35f, .39f, .42f), true);
                    for (int i = 0; i < 4; i++)
                        Part("Can Rib " + i, PrimitiveType.Cylinder, root.transform, new Vector3(0, .22f + i * .17f, 0), new Vector3(.405f, .014f, .405f), "Steel", new Color(.35f, .39f, .42f), true);
                }
                else
                {
                    Part("Brick", PrimitiveType.Cube, root.transform, new Vector3(0, .42f, 0), new Vector3(1.12f, .78f, .75f), "Concrete", new Color(.55f, .55f, .52f), true);
                    for (int i = 0; i < 4; i++)
                        Part("Brick Hole " + i, PrimitiveType.Cube, root.transform, new Vector3(-.36f + i * .24f, .52f, -.385f), new Vector3(.14f, .25f, .01f), "Brick Hole", new Color(.24f, .24f, .23f), true);
                }
                result[kind] = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Prefabs/" + names[kind].Replace(' ', '_') + ".prefab");
                Object.DestroyImmediate(root);
            }
            return result;
        }

        private static GameObject BuildPreview(GameObject[] prefabs)
        {
            GameObject preview = new GameObject("EDIT MODE PREVIEW - hidden during play");
            float[] positions = { -2.8f, 1.2f, 4.8f };
            for (int i = 0; i < 3; i++)
            {
                GameObject item = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i]);
                item.transform.SetParent(preview.transform);
                item.transform.position = new Vector3(positions[i], -.34f, 0);
            }
            return preview;
        }

        private static void BuildHud(ChargeSmash3DGame game, Sprite outerRing, Sprite movingRing)
        {
            GameObject canvasGo = new GameObject("Gameplay HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.matchWidthOrHeight = .5f;
            RectTransform root = canvasGo.GetComponent<RectTransform>();

            game.scoreText = TextUI("Score", root, "SCORE  0", 37, TextAnchor.MiddleLeft, new Color(1f, .94f, .82f), new Vector2(30, -20), new Vector2(360, 65), new Vector2(0, 1));
            game.comboText = TextUI("Combo", root, "COMBO 0   ×1.0", 34, TextAnchor.MiddleCenter, new Color(1f, .83f, .33f), new Vector2(0, -20), new Vector2(420, 65), new Vector2(.5f, 1));
            RectTransform heartPanel = Panel("Three Hearts", root, new Vector2(-33, -25), new Vector2(255, 62), new Vector2(1, 1), new Color(.28f, .17f, .1f, .95f));
            game.hearts = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                Text heart = TextUI("Heart " + (i + 1), heartPanel, "♥", 53, TextAnchor.MiddleCenter, new Color(1f, .25f, .28f), new Vector2(42 + i * 83, 0), new Vector2(75, 65), new Vector2(0, .5f));
                game.hearts[i] = heart;
            }

            game.feedbackText = TextUI("Result Feedback", root, "", 45, TextAnchor.MiddleCenter, new Color(1f, .88f, .45f), new Vector2(0, -148), new Vector2(670, 68), new Vector2(.5f, 1));
            RectTransform resultScale = Panel("Result Scale", root, new Vector2(0, -89), new Vector2(840, 46), new Vector2(.5f, 1), new Color(.05f, .07f, .08f, .76f));
            string[] resultNames = { "MISS", "WEAK", "HIT", "PERFECT", "OVERCHARGE" };
            game.resultTabs = new Image[resultNames.Length];
            game.resultLabels = new Text[resultNames.Length];
            for (int i = 0; i < resultNames.Length; i++)
            {
                RectTransform tab = Panel("Result " + resultNames[i], resultScale, new Vector2(5 + i * 166, 0),
                    new Vector2(162, 38), new Vector2(0, .5f), new Color(.09f, .11f, .13f, .82f));
                game.resultTabs[i] = tab.GetComponent<Image>();
                game.resultLabels[i] = TextUI("Result Label " + resultNames[i], tab, resultNames[i], 20,
                    TextAnchor.MiddleCenter, new Color(.8f, .82f, .81f, .8f), Vector2.zero,
                    new Vector2(162, 38), new Vector2(.5f, .5f));
            }
            game.hintText = TextUI("Current Object Timing", root, "MỀM  •  0.8 BEAT", 22, TextAnchor.MiddleRight, new Color(1f, .91f, .69f), new Vector2(-37, 186), new Vector2(350, 42), new Vector2(1, 0));

            Panel("Long Charge Bar Back", root, new Vector2(127, 67), new Vector2(1435, 77), new Vector2(0, 0), new Color(.08f, .1f, .12f, .95f));
            RectTransform track = Panel("Charge Bar Track", root, new Vector2(235, 84), new Vector2(1290, 41), new Vector2(0, 0), new Color(.17f, .2f, .23f, 1));
            game.barFill = Panel("Charge Fill", track, Vector2.zero, new Vector2(0, 41), new Vector2(0, 0), new Color(.16f, .75f, 1f));
            game.barFill.pivot = new Vector2(0, 0);
            game.minMarker = Panel("Minimum Hit Threshold", track, Vector2.zero, new Vector2(4, 53), new Vector2(0, 0), new Color(1f, .75f, .2f));
            game.perfectMarker = Panel("Perfect Window", track, Vector2.zero, new Vector2(64, 53), new Vector2(0, 0), new Color(.24f, 1f, .32f, .48f));
            game.perfectMarker.pivot = new Vector2(.5f, 0);
            game.overMarker = Panel("Overcharge Limit", track, Vector2.zero, new Vector2(6, 53), new Vector2(0, 0), new Color(1f, .24f, .22f));
            game.perfectLabel = TextUI("Perfect Label", root, "PERFECT", 18, TextAnchor.MiddleCenter, new Color(.42f, 1f, .48f), new Vector2(1120, 137), new Vector2(140, 30), new Vector2(0, 0));
            game.perfectLabel.rectTransform.pivot = new Vector2(.5f, 0);

            GameObject circleGo = new GameObject("Charge Circle - fixed 0 and T2 rings", typeof(RectTransform), typeof(Image));
            RectTransform circleRect = circleGo.GetComponent<RectTransform>();
            circleRect.SetParent(root, false);
            circleRect.anchorMin = circleRect.anchorMax = new Vector2(0, 0);
            circleRect.pivot = new Vector2(.5f, .5f);
            circleRect.anchoredPosition = new Vector2(167, 106);
            circleRect.sizeDelta = new Vector2(177, 177);
            game.chargeCircle = circleGo.GetComponent<Image>();
            game.chargeCircle.sprite = outerRing;
            game.chargeCircle.color = Color.white;
            game.chargeCircle.raycastTarget = false;
            GameObject movingGo = new GameObject("Moving Inner Timing Circle", typeof(RectTransform), typeof(Image));
            RectTransform movingRect = movingGo.GetComponent<RectTransform>();
            movingRect.SetParent(circleRect, false);
            movingRect.anchorMin = movingRect.anchorMax = new Vector2(.5f, .5f);
            movingRect.pivot = new Vector2(.5f, .5f);
            movingRect.anchoredPosition = Vector2.zero;
            movingRect.sizeDelta = new Vector2(177, 177);
            Image movingImage = movingGo.GetComponent<Image>();
            movingImage.sprite = movingRing;
            movingImage.color = new Color(1f, .84f, .12f);
            movingImage.raycastTarget = false;
            game.movingCircleRing = movingRect;
            GameObject pulseGo = new GameObject("Accurate Circle Pulse - expand and fade", typeof(RectTransform), typeof(Image));
            RectTransform pulseRect = pulseGo.GetComponent<RectTransform>();
            pulseRect.SetParent(circleRect, false);
            pulseRect.anchorMin = pulseRect.anchorMax = new Vector2(.5f, .5f);
            pulseRect.pivot = new Vector2(.5f, .5f);
            pulseRect.anchoredPosition = Vector2.zero;
            pulseRect.sizeDelta = new Vector2(60, 60);
            game.timingPulseRing = pulseGo.GetComponent<Image>();
            game.timingPulseRing.sprite = movingRing;
            game.timingPulseRing.color = new Color(1f, .94f, .52f, 0);
            game.timingPulseRing.raycastTarget = false;
            game.timingPulseRing.enabled = false;
            GameObject fixedOverlayGo = new GameObject("Fixed white 0 and T2 outlines", typeof(RectTransform), typeof(Image));
            RectTransform fixedOverlayRect = fixedOverlayGo.GetComponent<RectTransform>();
            fixedOverlayRect.SetParent(circleRect, false);
            fixedOverlayRect.anchorMin = fixedOverlayRect.anchorMax = new Vector2(.5f, .5f);
            fixedOverlayRect.pivot = new Vector2(.5f, .5f);
            fixedOverlayRect.anchoredPosition = Vector2.zero;
            fixedOverlayRect.sizeDelta = new Vector2(177, 177);
            Image fixedOverlay = fixedOverlayGo.GetComponent<Image>();
            fixedOverlay.sprite = outerRing;
            fixedOverlay.color = Color.white;
            fixedOverlay.raycastTarget = false;
            TextUI("Zero Ring Label", circleRect, "0", 17, TextAnchor.MiddleCenter, Color.white,
                Vector2.zero, new Vector2(34, 24), new Vector2(.5f, .5f));
            TextUI("T2 Ring Label", circleRect, "T2", 15, TextAnchor.MiddleCenter, Color.white,
                new Vector2(0, 69), new Vector2(42, 22), new Vector2(.5f, .5f));
            TextUI("Charge Label", root, "CHARGE", 19, TextAnchor.MiddleCenter, new Color(1f, .9f, .64f), new Vector2(107, 12), new Vector2(120, 30), new Vector2(0, 0));

            RectTransform over = Panel("Game Over Panel", root, Vector2.zero, new Vector2(1600, 900), new Vector2(.5f, .5f), new Color(0f, 0f, 0f, .75f));
            over.anchorMin = Vector2.zero;
            over.anchorMax = Vector2.one;
            over.offsetMin = over.offsetMax = Vector2.zero;
            TextUI("Game Over Title", over, "HẾT TIM", 67, TextAnchor.MiddleCenter, new Color(1f, .42f, .36f), new Vector2(0, 100), new Vector2(600, 90), new Vector2(.5f, .5f));
            game.finalScoreText = TextUI("Final Score And Restart", over, "", 38, TextAnchor.MiddleCenter, Color.white, new Vector2(0, -8), new Vector2(800, 150), new Vector2(.5f, .5f));
            game.gameOverPanel = over.gameObject;
            over.gameObject.SetActive(false);
        }

        private static GameObject Part(string name, PrimitiveType primitive, Transform parent, Vector3 position, Vector3 scale, string materialName, Color color, bool local = false)
        {
            GameObject go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.transform.SetParent(parent, false);
            if (local) go.transform.localPosition = position;
            else go.transform.position = position;
            go.transform.localScale = scale;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);
            go.GetComponent<Renderer>().sharedMaterial = MaterialFor(materialName, color);
            return go;
        }

        private static Material MaterialFor(string name, Color color)
        {
            if (Materials.TryGetValue(name, out Material existing)) return existing;
            string path = Folder + "/Materials/" + name.Replace(' ', '_') + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                material = new Material(shader) { name = name };
                material.color = color;
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .35f);
                AssetDatabase.CreateAsset(material, path);
            }
            Materials[name] = material;
            return material;
        }

        private static Sprite BuildRingSprite(string name, float[] radii, float halfStroke, float feather)
        {
            string path = Folder + "/" + name + ".png";
            const int pixels = 256;
            Texture2D texture = new Texture2D(pixels, pixels, TextureFormat.RGBA32, false);
            Color32[] colors = new Color32[pixels * pixels];
            for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++)
            {
                float dx = (x + .5f - pixels * .5f) / pixels;
                float dy = (y + .5f - pixels * .5f) / pixels;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = 0f;
                foreach (float radius in radii)
                    alpha = Mathf.Max(alpha, Mathf.Clamp01((halfStroke + feather - Mathf.Abs(distance - radius)) / feather));
                colors[y * pixels + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255));
            }
            texture.SetPixels32(colors);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static int Ensure3DRenderer()
        {
            const string pipelinePath = "Assets/Settings/UniversalRP.asset";
            const string rendererPath = Folder + "/ChargeSmash3D_ForwardRenderer.asset";
            UniversalRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null) return 0;
            UniversalRendererData data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                data.name = "ChargeSmash3D_ForwardRenderer";
                AssetDatabase.CreateAsset(data, rendererPath);
            }
            SerializedObject serialized = new SerializedObject(pipeline);
            SerializedProperty list = serialized.FindProperty("m_RendererDataList");
            if (list == null) return 0;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == data) return i;
            int index = list.arraySize;
            list.arraySize++;
            list.GetArrayElementAtIndex(index).objectReferenceValue = data;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssets();
            return index;
        }

        private static RectTransform Panel(string name, RectTransform parent, Vector2 position, Vector2 size, Vector2 anchor, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        private static Text TextUI(string name, RectTransform parent, string message, int size, TextAnchor alignment, Color color, Vector2 position, Vector2 dimensions, Vector2 anchor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            Text text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.text = message;
            text.raycastTarget = false;
            return text;
        }

        private static void AddToBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene entry in scenes)
                if (entry.path == ScenePath) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
