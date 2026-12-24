using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChargeAndSmash.ThreeD.Editor
{
    // Menu: ChargeSmash > Build Lab Background And Conveyor
    //   * Electric_Lab_Set.prefab: the background (electric physics lab), replaces Workshop_Set in the open scene.
    //   * Conveyor_Assembly.prefab: same root, slats and strike ring, new frame / belt / rollers / end drum / feeder.
    // Every box is a mesh of its real size with the same small bevel. (The old set stretched one unit cube, so on long
    // parts the bevel was stretched too: shelves, wall and belt looked cut off at both ends.)
    public static class ChargeSmash3DLabBuilder
    {
        private const string Root = "Assets/ChargeSmash3D";
        private const string MeshFile = Root + "/Meshes/Lab_Meshes.asset";
        private const string LabPrefab = Root + "/Prefabs/Electric_Lab_Set.prefab";
        private const string BeltPrefab = Root + "/Prefabs/Conveyor_Assembly.prefab";
        private const string Tex = Root + "/Textures/Lab/";

        /// <summary>Left end of the belt surface. ArcadeGame.BeltLeftX uses the same number.</summary>
        public const float BeltLeft = -3.8f;
        private const float FeederX = 7.75f;

        private static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

        [MenuItem("ChargeSmash/Build Lab Background And Conveyor")]
        public static void Build()
        {
            meshes.Clear();
            if (AssetDatabase.LoadMainAssetAtPath(MeshFile) != null) AssetDatabase.DeleteAsset(MeshFile);
            AssetDatabase.CreateAsset(new Mesh { name = "Lab_Meshes" }, MeshFile);

            GameObject lab = BuildLab();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(lab, LabPrefab);
            UnityEngine.Object.DestroyImmediate(lab);
            BuildConveyor();
            FixMachineBevels();
            AssetDatabase.SaveAssets();

            foreach (string old in new[] { "Workshop_Set", "Electric_Lab_Set" })
            {
                GameObject go = GameObject.Find(old);
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Electric_Lab_Set";
            instance.transform.SetSiblingIndex(2);
            EditorSceneManager.MarkSceneDirty(instance.scene);
            Debug.Log("[Lab] Background and conveyor rebuilt.");
        }

        // ================================================================ background
        private static GameObject BuildLab()
        {
            Material plaster = Mat("Lab Wall", new Color(.50f, .44f, .36f), 0f, .1f);
            Material panel = Mat("Lab Wainscot", new Color(.25f, .145f, .09f), 0f, .25f);
            Material rail = Mat("Lab Rail", new Color(.40f, .235f, .13f), 0f, .35f);
            Material bench = Mat("Lab Bench Top", new Color(.50f, .30f, .165f), 0f, .4f);
            Material cabinet = Mat("Lab Cabinet", new Color(.20f, .27f, .27f), .05f, .35f);
            Material door = Mat("Lab Cabinet Door", new Color(.255f, .335f, .33f), .05f, .4f);
            Material brass = Mat("Lab Brass", new Color(.78f, .55f, .24f), .7f, .6f);
            Material steel = Mat("Lab Steel", new Color(.55f, .58f, .58f), .6f, .55f);
            Material dark = Mat("Lab Dark", new Color(.09f, .10f, .11f), .1f, .35f);
            Material wood = Mat("Lab Shelf", new Color(.36f, .21f, .12f), 0f, .3f);
            Material frame = Mat("Lab Frame", new Color(.44f, .27f, .15f), 0f, .35f);
            GameObject go = new GameObject("Electric Lab Set");
            Transform t = go.transform;

            // ---- wall, wainscot, bench
            Box("Wall", t, new Vector3(0, 2.6f, 3.62f), new Vector3(32, 10, .2f), plaster, .02f);
            Box("Wainscot", t, new Vector3(0, -.35f, 3.48f), new Vector3(32, 2.6f, .12f), panel, .02f);
            Box("Wainscot rail", t, new Vector3(0, 1.0f, 3.42f), new Vector3(32, .14f, .24f), rail, .03f);
            for (int i = 0; i < 21; i++) Box("Wainscot batten " + i, t, new Vector3(-15f + i * 1.5f, -.3f, 3.40f), new Vector3(.09f, 2.45f, .06f), rail, .015f);
            Box("Bench top", t, new Vector3(0, -1.03f, .55f), new Vector3(32, .31f, 4.1f), bench, .05f);
            Box("Bench edge", t, new Vector3(0, -1.08f, -1.55f), new Vector3(32, .26f, .14f), rail, .04f);
            Box("Cabinet body", t, new Vector3(0, -3.1f, -1.12f), new Vector3(32, 3.8f, .3f), cabinet, .03f);
            for (int i = 0; i < 12; i++)
            {
                float x = -14.3f + i * 2.6f;
                Box("Drawer " + i, t, new Vector3(x, -1.66f, -1.32f), new Vector3(2.36f, .66f, .12f), door, .04f);
                Box("Door " + i, t, new Vector3(x, -3.25f, -1.32f), new Vector3(2.36f, 2.3f, .12f), door, .04f);
                Box("Drawer handle " + i, t, new Vector3(x, -1.62f, -1.46f), new Vector3(.62f, .075f, .1f), brass, .03f);
                Box("Door handle " + i, t, new Vector3(x + (i % 2 == 0 ? .96f : -.96f), -2.75f, -1.46f), new Vector3(.075f, .56f, .1f), brass, .03f);
            }

            // ---- window (left)
            Transform w = Group("Window", t, new Vector3(-7.55f, 3.55f, 3.45f));
            Quad("View", w, Vector3.zero, new Vector2(2.5f, 2.5f), PictureMat("Lab Window View", "Lab_Window", .85f));
            Box("Frame top", w, new Vector3(0, 1.32f, -.08f), new Vector3(2.9f, .18f, .2f), frame, .03f);
            Box("Frame bottom", w, new Vector3(0, -1.32f, -.08f), new Vector3(2.9f, .18f, .2f), frame, .03f);
            Box("Frame left", w, new Vector3(-1.36f, 0, -.08f), new Vector3(.18f, 2.5f, .2f), frame, .03f);
            Box("Frame right", w, new Vector3(1.36f, 0, -.08f), new Vector3(.18f, 2.5f, .2f), frame, .03f);
            Box("Bar vertical", w, new Vector3(0, 0, -.07f), new Vector3(.09f, 2.5f, .1f), frame, .02f);
            Box("Bar horizontal", w, new Vector3(0, .15f, -.07f), new Vector3(2.6f, .09f, .1f), frame, .02f);
            Box("Sill", w, new Vector3(0, -1.46f, -.22f), new Vector3(3.2f, .12f, .5f), rail, .03f);

            // ---- chalkboard with the RC circuit
            Transform b = Group("Chalkboard", t, new Vector3(-1.35f, 2.82f, 3.45f));
            Quad("Board", b, Vector3.zero, new Vector2(4.8f, 3f), PictureMat("Lab Chalkboard", "Lab_Chalkboard", .72f));
            Box("Board frame top", b, new Vector3(0, 1.57f, -.05f), new Vector3(5.1f, .14f, .14f), frame, .03f);
            Box("Board frame bottom", b, new Vector3(0, -1.57f, -.05f), new Vector3(5.1f, .14f, .14f), frame, .03f);
            Box("Board frame left", b, new Vector3(-2.47f, 0, -.05f), new Vector3(.14f, 3f, .14f), frame, .03f);
            Box("Board frame right", b, new Vector3(2.47f, 0, -.05f), new Vector3(.14f, 3f, .14f), frame, .03f);
            Box("Chalk tray", b, new Vector3(0, -1.66f, -.17f), new Vector3(3.2f, .06f, .26f), rail, .02f);
            Box("Eraser", b, new Vector3(1.1f, -1.57f, -.18f), new Vector3(.36f, .12f, .15f), dark, .03f);
            Cyl("Chalk white", b, new Vector3(-.5f, -1.6f, -.18f), .05f, .26f, new Vector3(0, 0, 90), Mat("Lab Chalk", new Color(.9f, .9f, .86f), 0, .1f));
            Cyl("Chalk yellow", b, new Vector3(-.9f, -1.6f, -.18f), .05f, .22f, new Vector3(0, 0, 90), Mat("Lab Chalk Yellow", new Color(.95f, .78f, .3f), 0, .1f));

            // ---- two shelves with equipment (right)
            BuildShelves(t, wood, rail, steel, dark, brass);

            // ---- lamps
            Lamp(t, new Vector3(-4.75f, 4.75f, 2.4f), dark, 2.0f);
            Lamp(t, new Vector3(1.75f, 4.95f, 2.4f), dark, 1.8f);

            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static void BuildShelves(Transform t, Material wood, Material rail, Material steel, Material dark, Material brass)
        {
            Material copper = Mat("Lab Copper", new Color(.82f, .42f, .16f), .65f, .6f);
            Material teal = Mat("Lab Teal", new Color(.16f, .38f, .42f), .15f, .45f);
            Material cream = Mat("Lab Cream", new Color(.80f, .74f, .60f), 0f, .3f);
            Material red = Mat("Lab Red", new Color(.62f, .17f, .13f), .05f, .45f);
            Material blue = Mat("Lab Blue", new Color(.17f, .27f, .50f), .05f, .45f);
            Material green = Mat("Lab Green", new Color(.24f, .42f, .25f), 0f, .3f);
            Material mustard = Mat("Lab Mustard", new Color(.76f, .53f, .16f), 0f, .4f);
            Material glass = Mat("Lab Glass", new Color(.62f, .76f, .76f), 0f, .9f);
            Material bulb = Mat("Lab Bulb Glow", new Color(1f, .74f, .36f), 0f, .8f, .9f);
            Material ledG = Mat("Lab Led Green", new Color(.3f, 1f, .5f), 0f, .6f, 1.6f);
            Material ledR = Mat("Lab Led Red", new Color(1f, .3f, .2f), 0f, .6f, 1.6f);

            const float cx = 5.45f, len = 7.0f, z = 3.08f;
            float[] y = { 1.55f, 3.12f };
            for (int i = 0; i < 2; i++)
            {
                Box("Shelf " + i, t, new Vector3(cx, y[i], z), new Vector3(len, .12f, .8f), wood, .03f);
                Box("Shelf lip " + i, t, new Vector3(cx, y[i] - .01f, z - .42f), new Vector3(len, .16f, .06f), rail, .02f);
                for (int k = 0; k < 3; k++) Box("Bracket " + i + k, t, new Vector3(cx - 3f + k * 3f, y[i] - .2f, z + .1f), new Vector3(.09f, .3f, .5f), dark, .02f);
            }
            float s0 = y[0] + .06f, s1 = y[1] + .06f;

            // lower shelf: oscilloscope, coil, multimeter, capacitors, power supply
            Transform o = Group("Oscilloscope", t, new Vector3(3.0f, s0, z - .02f));
            Box("Case", o, new Vector3(0, .5f, 0), new Vector3(1.55f, .92f, .6f), cream, .06f);
            Box("Bezel", o, new Vector3(-.26f, .53f, -.31f), new Vector3(.92f, .7f, .05f), dark, .03f);
            Quad("Screen", o, new Vector3(-.26f, .53f, -.345f), new Vector2(.8f, .58f), PictureMat("Lab Scope Screen", "Lab_Scope", 1.1f));
            for (int i = 0; i < 3; i++) Cyl("Knob " + i, o, new Vector3(.47f, .76f - i * .23f, -.34f), .15f, .08f, new Vector3(90, 0, 0), dark);
            Cyl("Foot L", o, new Vector3(-.55f, .02f, 0), .12f, .05f, Vector3.zero, dark);
            Cyl("Foot R", o, new Vector3(.55f, .02f, 0), .12f, .05f, Vector3.zero, dark);

            Transform c = Group("Coil", t, new Vector3(4.5f, s0, z));
            Box("Base", c, new Vector3(0, .05f, 0), new Vector3(.95f, .1f, .5f), wood, .02f);
            Cyl("Core", c, new Vector3(0, .42f, 0), .3f, .84f, new Vector3(0, 0, 90), dark);
            for (int i = 0; i < 9; i++) Cyl("Turn " + i, c, new Vector3(-.28f + i * .07f, .42f, 0), .52f, .055f, new Vector3(0, 0, 90), copper);
            Cyl("Flange L", c, new Vector3(-.36f, .42f, 0), .64f, .05f, new Vector3(0, 0, 90), cream);
            Cyl("Flange R", c, new Vector3(.36f, .42f, 0), .64f, .05f, new Vector3(0, 0, 90), cream);

            Transform m = Group("Multimeter", t, new Vector3(5.62f, s0, z - .05f));
            m.localRotation = Quaternion.Euler(-8f, 0, 0);
            Box("Case", m, new Vector3(0, .43f, 0), new Vector3(.56f, .86f, .2f), mustard, .05f);
            Box("Display", m, new Vector3(0, .66f, -.11f), new Vector3(.42f, .22f, .02f), glass, .01f);
            Cyl("Dial", m, new Vector3(0, .33f, -.11f), .3f, .05f, new Vector3(90, 0, 0), dark);
            Box("Dial mark", m, new Vector3(0, .38f, -.145f), new Vector3(.035f, .13f, .02f), cream, .005f);

            Transform k3 = Group("Capacitors", t, new Vector3(6.6f, s0, z));
            float[] h = { .78f, .56f, .4f };
            Material[] cm = { blue, teal, red };
            for (int i = 0; i < 3; i++)
            {
                float x = -.38f + i * .4f, d = .36f - i * .05f;
                Cyl("Capacitor " + i, k3, new Vector3(x, h[i] * .5f, 0), d, h[i], Vector3.zero, cm[i]);
                Cyl("Capacitor top " + i, k3, new Vector3(x, h[i] + .015f, 0), d * .92f, .03f, Vector3.zero, steel);
                Box("Minus stripe " + i, k3, new Vector3(x, h[i] * .5f, -d * .5f), new Vector3(d * .3f, h[i] * .86f, .02f), cream, .004f);
            }

            Transform p = Group("Power supply", t, new Vector3(8.05f, s0, z));
            Box("Case", p, new Vector3(0, .4f, 0), new Vector3(1.3f, .8f, .6f), teal, .05f);
            Box("Meter 1", p, new Vector3(-.3f, .55f, -.31f), new Vector3(.46f, .26f, .03f), dark, .01f);
            Box("Meter 2", p, new Vector3(.28f, .55f, -.31f), new Vector3(.46f, .26f, .03f), dark, .01f);
            Box("Reading 1", p, new Vector3(-.3f, .55f, -.335f), new Vector3(.3f, .08f, .01f), ledG, .003f);
            Box("Reading 2", p, new Vector3(.28f, .55f, -.335f), new Vector3(.3f, .08f, .01f), ledG, .003f);
            Cyl("Terminal red", p, new Vector3(-.3f, .2f, -.34f), .12f, .09f, new Vector3(90, 0, 0), red);
            Cyl("Terminal black", p, new Vector3(0, .2f, -.34f), .12f, .09f, new Vector3(90, 0, 0), dark);
            Ball("Power led", p, new Vector3(.4f, .2f, -.32f), .09f, ledR);

            // upper shelf: books, bulb on a stand, resistor model, boxes, plant
            Transform bk = Group("Books", t, new Vector3(2.35f, s1, z));
            float bx = 0;
            float[] bw = { .16f, .2f, .13f, .18f, .15f, .2f, .14f };
            float[] bh = { .82f, .74f, .88f, .7f, .8f, .86f, .68f };
            Material[] bm = { blue, red, cream, teal, mustard, green, red };
            for (int i = 0; i < bw.Length; i++)
            {
                bx += bw[i] * .5f;
                Box("Book " + i, bk, new Vector3(bx, bh[i] * .5f, 0), new Vector3(bw[i] - .012f, bh[i], .5f), bm[i], .015f);
                Box("Title " + i, bk, new Vector3(bx, bh[i] * .72f, -.255f), new Vector3(bw[i] * .6f, .09f, .01f), brass, .002f);
                bx += bw[i] * .5f;
            }
            Transform lb = Group("Bulb", t, new Vector3(4.35f, s1, z));
            Box("Base", lb, new Vector3(0, .06f, 0), new Vector3(.66f, .12f, .46f), wood, .02f);
            Cyl("Socket", lb, new Vector3(0, .21f, 0), .2f, .18f, Vector3.zero, brass);
            Ball("Glass", lb, new Vector3(0, .53f, 0), .54f, bulb);

            Transform rs = Group("Resistor model", t, new Vector3(5.6f, s1, z));
            Box("Stand", rs, new Vector3(0, .05f, 0), new Vector3(1.1f, .1f, .36f), wood, .02f);
            Box("Post L", rs, new Vector3(-.45f, .24f, 0), new Vector3(.05f, .36f, .05f), steel, .01f);
            Box("Post R", rs, new Vector3(.45f, .24f, 0), new Vector3(.05f, .36f, .05f), steel, .01f);
            Cyl("Lead", rs, new Vector3(0, .42f, 0), .05f, .96f, new Vector3(0, 0, 90), steel);
            Cyl("Body", rs, new Vector3(0, .42f, 0), .27f, .58f, new Vector3(0, 0, 90), cream);
            Material[] bands = { red, blue, mustard, brass };
            for (int i = 0; i < 4; i++) Cyl("Band " + i, rs, new Vector3(-.19f + i * .12f + (i == 3 ? .04f : 0), .42f, 0), .285f, .055f, new Vector3(0, 0, 90), bands[i]);

            Transform bo = Group("Parts boxes", t, new Vector3(7.1f, s1, z));
            Material[] box = { teal, mustard, red };
            for (int i = 0; i < 3; i++)
            {
                Vector3 at = i < 2 ? new Vector3(-.36f + i * .72f, .19f, 0) : new Vector3(0, .57f, 0);
                Box("Box " + i, bo, at, new Vector3(.66f, .36f, .5f), box[i], .03f);
                Box("Label " + i, bo, at + new Vector3(0, 0, -.255f), new Vector3(.34f, .14f, .01f), cream, .003f);
            }
            Transform pl = Group("Plant", t, new Vector3(8.45f, s1, z));
            Cyl("Pot", pl, new Vector3(0, .17f, 0), .38f, .34f, Vector3.zero, copper);
            Vector3[] leaf = { new Vector3(0, .6f, 0), new Vector3(-.2f, .5f, .02f), new Vector3(.2f, .5f, 0), new Vector3(-.1f, .72f, 0), new Vector3(.12f, .74f, .02f) };
            for (int i = 0; i < leaf.Length; i++) Ball("Leaf " + i, pl, leaf[i], .42f, green);
        }

        private static void Lamp(Transform t, Vector3 at, Material dark, float intensity)
        {
            Transform l = Group("Pendant lamp", t, at);
            Cyl("Cord", l, new Vector3(0, 1.6f, 0), .035f, 3f, Vector3.zero, dark);
            Cyl("Cap", l, new Vector3(0, .13f, 0), .42f, .26f, Vector3.zero, dark);
            Cyl("Shade", l, new Vector3(0, 0, 0), 1.1f, .14f, Vector3.zero, Mat("Lab Lamp Shade", new Color(.18f, .33f, .33f), .3f, .5f));
            Ball("Bulb", l, new Vector3(0, -.08f, 0), .42f, Mat("Lab Bulb Glow", new Color(1f, .74f, .36f), 0f, .8f, .9f));
            GameObject g = new GameObject("Light", typeof(Light));
            g.transform.SetParent(l, false);
            g.transform.localPosition = new Vector3(0, -.45f, -.5f);
            Light li = g.GetComponent<Light>();
            li.type = LightType.Point;
            li.range = 6f;
            li.intensity = intensity;
            li.color = new Color(1f, .78f, .5f);
            li.shadows = LightShadows.None;
        }

        // ================================================================ conveyor
        private static void BuildConveyor()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BeltPrefab);
            try
            {
                // keep the moving slats and the strike ring (the game holds references to them), rebuild everything else
                List<GameObject> old = new List<GameObject>();
                Material slatMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Conveyor_Slat.mat");
                Mesh slatMesh = BoxMesh(new Vector3(.06f, .03f, 1.46f), .008f);
                foreach (Transform c in root.transform)
                {
                    if (c.name.StartsWith("Moving Belt Slat"))
                    {
                        int i = int.Parse(c.name.Substring("Moving Belt Slat ".Length));
                        c.localPosition = new Vector3(BeltLeft + .25f + i * .5f, -.352f, 0);
                        c.localScale = Vector3.one;
                        c.GetComponent<MeshFilter>().sharedMesh = slatMesh;
                        c.GetComponent<MeshRenderer>().sharedMaterial = slatMat;
                    }
                    else if (!c.name.StartsWith("Hammer Strike Zone")) old.Add(c.gameObject);
                }
                foreach (GameObject g in old) UnityEngine.Object.DestroyImmediate(g);

                Transform t = root.transform;
                Material belt = Mat("Conveyor Rubber", new Color(.13f, .145f, .155f), .02f, .3f);
                Material steel = Mat("Conveyor Frame", new Color(.46f, .50f, .51f), .55f, .5f);
                Material rollerM = Mat("Conveyor Roller", new Color(.60f, .63f, .63f), .6f, .6f);
                Material dark = Mat("Lab Dark", new Color(.09f, .10f, .11f), .1f, .35f);
                Material body = Mat("Feeder Body", new Color(.15f, .35f, .40f), .3f, .45f);
                Material trim = Mat("Feeder Trim", new Color(.42f, .47f, .47f), .55f, .5f);

                const float right = 16f, drum = .24f, top = -.37f;      // belt surface
                float midY = top - drum, len = right - (BeltLeft + drum), cx = (right + BeltLeft + drum) * .5f;
                Box("Belt top", t, new Vector3(cx, top - .035f, 0), new Vector3(len, .07f, 1.5f), belt, .01f);
                Box("Belt return", t, new Vector3(cx, top - 2 * drum + .035f, 0), new Vector3(len, .07f, 1.5f), belt, .01f);
                Cyl("End drum", t, new Vector3(BeltLeft + drum, midY, 0), drum * 2f, 1.5f, new Vector3(90, 0, 0), belt);
                Cyl("End drum axle", t, new Vector3(BeltLeft + drum, midY, 0), .16f, 1.72f, new Vector3(90, 0, 0), rollerM);
                Box("Shadow core", t, new Vector3(cx, midY, .25f), new Vector3(len - .2f, drum * 2f - .14f, .9f), dark, .01f);
                for (int i = 0; i < 23; i++)
                {
                    float x = BeltLeft + drum + .75f + i * .75f;
                    if (x > FeederX + .3f) break;
                    Cyl("Roller " + i, t, new Vector3(x, midY, -.42f), .3f, .7f, new Vector3(90, 0, 0), rollerM);
                    Cyl("Roller hub " + i, t, new Vector3(x, midY, -.79f), .11f, .06f, new Vector3(90, 0, 0), dark);
                }
                foreach (float z in new[] { -.80f, .80f })
                {
                    string side = z < 0 ? "Front" : "Rear";
                    Box(side + " lower rail", t, new Vector3(cx, -.845f, z), new Vector3(len, .1f, .09f), steel, .02f);
                }
                Box("Rear guide", t, new Vector3(cx, -.32f, .80f), new Vector3(len, .16f, .07f), steel, .02f);
                for (int i = 0; i < 6; i++)
                {
                    float x = BeltLeft + drum + 1.125f + i * 2.25f;
                    if (x > FeederX) break;
                    Box("Side plate " + i, t, new Vector3(x, midY - .02f, -.82f), new Vector3(.16f, .5f, .05f), steel, .015f);
                }

                // the machine the objects come out of: it covers the point where they appear
                Transform f = Group("Feeder", t, new Vector3(FeederX, 0, 0));
                const float fw = 9f, fh = 2.35f, fy = -.87f;
                Box("Body", f, new Vector3(fw * .5f + .12f, fy + fh * .5f, 0), new Vector3(fw, fh, 2.3f), body, .08f);
                Box("Mouth frame", f, new Vector3(.1f, fy + 1.05f, 0), new Vector3(.3f, 2.1f, 2.44f), trim, .05f);
                Quad("Warning stripes", f, new Vector3(.1f, fy + 1.05f, -1.23f), new Vector2(.24f, 2f), PictureMat("Feeder Stripes", "Lab_Stripes", .55f, new Vector2(1f, 8f)));
                for (int i = 0; i < 5; i++) Box("Curtain " + i, f, new Vector3(-.07f, .33f, -.6f + i * .3f), new Vector3(.03f, 1.25f, .26f), dark, .006f);
                Box("Top cap", f, new Vector3(fw * .5f + .12f, fy + fh + .05f, 0), new Vector3(fw + .1f, .14f, 2.42f), trim, .04f);
                Box("Sign plate", f, new Vector3(.9f, .8f, -1.17f), new Vector3(1.06f, .56f, .05f), trim, .02f);
                Quad("Sign", f, new Vector3(.9f, .8f, -1.2f), new Vector2(.98f, .49f), PictureMat("Feeder Sign", "Lab_FeederSign", .6f));
                for (int i = 0; i < 4; i++) Box("Vent " + i, f, new Vector3(.9f, .2f - i * .13f, -1.165f), new Vector3(.8f, .06f, .04f), dark, .01f);
                Cyl("Lamp base", f, new Vector3(.45f, fy + fh + .17f, 0), .24f, .1f, Vector3.zero, dark);
                Ball("Lamp", f, new Vector3(.45f, fy + fh + .27f, 0), .24f, Mat("Feeder Lamp", new Color(1f, .6f, .15f), 0f, .7f, 1.8f));
                Box("Feeder foot", f, new Vector3(fw * .5f + .12f, -.83f, -.1f), new Vector3(fw + .06f, .1f, 2.46f), dark, .02f);
                PrefabUtility.SaveAsPrefabAsset(root, BeltPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ================================================================ machine
        /// <summary>Battery, motor, hammer: same parts and places, only the stretched bevels are replaced by real-size ones.</summary>
        private static void FixMachineBevels()
        {
            const string path = Root + "/Prefabs/Machine_Assembly.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.sharedMesh == null || f.sharedMesh.name != "Beveled_Housing" || f.transform.childCount > 0) continue;
                    if (f.name.StartsWith("Charge LED") || f.name.StartsWith("Capacitor Charge Light")) continue; // scaled by the game
                    Vector3 s = f.transform.localScale;
                    float min = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
                    f.sharedMesh = BoxMesh(s, Mathf.Min(.05f, min * .22f));
                    f.transform.localScale = Vector3.one;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ================================================================ parts
        private static Transform Group(string name, Transform parent, Vector3 pos)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            return g.transform;
        }

        private static GameObject Part(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            GameObject g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localEulerAngles = euler;
            g.transform.localScale = scale;
            g.GetComponent<MeshFilter>().sharedMesh = mesh;
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return g;
        }

        private static void Box(string name, Transform p, Vector3 pos, Vector3 size, Material m, float bevel) { Part(name, p, BoxMesh(size, bevel), m, pos, Vector3.zero, Vector3.one); }
        private static void Cyl(string name, Transform p, Vector3 pos, float d, float h, Vector3 euler, Material m) { Part(name, p, Builtin("New-Cylinder.fbx"), m, pos, euler, new Vector3(d, h * .5f, d)); }
        private static void Ball(string name, Transform p, Vector3 pos, float d, Material m) { Part(name, p, Builtin("New-Sphere.fbx"), m, pos, Vector3.zero, Vector3.one * d); }
        private static void Quad(string name, Transform p, Vector3 pos, Vector2 size, Material m) { Part(name, p, Builtin("Quad.fbx"), m, pos, Vector3.zero, new Vector3(size.x, size.y, 1f)); }
        private static Mesh Builtin(string n) { return Resources.GetBuiltinResource<Mesh>(n); }

        /// <summary>A box of the given real size with a constant chamfer on every edge.</summary>
        private static Mesh BoxMesh(Vector3 size, float bevel)
        {
            string key = "Box_" + size.x.ToString("0.###") + "_" + size.y.ToString("0.###") + "_" + size.z.ToString("0.###") + "_" + bevel.ToString("0.###");
            Mesh m;
            if (meshes.TryGetValue(key, out m)) return m;
            Vector3 h = size * .5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .9f);
            List<Vector3> v = new List<Vector3>();
            List<Vector3> n = new List<Vector3>();
            List<int> tri = new List<int>();
            Action<Vector3[]> face = pts =>
            {
                Vector3 normal = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]).normalized;
                Vector3 mid = Vector3.zero;
                foreach (Vector3 q in pts) mid += q;
                if (Vector3.Dot(normal, mid) < 0f) { Array.Reverse(pts); normal = -normal; }
                int s = v.Count;
                foreach (Vector3 q in pts) { v.Add(q); n.Add(normal); }
                for (int i = 1; i + 1 < pts.Length; i++) { tri.Add(s); tri.Add(s + i); tri.Add(s + i + 1); }
            };
            // corner point lying on the face whose axis is a
            Func<int, float, float, float, Vector3> P = (a, sx, sy, sz) => new Vector3(sx * (h.x - (a == 0 ? 0 : b)), sy * (h.y - (a == 1 ? 0 : b)), sz * (h.z - (a == 2 ? 0 : b)));
            foreach (float s in new[] { -1f, 1f })
            {
                face(new[] { P(0, s, -1, -1), P(0, s, 1, -1), P(0, s, 1, 1), P(0, s, -1, 1) });
                face(new[] { P(1, -1, s, -1), P(1, 1, s, -1), P(1, 1, s, 1), P(1, -1, s, 1) });
                face(new[] { P(2, -1, -1, s), P(2, 1, -1, s), P(2, 1, 1, s), P(2, -1, 1, s) });
                foreach (float r in new[] { -1f, 1f })
                {
                    face(new[] { P(0, s, r, -1), P(1, s, r, -1), P(1, s, r, 1), P(0, s, r, 1) });
                    face(new[] { P(0, s, -1, r), P(2, s, -1, r), P(2, s, 1, r), P(0, s, 1, r) });
                    face(new[] { P(1, -1, s, r), P(2, -1, s, r), P(2, 1, s, r), P(1, 1, s, r) });
                    foreach (float q in new[] { -1f, 1f }) face(new[] { P(0, s, r, q), P(1, s, r, q), P(2, s, r, q) });
                }
            }
            m = new Mesh { name = key };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            AssetDatabase.AddObjectToAsset(m, MeshFile);
            meshes[key] = m;
            return m;
        }

        private static Material Mat(string name, Color color, float metallic, float smooth, float emission = 0f)
        {
            string path = Root + "/Materials/" + name.Replace(' ', '_') + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A picture that is readable whatever the light does: unlit, darkened by brightness.</summary>
        private static Material PictureMat(string name, string picture, float brightness, Vector2? tiling = null)
        {
            string path = Root + "/Materials/" + name.Replace(' ', '_') + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + picture + ".png"));
            m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            m.SetColor("_BaseColor", new Color(brightness, brightness, brightness, 1f));
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
