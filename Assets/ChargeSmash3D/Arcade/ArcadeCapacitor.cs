using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ArcadeGame (partial)  -  the BIG CAPACITOR on the workbench. It replaces the battery HUD: the player reads the
    //  charge from the glass window (a glowing column that changes colour), from the 30 / 50 / 70 % marks on its body and
    //  from the electric arcs, which get busier as the charge rises. Built from primitives at runtime.
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        private const float TableTop = -0.88f;               // top of the workbench
        private const float CapX = -6.95f, CapZ = -0.3f, CapRadius = .95f;
        private const float WinBottom = .42f, WinHeight = 1.8f; // glass window, local to the capacitor root (y from the table)

        private Transform capRoot, capFillRoot, capSparkAnchor, capReadoutT;
        private Material capFillMat;
        private Light capLight;
        private TextMesh capReadout;
        private Vector3 capBasePos;
        private readonly List<Renderer> capMarkRenderers = new List<Renderer>();
        private readonly List<Material> capMarkMats = new List<Material>();
        private readonly List<TextMesh> capLabels = new List<TextMesh>();
        private readonly List<List<GameObject>> capMarkGroups = new List<List<GameObject>>();
        private bool[] capMarkVisible = { true, true, true };
        private float[] capMarkPulse = { 0f, 0f, 0f };

        /// <summary>Which of the 30 / 50 / 70 % marks are drawn on the capacitor (levels show only the ones they teach).</summary>
        public void SetCapacitorMarks(bool m30, bool m50, bool m70)
        {
            capMarkVisible = new[] { m30, m50, m70 };
            for (int i = 0; i < capMarkGroups.Count; i++)
                foreach (GameObject g in capMarkGroups[i]) if (g != null) g.SetActive(capMarkVisible[i]);
        }

        /// <summary>Makes a mark blink (tutorial highlight).</summary>
        public void PulseCapacitorMark(int index, float seconds) { if (index >= 0 && index < 3) capMarkPulse[index] = seconds; }

        public Vector3 CapacitorMarkWorld(int index)
        {
            if (capRoot == null) return Vector3.zero;
            return capRoot.TransformPoint(new Vector3(0f, WinBottom + WinHeight * Thresholds[Mathf.Clamp(index, 0, 2)], -CapRadius - .1f));
        }

        public Vector3 CapacitorWorld => capRoot != null ? capRoot.position + Vector3.up * 1.4f : new Vector3(CapX, 0f, CapZ);
        private LineRenderer[] capArcs;
        private float capArcTimer;

        private static readonly Color CapGold = new Color(1f, .8f, .2f);

        private const float BatteryX = -8.55f, BatteryZ = -.3f, BatteryScale = .58f;

        // the old battery model is kept, smaller, as a supply standing beside the big capacitor
        private void PlaceSideBattery(List<Transform> parts)
        {
            if (parts.Count == 0) return;
            GameObject g = new GameObject("Battery (beside capacitor)");
            g.transform.position = new Vector3(-8.1f, TableTop, -.18f); // the old battery's own spot, so its parts keep their layout
            foreach (Transform p in parts)
            {
                p.gameObject.SetActive(true);
                p.SetParent(g.transform, true);
            }
            g.transform.position = new Vector3(BatteryX, TableTop, BatteryZ);
            g.transform.localScale = Vector3.one * BatteryScale;
        }

        private void InitCapacitor()
        {
            // the old 3D battery, the small capacitor and their cables make room for the big one
            GameObject machine = GameObject.Find("Machine_Assembly");
            List<Transform> sideBattery = new List<Transform>();
            if (machine != null)
                foreach (Transform child in machine.transform)
                {
                    string n = child.name;
                    if (n == "Battery shell" || n == "Battery base" || n == "Battery charge window" || n == "Positive terminal" || n == "Negative terminal")
                        sideBattery.Add(child); // the battery stays, as a small supply standing beside the capacitor
                    else if (n.StartsWith("Battery") || n.EndsWith("terminal") || n == "Capacitor" || n == "Capacitor motor cable")
                        child.gameObject.SetActive(false);
                }
            PlaceSideBattery(sideBattery);
            GameObject old = GameObject.Find("Big Capacitor");
            if (old != null) Destroy(old);

            GameObject rootGo = new GameObject("Big Capacitor");
            capRoot = rootGo.transform;
            capBasePos = new Vector3(CapX, TableTop, CapZ);
            capRoot.position = capBasePos;

            Material steel = Mat(new Color(.16f, .3f, .5f), Color.black, .75f, .55f);
            Material darkSteel = Mat(new Color(.09f, .1f, .13f), Color.black, .6f, .7f);
            Material light = Mat(new Color(.82f, .86f, .9f), Color.black, .8f, .8f);
            Material copper = Mat(new Color(.85f, .5f, .25f), Color.black, .8f, .9f);
            Material band = Mat(new Color(.93f, .94f, .96f), Color.black, .5f, .1f);
            Material back = Mat(new Color(.02f, .03f, .04f), Color.black, .9f, .1f);

            // body
            Part(capRoot, PrimitiveType.Cylinder, "Base plate", new Vector3(0f, .05f, .1f), new Vector3(2.2f, .05f, 2.3f), Vector3.zero, darkSteel);
            Part(capRoot, PrimitiveType.Cylinder, "Body", new Vector3(0f, 1.25f, 0f), new Vector3(CapRadius * 2f, 1.15f, CapRadius * 2f), Vector3.zero, steel);
            Part(capRoot, PrimitiveType.Cylinder, "Bottom collar", new Vector3(0f, .14f, 0f), new Vector3(2.08f, .07f, 2.08f), Vector3.zero, light);
            Part(capRoot, PrimitiveType.Cylinder, "Mid ring", new Vector3(0f, 2.05f, 0f), new Vector3(1.97f, .09f, 1.97f), Vector3.zero, band);
            Part(capRoot, PrimitiveType.Cylinder, "Top collar", new Vector3(0f, 2.4f, 0f), new Vector3(2.06f, .06f, 2.06f), Vector3.zero, light);
            Part(capRoot, PrimitiveType.Cylinder, "Top cap", new Vector3(0f, 2.5f, 0f), new Vector3(1.84f, .06f, 1.84f), Vector3.zero, darkSteel);
            for (int s = -1; s <= 1; s += 2)
            {
                Part(capRoot, PrimitiveType.Cylinder, "Terminal post", new Vector3(.46f * s, 2.72f, 0f), new Vector3(.3f, .22f, .3f), Vector3.zero, copper);
                Part(capRoot, PrimitiveType.Cylinder, "Terminal nut", new Vector3(.46f * s, 2.96f, 0f), new Vector3(.42f, .035f, .42f), Vector3.zero, light);
            }

            // glass window: frame, black back plate, fill column (scaled from its bottom edge) and the 30 / 50 / 70 % marks
            float zf = -CapRadius - .06f;
            Part(capRoot, PrimitiveType.Cube, "Window frame", new Vector3(0f, WinBottom + WinHeight * .5f, -.88f), new Vector3(.84f, WinHeight + .16f, .24f), Vector3.zero, light);
            Part(capRoot, PrimitiveType.Cube, "Window back", new Vector3(0f, WinBottom + WinHeight * .5f, zf + .005f), new Vector3(.64f, WinHeight, .02f), Vector3.zero, back);

            GameObject fillRoot = new GameObject("Charge fill");
            capFillRoot = fillRoot.transform;
            capFillRoot.SetParent(capRoot, false);
            capFillRoot.localPosition = new Vector3(0f, WinBottom, zf - .005f);
            capFillMat = new Material(Mat(new Color(.2f, .8f, 1f), new Color(.3f, 1.2f, 1.6f), .9f, 0f));
            GameObject fill = Part(capFillRoot, PrimitiveType.Cube, "Fill", new Vector3(0f, .5f, 0f), new Vector3(.5f, 1f, .03f), Vector3.zero, capFillMat);
            fill.GetComponent<Renderer>().sharedMaterial = capFillMat;

            Font f = hudFont != null ? hudFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            capMarkRenderers.Clear();
            capMarkMats.Clear();
            capLabels.Clear();
            capMarkGroups.Clear();
            for (int i = 0; i < Thresholds.Length; i++)
            {
                float y = WinBottom + WinHeight * Thresholds[i];
                Material markMat = new Material(Mat(Color.white, new Color(.5f, .5f, .5f), .3f, 0f));
                GameObject mark = Part(capRoot, PrimitiveType.Cube, "Mark " + Mathf.RoundToInt(Thresholds[i] * 100f), new Vector3(0f, y, zf - .03f), new Vector3(.8f, .055f, .02f), Vector3.zero, markMat);
                mark.GetComponent<Renderer>().sharedMaterial = markMat;
                capMarkRenderers.Add(mark.GetComponent<Renderer>());
                capMarkMats.Add(markMat);
                // side notches so the mark is easy to line up from a distance
                GameObject notchL = Part(capRoot, PrimitiveType.Cube, "Notch L", new Vector3(-.55f, y, zf - .03f), new Vector3(.22f, .07f, .02f), Vector3.zero, markMat);
                GameObject notchR = Part(capRoot, PrimitiveType.Cube, "Notch R", new Vector3(.55f, y, zf - .03f), new Vector3(.22f, .07f, .02f), Vector3.zero, markMat);
                capMarkGroups.Add(new List<GameObject> { mark, notchL, notchR });

                GameObject label = new GameObject("Mark label " + i);
                label.transform.SetParent(capRoot, false);
                label.transform.localPosition = new Vector3(.74f, y, zf - .04f);
                TextMesh tm = label.AddComponent<TextMesh>();
                tm.font = f;
                tm.text = Mathf.RoundToInt(Thresholds[i] * 100f) + "%";
                tm.fontSize = 48;
                tm.characterSize = .07f;
                tm.anchor = TextAnchor.MiddleLeft;
                tm.color = Color.white;
                label.GetComponent<MeshRenderer>().sharedMaterial = f.material;
                label.SetActive(false);
                capLabels.Add(tm);
            }

            // live readout above the capacitor (only with percentages on / in the tutorial)
            GameObject readout = new GameObject("Charge readout");
            capReadoutT = readout.transform;
            capReadoutT.SetParent(capRoot, false);
            capReadoutT.localPosition = new Vector3(0f, 3.4f, -.2f);
            capReadout = readout.AddComponent<TextMesh>();
            capReadout.font = f;
            capReadout.fontSize = 64;
            capReadout.characterSize = .1f;
            capReadout.anchor = TextAnchor.MiddleCenter;
            capReadout.alignment = TextAlignment.Center;
            capReadout.color = Color.white;
            readout.GetComponent<MeshRenderer>().sharedMaterial = f.material;
            readout.SetActive(false);

            // glow on the workbench / hammer side + the arcs
            GameObject lightGo = new GameObject("Capacitor glow");
            lightGo.transform.SetParent(capRoot, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.4f, -2.2f);
            capLight = lightGo.AddComponent<Light>();
            capLight.type = LightType.Point;
            capLight.range = 6.5f;
            capLight.intensity = 0f;
            capLight.shadows = LightShadows.None;

            Shader sprite = Shader.Find("Sprites/Default");
            Material arcMat = sprite != null ? new Material(sprite) : null;
            capArcs = new LineRenderer[6];
            for (int i = 0; i < capArcs.Length; i++)
            {
                GameObject go = new GameObject("Arc " + i, typeof(LineRenderer));
                go.transform.SetParent(capRoot, false);
                LineRenderer lr = go.GetComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 8;
                lr.numCapVertices = 2;
                lr.alignment = LineAlignment.View;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                if (arcMat != null) lr.sharedMaterial = arcMat;
                lr.sortingOrder = 40;
                lr.enabled = false;
                capArcs[i] = lr;
            }

            // a short copper cable from the capacitor to the motor
            Vector3 a = capRoot.TransformPoint(new Vector3(CapRadius - .02f, .55f, 0f));
            Vector3 b = new Vector3(-5.79f, -0.35f, -0.2f);
            GameObject cable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cable.name = "Capacitor cable";
            Destroy(cable.GetComponent<Collider>());
            cable.transform.SetParent(capRoot, true);
            cable.transform.position = (a + b) * .5f;
            cable.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            cable.transform.localScale = new Vector3(.14f, (b - a).magnitude * .5f, .14f);
            cable.GetComponent<Renderer>().sharedMaterial = copper;

            // a short wire from the little battery to the capacitor
            Vector3 la = new Vector3(BatteryX + .36f, TableTop + .38f, CapZ), lb = capRoot.TransformPoint(new Vector3(-CapRadius + .02f, .38f, 0f));
            GameObject link = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            link.name = "Battery link wire";
            Destroy(link.GetComponent<Collider>());
            link.transform.SetParent(capRoot, true);
            link.transform.position = (la + lb) * .5f;
            link.transform.rotation = Quaternion.FromToRotation(Vector3.up, (lb - la).normalized);
            link.transform.localScale = new Vector3(.08f, (lb - la).magnitude * .5f, .08f);
            link.GetComponent<Renderer>().sharedMaterial = copper;

            // anchor for sparks and the overload explosion (top of the capacitor)
            GameObject anchor = new GameObject("Capacitor spark anchor");
            capSparkAnchor = anchor.transform;
            capSparkAnchor.SetParent(capRoot, false);
            capSparkAnchor.localPosition = new Vector3(0f, 2.9f, 0f);
            capacitorLamp = capSparkAnchor;
            capacitorLeds = null;

            // the lightning that runs to the hammer now starts at the big capacitor
            if (chargeElectricity != null && chargeElectricity.machineRoute != null && chargeElectricity.machineRoute.Length > 16)
            {
                Vector3[] way =
                {
                    new Vector3(CapX + .46f, TableTop + 3.0f, CapZ - .3f), new Vector3(CapX + .9f, TableTop + 3.0f, -1.0f),
                    new Vector3(CapX + 1.35f, TableTop + 2.4f, -1.2f), new Vector3(CapX + 1.4f, TableTop + 1.2f, -1.2f),
                    new Vector3(CapX + 1.35f, TableTop + .2f, -1.15f), new Vector3(-6.0f, -0.47f, -1.0f)
                };
                float[] seg = new float[way.Length];
                for (int i = 1; i < way.Length; i++) seg[i] = seg[i - 1] + Vector3.Distance(way[i - 1], way[i]);
                const int replaced = 15; // points 0..14 of the old route ran through the battery and the old capacitor
                for (int p = 0; p < replaced; p++)
                {
                    float d = seg[way.Length - 1] * p / (replaced - 1f);
                    int s = 1;
                    while (s < way.Length - 1 && d > seg[s]) s++;
                    chargeElectricity.machineRoute[p] = Vector3.Lerp(way[s - 1], way[s], Mathf.InverseLerp(seg[s - 1], seg[s], d));
                }
            }
        }

        // the whole fill column follows the charge, fading smoothly: blue (0 %) -> green (30 %) -> yellow (50 %) -> red (70 %) -> deep red (100 %)
        private static Color CapColor(float e)
        {
            Color[] stops = { new Color(.15f, .6f, 1f), new Color(.3f, .92f, .3f), new Color(1f, .88f, .15f), new Color(1f, .26f, .12f), new Color(.95f, .02f, .02f) };
            float[] at = { 0f, .3f, .5f, .7f, 1f };
            e = Mathf.Clamp01(e);
            for (int i = 1; i < at.Length; i++)
                if (e <= at[i]) return Color.Lerp(stops[i - 1], stops[i], Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(at[i - 1], at[i], e)));
            return stops[stops.Length - 1];
        }

        private void UpdateCapacitor(double now, float shown)
        {
            if (capRoot == null) return;
            float e = Mathf.Clamp01(shown);
            bool fever = FeverActive;
            bool danger = phase == Phase.Charging && (fullTimer > 0f || (LevelInstantOverload && energy >= .86f));
            float dangerK = !danger ? 0f : LevelInstantOverload ? Mathf.InverseLerp(.86f, fullThreshold, energy) : Mathf.Clamp01(fullTimer / thermalSeconds);
            bool blown = phase == Phase.Locked || overFlash > 0f;

            Color c = fever ? CapGold : CapColor(e);
            if (blown) c = Mathf.FloorToInt((float)now * 12f) % 2 == 0 ? new Color(1f, .2f, .17f) : new Color(.45f, .08f, .08f);
            else if (danger) c = Color.Lerp(new Color(.95f, .02f, .02f), new Color(1f, .22f, .12f), .5f + .5f * Mathf.Sin((float)now * Mathf.Lerp(8f, 30f, dangerK)));

            // fill column
            bool hasFill = e > .004f;
            capFillRoot.gameObject.SetActive(hasFill);
            if (hasFill)
            {
                capFillRoot.localScale = new Vector3(1f, WinHeight * e, 1f);
                float glow = .7f + e * .9f; // gentle emission so the hue (blue/green/yellow/red) stays readable instead of washing out to white
                capFillMat.SetColor("_BaseColor", c);
                capFillMat.SetColor("_EmissionColor", c * glow);
            }
            if (capLight != null)
            {
                capLight.color = c;
                capLight.intensity = hasFill ? Mathf.Lerp(.2f, 3.2f, e) * (blown ? 1.6f : 1f) : 0f;
            }

            // marks: white, turning gold once the charge has reached them
            for (int i = 0; i < capMarkMats.Count; i++)
            {
                bool reached = e + .0001f >= Thresholds[i] && e > 0f;
                Color mc = reached ? new Color(1f, .93f, .35f) : Color.white;
                Color em = reached ? new Color(1.6f, 1.3f, .3f) : new Color(.45f, .45f, .45f);
                if (capMarkPulse[i] > 0f)
                {
                    capMarkPulse[i] -= Time.unscaledDeltaTime;
                    float k = .5f + .5f * Mathf.Sin(Time.unscaledTime * 12f);
                    mc = Color.Lerp(mc, new Color(1f, .8f, .2f), k);
                    em = Color.Lerp(em, new Color(3f, 2.2f, .4f), k);
                }
                capMarkMats[i].SetColor("_BaseColor", mc);
                capMarkMats[i].SetColor("_EmissionColor", em);
            }
            bool pct = PercentVisible;
            for (int i = 0; i < capLabels.Count; i++)
            {
                bool lab = pct && capMarkVisible[i];
                if (capLabels[i].gameObject.activeSelf != lab) capLabels[i].gameObject.SetActive(lab);
                capLabels[i].color = e + .0001f >= Thresholds[i] && e > 0f ? new Color(1f, .93f, .35f) : new Color(1f, 1f, 1f, .85f);
            }
            if (capReadout != null)
            {
                bool show = pct && (phase == Phase.Charging || phase == Phase.Transferring || phase == Phase.Armed || fever);
                if (capReadout.gameObject.activeSelf != show) capReadout.gameObject.SetActive(show);
                if (show)
                {
                    float shownValue = phase == Phase.Charging ? energy : hammerEnergy;
                    capReadout.text = fever ? "100%" : DisplayPercent(shownValue) + "%";
                    capReadout.color = c;
                }
            }

            // arcs: more of them, and longer, the fuller the capacitor is
            int arcCount = blown ? 6 : (e > .03f ? Mathf.Clamp(Mathf.CeilToInt(e * 6f), 1, 6) : 0);
            capArcTimer -= Time.deltaTime;
            bool refresh = capArcTimer <= 0f;
            if (refresh) capArcTimer = .05f;
            Color arcColor = Color.Lerp(new Color(.55f, .92f, 1f, .95f), new Color(1f, .75f, .3f, .95f), Mathf.Clamp01(dangerK * 1.4f + (blown ? 1f : 0f)));
            for (int i = 0; i < capArcs.Length; i++)
            {
                LineRenderer lr = capArcs[i];
                bool on = i < arcCount;
                if (lr.enabled != on) lr.enabled = on;
                if (!on || !refresh) continue;
                float side = Random.value < .5f ? -1f : 1f;
                Vector3 start = new Vector3(.46f * side, 3.0f, 0f);
                float ang = Random.Range(-2.4f, -.75f); // the front half of the shell
                float h = Random.Range(.7f, 2.3f);
                Vector3 end = new Vector3(Mathf.Cos(ang) * CapRadius * 1.05f, h, Mathf.Sin(ang) * CapRadius * 1.05f - .05f);
                if (Random.value < .35f) end = new Vector3(-.46f * side, 3.0f, 0f); // sometimes jump from terminal to terminal
                for (int p = 0; p < lr.positionCount; p++)
                {
                    float t = p / (lr.positionCount - 1f);
                    Vector3 pos = Vector3.Lerp(start, end, t);
                    float amp = Mathf.Sin(t * Mathf.PI) * (.18f + e * .22f);
                    pos += new Vector3(Random.Range(-amp, amp), Random.Range(-amp, amp) + Mathf.Sin(t * Mathf.PI) * .35f, Random.Range(-amp, 0f) - .1f * Mathf.Sin(t * Mathf.PI));
                    lr.SetPosition(p, pos);
                }
                lr.startWidth = lr.endWidth = .04f + e * .035f;
                lr.startColor = lr.endColor = arcColor;
            }

            // shaking when it is about to blow
            Vector3 jitter = Vector3.zero;
            if (danger) jitter = (Vector3)Random.insideUnitCircle * (.012f + dangerK * .045f);
            else if (blown) jitter = (Vector3)Random.insideUnitCircle * .04f;
            capRoot.position = capBasePos + jitter;
        }

        private void ResetCapacitor()
        {
            if (capRoot == null) return;
            capRoot.position = capBasePos;
            if (capFillRoot != null) capFillRoot.gameObject.SetActive(false);
            if (capArcs != null) foreach (LineRenderer lr in capArcs) lr.enabled = false;
            if (capLight != null) capLight.intensity = 0f;
        }
    }
}
