using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ArcadeGame (partial)  -  the objects on the belt: FRUIT (30 %), CAN (50 %), GEM (70 %).
    //
    //  * 3 fruits (apple, watermelon, banana), 2 cans (soda, food), 3 gems (ruby, diamond, emerald), all built
    //    from primitives / a generated gem mesh. Variants only change the look, never the numbers.
    //  * Hit without enough power:  fruit cracks and shows its flesh, can gets dented, gem cracks.
    //  * Hit with enough power:     fruit bursts (peel + juice, a juice splash on the screen, the hammer gets stained),
    //                               can is crushed flat, gem explodes into shards.
    //  * Everything that is not smashed rides to the end of the belt and drops into a trash bin.
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        // ================================================================ looks
        public static int VariantCount(ArcadeObjectType type)
        {
            switch (type)
            {
                case ArcadeObjectType.Soft: return 3;   // apple, watermelon, banana
                case ArcadeObjectType.Medium: return 2; // soda can, food can
                case ArcadeObjectType.Hard: return 3;   // ruby, diamond, emerald
                default: return 1;
            }
        }

        private static readonly Color[] FruitJuice = { new Color(.84f, .95f, .42f), new Color(1f, .2f, .34f), new Color(1f, .93f, .55f) };
        private static readonly Color[] FruitPeel = { new Color(.84f, .08f, .08f), new Color(.24f, .6f, .22f), new Color(1f, .84f, .18f) };
        private static readonly Color[] FruitFlesh = { new Color(1f, .96f, .78f), new Color(1f, .3f, .38f), new Color(1f, .96f, .8f) };
        private static readonly Color[] GemColor = { new Color(.92f, .04f, .16f), new Color(.78f, .94f, 1f), new Color(.06f, .84f, .4f) };
        private static readonly Color[] CanMetal = { new Color(.2f, .45f, .95f), new Color(.82f, .84f, .86f) };

        private readonly int[] lastVariant = { -1, -1, -1 };

        private int PickVariant(ArcadeObjectType type)
        {
            int count = VariantCount(type);
            if (count <= 1 || (int)type > 2) return 0;
            int forced = LevelForcedVariant(type);
            if (forced >= 0) return Mathf.Min(forced, count - 1);
            int v = Random.Range(0, count);
            if (v == lastVariant[(int)type]) v = (v + 1 + Random.Range(0, count - 1)) % count; // never the same look twice in a row
            lastVariant[(int)type] = v;
            return v;
        }

        // ================================================================ materials (cached, shared by every item)
        private readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        private static Color Tint(Color c, float k) { return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f); }

        private Material Mat(Color color, Color emission, float smooth = .55f, float metal = .1f)
        {
            string key = color.ToString("F2") + emission.ToString("F2") + smooth.ToString("F2") + metal.ToString("F2");
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                m = new Material(shader);
                m.SetColor("_BaseColor", color);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
                if (m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission);
                }
            }
            else m = MakeMaterial(color, emission, smooth, metal);
            matCache[key] = m;
            return m;
        }

        // ================================================================ building the objects
        private GameObject BuildItemVisual(ArcadeObjectType type, bool frenzyBonus, int variant)
        {
            if (!frenzyBonus && (int)type <= 2) return BuildCategoryItem(type, variant);
            return BuildProceduralItem(type, frenzyBonus);
        }

        private GameObject BuildCategoryItem(ArcadeObjectType type, int variant)
        {
            GameObject root = new GameObject("Arcade item");
            GameObject bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(root.transform, false);
            switch (type)
            {
                case ArcadeObjectType.Soft: BuildFruit(root.transform, bodyGo.transform, variant); break;
                case ArcadeObjectType.Medium: BuildCan(root.transform, bodyGo.transform, variant); break;
                default: BuildGem(root.transform, bodyGo.transform, variant); break;
            }
            root.transform.localScale = Vector3.one * CategoryScale(type);
            return root;
        }

        // a jagged line made of thin boxes (cracks)
        private static void MakeCrack(Transform parent, Vector3 from, Vector3 to, int segments, float jitter, float thickness, Material mat)
        {
            Vector3 prev = from;
            Vector3 dir = to - from;
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f).normalized;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 p = Vector3.Lerp(from, to, t);
                if (i < segments) p += perp * ((i % 2 == 0 ? 1f : -1f) * jitter * (.6f + .4f * ((i * 37) % 5) / 4f));
                Vector3 d = p - prev;
                float len = d.magnitude;
                if (len > .001f)
                    Part(parent, PrimitiveType.Cube, "Crack", (prev + p) * .5f,
                        new Vector3(thickness, len + thickness * .6f, thickness * .6f),
                        new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f), mat);
                prev = p;
            }
        }

        private static Transform MakeCrackRoot(Transform parent)
        {
            GameObject go = new GameObject("Crack Lines");
            go.transform.SetParent(parent, false);
            go.SetActive(false);
            return go.transform;
        }

        // ---------------------------------------------------------------- fruit
        private void BuildFruit(Transform root, Transform body, int variant)
        {
            Transform cracks = MakeCrackRoot(root);
            Material crackDark = Mat(new Color(.2f, .08f, .04f), Color.black, .2f, 0f);
            Material flesh = Mat(FruitFlesh[variant], Tint(FruitFlesh[variant], .12f), .6f, 0f);
            switch (variant)
            {
                case 0: // apple
                {
                    Material skin = Mat(new Color(.86f, .09f, .1f), Color.black, .8f, 0f);
                    Material dark = Mat(new Color(.55f, .04f, .06f), Color.black, .6f, 0f);
                    Material stem = Mat(new Color(.36f, .22f, .1f), Color.black, .25f, 0f);
                    Material leaf = Mat(new Color(.25f, .72f, .22f), Color.black, .5f, 0f);
                    Material shine = Mat(Color.white, new Color(.45f, .45f, .45f), .95f, 0f);
                    Part(body, PrimitiveType.Sphere, "Apple", new Vector3(0f, .47f, 0f), new Vector3(.96f, .88f, .94f), Vector3.zero, skin);
                    Part(body, PrimitiveType.Sphere, "Apple dip", new Vector3(0f, .9f, 0f), new Vector3(.3f, .1f, .3f), Vector3.zero, dark);
                    Part(body, PrimitiveType.Cylinder, "Stem", new Vector3(0f, .98f, 0f), new Vector3(.06f, .1f, .06f), new Vector3(0f, 0f, 14f), stem);
                    Part(body, PrimitiveType.Sphere, "Leaf", new Vector3(.16f, 1.02f, 0f), new Vector3(.26f, .05f, .13f), new Vector3(0f, 0f, 22f), leaf);
                    Part(body, PrimitiveType.Sphere, "Shine", new Vector3(-.24f, .64f, -.36f), new Vector3(.16f, .11f, .05f), new Vector3(0f, 0f, 20f), shine);
                    Part(cracks, PrimitiveType.Sphere, "Flesh", new Vector3(.02f, .5f, -.47f), new Vector3(.52f, .38f, .08f), new Vector3(0f, 0f, -10f), flesh);
                    MakeCrack(cracks, new Vector3(-.2f, .82f, -.53f), new Vector3(.15f, .16f, -.53f), 5, .07f, .035f, crackDark);
                    MakeCrack(cracks, new Vector3(-.02f, .55f, -.53f), new Vector3(.34f, .62f, -.53f), 3, .05f, .03f, crackDark);
                    break;
                }
                case 1: // watermelon: round, light green, dark wavy stripes that meet at the poles, curly vine
                {
                    Material rind = Mat(new Color(.46f, .76f, .32f), Color.black, .6f, 0f);
                    Material stripe = Mat(new Color(.07f, .27f, .1f), Color.black, .45f, 0f);
                    Material vine = Mat(new Color(.55f, .72f, .3f), Color.black, .3f, 0f);
                    Material seed = Mat(new Color(.05f, .03f, .03f), Color.black, .5f, 0f);
                    const float R = .47f, cy = .46f;
                    Part(body, PrimitiveType.Sphere, "Melon", new Vector3(0f, cy, 0f), new Vector3(R * 2f, R * 1.96f, R * 1.96f), Vector3.zero, rind);
                    float[] phi = { -68f, -46f, -23f, 0f, 23f, 46f, 68f };
                    float[] thick = { .05f, .07f, .06f, .085f, .065f, .06f, .05f };
                    float d = (R + .008f) * 2f;
                    for (int i = 0; i < phi.Length; i++)
                    {
                        // each stripe is a thin ring through both poles; a second, narrower ring a few degrees off makes the edge jagged
                        Part(body, PrimitiveType.Cylinder, "Stripe", new Vector3(0f, cy, 0f), new Vector3(d, thick[i] * .5f, d), new Vector3(0f, phi[i], 90f), stripe);
                        Part(body, PrimitiveType.Cylinder, "Stripe edge", new Vector3(0f, cy, 0f), new Vector3(d * .998f, .014f, d * .998f), new Vector3(0f, phi[i] + (i % 2 == 0 ? 4f : -4f), 90f), stripe);
                    }
                    Part(body, PrimitiveType.Cylinder, "Vine", new Vector3(0f, .98f, 0f), new Vector3(.05f, .1f, .05f), Vector3.zero, vine);
                    Part(body, PrimitiveType.Cylinder, "Vine curl", new Vector3(-.07f, 1.12f, 0f), new Vector3(.04f, .07f, .04f), new Vector3(0f, 0f, 55f), vine);
                    Part(body, PrimitiveType.Cylinder, "Vine tip", new Vector3(-.186f, 1.15f, 0f), new Vector3(.032f, .06f, .032f), new Vector3(0f, 0f, 100f), vine);
                    Part(cracks, PrimitiveType.Sphere, "Flesh", new Vector3(0f, .46f, -.45f), new Vector3(.58f, .42f, .1f), new Vector3(0f, 0f, 8f), flesh);
                    foreach (Vector3 s in new[] { new Vector3(-.18f, .52f, -.5f), new Vector3(.07f, .4f, -.5f), new Vector3(.2f, .56f, -.5f), new Vector3(-.05f, .62f, -.5f) })
                        Part(cracks, PrimitiveType.Sphere, "Seed", s, new Vector3(.05f, .08f, .03f), new Vector3(0f, 0f, 20f), seed);
                    MakeCrack(cracks, new Vector3(-.3f, .76f, -.53f), new Vector3(.28f, .14f, -.53f), 6, .06f, .032f, crackDark);
                    break;
                }
                default: // banana: smooth curved crescent, green neck, tan cut stem, dark tip
                {
                    GameObject bananaPrefab = Resources.Load<GameObject>("Arcade/ArcadeBanana");
                    if (bananaPrefab != null)
                    {
                        // the banana from the FastMesh "Casual Vegetable Pack" (copied with URP materials into Resources/Arcade)
                        const float bs = 1.3f;
                        GameObject model = Instantiate(bananaPrefab, body, false);
                        model.name = "Banana model";
                        model.transform.localScale = Vector3.one * bs;
                        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // stem on the left, like the reference photo
                        model.transform.localPosition = new Vector3(0f, .03f + .4f * bs, 0f);
                        foreach (Collider col in model.GetComponentsInChildren<Collider>()) Destroy(col);
                        Part(cracks, PrimitiveType.Sphere, "Flesh", new Vector3(.02f, .27f, -.16f), new Vector3(.42f, .12f, .06f), new Vector3(0f, 0f, -18f), flesh);
                        MakeCrack(cracks, new Vector3(-.16f, .4f, -.19f), new Vector3(-.09f, .2f, -.19f), 3, .03f, .028f, crackDark);
                        MakeCrack(cracks, new Vector3(.1f, .33f, -.19f), new Vector3(.18f, .14f, -.19f), 3, .03f, .028f, crackDark);
                        break;
                    }
                    Material skin = Mat(new Color(1f, .84f, .16f), Color.black, .55f, 0f);
                    Material blend = Mat(new Color(.86f, .8f, .2f), Color.black, .5f, 0f);
                    Material neck = Mat(new Color(.62f, .72f, .2f), Color.black, .4f, 0f);
                    Material cut = Mat(new Color(.8f, .66f, .4f), Color.black, .3f, 0f);
                    Material tip = Mat(new Color(.2f, .12f, .06f), Color.black, .3f, 0f);
                    // the centre line is a cubic curve from the dark tip (right) up to the stem (left)
                    Vector2 p0 = new Vector2(.665f, .42f), p1 = new Vector2(.285f, .1f), p2 = new Vector2(-.625f, .1f), p3 = new Vector2(-.655f, .74f);
                    const int seg = 22;
                    for (int i = 0; i <= seg; i++)
                    {
                        float t = i / (float)seg, u = 1f - t;
                        Vector2 p = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
                        float r;
                        if (t < .12f) r = Mathf.Lerp(.045f, .17f, t / .12f);
                        else if (t < .5f) r = Mathf.Lerp(.17f, .19f, (t - .12f) / .38f);
                        else if (t < .82f) r = Mathf.Lerp(.19f, .085f, Mathf.SmoothStep(0f, 1f, (t - .5f) / .32f));
                        else r = .08f;
                        Material m = t > .9f ? neck : (t > .78f ? blend : skin);
                        Part(body, PrimitiveType.Sphere, "Banana", new Vector3(p.x, p.y, 0f), new Vector3(2f * r, 2f * r, 1.8f * r), Vector3.zero, m);
                    }
                    Part(body, PrimitiveType.Sphere, "Tip", new Vector3(.69f, .435f, 0f), Vector3.one * .1f, Vector3.zero, tip);
                    Part(body, PrimitiveType.Cylinder, "Stem", new Vector3(-.655f, .8f, 0f), new Vector3(.14f, .06f, .12f), new Vector3(0f, 0f, 3f), cut);
                    Part(body, PrimitiveType.Cylinder, "Stem top", new Vector3(-.66f, .865f, 0f), new Vector3(.12f, .012f, .1f), new Vector3(0f, 0f, 3f), tip);
                    Part(cracks, PrimitiveType.Sphere, "Flesh", new Vector3(-.12f, .23f, -.15f), new Vector3(.5f, .14f, .07f), new Vector3(0f, 0f, -10f), flesh);
                    MakeCrack(cracks, new Vector3(-.32f, .34f, -.2f), new Vector3(-.22f, .15f, -.2f), 3, .03f, .028f, crackDark);
                    MakeCrack(cracks, new Vector3(-.02f, .34f, -.2f), new Vector3(.08f, .15f, -.2f), 3, .03f, .028f, crackDark);
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- cans
        private void BuildCan(Transform root, Transform body, int variant)
        {
            Transform dents = MakeCrackRoot(body); // dent marks live inside the body so they deform with it
            Material alu = Mat(new Color(.8f, .82f, .85f), Color.black, .9f, .9f);
            if (variant == 0) // soda can
            {
                Material paint = Mat(new Color(.12f, .38f, .86f), Color.black, .75f, .5f);
                Material white = Mat(new Color(.95f, .97f, 1f), Color.black, .6f, .2f);
                Material red = Mat(new Color(.9f, .15f, .15f), Color.black, .6f, .2f);
                Material shade = Mat(new Color(.04f, .1f, .3f), Color.black, .4f, .3f);
                Part(body, PrimitiveType.Cylinder, "Can", new Vector3(0f, .46f, 0f), new Vector3(.62f, .4f, .62f), Vector3.zero, paint);
                Part(body, PrimitiveType.Cylinder, "Wave", new Vector3(0f, .46f, 0f), new Vector3(.635f, .09f, .635f), Vector3.zero, white);
                Part(body, PrimitiveType.Cylinder, "Stripe", new Vector3(0f, .34f, 0f), new Vector3(.635f, .018f, .635f), Vector3.zero, red);
                Part(body, PrimitiveType.Cylinder, "Neck", new Vector3(0f, .88f, 0f), new Vector3(.5f, .05f, .5f), Vector3.zero, alu);
                Part(body, PrimitiveType.Cylinder, "Lid", new Vector3(0f, .935f, 0f), new Vector3(.46f, .015f, .46f), Vector3.zero, alu);
                Part(body, PrimitiveType.Cube, "Tab", new Vector3(.04f, .955f, 0f), new Vector3(.17f, .015f, .1f), Vector3.zero, alu);
                Part(body, PrimitiveType.Cylinder, "Bottom", new Vector3(0f, .02f, 0f), new Vector3(.56f, .02f, .56f), Vector3.zero, alu);
                Part(dents, PrimitiveType.Sphere, "Dent", new Vector3(.1f, .62f, -.29f), new Vector3(.24f, .3f, .07f), new Vector3(0f, 0f, 20f), shade);
                Part(dents, PrimitiveType.Sphere, "Dent", new Vector3(-.12f, .3f, -.28f), new Vector3(.2f, .18f, .06f), new Vector3(0f, 0f, -15f), shade);
            }
            else // food can
            {
                Material label = Mat(new Color(.85f, .22f, .12f), Color.black, .5f, .2f);
                Material cream = Mat(new Color(.97f, .92f, .75f), Color.black, .5f, 0f);
                Material rib = Mat(new Color(.55f, .57f, .6f), Color.black, .7f, .8f);
                Material shade = Mat(new Color(.25f, .26f, .28f), Color.black, .4f, .5f);
                Part(body, PrimitiveType.Cylinder, "Can", new Vector3(0f, .31f, 0f), new Vector3(.8f, .28f, .8f), Vector3.zero, alu);
                Part(body, PrimitiveType.Cylinder, "Label", new Vector3(0f, .31f, 0f), new Vector3(.815f, .17f, .815f), Vector3.zero, label);
                Part(body, PrimitiveType.Sphere, "Emblem", new Vector3(0f, .31f, -.405f), new Vector3(.3f, .2f, .03f), Vector3.zero, cream);
                Part(body, PrimitiveType.Cylinder, "Rim top", new Vector3(0f, .6f, 0f), new Vector3(.86f, .02f, .86f), Vector3.zero, alu);
                Part(body, PrimitiveType.Cylinder, "Rim bottom", new Vector3(0f, .03f, 0f), new Vector3(.86f, .02f, .86f), Vector3.zero, alu);
                Part(body, PrimitiveType.Cylinder, "Rib top", new Vector3(0f, .5f, 0f), new Vector3(.83f, .008f, .83f), Vector3.zero, rib);
                Part(body, PrimitiveType.Cylinder, "Rib bottom", new Vector3(0f, .12f, 0f), new Vector3(.83f, .008f, .83f), Vector3.zero, rib);
                Part(body, PrimitiveType.Cube, "Pull ring", new Vector3(.1f, .615f, 0f), new Vector3(.2f, .012f, .12f), Vector3.zero, rib);
                Part(dents, PrimitiveType.Sphere, "Dent", new Vector3(.18f, .4f, -.38f), new Vector3(.26f, .22f, .07f), new Vector3(0f, 0f, 25f), shade);
                Part(dents, PrimitiveType.Sphere, "Dent", new Vector3(-.2f, .2f, -.37f), new Vector3(.22f, .16f, .06f), new Vector3(0f, 0f, -10f), shade);
            }
        }

        // ---------------------------------------------------------------- gems
        private static readonly Mesh[] gemMeshes = new Mesh[3];
        private static Mesh shardMesh;

        private static Mesh BuildGemMesh(int sides, float radius, float tableFrac, float crownH, float girdleH, float pavH, float stretchX, float rot)
        {
            List<Vector3> verts = new List<Vector3>();
            List<int>[] subs = { new List<int>(), new List<int>(), new List<int>() };
            float top = girdleH * .5f, bot = -girdleH * .5f;

            Vector3 Ring(float r, float y, int i)
            {
                float a = rot + i / (float)sides * Mathf.PI * 2f;
                return new Vector3(Mathf.Cos(a) * r * stretchX, y, Mathf.Sin(a) * r);
            }

            void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                Vector3 mid = (a + b + c) / 3f;
                if (Vector3.Dot(n, mid) < 0f) { Vector3 t = b; b = c; c = t; } // the gem is convex: faces must look away from its centre
                int s = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                subs[sub].Add(s); subs[sub].Add(s + 1); subs[sub].Add(s + 2);
            }

            Vector3 culet = new Vector3(0f, bot - pavH, 0f);
            Vector3 tableCentre = new Vector3(0f, top + crownH, 0f);
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                Vector3 t0 = Ring(radius * tableFrac, top + crownH, i), t1 = Ring(radius * tableFrac, top + crownH, j);
                Vector3 g0 = Ring(radius, top, i), g1 = Ring(radius, top, j);
                Vector3 b0 = Ring(radius, bot, i), b1 = Ring(radius, bot, j);
                int crownSub = i % 2 == 0 ? 0 : 1;
                Tri(2, tableCentre, t0, t1);
                Tri(crownSub, t0, g0, g1);
                Tri(crownSub, t0, g1, t1);
                Tri(2, g0, b0, b1);
                Tri(2, g0, b1, g1);
                Tri(i % 2 == 0 ? 1 : 0, b0, culet, b1);
            }
            Mesh m = new Mesh();
            m.name = "Gem";
            m.SetVertices(verts);
            m.subMeshCount = 3;
            for (int s = 0; s < 3; s++) m.SetTriangles(subs[s], s);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh GetGemMesh(int index, int sides, float radius, float tableFrac, float crownH, float girdleH, float pavH, float stretchX, float rot)
        {
            if (gemMeshes[index] == null) gemMeshes[index] = BuildGemMesh(sides, radius, tableFrac, crownH, girdleH, pavH, stretchX, rot);
            return gemMeshes[index];
        }

        private Material[] GemMaterials(int variant)
        {
            Color c = GemColor[variant];
            Color pale = Color.Lerp(c, Color.white, .38f);
            return new[]
            {
                Mat(Tint(c, .82f), Tint(c, .42f), .95f, .25f),
                Mat(Tint(c, 1.15f), Tint(c, .95f), .95f, .25f),
                Mat(pale, Tint(pale, 1.05f), 1f, .1f)
            };
        }

        private void BuildGem(Transform root, Transform body, int variant)
        {
            float R;
            Mesh mesh;
            float crownH, girdleH;
            switch (variant)
            {
                case 0: R = .38f; crownH = .17f; girdleH = .03f; mesh = GetGemMesh(0, 8, R, .62f, crownH, girdleH, .30f, 1.3f, Mathf.PI / 8f); break;   // ruby: oval
                case 1: R = .44f; crownH = .2f; girdleH = .03f; mesh = GetGemMesh(1, 12, R, .56f, crownH, girdleH, .36f, 1f, 0f); break;               // diamond: round brilliant
                default: R = .4f; crownH = .12f; girdleH = .05f; mesh = GetGemMesh(2, 8, R, .74f, crownH, girdleH, .22f, 1.35f, Mathf.PI / 8f); break; // emerald: step cut
            }
            GameObject gem = new GameObject("Gem");
            gem.transform.SetParent(body, false);
            gem.transform.localPosition = new Vector3(0f, R * 1.02f, 0f);
            gem.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // table towards the camera, the gem stands on its edge
            gem.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = gem.AddComponent<MeshRenderer>();
            mr.sharedMaterials = GemMaterials(variant);

            // crack lines, drawn in front of the table, shown when the hit was too weak
            Transform cracks = MakeCrackRoot(root);
            Material line = Mat(new Color(1f, 1f, .9f), new Color(2.2f, 2.2f, 2f), .3f, 0f);
            float z = -(girdleH * .5f + crownH) - .02f;
            float cy = R * 1.02f;
            Vector3 O = new Vector3(0f, cy, z);
            MakeCrack(cracks, O + new Vector3(-.5f * R, .72f * R, 0f), O + new Vector3(.35f * R, -.78f * R, 0f), 5, .09f * R, .03f, line);
            MakeCrack(cracks, O + new Vector3(-.04f * R, .06f * R, 0f), O + new Vector3(.62f * R * 1.1f, .4f * R, 0f), 3, .06f * R, .026f, line);
            MakeCrack(cracks, O + new Vector3(-.1f * R, -.22f * R, 0f), O + new Vector3(-.62f * R * 1.1f, -.46f * R, 0f), 3, .06f * R, .026f, line);
        }

        // ================================================================ weak hit: crack / dent
        private void Crack(MovingItem item)
        {
            if (item.cracked || item.visual == null) return;
            item.cracked = true;
            Transform t = item.visual.transform;
            bool category = !item.sched.isFrenzyBonus && (int)item.spec.type <= 2;
            if (!category)
            {
                // golden battery, ice capacitor, bomb: just get darker
                foreach (Renderer renderer in item.visual.GetComponentsInChildren<Renderer>())
                    if (renderer.material.HasProperty("_BaseColor"))
                        renderer.material.color *= .7f;
                return;
            }
            Transform cracks = t.Find("Crack Lines");
            Transform body = t.Find("Body");
            if (cracks == null && body != null) cracks = body.Find("Crack Lines");
            if (cracks != null) cracks.gameObject.SetActive(true);
            if (item.spec.type == ArcadeObjectType.Medium && body != null)
            {
                // dented: squeezed, wider and leaning over
                body.localScale = new Vector3(1.14f, .82f, 1.06f);
                body.localRotation = Quaternion.Euler(0f, 0f, item.variant == 0 ? 9f : -7f);
            }
            if (juice != null)
            {
                Vector3 p = t.position + Vector3.up * .45f;
                if (item.spec.type == ArcadeObjectType.Soft) juice.Splash(p, FruitJuice[item.variant], 8, .55f, .8f);
                else if (item.spec.type == ArcadeObjectType.Medium) juice.Splash(p, new Color(.85f, .88f, .95f), 8, .6f, .7f);
                else juice.Splash(p, Color.Lerp(GemColor[item.variant], Color.white, .5f), 9, .65f, .7f);
            }
        }

        // ================================================================ successful hit
        private void Smash(MovingItem item)
        {
            item.resolved = true;
            if (item.visual == null) return;
            bool special = item.sched.isFrenzyBonus || (int)item.spec.type > 2;
            if (special) { SmashGeneric(item); return; }
            Vector3 pos = item.visual.transform.position;
            switch (item.spec.type)
            {
                case ArcadeObjectType.Soft: SmashFruit(item, pos); break;
                case ArcadeObjectType.Medium: SmashCan(item, pos); break;
                default: SmashGem(item, pos); break;
            }
            if (item.tag != null) item.tag.gameObject.SetActive(false);
        }

        // golden battery, ice capacitor, bomb
        private void SmashGeneric(MovingItem item)
        {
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

        private void SpawnChunk(Vector3 pos, Color color, PrimitiveType shape, float size, Vector3 force, float life, bool glow)
        {
            GameObject chunk = GameObject.CreatePrimitive(shape);
            chunk.name = "Smash fragment";
            Collider col = chunk.GetComponent<Collider>();
            if (col != null) Destroy(col);
            chunk.transform.position = pos + Random.insideUnitSphere * .12f;
            chunk.transform.localScale = new Vector3(size * Random.Range(.7f, 1.3f), size * Random.Range(.7f, 1.3f), size * Random.Range(.7f, 1.3f));
            chunk.transform.rotation = Random.rotation;
            chunk.GetComponent<Renderer>().sharedMaterial = Mat(color, glow ? Tint(color, .9f) : Color.black, glow ? .95f : .45f, glow ? .2f : 0f);
            Rigidbody rb = chunk.AddComponent<Rigidbody>();
            rb.AddForce(force, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 3f, ForceMode.Impulse);
            Destroy(chunk, life);
        }

        private void SmashFruit(MovingItem item, Vector3 pos)
        {
            int v = item.variant;
            Color juiceColor = FruitJuice[v];
            Vector3 c = pos + new Vector3(0f, .45f, 0f);
            for (int i = 0; i < 10; i++)
            {
                bool inside = i % 3 == 0;
                Color col = inside ? FruitFlesh[v] : FruitPeel[v];
                SpawnChunk(c, col, i % 2 == 0 ? PrimitiveType.Cube : PrimitiveType.Sphere, Random.Range(.1f, .2f),
                    new Vector3(Random.Range(-2.4f, 2.4f), Random.Range(2f, 5f), Random.Range(-1.6f, .2f)), .9f, false);
            }
            if (juice != null)
            {
                juice.Splash(c, juiceColor, 30, 1.15f, 1f);
                juice.Splash(c, Color.Lerp(juiceColor, Color.white, .45f), 10, .7f, .7f);
            }
            StainHammer(juiceColor);
            if (splat != null) splat.Spawn(juiceColor, 2);
            Destroy(item.visual);
            item.visual = null;
        }

        private void SmashCan(MovingItem item, Vector3 pos)
        {
            Transform t = item.visual.transform;
            Transform body = t.Find("Body");
            if (body != null)
            {
                body.localScale = new Vector3(1.75f, .14f, 1.6f); // crushed flat
                body.localRotation = Quaternion.identity;
                Transform dents = body.Find("Crack Lines");
                if (dents != null) dents.gameObject.SetActive(false);
            }
            Vector3 c = pos + new Vector3(0f, .35f, 0f);
            for (int i = 0; i < 7; i++)
                SpawnChunk(c, Color.Lerp(CanMetal[item.variant], new Color(.7f, .72f, .75f), Random.value), PrimitiveType.Cube, Random.Range(.07f, .14f),
                    new Vector3(Random.Range(-2.6f, 2.6f), Random.Range(1.5f, 4f), Random.Range(-1.5f, .2f)), .7f, false);
            if (juice != null)
            {
                juice.Splash(c, new Color(.92f, .94f, 1f), 24, 1.2f, .8f);
                juice.Ring(c, new Color(.85f, .9f, 1f, .9f), 2.4f);
            }
            GameObject corpse = item.visual;
            item.visual = null;
            StartCoroutine(CorpseRoutine(corpse));
        }

        // the flattened can keeps riding the belt for a moment, then pops away
        private IEnumerator CorpseRoutine(GameObject corpse)
        {
            float age = 0f;
            Vector3 baseScale = corpse != null ? corpse.transform.localScale : Vector3.one;
            while (corpse != null && age < .5f)
            {
                float dt = Time.deltaTime;
                age += dt;
                float speed = UnitsPerBeat * BeltScale / (float)Crotchet;
                Vector3 p = corpse.transform.position;
                p.x -= speed * dt;
                corpse.transform.position = p;
                if (age > .36f) corpse.transform.localScale = baseScale * Mathf.Clamp01(1f - (age - .36f) / .14f);
                yield return null;
            }
            if (corpse != null) Destroy(corpse);
        }

        private void SmashGem(MovingItem item, Vector3 pos)
        {
            int v = item.variant;
            Color c0 = GemColor[v];
            Vector3 c = pos + new Vector3(0f, .42f, -.1f);
            if (shardMesh == null) shardMesh = BuildGemMesh(5, .5f, .5f, .35f, .1f, .5f, 1f, 0f);
            Material[] mats = GemMaterials(v);
            for (int i = 0; i < 12; i++)
            {
                GameObject shard = new GameObject("Gem shard");
                shard.transform.position = c + Random.insideUnitSphere * .12f;
                shard.transform.rotation = Random.rotation;
                shard.transform.localScale = Vector3.one * Random.Range(.18f, .38f);
                shard.AddComponent<MeshFilter>().sharedMesh = shardMesh;
                shard.AddComponent<MeshRenderer>().sharedMaterials = mats;
                Rigidbody rb = shard.AddComponent<Rigidbody>();
                rb.AddForce(new Vector3(Random.Range(-3.4f, 3.4f), Random.Range(2.5f, 6f), Random.Range(-2f, .3f)), ForceMode.Impulse);
                rb.AddTorque(Random.insideUnitSphere * 4f, ForceMode.Impulse);
                Destroy(shard, 1f);
            }
            if (juice != null)
            {
                juice.Splash(c, Color.Lerp(c0, Color.white, .35f), 30, 1.25f, .9f);
                juice.Splash(c, Color.white, 12, 1f, .6f);
                juice.Ring(c, new Color(Mathf.Lerp(c0.r, 1f, .5f), Mathf.Lerp(c0.g, 1f, .5f), Mathf.Lerp(c0.b, 1f, .5f), .95f), 3.2f);
            }
            Destroy(item.visual);
            item.visual = null;
        }

        // ================================================================ hammer juice stain
        private Renderer[] stainRenderers;
        private Color[] stainBase;
        private Color stainColor;
        private double stainStart = -100.0;
        private bool stainInit;

        private void InitStain()
        {
            if (stainInit || hammerPivot == null) return;
            stainInit = true;
            List<Renderer> list = new List<Renderer>();
            foreach (Renderer r in hammerPivot.GetComponentsInChildren<Renderer>())
                if (r.name == "Hammer head" || r.name == "Hammer red face" || r.name == "Hammer top enamel") list.Add(r);
            stainRenderers = list.ToArray();
            stainBase = new Color[stainRenderers.Length];
            for (int i = 0; i < stainRenderers.Length; i++)
            {
                Material m = stainRenderers[i].material; // own instance, so the shared hammer materials stay clean
                stainBase[i] = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            }
        }

        private void StainHammer(Color color)
        {
            InitStain();
            stainColor = color;
            stainStart = Now;
        }

        // full colour for a moment, then it fades away over ~2.5 seconds
        private void UpdateHammerStain(double now)
        {
            if (stainRenderers == null) return;
            float t = (float)(now - stainStart);
            float s = (t < 0f || t > 2.6f) ? 0f : Mathf.Clamp01(1f - Mathf.Max(0f, t - .35f) / 2.2f);
            s = s * s * (3f - 2f * s);
            for (int i = 0; i < stainRenderers.Length; i++)
            {
                Color c = Color.Lerp(stainBase[i], stainColor, .85f * s);
                Material m = stainRenderers[i].material;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c;
            }
        }

        // ================================================================ trash bin at the end of the belt
        // After the hammer the item slides towards the camera (the pedestal and the motor are in the way at z = 0), leaves the
        // front edge of the belt and drops into an open-backed bin standing on the workbench next to the belt.
        private const float SlideFromX = -3.3f, SlideToX = -4.05f, BeltEndX = -4.05f;
        private const float SlideZ = -.75f;
        private const float BinX = -4.3f, BinZ = -1.22f, BinFloorY = -.8f, FallGravity = 16f;
        private Transform binRoot;
        private ArcadeSplat splat;

        private void InitItems()
        {
            ArcadeSplat old = GetComponent<ArcadeSplat>();
            if (old != null) Destroy(old);
            splat = gameObject.AddComponent<ArcadeSplat>();
            splat.Init(hudCanvas);
            InitScreenFx();
            BuildTrashBin();
        }

        // ---------------------------------------------------------------- trash-can icon, drawn into a texture
        private static Texture2D trashIconTex;
        private static Material trashIconMat;

        private static float RRect(float px, float py, float cx, float cy, float hw, float hh, float r)
        {
            float dx = Mathf.Abs(px - cx) - (hw - r), dy = Mathf.Abs(py - cy) - (hh - r);
            float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - r;
        }

        private static float VCapsule(float px, float py, float cx, float y0, float y1, float r)
        {
            float dx = px - cx, dy = py - Mathf.Clamp(py, y0, y1);
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        // x, y in a 600 x 600 picture, y pointing down
        private static bool TrashInk(float x, float y)
        {
            bool ink = RRect(x, y, 306f, 139f, 178f, 24f, 24f) < 0f; // lid
            if (!ink && RRect(x, y, 308f, 91f, 96f, 29f, 24f) < 0f && RRect(x, y, 308f, 103f, 70f, 15f, 12f) >= 0f) ink = true; // handle
            if (!ink && y > 186f && y < 537f) // tapered body
            {
                float k = (y - 186f) / 351f;
                if (x > Mathf.Lerp(147f, 168f, k) && x < Mathf.Lerp(465f, 444f, k) && RRect(x, y, 306f, 361.5f, 165f, 175.5f, 28f) < 0f) ink = true;
            }
            if (!ink) return false;
            if (y > 222f && y < 487f &&
                (VCapsule(x, y, 224f, 234.5f, 474.5f, 12.5f) < 0f || VCapsule(x, y, 300f, 234.5f, 474.5f, 12.5f) < 0f || VCapsule(x, y, 380f, 234.5f, 474.5f, 12.5f) < 0f))
                return false; // the three slots
            return true;
        }

        private static Material TrashIconMaterial()
        {
            if (trashIconMat != null && trashIconTex != null) return trashIconMat;
            const int N = 256;
            Texture2D tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            Color ink = new Color(.03f, .03f, .04f), paper = new Color(.95f, .97f, .95f);
            Color[] px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float cov = 0f;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                            if (TrashInk((x + (sx + .5f) * .5f) * 600f / N, (N - (y + (sy + .5f) * .5f)) * 600f / N)) cov += .25f;
                    px[y * N + x] = Color.Lerp(paper, ink, cov);
                }
            tex.SetPixels(px);
            tex.Apply(true);
            trashIconTex = tex;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            trashIconMat = new Material(sh);
            if (trashIconMat.HasProperty("_BaseMap")) trashIconMat.SetTexture("_BaseMap", tex);
            if (trashIconMat.HasProperty("_MainTex")) trashIconMat.SetTexture("_MainTex", tex);
            if (trashIconMat.HasProperty("_BaseColor")) trashIconMat.SetColor("_BaseColor", Color.white);
            return trashIconMat;
        }

private void BuildTrashBin()
        {
            GameObject old = GameObject.Find("Trash Bin");
            if (old != null) Destroy(old);
            GameObject root = new GameObject("Trash Bin");
            binRoot = root.transform;
            const float width = 1.5f, front = -1.62f, backEdge = -.95f, height = .56f, th = .05f;
            float depth = backEdge - front;
            float cz = (front + backEdge) * .5f;
            binRoot.position = new Vector3(BinX, TableTop, cz);
            Material metal = Mat(new Color(.17f, .24f, .21f), Color.black, .55f, .6f);
            Material rim = Mat(new Color(.42f, .48f, .45f), Color.black, .7f, .8f);
            Material inner = Mat(new Color(.03f, .04f, .04f), Color.black, .2f, 0f);
            Part(binRoot, PrimitiveType.Cube, "Floor", new Vector3(0f, .03f, 0f), new Vector3(width, .06f, depth), Vector3.zero, inner);
            Part(binRoot, PrimitiveType.Cube, "Wall front", new Vector3(0f, height * .5f, -depth * .5f), new Vector3(width, height, th), Vector3.zero, metal);
            Part(binRoot, PrimitiveType.Cube, "Wall left", new Vector3(-width * .5f, height * .5f, 0f), new Vector3(th, height, depth), Vector3.zero, metal);
            Part(binRoot, PrimitiveType.Cube, "Wall right", new Vector3(width * .5f, height * .5f, 0f), new Vector3(th, height, depth), Vector3.zero, metal);
            Part(binRoot, PrimitiveType.Cube, "Rim front", new Vector3(0f, height, -depth * .5f), new Vector3(width + .1f, .06f, th + .07f), Vector3.zero, rim);
            Part(binRoot, PrimitiveType.Cube, "Rim left", new Vector3(-width * .5f, height, 0f), new Vector3(th + .07f, .06f, depth + .02f), Vector3.zero, rim);
            Part(binRoot, PrimitiveType.Cube, "Rim right", new Vector3(width * .5f, height, 0f), new Vector3(th + .07f, .06f, depth + .02f), Vector3.zero, rim);
            // trash-can icon (black on a light plate) in place of the old text label
            Material frameMat = Mat(new Color(.12f, .16f, .14f), Color.black, .4f, .3f);
            Part(binRoot, PrimitiveType.Cube, "Icon frame", new Vector3(0f, height * .5f, -depth * .5f - .031f), new Vector3(.46f, .46f, .012f), Vector3.zero, frameMat);
            Part(binRoot, PrimitiveType.Quad, "Trash icon", new Vector3(0f, height * .5f, -depth * .5f - .039f), new Vector3(.42f, .42f, 1f), Vector3.zero, TrashIconMaterial());
        }

        private void StartFall(MovingItem item)
        {
            item.falling = true;
            Vector3 p = item.visual.transform.position;
            const float vy0 = .9f;
            float drop = Mathf.Max(.05f, p.y - BinFloorY);
            float tFall = (vy0 + Mathf.Sqrt(vy0 * vy0 + 2f * FallGravity * drop)) / FallGravity;
            item.fallVel = new Vector3((BinX - p.x) / tFall, vy0, (BinZ - p.z) / tFall); // lands in the middle of the bin
            item.fallSpin = new Vector3(Random.Range(-90f, 90f), Random.Range(-120f, 120f), Random.Range(-260f, 260f));
        }

        private void UpdateFalling(MovingItem item)
        {
            if (item.visual == null) return;
            float dt = Time.deltaTime;
            Transform t = item.visual.transform;
            item.fallVel.y -= FallGravity * dt;
            t.position += item.fallVel * dt;
            t.Rotate(item.fallSpin * dt, Space.World);
            if (item.fallVel.y < 0f && t.position.y <= BinFloorY)
            {
                Vector3 p = t.position;
                p.y = BinFloorY;
                t.position = p;
                item.binned = true;
                PlaySfx(ArcadeAudio.Id.Trash, .75f);
                if (juice != null) juice.Dust(p + Vector3.up * .3f, new Color(.7f, .72f, .68f, .6f));
                GameObject dead = item.visual;
                item.visual = null;
                StartCoroutine(BinShrink(dead));
            }
        }

        private IEnumerator BinShrink(GameObject go)
        {
            if (go == null) yield break;
            Vector3 start = go.transform.localScale;
            float age = 0f;
            while (go != null && age < .16f)
            {
                age += Time.deltaTime;
                go.transform.localScale = start * Mathf.Clamp01(1f - age / .16f);
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        // ================================================================ items on the belt
        private void SpawnItem(ArcadeScheduled s)
        {
            ArcadeObjectSpec spec = ArcadeSpecs.Get(s.type);
            int variant = s.isFrenzyBonus ? 0 : PickVariant(s.type);
            GameObject go = BuildItemVisual(s.type, s.isFrenzyBonus, variant);
            go.transform.SetParent(spawnedItemsRoot, false);
            go.transform.position = new Vector3(SpawnX, ObjectY, 0);
            go.name = $"{(s.isFrenzyBonus ? "Fever gold" : "Item")} {s.id} - {spec.type}";

            MovingItem item = new MovingItem { sched = s, spec = spec, visual = go, variant = variant };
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

        private void UpdateItems(double now)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                MovingItem item = items[i];
                float x = ItemX(item);
                if (item.visual != null)
                {
                    CheckKnock(item, x, now);
                    if (item.falling) UpdateFalling(item);
                    else if (item.knocked) UpdateKnock(item);
                    else
                    {
                        // after the hammer the item slides towards the camera so it clears the pedestal, then falls off the front of the belt
                        float slide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SlideFromX, SlideToX, x));
                        float z = SlideZ * slide;
                        item.visual.transform.position = new Vector3(x, ObjectY, z);
                        // pop-in when it appears on the belt, and a small swell while it sits in the strike zone
                        float pop = EaseOutBack(Mathf.Clamp01((float)((now - item.born) / .35)));
                        bool inZone = !item.passed && !item.resolved && Mathf.Abs(x - HammerX) <= strikeHalfWidth;
                        item.zoom = Mathf.MoveTowards(item.zoom, inZone ? 1.07f : 1f, Time.deltaTime * 1.2f);
                        float k = pop * item.zoom;
                        if (item.spec.isHazard)
                        {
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
                }

                if (!item.resolved && !item.passed && x < HammerX - strikeHalfWidth)
                {
                    item.passed = true;
                    OnPassedHammer(item);
                }

                if (!item.falling && !item.knocked && !item.resolved && item.visual != null && x < BeltEndX) StartFall(item);

                if (item.resolved || item.binned || (item.visual == null && x < BeltEndX - 3f))
                {
                    item.sched.resolved = true;
                    DestroyItem(item);
                    items.RemoveAt(i);
                }
            }
        }

        // ================================================================ round reset
        private void ResetItemFx()
        {
            stainStart = -100.0;
            UpdateHammerStain(Now);
            if (splat != null) splat.Clear();
            if (screenFx != null) screenFx.Clear();
        }

        // ================================================================ sounds for the objects
        private void PlayFailSfx(ArcadeObjectType type)
        {
            if (!feedbackSounds || audio == null) return;
            switch (type)
            {
                case ArcadeObjectType.Soft: audio.PlayItem(0, false, 1f); break;
                case ArcadeObjectType.Medium: audio.PlayItem(1, false, 1f); break;
                case ArcadeObjectType.Hard: audio.PlayItem(2, false, 1f); break;
                default: PlaySfx(ArcadeAudio.Id.Weak); break;
            }
        }

        // successful hit: the sound of the object itself + the combo "kill" sound on top (1 -> 5, then it stays at 5)
        private void PlayHitSfx(ArcadeObjectType type)
        {
            if (!feedbackSounds || audio == null) return;
            switch (type)
            {
                case ArcadeObjectType.Soft: audio.PlayItem(0, true, 1f); break;
                case ArcadeObjectType.Medium: audio.PlayItem(1, true, 1f); break;
                case ArcadeObjectType.Hard: audio.PlayItem(2, true, 1f); break;
                case ArcadeObjectType.Frenzy: audio.PlayHit(3, 0, .6f); break;
                case ArcadeObjectType.Freeze: audio.PlayHit(4, 0, .6f); break;
                default: audio.PlayItem(2, true, .8f); break;
            }
            audio.PlayCombo(Mathf.Clamp(combo, 1, 5) - 1);
        }

        // golden hits during fever
        private void FeverZapSfx(int hits)
        {
            if (!feedbackSounds || audio == null) return;
            audio.PlayHit(3, 0, .55f);
            audio.PlayCombo(Mathf.Clamp(combo, 1, 5) - 1);
        }

        // the old "combo milestone" arpeggio is gone: it was covering the combo ladder
        private void MilestoneSfx(int comboValue) { }
    }
}
