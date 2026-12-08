using UnityEngine;
using UnityEngine.Rendering;

namespace ChargeAndSmash.ThreeD
{
    public sealed class ChargeSmash3DChargeElectricity : MonoBehaviour
    {
        public Material electricMaterial;
        public Transform hammerPivot;
        public Vector3[] machineRoute;

        private const int TraceSamples = 112;
        private const int PacketSamples = 22;
        private const int PacketCount = 4;
        private readonly Vector3[] hammerRoute = {
            new Vector3(0, 0, -.46f), new Vector3(.65f, 0, -.46f),
            new Vector3(1.25f, 0, -.46f), new Vector3(1.67f, 0, -.46f)
        };
        private Vector3[] route;
        private float[] distances;
        private float totalDistance;
        private Vector3[] tracePoints;
        private Vector3[][] packetPoints;
        private Vector3[][] crownPoints;
        private LineRenderer trace;
        private LineRenderer traceGlow;
        private LineRenderer[] packets;
        private LineRenderer[] packetGlows;
        private LineRenderer[] crown;
        private bool initialized;

        private void Awake()
        {
            Initialize();
            Stop();
        }

        private void Initialize()
        {
            if (initialized || electricMaterial == null || machineRoute == null || machineRoute.Length < 2) return;
            initialized = true;
            route = new Vector3[machineRoute.Length + hammerRoute.Length];
            distances = new float[route.Length];
            tracePoints = new Vector3[TraceSamples];
            traceGlow = CreateLine("Soft blue current glow", TraceSamples, false);
            trace = CreateLine("Flickering current path", TraceSamples, false);
            packets = new LineRenderer[PacketCount];
            packetGlows = new LineRenderer[PacketCount];
            packetPoints = new Vector3[PacketCount][];
            for (int i = 0; i < PacketCount; i++)
            {
                packetGlows[i] = CreateLine("Travelling charge glow " + i, PacketSamples, true);
                packets[i] = CreateLine("Travelling charge core " + i, PacketSamples, true);
                packetPoints[i] = new Vector3[PacketSamples];
            }
            crown = new LineRenderer[2];
            crownPoints = new Vector3[2][];
            for (int i = 0; i < crown.Length; i++)
            {
                crown[i] = CreateLine("Hammer charge arc " + i, 18, true);
                crownPoints[i] = new Vector3[18];
            }
        }

        private LineRenderer CreateLine(string label, int count, bool tapered)
        {
            GameObject go = new GameObject(label, typeof(LineRenderer));
            go.transform.SetParent(transform, false);
            LineRenderer line = go.GetComponent<LineRenderer>();
            line.sharedMaterial = electricMaterial;
            line.useWorldSpace = true;
            line.alignment = LineAlignment.View;
            line.positionCount = count;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            if (tapered)
                line.widthCurve = new AnimationCurve(new Keyframe(0, 0), new Keyframe(.3f, .8f),
                    new Keyframe(.8f, 1f), new Keyframe(1, 0));
            else
                line.widthCurve = AnimationCurve.Constant(0, 1, 1);
            line.enabled = false;
            return line;
        }

        public void Stop()
        {
            if (!initialized) return;
            trace.enabled = traceGlow.enabled = false;
            for (int i = 0; i < PacketCount; i++)
                packets[i].enabled = packetGlows[i].enabled = false;
            foreach (LineRenderer line in crown) line.enabled = false;
        }

        private void OnDisable() => Stop();

        public void SetCharge(bool active, float amount, double secondsHeld)
        {
            Initialize();
            if (!initialized) return;
            if (!active || hammerPivot == null)
            {
                Stop();
                return;
            }

            float charge = Mathf.Clamp01(amount);
            float time = (float)secondsHeld;
            // Fixed points use machine space; the final points follow the animated hammer arm.
            for (int i = 0; i < machineRoute.Length; i++) route[i] = transform.TransformPoint(machineRoute[i]);
            for (int i = 0; i < hammerRoute.Length; i++)
                route[machineRoute.Length + i] = hammerPivot.TransformPoint(hammerRoute[i]);
            totalDistance = 0;
            for (int i = 1; i < route.Length; i++)
            {
                totalDistance += Vector3.Distance(route[i - 1], route[i]);
                distances[i] = totalDistance;
            }

            float reveal = Mathf.Clamp01(time / .22f);
            float flickerFrame = Mathf.Floor(time * 28f);
            float jitter = .018f + charge * .055f;
            for (int i = 0; i < TraceSamples; i++)
            {
                float along = (float)i / (TraceSamples - 1) * reveal;
                tracePoints[i] = SampleRoute(along) + Jitter(i, flickerFrame, jitter);
            }
            float flicker = .75f + .25f * Mathf.Sin(time * 63f);
            Draw(traceGlow, tracePoints, .12f + charge * .045f,
                new Color(.03f, .34f, 1f, (.13f + charge * .12f) * flicker));
            Draw(trace, tracePoints, .022f + charge * .017f,
                new Color(.06f, .78f, 1f, (.33f + charge * .28f) * flicker));

            for (int i = 0; i < PacketCount; i++)
            {
                float head = Mathf.Repeat(time * (1.15f + charge * .45f) - i / (float)PacketCount, 1f);
                float tail = Mathf.Max(0, head - .09f);
                if (head > reveal || head < .015f)
                {
                    packets[i].enabled = packetGlows[i].enabled = false;
                    continue;
                }
                for (int p = 0; p < PacketSamples; p++)
                {
                    float along = Mathf.Lerp(tail, head, p / (float)(PacketSamples - 1));
                    packetPoints[i][p] = SampleRoute(along) + Jitter(p + i * 37, flickerFrame, jitter * .8f);
                }
                Draw(packetGlows[i], packetPoints[i], .15f + charge * .06f, new Color(.02f, .4f, 1f, .42f));
                Draw(packets[i], packetPoints[i], .04f + charge * .022f, new Color(.65f, .98f, 1f, .95f));
            }

            for (int i = 0; i < crown.Length; i++)
            {
                if (reveal < 1f) { crown[i].enabled = false; continue; }
                for (int p = 0; p < crownPoints[i].Length; p++)
                {
                    float angle = time * (4f + charge * 3f) + i * Mathf.PI + p * .085f;
                    Vector3 local = new Vector3(1.67f + Mathf.Cos(angle) * .58f,
                        Mathf.Sin(angle) * .58f, -.48f);
                    crownPoints[i][p] = hammerPivot.TransformPoint(local) + Jitter(p + i * 11, flickerFrame, jitter);
                }
                Draw(crown[i], crownPoints[i], .027f + charge * .025f, new Color(.3f, .9f, 1f, .55f + charge * .35f));
            }
        }

        private Vector3 SampleRoute(float progress)
        {
            float distance = progress * totalDistance;
            for (int i = 1; i < route.Length; i++)
                if (distance <= distances[i])
                    return Vector3.Lerp(route[i - 1], route[i],
                        Mathf.InverseLerp(distances[i - 1], distances[i], distance));
            return route[route.Length - 1];
        }

        private static Vector3 Jitter(int sample, float frame, float amount)
        {
            return new Vector3((Mathf.PerlinNoise(sample * .73f, frame * .37f) - .5f) * 2f,
                (Mathf.PerlinNoise(sample * .51f + 19f, frame * .41f) - .5f) * 2f, 0) * amount;
        }

        private static void Draw(LineRenderer line, Vector3[] points, float width, Color color)
        {
            line.enabled = true;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.SetPositions(points);
        }
    }
}
