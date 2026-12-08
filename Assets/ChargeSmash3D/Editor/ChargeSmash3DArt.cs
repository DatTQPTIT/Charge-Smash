using System;
using System.Collections.Generic;
using System.IO;
using ChargeAndSmash.ThreeD;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChargeAndSmash.ThreeD.Editor
{
    // Builds reusable mesh assets and prefabs; the playable scene only contains prefab instances.
    internal static class ChargeSmash3DArt
    {
        private const string Root = "Assets/ChargeSmash3D";
        private const string Meshes = Root + "/Meshes";
        private const string Prefabs = Root + "/Prefabs";
        private const string Materials = Root + "/Materials";
        private static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
        private static readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();

        private static Mesh Bevel => MeshAsset("Beveled_Housing", () => BeveledBox(.09f));
        private static Mesh Cylinder => MeshAsset("Lathed_Cylinder", () => Lathe(new[] {
            new Vector2(0, 0), new Vector2(.48f, 0), new Vector2(.5f, .035f),
            new Vector2(.5f, .965f), new Vector2(.48f, 1), new Vector2(0, 1) }, 24));
        private static Mesh Disk => MeshAsset("Raised_Metal_Disk", () => Lathe(new[] {
            new Vector2(0, 0), new Vector2(.46f, 0), new Vector2(.5f, .08f),
            new Vector2(.5f, .92f), new Vector2(.46f, 1), new Vector2(0, 1) }, 32));

        private static Material Mat(string name, Color color, float metallic = 0, float smooth = .34f, bool emission = false)
        {
            if (materialCache.TryGetValue(name, out Material cached)) return cached;
            Directory.CreateDirectory(Materials);
            string path = Materials + "/" + name.Replace(' ', '_') + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(shader != null ? shader : Shader.Find("Standard"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.name = name;
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
            if (emission)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * 2.5f);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (name.Contains("Wood") || name.Contains("Concrete") || name.Contains("Belt"))
            {
                Texture2D texture = PatternTexture(name, color);
                if (texture != null) mat.SetTexture("_BaseMap", texture);
            }
            EditorUtility.SetDirty(mat);
            materialCache[name] = mat;
            return mat;
        }

        private static Texture2D PatternTexture(string name, Color baseColor)
        {
            string path = Materials + "/" + name.Replace(' ', '_') + "_Pattern.png";
            if (!File.Exists(path))
            {
                Texture2D image = new Texture2D(128, 128, TextureFormat.RGB24, false);
                Color[] pixels = new Color[128 * 128];
                bool wood = name.Contains("Wood");
                for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float grain = wood ? Mathf.Sin((y + 3f * Mathf.Sin(x * .07f)) * .37f) * .055f : 0;
                    float noise = (Mathf.PerlinNoise(x * .19f + 4, y * .21f + 9) - .5f) * (wood ? .11f : .17f);
                    pixels[y * 128 + x] = Color.white * Mathf.Clamp(1f + grain + noise, .72f, 1.2f);
                }
                image.SetPixels(pixels);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(image);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer != null)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.mipmapEnabled = true;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Mesh MeshAsset(string name, Func<Mesh> create)
        {
            if (meshCache.TryGetValue(name, out Mesh cached)) return cached;
            Directory.CreateDirectory(Meshes);
            string path = Meshes + "/" + name + ".asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = create();
                mesh.name = name;
                AssetDatabase.CreateAsset(mesh, path);
            }
            meshCache[name] = mesh;
            return mesh;
        }

        private static GameObject Part(string name, Transform parent, Mesh mesh, Material material, Vector3 pos, Vector3 scale)
        {
            GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
            => Part(name, parent, Bevel, mat, pos, scale);

        private static GameObject Round(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
            => Part(name, parent, Cylinder, mat, pos, scale);

        private static GameObject NewRoot(string name) => new GameObject(name);

        private static GameObject Save(GameObject source, string name)
        {
            Directory.CreateDirectory(Prefabs);
            string path = Prefabs + "/" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(source, path);
            UnityEngine.Object.DestroyImmediate(source);
            return prefab;
        }

        private static Transform Instance(GameObject prefab)
            => ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).transform;

        public static void BuildWorkshop()
        {
            Material wood = Mat("Wood", new Color(.55f, .31f, .15f));
            Material dark = Mat("Wood Dark", new Color(.28f, .15f, .09f));
            Material trim = Mat("Wood Trim", new Color(.71f, .42f, .22f));
            Material wall = Mat("Workshop Plaster", new Color(.38f, .25f, .19f));
            Material glass = Mat("Window Blue", new Color(.35f, .59f, .67f), .05f, .65f);
            Material prop = Mat("Workshop Props", new Color(.49f, .4f, .3f));
            GameObject root = NewRoot("Workshop Set");
            Box("Rear plaster wall", root.transform, new Vector3(0, 1.8f, 3.5f), new Vector3(20, 9, .25f), wall);
            Box("Workbench top", root.transform, new Vector3(0, -1.03f, .2f), new Vector3(20, .31f, 3.4f), wood);
            Box("Workbench front", root.transform, new Vector3(0, -2.6f, -1.24f), new Vector3(20, 2.7f, .26f), dark);
            Box("Workbench lip", root.transform, new Vector3(0, -1.14f, -1.44f), new Vector3(20, .15f, .42f), trim);
            for (int i = 0; i < 8; i++)
                Box("Front wood seam " + i, root.transform, new Vector3(-9.1f + i * 2.6f, -2.3f, -1.39f), new Vector3(.035f, 2.3f, .025f), trim);
            for (int i = 0; i < 3; i++)
            {
                Box("Shelf " + i, root.transform, new Vector3(2.2f, 1.75f + i * 1.25f, 2.98f), new Vector3(11.8f, .13f, .7f), dark);
                Box("Shelf front " + i, root.transform, new Vector3(2.2f, 1.69f + i * 1.25f, 2.56f), new Vector3(11.8f, .1f, .12f), trim);
            }
            for (int i = 0; i < 7; i++)
                Round("Shelf jar " + i, root.transform, new Vector3(-2.4f + i * 1.5f, 1.85f, 2.65f), new Vector3(.32f, .37f + (i % 3) * .13f, .32f), prop);
            Box("Window pane", root.transform, new Vector3(-8.18f, 3f, 3.24f), new Vector3(2.1f, 2.5f, .04f), glass);
            Box("Window left", root.transform, new Vector3(-9.3f, 3f, 3.12f), new Vector3(.13f, 2.8f, .15f), trim);
            Box("Window right", root.transform, new Vector3(-7.06f, 3f, 3.12f), new Vector3(.13f, 2.8f, .15f), trim);
            Box("Window center", root.transform, new Vector3(-8.18f, 3f, 3.1f), new Vector3(.1f, 2.7f, .14f), trim);
            Box("Window sill", root.transform, new Vector3(-8.18f, 1.62f, 3.07f), new Vector3(2.6f, .16f, .4f), wood);
            GameObject lamp = new GameObject("Hanging warm lamp", typeof(Light));
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(-8f, 4.05f, 1.55f);
            Light point = lamp.GetComponent<Light>();
            point.type = LightType.Point; point.range = 7f; point.intensity = 2.5f;
            point.color = new Color(1f, .66f, .33f);
            Round("Lamp shade", lamp.transform, new Vector3(0, -.12f, 0), new Vector3(.75f, .3f, .75f), dark);
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            Instance(Save(root, "Workshop_Set"));
        }

        public static Transform BuildMachine()
        {
            Material blue = Mat("Machine Teal", new Color(.12f, .32f, .38f), .5f, .48f);
            Material edge = Mat("Machine Edge", new Color(.4f, .44f, .44f), .7f, .55f);
            Material steel = Mat("Hammer Steel", new Color(.5f, .55f, .56f), .75f, .63f);
            Material red = Mat("Hammer Enamel", new Color(.87f, .22f, .15f), .35f, .56f);
            Material copper = Mat("Copper Wire", new Color(.9f, .45f, .11f), .7f, .65f);
            Material amber = Mat("Capacitor Amber", new Color(.56f, .36f, .17f), .15f, .68f);
            Material glow = Mat("Charge Gold Glow", new Color(1f, .61f, .08f), 0, .7f, true);
            Material dark = Mat("Rubber Dark", new Color(.1f, .12f, .13f), 0, .26f);
            GameObject root = NewRoot("Battery Capacitor Motor Hammer");
            Box("Battery shell", root.transform, new Vector3(-8.1f, -.38f, -.18f), new Vector3(1.2f, 1.15f, .95f), blue);
            Box("Battery base", root.transform, new Vector3(-8.1f, -.93f, -.18f), new Vector3(1.38f, .16f, 1.06f), dark);
            Box("Battery charge window", root.transform, new Vector3(-8.1f, -.39f, -.68f), new Vector3(.73f, .22f, .045f), Mat("Electric Cyan Glow", new Color(.05f, .77f, 1f), 0, .7f, true));
            Round("Positive terminal", root.transform, new Vector3(-8.4f, .22f, -.18f), new Vector3(.27f, .17f, .27f), copper);
            Round("Negative terminal", root.transform, new Vector3(-7.8f, .22f, -.18f), new Vector3(.27f, .17f, .27f), edge);
            Cable("Battery copper cable", root.transform, new[] {new Vector3(-7.8f,.35f,-.2f),new Vector3(-7.48f,.39f,-.27f),new Vector3(-7.21f,.04f,-.3f),new Vector3(-7.03f,-.21f,-.2f)}, .055f, copper);

            GameObject capacitor = NewRoot("Capacitor"); capacitor.transform.SetParent(root.transform, false);
            Round("Capacitor vessel", capacitor.transform, new Vector3(-6.7f, -.94f, -.15f), new Vector3(.65f, 1.14f, .65f), amber);
            Round("Top collar", capacitor.transform, new Vector3(-6.7f, .18f, -.15f), new Vector3(.76f, .12f, .76f), edge);
            Round("Bottom collar", capacitor.transform, new Vector3(-6.7f, -.97f, -.15f), new Vector3(.76f, .12f, .76f), edge);
            Box("Charge window", capacitor.transform, new Vector3(-6.7f, -.37f, -.51f), new Vector3(.3f, .9f, .04f), dark);
            for (int i = 0; i < 5; i++)
                Box("Charge LED " + i, capacitor.transform, new Vector3(-6.7f, -.72f + i * .18f, -.54f), new Vector3(.23f, .12f, .045f), glow);
            Box("Capacitor Charge Light", capacitor.transform, new Vector3(-6.7f, -.37f, -.55f), new Vector3(.18f, .06f, .052f), glow);
            Cable("Capacitor motor cable", root.transform, new[] {new Vector3(-6.37f,-.53f,-.1f),new Vector3(-6.02f,-.47f,-.15f),new Vector3(-5.73f,-.41f,-.18f)}, .06f, copper);

            Box("Motor base", root.transform, new Vector3(-5.18f, -.81f, -.12f), new Vector3(1.58f, .4f, 1.03f), dark);
            Box("Motor housing", root.transform, new Vector3(-5.18f, -.37f, -.12f), new Vector3(1.22f, .74f, .88f), blue);
            GameObject wheelPivot = NewRoot("Motor Wheel Rotation");
            wheelPivot.transform.SetParent(root.transform, false);
            wheelPivot.transform.localPosition = new Vector3(-5.18f, -.31f, -.65f);
            Round("Motor flywheel", wheelPivot.transform, Vector3.zero, new Vector3(1.06f, .13f, 1.06f), steel).transform.localRotation = Quaternion.Euler(90, 0, 0);
            Round("Motor hub", wheelPivot.transform, new Vector3(0, 0, -.08f), new Vector3(.36f, .12f, .36f), copper).transform.localRotation = Quaternion.Euler(90, 0, 0);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * .25f;
                Round("Flywheel bolt " + i, wheelPivot.transform, new Vector3(Mathf.Cos(a) * .39f, Mathf.Sin(a) * .39f, -.1f), new Vector3(.075f, .05f, .075f), edge).transform.localRotation = Quaternion.Euler(90, 0, 0);
            }
            Box("Hammer pedestal", root.transform, new Vector3(-4.35f, .37f, .15f), new Vector3(.45f, 2.32f, .72f), blue);
            GameObject pivot = NewRoot("Hammer Pivot - Animated"); pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(-4.35f, 1.5f, -.28f);
            Box("Hammer arm", pivot.transform, new Vector3(.82f, 0, 0), new Vector3(1.85f, .29f, .38f), steel);
            Box("Hammer head", pivot.transform, new Vector3(1.67f, 0, 0), new Vector3(.8f, .88f, .68f), steel);
            Box("Hammer red face", pivot.transform, new Vector3(1.67f, -.48f, 0), new Vector3(.73f, .1f, .62f), red);
            Box("Hammer top enamel", pivot.transform, new Vector3(1.67f, .45f, 0), new Vector3(.68f, .1f, .61f), red);
            Round("Pivot ring", pivot.transform, new Vector3(0, 0, -.28f), new Vector3(.53f, .14f, .53f), edge).transform.localRotation = Quaternion.Euler(90, 0, 0);
            pivot.transform.localRotation = Quaternion.Euler(0, 0, ChargeSmash3DGame.DefaultHammerRestAngle);
            BuildChargingElectricity(root.transform, pivot.transform);
            return Instance(Save(root, "Machine_Assembly"));
        }

        private static void BuildChargingElectricity(Transform machine, Transform hammer)
        {
            const string path = Materials + "/Charging_Current_Additive.mat";
            Shader shader = Shader.Find("ChargeAndSmash/Charging Current");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.shaderKeywords = System.Array.Empty<string>();
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);

            GameObject effectRoot = NewRoot("Charging Electricity - Battery to Hammer");
            effectRoot.transform.SetParent(machine, false);
            ChargeSmash3DChargeElectricity effect = effectRoot.AddComponent<ChargeSmash3DChargeElectricity>();
            effect.hammerPivot = hammer;
            effect.electricMaterial = material;
            // These points run in front of the housings, following their cables and perimeters.
            effect.machineRoute = new[] {
                new Vector3(-7.8f,.35f,-.75f), new Vector3(-7.48f,.39f,-.75f),
                new Vector3(-7.18f,.04f,-.75f), new Vector3(-7.03f,-.21f,-.75f),
                new Vector3(-7.08f,-.53f,-.75f), new Vector3(-6.9f,-.77f,-.75f),
                new Vector3(-6.57f,-.77f,-.75f), new Vector3(-6.32f,-.46f,-.75f),
                new Vector3(-6.35f,-.1f,-.75f), new Vector3(-6.62f,.23f,-.75f),
                new Vector3(-6.96f,.08f,-.75f), new Vector3(-7.05f,-.25f,-.75f),
                new Vector3(-6.72f,-.48f,-.75f), new Vector3(-6.37f,-.53f,-.75f),
                new Vector3(-6.02f,-.47f,-.75f), new Vector3(-5.73f,-.41f,-.95f),
                new Vector3(-5.58f,-.72f,-.95f), new Vector3(-5.18f,-.86f,-.95f),
                new Vector3(-4.78f,-.7f,-.95f), new Vector3(-4.61f,-.31f,-.95f),
                new Vector3(-4.78f,.08f,-.95f), new Vector3(-5.18f,.25f,-.95f),
                new Vector3(-5.58f,.08f,-.95f), new Vector3(-5.73f,-.31f,-.95f),
                new Vector3(-5.18f,-.6f,-.95f), new Vector3(-4.42f,-.35f,-.8f),
                new Vector3(-4.35f,.5f,-.74f), new Vector3(-4.35f,1.5f,-.74f)
            };
        }

        public static Transform[] BuildBelt()
        {
            Material belt = Mat("Conveyor Belt", new Color(.12f, .14f, .15f), .08f, .28f);
            Material slat = Mat("Conveyor Slat", new Color(.22f, .25f, .26f), .28f, .34f);
            Material steel = Mat("Conveyor Steel", new Color(.42f, .46f, .47f), .7f, .55f);
            Material dark = Mat("Rubber Dark", new Color(.1f, .12f, .13f));
            GameObject root = NewRoot("Conveyor Assembly");
            Box("Continuous belt", root.transform, new Vector3(1.95f, -.67f, 0), new Vector3(14.4f, .58f, 1.52f), belt);
            Box("Front frame", root.transform, new Vector3(1.95f, -.9f, -.77f), new Vector3(14.5f, .2f, .13f), steel);
            Box("Rear frame", root.transform, new Vector3(1.95f, -.9f, .77f), new Vector3(14.5f, .2f, .13f), steel);
            for (int i = 0; i < 14; i++)
            {
                float x = -4.8f + i * 1.04f;
                Round("Roller " + i, root.transform, new Vector3(x, -.88f, -.83f), new Vector3(.31f, .14f, .31f), steel).transform.localRotation = Quaternion.Euler(90, 0, 0);
                Round("Roller hub " + i, root.transform, new Vector3(x, -.88f, -.91f), new Vector3(.13f, .06f, .13f), dark).transform.localRotation = Quaternion.Euler(90, 0, 0);
            }
            for (int i = 0; i < 28; i++)
                Box("Moving Belt Slat " + i, root.transform, new Vector3(-5.05f + i * .5f, -.357f, 0), new Vector3(.055f, .026f, 1.49f), slat);
            // This fixed ring marks the object's strike position beneath the hammer.
            Material strikeZone = Mat("Hammer Strike Zone", new Color(1f, .66f, .03f), 0, .35f, true);
            strikeZone.SetColor("_EmissionColor", new Color(1.2f, .65f, 0));
            EditorUtility.SetDirty(strikeZone);
            Part("Hammer Strike Zone Circle", root.transform,
                RebuildStrikeZoneMesh(), strikeZone,
                new Vector3(-2.8f, -.299f, 0), Vector3.one);
            Transform instance = Instance(Save(root, "Conveyor_Assembly"));
            Transform[] slats = new Transform[28];
            for (int i = 0; i < slats.Length; i++) slats[i] = instance.Find("Moving Belt Slat " + i);
            return slats;
        }

        private static Mesh RebuildStrikeZoneMesh()
        {
            // Keep the existing mesh asset GUID so every prefab reference survives a scene rebuild.
            Mesh mesh = MeshAsset("Hammer_Strike_Zone_Ring", StrikeZoneRing);
            Mesh updated = StrikeZoneRing();
            mesh.Clear();
            mesh.vertices = updated.vertices;
            mesh.triangles = updated.triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(updated);
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Mesh StrikeZoneRing()
        {
            const int segments = 64;
            const int tubeSides = 12;
            const float ringRadius = .68f;
            const float tubeRadius = .045f;
            Vector3[] vertices = new Vector3[(segments + 1) * tubeSides];
            int[] triangles = new int[segments * tubeSides * 6];
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                for (int side = 0; side < tubeSides; side++)
                {
                    float aroundTube = side * Mathf.PI * 2f / tubeSides;
                    vertices[i * tubeSides + side] = radial * (ringRadius + tubeRadius * Mathf.Cos(aroundTube))
                        + Vector3.up * (tubeRadius * Mathf.Sin(aroundTube));
                    if (i == segments) continue;
                    int nextSide = (side + 1) % tubeSides;
                    int a = i * tubeSides + side;
                    int b = (i + 1) * tubeSides + side;
                    int c = i * tubeSides + nextSide;
                    int d = (i + 1) * tubeSides + nextSide;
                    int t = (i * tubeSides + side) * 6;
                    triangles[t] = a; triangles[t + 1] = c; triangles[t + 2] = b;
                    triangles[t + 3] = b; triangles[t + 4] = c; triangles[t + 5] = d;
                }
            }
            Mesh mesh = new Mesh { vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static GameObject[] BuildItemPrefabs()
        {
            Material apple = Mat("Apple Red", new Color(.83f, .08f, .06f), .02f, .53f);
            Material leaf = Mat("Leaf Green", new Color(.14f, .42f, .14f));
            Material stem = Mat("Wood Dark", new Color(.28f, .15f, .09f));
            Material can = Mat("Can Tin", new Color(.64f, .7f, .72f), .85f, .75f);
            Material rim = Mat("Can Rim", new Color(.35f, .41f, .43f), .85f, .7f);
            Material label = Mat("Can Blue Label", new Color(.15f, .45f, .57f), .12f, .46f);
            Material concrete = Mat("Concrete Body", new Color(.58f, .58f, .54f), 0, .12f);
            Material crack = Mat("Crack Charcoal", new Color(.09f, .08f, .07f));
            GameObject[] prefabs = new GameObject[3];

            GameObject a = NewRoot("Soft Apple");
            Part("Apple sculpted body", a.transform, MeshAsset("Apple_Sculpt", Apple), apple, Vector3.zero, Vector3.one);
            Round("Stem", a.transform, new Vector3(0, .84f, -.02f), new Vector3(.07f, .2f, .07f), stem).transform.localRotation = Quaternion.Euler(0, 0, -18);
            Part("Leaf", a.transform, MeshAsset("Leaf_Sculpt", Leaf), leaf, new Vector3(.1f, .93f, 0), Vector3.one);
            AddCrack(a.transform, crack, .48f);
            prefabs[0] = Save(a, "Soft_Apple");

            GameObject c = NewRoot("Medium Can");
            Part("Tin body", c.transform, MeshAsset("Can_Curved_Shell", Can), can, Vector3.zero, Vector3.one);
            Round("Upper rim", c.transform, new Vector3(0, .9f, 0), new Vector3(.88f, .07f, .88f), rim);
            Round("Lower rim", c.transform, new Vector3(0, .02f, 0), new Vector3(.88f, .07f, .88f), rim);
            Round("Colored label", c.transform, new Vector3(0, .28f, 0), new Vector3(.825f, .42f, .825f), label);
            for (int i = 0; i < 5; i++)
                Round("Embossed ring " + i, c.transform, new Vector3(0, .18f + i * .15f, 0), new Vector3(.84f, .026f, .84f), can);
            AddCrack(c.transform, crack, .47f);
            prefabs[1] = Save(c, "Medium_Can");

            GameObject b = NewRoot("Hard Brick");
            // The four openings go through the entire depth; bars form the solid concrete shell.
            Box("Brick bottom", b.transform, new Vector3(0, .09f, 0), new Vector3(1.22f, .18f, .79f), concrete);
            Box("Brick top", b.transform, new Vector3(0, .72f, 0), new Vector3(1.22f, .18f, .79f), concrete);
            for (int i = 0; i < 5; i++)
                Box("Hole divider " + i, b.transform, new Vector3(-.54f + i * .27f, .405f, 0), new Vector3(.14f, .48f, .79f), concrete);
            AddCrack(b.transform, crack, .44f);
            prefabs[2] = Save(b, "Hard_Brick");
            return prefabs;
        }

        public static GameObject BuildFragmentPrefab()
        {
            GameObject root = NewRoot("Smash Fragment");
            Box("Jagged chunk", root.transform, Vector3.zero, Vector3.one, Mat("Fragment Neutral", new Color(.65f, .58f, .48f)));
            root.AddComponent<BoxCollider>();
            return Save(root, "Smash_Fragment");
        }

        public static GameObject BuildElectricPrefab()
        {
            GameObject root = NewRoot("Overcharge Arcs");
            Material cyan = Mat("Electric Cyan Glow", new Color(.05f, .77f, 1f), 0, .7f, true);
            for (int i = 0; i < 4; i++)
            {
                float x = -5.95f + i * .31f;
                Cable("Electric arc " + i, root.transform, new[] {
                    new Vector3(x,-.1f,-.9f),new Vector3(x+.1f,.13f,-.9f),
                    new Vector3(x-.08f,.35f,-.9f),new Vector3(x+.04f,.55f,-.9f) }, .025f, cyan);
            }
            return Save(root, "Overcharge_Arcs");
        }

        private static void AddCrack(Transform root, Material mat, float y)
        {
            GameObject cracks = NewRoot("Crack Lines"); cracks.transform.SetParent(root, false);
            for (int i = 0; i < 3; i++)
            {
                GameObject line = Box("Crack " + i, cracks.transform,
                    new Vector3(-.21f + i * .17f, y + (i % 2) * .12f, -.43f),
                    new Vector3(.035f, .31f, .018f), mat);
                line.transform.localRotation = Quaternion.Euler(0, 0, i % 2 == 0 ? 28 : -36);
            }
            cracks.SetActive(false);
        }

        private static void Cable(string name, Transform parent, Vector3[] points, float radius, Material mat)
        {
            Mesh mesh = MeshAsset(name.Replace(' ', '_'), () => Tube(points, radius));
            Part(name, parent, mesh, mat, Vector3.zero, Vector3.one);
        }

        private static Mesh Lathe(Vector2[] profile, int sides)
        {
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> tris = new List<int>();
            for (int p = 0; p < profile.Length; p++)
            for (int s = 0; s <= sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * profile[p].x, profile[p].y, Mathf.Sin(a) * profile[p].x));
                uv.Add(new Vector2((float)s / sides, (float)p / (profile.Length - 1)));
            }
            for (int p = 0; p < profile.Length - 1; p++)
            for (int s = 0; s < sides; s++)
            {
                int a = p * (sides + 1) + s, b = a + sides + 1;
                tris.Add(a); tris.Add(b); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
            }
            Mesh mesh = new Mesh { vertices = verts.ToArray(), uv = uv.ToArray(), triangles = tris.ToArray() };
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private static Mesh Apple()
        {
            return Lathe(new[] { new Vector2(0,.04f), new Vector2(.22f,.06f),
                new Vector2(.38f,.16f), new Vector2(.45f,.37f), new Vector2(.44f,.59f),
                new Vector2(.34f,.77f), new Vector2(.16f,.83f), new Vector2(.05f,.79f),
                new Vector2(0,.82f) }, 32);
        }

        private static Mesh Can()
        {
            return Lathe(new[] { new Vector2(0,.04f), new Vector2(.38f,.04f),
                new Vector2(.405f,.07f), new Vector2(.405f,.87f),
                new Vector2(.38f,.91f), new Vector2(0,.91f) }, 32);
        }

        private static Mesh Leaf()
        {
            Vector3[] v = {new Vector3(0,0,0), new Vector3(.22f,.09f,-.08f),
                new Vector3(.38f,.04f,0), new Vector3(.22f,.09f,.08f),
                new Vector3(.22f,.045f,0)};
            int[] t = {0,1,4,1,2,4,2,3,4,3,0,4,4,1,0,4,2,1,4,3,2,4,0,3};
            Mesh mesh = new Mesh { vertices = v, triangles = t };
            mesh.RecalculateNormals(); return mesh;
        }

        private static Mesh Tube(Vector3[] points, float radius)
        {
            const int sides = 8;
            List<Vector3> v = new List<Vector3>(); List<int> t = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 tangent = (points[Mathf.Min(i+1,points.Length-1)] - points[Mathf.Max(i-1,0)]).normalized;
                Vector3 right = Vector3.Cross(tangent, Vector3.forward).normalized;
                if (right.sqrMagnitude < .01f) right = Vector3.right;
                Vector3 up = Vector3.Cross(tangent, right).normalized;
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2 / sides;
                    v.Add(points[i] + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
                }
            }
            for (int i = 0; i < points.Length-1; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i*sides+j, b = i*sides+(j+1)%sides, c = a+sides, d = b+sides;
                t.Add(a);t.Add(c);t.Add(b);t.Add(b);t.Add(c);t.Add(d);
            }
            Mesh mesh = new Mesh { vertices = v.ToArray(), triangles = t.ToArray() };
            mesh.RecalculateNormals(); return mesh;
        }

        private static Mesh BeveledBox(float bevel)
        {
            List<Vector3> vertices = new List<Vector3>(); List<int> triangles = new List<int>();
            float h = .5f, q = h - bevel;
            // Each face has an inset quad. Edge strips and corner caps connect the six insets.
            Vector3[] normals = {Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
            Vector3[] axesU = {Vector3.forward,Vector3.back,Vector3.right,Vector3.right,Vector3.right,Vector3.left};
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = normals[f], u = axesU[f], w = Vector3.Cross(n,u);
                AddQuad(vertices, triangles, n*h-u*q-w*q, n*h+u*q-w*q, n*h+u*q+w*q, n*h-u*q+w*q);
            }
            for (int axis = 0; axis < 3; axis++)
            for (int s1 = -1; s1 <= 1; s1 += 2)
            for (int s2 = -1; s2 <= 1; s2 += 2)
            {
                Vector3 a = Vector3.zero, b = Vector3.zero, c = Vector3.zero, d = Vector3.zero;
                int other1=(axis+1)%3, other2=(axis+2)%3;
                a[axis]=-q;b[axis]=q;c[axis]=q;d[axis]=-q;
                a[other1]=b[other1]=s1*h;c[other1]=d[other1]=s1*q;
                a[other2]=b[other2]=s2*q;c[other2]=d[other2]=s2*h;
                AddQuad(vertices,triangles,a,b,c,d);
            }
            for (int sx=-1;sx<=1;sx+=2)
            for (int sy=-1;sy<=1;sy+=2)
            for (int sz=-1;sz<=1;sz+=2)
            {
                Vector3 a=new Vector3(sx*h,sy*q,sz*q), b=new Vector3(sx*q,sy*h,sz*q), c=new Vector3(sx*q,sy*q,sz*h);
                AddTri(vertices,triangles,a,b,c);
            }
            Mesh mesh=new Mesh{vertices=vertices.ToArray(),triangles=triangles.ToArray()};
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }

        private static void AddQuad(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        { int i=v.Count;v.Add(a);v.Add(b);v.Add(c);v.Add(d);t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3); }
        private static void AddTri(List<Vector3> v,List<int> t,Vector3 a,Vector3 b,Vector3 c)
        { int i=v.Count;v.Add(a);v.Add(b);v.Add(c);t.Add(i);t.Add(i+1);t.Add(i+2); }
    }
}
