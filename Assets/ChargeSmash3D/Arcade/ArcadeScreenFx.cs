using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  Effects that happen "on the glass" when an item the hammer knocked off the belt flies into the screen:
    //   - a fruit leaves a big juice splash that slowly runs down,
    //   - a can or gem leaves a light crack (white hairlines on a faint shadow) that fades away.
    //  Both last a few seconds and then the screen is back to normal. They sit under the HUD text.
    // ======================================================================================
    public sealed class ArcadeScreenFx : MonoBehaviour
    {
        private sealed class Fx
        {
            public RawImage image;
            public float age, life, startAlpha, drift, baseSize;
            public bool crack;
            public Color color;
        }

        public const float CrackSeconds = 2.8f;
        public const float SplashSeconds = 2.6f;

        private RectTransform root, canvasRect;
        private readonly List<Fx> live = new List<Fx>();
        private readonly Queue<RawImage> pool = new Queue<RawImage>();
        private Texture2D[] splashTextures, crackTextures;

        public int LiveCount => live.Count;

        public void Init(Canvas canvas)
        {
            if (canvas == null) return;
            canvasRect = canvas.transform as RectTransform;
            Transform old = canvas.transform.Find("Screen Fx");
            if (old != null) Destroy(old.gameObject);
            GameObject go = new GameObject("Screen Fx", typeof(RectTransform));
            root = go.GetComponent<RectTransform>();
            root.SetParent(canvas.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.SetSiblingIndex(3); // above the old juice splats, below score / combo / messages
        }

        // ---------------------------------------------------------------- spawning
        public void Splash(Vector2 pos, Color color, int count)
        {
            if (root == null) return;
            if (splashTextures == null)
            {
                splashTextures = new Texture2D[3];
                for (int i = 0; i < 3; i++) splashTextures[i] = MakeSplash(160, 300 + i * 29);
            }
            float h = canvasRect != null ? canvasRect.rect.height : 1080f;
            float w = canvasRect != null ? canvasRect.rect.width : 1920f;
            for (int i = 0; i < count; i++)
            {
                RawImage img = Take();
                img.texture = splashTextures[Random.Range(0, splashTextures.Length)];
                float size = (i == 0 ? Random.Range(.34f, .42f) : Random.Range(.16f, .28f)) * h;
                Vector2 p = pos + (i == 0 ? Vector2.zero : Random.insideUnitCircle * .2f * h);
                p.x = Mathf.Clamp(p.x, -w * .5f + size * .3f, w * .5f - size * .3f);
                p.y = Mathf.Clamp(p.y, -h * .5f + size * .3f, h * .5f - size * .3f);
                RectTransform rt = img.rectTransform;
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = p;
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                rt.localScale = Vector3.one;
                Color c = Color.Lerp(color, Color.white, .08f);
                c.a = .62f;
                img.color = c;
                live.Add(new Fx { image = img, life = SplashSeconds * Random.Range(.85f, 1.05f), startAlpha = .62f, drift = Random.Range(14f, 34f), color = c, baseSize = size });
            }
        }

        public void Crack(Vector2 pos)
        {
            if (root == null) return;
            if (crackTextures == null)
            {
                crackTextures = new Texture2D[3];
                for (int i = 0; i < 3; i++) crackTextures[i] = MakeCrack(384, 700 + i * 41);
            }
            float h = canvasRect != null ? canvasRect.rect.height : 1080f;
            RawImage img = Take();
            img.texture = crackTextures[Random.Range(0, crackTextures.Length)];
            float size = Random.Range(.55f, .7f) * h;
            RectTransform rt = img.rectTransform;
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = pos;
            rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            img.color = Color.white;
            live.Add(new Fx { image = img, crack = true, life = CrackSeconds, startAlpha = .85f, color = Color.white, baseSize = size });
        }

        public void Clear()
        {
            foreach (Fx f in live)
            {
                if (f.image == null) continue;
                f.image.gameObject.SetActive(false);
                pool.Enqueue(f.image);
            }
            live.Clear();
        }

        private RawImage Take()
        {
            RawImage img;
            if (pool.Count > 0) img = pool.Dequeue();
            else
            {
                GameObject go = new GameObject("Screen fx item", typeof(RectTransform), typeof(RawImage));
                go.transform.SetParent(root, false);
                img = go.GetComponent<RawImage>();
                img.raycastTarget = false;
            }
            img.gameObject.SetActive(true);
            return img;
        }

        private void Update()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Fx f = live[i];
                f.age += Time.unscaledDeltaTime;
                float t = f.age / f.life;
                if (t >= 1f)
                {
                    f.image.gameObject.SetActive(false);
                    pool.Enqueue(f.image);
                    live.RemoveAt(i);
                    continue;
                }
                Color c = f.color;
                RectTransform rt = f.image.rectTransform;
                if (f.crack)
                {
                    // snaps in, stays for about a second, then fades out
                    float a = t < .04f ? t / .04f : (t < .45f ? 1f : 1f - (t - .45f) / .55f);
                    c.a = f.startAlpha * Mathf.Clamp01(a);
                    float pop = t < .06f ? Mathf.Lerp(1.18f, 1f, t / .06f) : 1f;
                    rt.localScale = new Vector3(pop, pop, 1f);
                }
                else
                {
                    // splashes splat in quickly, then the juice slowly runs down and thins out
                    float a = t < .06f ? t / .06f : 1f - Mathf.Pow((t - .06f) / .94f, 1.4f);
                    c.a = f.startAlpha * Mathf.Clamp01(a);
                    float grow = t < .1f ? Mathf.Lerp(.6f, 1f, t / .1f) : 1f;
                    rt.localScale = new Vector3(grow, grow, 1f);
                    Vector2 p = rt.anchoredPosition;
                    p.y -= f.drift * Time.unscaledDeltaTime;
                    rt.anchoredPosition = p;
                }
                f.image.color = c;
            }
        }

        // ---------------------------------------------------------------- textures
        private static Texture2D MakeSplash(int size, int seed)
        {
            System.Random rng = new System.Random(seed);
            int drops = 10 + rng.Next(6);
            float[] dx = new float[drops], dy = new float[drops], dr = new float[drops];
            for (int i = 0; i < drops; i++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float d = .42f + (float)rng.NextDouble() * .45f;
                dx[i] = Mathf.Cos(a) * d;
                dy[i] = Mathf.Sin(a) * d;
                dr[i] = .03f + (float)rng.NextDouble() * .09f;
            }
            float lobes = 6 + rng.Next(4), phase = (float)(rng.NextDouble() * 6.28);
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(v, u);
                    float edge = .4f + .1f * Mathf.Sin(ang * lobes + phase) + .05f * Mathf.Sin(ang * (lobes + 3f) + phase * 2f);
                    float a = Mathf.Clamp01((edge - r) / .07f);
                    for (int i = 0; i < drops; i++)
                    {
                        float ddx = u - dx[i], ddy = v - dy[i];
                        float dd = Mathf.Sqrt(ddx * ddx + ddy * ddy);
                        a = Mathf.Max(a, Mathf.Clamp01((dr[i] - dd) / .025f));
                    }
                    // a slightly lighter blob in the middle gives the juice some body
                    float shade = 1f - .18f * Mathf.Clamp01(1f - r / .35f);
                    px[y * size + x] = new Color(shade, shade, shade, a);
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        // light crack: thin white hairlines with a faint dark edge, a few branches and two broken rings
        private static Texture2D MakeCrack(int size, int seed)
        {
            System.Random rng = new System.Random(seed);
            float[] white = new float[size * size];
            float[] shadow = new float[size * size];
            Vector2 c = new Vector2(size * .5f, size * .5f);
            float R = size * .5f;
            int rays = 8 + rng.Next(3);
            float off = (float)(rng.NextDouble() * 6.28);
            float[] angles = new float[rays];
            float[] lens = new float[rays];
            for (int i = 0; i < rays; i++)
            {
                angles[i] = off + i * Mathf.PI * 2f / rays + ((float)rng.NextDouble() - .5f) * .5f;
                lens[i] = R * (.4f + .5f * (float)rng.NextDouble());
                Trace(white, shadow, size, c, angles[i], lens[i], 1.7f, rng, 0);
            }
            for (int ring = 0; ring < 2; ring++)
            {
                float rr = R * (ring == 0 ? .16f : .3f);
                for (int i = 0; i < rays; i++)
                {
                    if (rng.NextDouble() < .3) continue; // broken ring
                    int j = (i + 1) % rays;
                    Vector2 a = c + new Vector2(Mathf.Cos(angles[i]), Mathf.Sin(angles[i])) * rr * (.9f + .2f * (float)rng.NextDouble());
                    Vector2 b = c + new Vector2(Mathf.Cos(angles[j]), Mathf.Sin(angles[j])) * rr * (.9f + .2f * (float)rng.NextDouble());
                    if (lens[i] < rr || lens[j] < rr) continue;
                    Vector2 mid = (a + b) * .5f + new Vector2((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f) * rr * .25f;
                    Line(white, shadow, size, a, mid, .9f);
                    Line(white, shadow, size, mid, b, .9f);
                }
            }
            // faint impact star in the middle
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c.x, dy = y - c.y;
                    float g = .45f * Mathf.Exp(-(dx * dx + dy * dy) / (2f * (R * .05f) * (R * .05f)));
                    white[y * size + x] = Mathf.Max(white[y * size + x], g);
                }
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[size * size];
            Color dark = new Color(.08f, .1f, .14f);
            for (int i = 0; i < px.Length; i++)
            {
                float alpha = Mathf.Max(white[i], shadow[i] * .45f);
                Color col = Color.Lerp(dark, Color.white, Mathf.Clamp01(white[i] / Mathf.Max(alpha, .001f)));
                col.a = alpha;
                px[i] = col;
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static void Trace(float[] white, float[] shadow, int size, Vector2 from, float ang, float len, float th, System.Random rng, int depth)
        {
            Vector2 p = from;
            float walked = 0f;
            while (walked < len)
            {
                float step = size * (.022f + .03f * (float)rng.NextDouble());
                ang += ((float)rng.NextDouble() - .5f) * .7f;
                Vector2 q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * step;
                float k = 1f - .6f * walked / len;
                Line(white, shadow, size, p, q, th * k);
                walked += step;
                if (depth < 2 && walked > len * .2f && rng.NextDouble() < .2)
                {
                    float side = rng.NextDouble() < .5 ? -1f : 1f;
                    Trace(white, shadow, size, q, ang + side * (.5f + .5f * (float)rng.NextDouble()), (len - walked) * .6f, th * .7f, rng, depth + 1);
                }
                p = q;
            }
        }

        private static void Line(float[] white, float[] shadow, int size, Vector2 a, Vector2 b, float radius)
        {
            float dist = Vector2.Distance(a, b);
            int n = Mathf.Max(1, Mathf.CeilToInt(dist * 2f));
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)n);
                Stamp(shadow, size, p, radius + 1.3f);
                Stamp(white, size, p, radius);
            }
        }

        private static void Stamp(float[] buf, int size, Vector2 p, float r)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(p.x - r - 1f)), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(p.x + r + 1f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(p.y - r - 1f)), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(p.y + r + 1f));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x + .5f - p.x) * (x + .5f - p.x) + (y + .5f - p.y) * (y + .5f - p.y));
                    float a = Mathf.Clamp01(r + .5f - d);
                    int idx = y * size + x;
                    if (a > buf[idx]) buf[idx] = a;
                }
        }
    }
}
