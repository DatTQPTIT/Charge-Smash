using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  Juice splats on the screen when a fruit is smashed. They sit behind the HUD text, stay in the upper part of
    //  the screen (away from the belt and the capacitor), are semi-transparent and fade out in about a second,
    //  so they never get in the way of reading the game.
    // ======================================================================================
    public sealed class ArcadeSplat : MonoBehaviour
    {
        private sealed class Blob
        {
            public RawImage image;
            public float age, life, startAlpha, drift;
            public Color color;
        }

        private RectTransform root, canvasRect;
        private readonly List<Blob> blobs = new List<Blob>();
        private readonly Queue<RawImage> pool = new Queue<RawImage>();
        private Texture2D[] textures;

        public void Init(Canvas canvas)
        {
            if (canvas == null) return;
            canvasRect = canvas.transform as RectTransform;
            Transform old = canvas.transform.Find("Juice Splat");
            if (old != null) Destroy(old.gameObject);
            GameObject go = new GameObject("Juice Splat", typeof(RectTransform));
            root = go.GetComponent<RectTransform>();
            root.SetParent(canvas.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.SetSiblingIndex(2); // above the vignette, below the score / combo / messages
            textures = new Texture2D[3];
            for (int i = 0; i < textures.Length; i++) textures[i] = MakeSplat(128, 100 + i * 17);
        }

        // a blobby splat: a soft core plus a few droplets thrown around it
        private static Texture2D MakeSplat(int size, int seed)
        {
            System.Random rng = new System.Random(seed);
            int drops = 7 + rng.Next(4);
            float[] dx = new float[drops], dy = new float[drops], dr = new float[drops];
            for (int i = 0; i < drops; i++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float d = .35f + (float)rng.NextDouble() * .45f;
                dx[i] = Mathf.Cos(a) * d;
                dy[i] = Mathf.Sin(a) * d;
                dr[i] = .05f + (float)rng.NextDouble() * .1f;
            }
            float lobes = 5 + rng.Next(3), phase = (float)(rng.NextDouble() * 6.28);
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(v, u);
                    float edge = .42f + .09f * Mathf.Sin(ang * lobes + phase) + .04f * Mathf.Sin(ang * (lobes + 3f) + phase * 2f);
                    float a = Mathf.Clamp01((edge - r) / .08f);
                    for (int i = 0; i < drops; i++)
                    {
                        float dd = Mathf.Sqrt((u - dx[i]) * (u - dx[i]) + (v - dy[i]) * (v - dy[i]));
                        a = Mathf.Max(a, Mathf.Clamp01((dr[i] - dd) / .03f));
                    }
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        public void Spawn(Color color, int count)
        {
            if (root == null) return;
            float w = canvasRect != null ? canvasRect.rect.width : 1920f;
            float h = canvasRect != null ? canvasRect.rect.height : 1080f;
            for (int i = 0; i < count; i++)
            {
                RawImage img = pool.Count > 0 ? pool.Dequeue() : NewImage();
                img.gameObject.SetActive(true);
                img.texture = textures[Random.Range(0, textures.Length)];
                float size = Random.Range(.16f, .27f) * h;
                RectTransform rt = img.rectTransform;
                rt.sizeDelta = new Vector2(size, size);
                // upper band only, never the middle where the belt, the hammer and the capacitor are
                float x = Random.Range(-.44f, .44f) * w;
                if (Mathf.Abs(x) < .12f * w) x += Mathf.Sign(x == 0f ? 1f : x) * .14f * w; // keep the time card clear
                rt.anchoredPosition = new Vector2(x, Random.Range(.12f, .4f) * h);
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                Color c = Color.Lerp(color, Color.white, .1f);
                c.a = .5f;
                img.color = c;
                blobs.Add(new Blob { image = img, life = Random.Range(1f, 1.3f), startAlpha = .5f, drift = Random.Range(18f, 40f), color = c });
            }
        }

        private RawImage NewImage()
        {
            GameObject go = new GameObject("Splat", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(root, false);
            RawImage img = go.GetComponent<RawImage>();
            img.raycastTarget = false;
            return img;
        }

        public void Clear()
        {
            foreach (Blob b in blobs)
            {
                if (b.image == null) continue;
                b.image.gameObject.SetActive(false);
                pool.Enqueue(b.image);
            }
            blobs.Clear();
        }

        private void Update()
        {
            for (int i = blobs.Count - 1; i >= 0; i--)
            {
                Blob b = blobs[i];
                b.age += Time.unscaledDeltaTime;
                float t = b.age / b.life;
                if (t >= 1f)
                {
                    b.image.gameObject.SetActive(false);
                    pool.Enqueue(b.image);
                    blobs.RemoveAt(i);
                    continue;
                }
                Color c = b.color;
                c.a = b.startAlpha * (t < .15f ? t / .15f : 1f - (t - .15f) / .85f);
                b.image.color = c;
                Vector2 p = b.image.rectTransform.anchoredPosition;
                p.y -= b.drift * Time.unscaledDeltaTime; // the juice slowly runs down
                b.image.rectTransform.anchoredPosition = p;
            }
        }
    }
}
