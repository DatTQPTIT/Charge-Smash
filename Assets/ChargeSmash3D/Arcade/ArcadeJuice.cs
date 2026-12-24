using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  GAME FEEL ("juice") for Arcade mode. Everything is generated from code, no assets needed:
    //    * hit sparks + shockwave ring + glow + dust, bigger for harder objects and long combos
    //    * hit-stop (a few frames of freeze) and a small camera zoom punch on big hits
    //    * electric sparks around the capacitor while charging (they turn orange near overload)
    //    * screen-edge vignette: fever (orange), slow-mo (ice), last 10 s / overload danger (red), flashes
    //    * speed lines during fever, combo milestone banner + confetti every 5 combo
    //  ArcadeGame feeds it with events (Hit, Explosion...) and with the current state every frame (Tick).
    // ======================================================================================
    public sealed class ArcadeJuice : MonoBehaviour
    {
        private sealed class SpeedLine
        {
            public RectTransform rt;
            public Image image;
            public float speed, len;
        }

        public bool hitStopEnabled = true;
        public bool cameraPunchEnabled = true;

        private ArcadeGame game;
        private Canvas canvas;
        private RectTransform canvasRect;
        private Font font;
        private Camera cam;

        private ParticleSystem sparks, glows, rings, electric;
        private Texture2D softTex, ringTex, vignetteTex;
        private RawImage vignette;
        private RectTransform linesRoot;
        private readonly List<SpeedLine> lines = new List<SpeedLine>();
        private Text milestone;
        private float milestoneT = 9f;

        private float baseOrtho, baseFov;
        private float feverK, freezeK, urgentK, flashK, punch, hitStopEnd, electricAcc;
        private Color flashColor = Color.white;

        private static readonly Color[] Confetti =
        {
            new Color(1f, .83f, .3f), new Color(1f, .5f, .25f), new Color(.55f, 1f, .5f),
            new Color(.5f, .9f, 1f), new Color(1f, .6f, .9f)
        };

        // ================================================================ setup
        public void Init(ArcadeGame g, Canvas c, Font f, Camera camera)
        {
            game = g;
            canvas = c;
            font = f;
            cam = camera;
            if (cam != null)
            {
                baseOrtho = cam.orthographicSize;
                baseFov = cam.fieldOfView;
            }

            softTex = MakeTex(64, r => r >= 1f ? 0f : Mathf.Pow(1f - r, 1.7f));
            ringTex = MakeTex(128, r => r > 1f ? 0f : Mathf.Exp(-Mathf.Pow((r - .8f) / .09f, 2f)));
            vignetteTex = MakeTex(128, r => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1.25f, r)));

            sparks = MakePs("Sparks", softTex, 700, true, 1.6f, AnimationCurve.Linear(0f, 1f, 1f, .15f));
            glows = MakePs("Glows", softTex, 200, false, 0f, AnimationCurve.Linear(0f, .6f, 1f, 1.4f));
            rings = MakePs("Rings", ringTex, 40, false, 0f, AnimationCurve.EaseInOut(0f, .15f, 1f, 1f));
            electric = MakePs("Electric", softTex, 300, true, 0f, AnimationCurve.Linear(0f, 1f, 1f, .2f));
            BuildUi();
        }

        private static Texture2D MakeTex(int size, System.Func<float, float> alphaByRadius)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2f - 1f;
                    float dy = (y + .5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alphaByRadius(r)));
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private ParticleSystem MakePs(string psName, Texture2D tex, int max, bool stretch, float gravity, AnimationCurve sizeCurve)
        {
            // Sprites/Default is always available in builds; fall back to the URP particle shader.
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return null;
            Material material = new Material(shader);
            material.mainTexture = tex;

            GameObject go = new GameObject(psName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = .5f;
            main.startSpeed = 0f;
            main.startSize = .2f;
            main.gravityModifier = gravity;
            main.maxParticles = max;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .45f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = 50;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (stretch)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .05f;
                renderer.lengthScale = 2.2f;
            }
            ps.Play();
            return ps;
        }

        private void BuildUi()
        {
            if (canvas == null) return;
            canvasRect = canvas.transform as RectTransform;
            foreach (string oldName in new[] { "Juice Lines", "Juice Vignette", "Juice Milestone" })
            {
                Transform old = canvas.transform.Find(oldName);
                if (old != null) Destroy(old.gameObject);
            }

            linesRoot = ArcadeUi.Stretch(canvas.transform, "Juice Lines");
            linesRoot.SetAsFirstSibling();
            for (int i = 0; i < 18; i++)
            {
                RectTransform rt = ArcadeUi.Rect(linesRoot, "Line", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(300f, 4f));
                SpeedLine line = new SpeedLine { rt = rt, image = ArcadeUi.Fill(rt, new Color(1f, .85f, .55f, 0f)) };
                RespawnLine(line, true);
                lines.Add(line);
            }
            linesRoot.gameObject.SetActive(false);

            RectTransform vg = ArcadeUi.Stretch(canvas.transform, "Juice Vignette");
            vg.SetSiblingIndex(1);
            vignette = vg.gameObject.AddComponent<RawImage>();
            vignette.texture = vignetteTex;
            vignette.raycastTarget = false;
            vignette.color = new Color(1f, 1f, 1f, 0f);

            milestone = ArcadeUi.Label(canvas.transform, "Juice Milestone", new Vector2(.5f, .5f), new Vector2(0f, 130f),
                new Vector2(900f, 140f), 96, TextAnchor.MiddleCenter, Color.white, font, true);
            milestone.gameObject.SetActive(false);
        }

        private void RespawnLine(SpeedLine line, bool initial)
        {
            float w = canvasRect != null ? canvasRect.rect.width : 1600f;
            float h = canvasRect != null ? canvasRect.rect.height : 900f;
            line.len = Random.Range(220f, 620f);
            line.speed = Random.Range(2600f, 4200f);
            line.rt.sizeDelta = new Vector2(line.len, Random.Range(2f, 5f));
            float x = initial ? Random.Range(-w * .5f, w * .5f + line.len) : w * .5f + line.len * .5f + Random.Range(0f, 400f);
            line.rt.anchoredPosition = new Vector2(x, Random.Range(-h * .5f, h * .5f));
        }

        // ================================================================ events
        private static void Emit(ParticleSystem ps, Vector3 pos, Vector3 velocity, Color color, float size, float life)
        {
            if (ps == null) return;
            ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
            p.position = pos;
            p.velocity = velocity;
            p.startColor = color;
            p.startSize = size;
            p.startLifetime = life;
            ps.Emit(p, 1);
        }

        /// <summary>A successful smash. tier 0 = Tao, 1 = Ong Bo, 2 = Khoi Gach.</summary>
        public void Hit(Vector3 pos, int tier, int combo)
        {
            pos.z = -1.2f;
            int n = 16 + tier * 10 + Mathf.Min(combo, 30) / 3;
            float power = 1f + tier * .28f;
            Color baseColor = tier == 0 ? new Color(1f, .82f, .3f) : tier == 1 ? new Color(1f, .62f, .2f) : new Color(1f, .95f, .6f);
            for (int i = 0; i < n; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float speed = Random.Range(3f, 8f) * power;
                Vector3 v = new Vector3(Mathf.Cos(angle) * speed, Mathf.Abs(Mathf.Sin(angle)) * speed * .9f + 1.5f, Random.Range(-.6f, .6f));
                Color c = Color.Lerp(baseColor, Color.white, Random.Range(0f, .6f));
                Emit(sparks, pos, v, c, Random.Range(.12f, .24f) * power * .9f, Random.Range(.35f, .7f));
            }
            Emit(rings, pos, Vector3.zero, new Color(1f, .9f, .55f, .95f), 2.6f + tier * 1f, .38f);
            Emit(glows, pos, Vector3.zero, new Color(1f, .85f, .45f, .85f), 2.4f + tier * .9f, .2f);
            for (int i = 0; i < 5; i++)
                Emit(glows, pos + new Vector3(Random.Range(-.4f, .4f), -.35f, 0f), new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(.3f, 1.2f), 0f),
                    new Color(.8f, .72f, .62f, .45f), Random.Range(.5f, .9f), .7f);
            punch = Mathf.Max(punch, .55f + tier * .22f);
        }

        /// <summary>Coloured droplets / chips (fruit juice, can foil, gem sparkle). power scales speed, size scales the droplets.</summary>
        public void Splash(Vector3 pos, Color color, int count, float power, float size)
        {
            pos.z = -1.2f;
            for (int i = 0; i < count; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float speed = Random.Range(2.2f, 7f) * power;
                Vector3 v = new Vector3(Mathf.Cos(angle) * speed, Mathf.Abs(Mathf.Sin(angle)) * speed * .9f + 1.2f, Random.Range(-.5f, .5f));
                Color c = Color.Lerp(color, Color.white, Random.Range(0f, .25f));
                Emit(sparks, pos, v, c, Random.Range(.1f, .22f) * size, Random.Range(.35f, .75f));
            }
            Emit(glows, pos, Vector3.zero, new Color(color.r, color.g, color.b, .5f), 1.6f * power, .16f);
            punch = Mathf.Max(punch, .12f);
        }

        public void Ring(Vector3 pos, Color color, float size)
        {
            pos.z = -1.2f;
            Emit(rings, pos, Vector3.zero, color, size, .35f);
        }

        public void Dust(Vector3 pos, Color color)
        {
            pos.z = -1.2f;
            for (int i = 0; i < 4; i++)
                Emit(glows, pos + new Vector3(Random.Range(-.3f, .3f), 0f, 0f), new Vector3(Random.Range(-.8f, .8f), Random.Range(.3f, 1f), 0f), color, Random.Range(.4f, .7f), .5f);
        }

        /// <summary>One golden object broken during fever: small and frequent.</summary>
        public void MiniHit(Vector3 pos)
        {
            pos.z = -1.2f;
            for (int i = 0; i < 7; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float speed = Random.Range(2.5f, 6f);
                Emit(sparks, pos, new Vector3(Mathf.Cos(angle) * speed, Mathf.Abs(Mathf.Sin(angle)) * speed + 1f, 0f),
                    Color.Lerp(new Color(1f, .8f, .25f), Color.white, Random.Range(0f, .5f)), Random.Range(.1f, .18f), Random.Range(.25f, .5f));
            }
            Emit(glows, pos, Vector3.zero, new Color(1f, .85f, .4f, .7f), 1.6f, .16f);
            punch = Mathf.Max(punch, .18f);
        }

        /// <summary>Hammer hit without enough energy.</summary>
        public void Weak(Vector3 pos)
        {
            pos.z = -1.2f;
            for (int i = 0; i < 9; i++)
            {
                float angle = Random.Range(.2f, Mathf.PI - .2f);
                float speed = Random.Range(1.5f, 4f);
                Emit(sparks, pos, new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed, 0f),
                    new Color(.75f, .75f, .8f), Random.Range(.08f, .15f), Random.Range(.25f, .45f));
            }
            Emit(rings, pos, Vector3.zero, new Color(.75f, .75f, .8f, .7f), 1.6f, .3f);
            punch = Mathf.Max(punch, .2f);
        }

        /// <summary>Capacitor explosion (thermal overload) or a Pin No hit.</summary>
        public void Explosion(Vector3 pos, bool big)
        {
            pos.z = -1.2f;
            int n = big ? 46 : 36;
            for (int i = 0; i < n; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float speed = Random.Range(4f, 11f);
                Color c = Color.Lerp(new Color(1f, .25f, .12f), new Color(1f, .85f, .3f), Random.value);
                Emit(sparks, pos, new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * .8f + 1f, Random.Range(-.5f, .5f)),
                    c, Random.Range(.14f, .3f), Random.Range(.4f, .85f));
            }
            Emit(rings, pos, Vector3.zero, new Color(1f, .35f, .25f, .95f), big ? 6f : 4.6f, .5f);
            Emit(glows, pos, Vector3.zero, new Color(1f, .45f, .2f, .9f), big ? 5.5f : 4f, .3f);
            flashColor = new Color(1f, .15f, .1f);
            flashK = .75f;
            punch = Mathf.Max(punch, 1f);
        }

        public void FeverBurst(Vector3 pos)
        {
            pos.z = -1.2f;
            for (int i = 0; i < 44; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float speed = Random.Range(4f, 10f);
                Emit(sparks, pos, new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * .8f + 2f, 0f),
                    Color.Lerp(new Color(1f, .7f, .15f), Color.white, Random.Range(0f, .5f)), Random.Range(.14f, .28f), Random.Range(.5f, .9f));
            }
            Emit(rings, pos, Vector3.zero, new Color(1f, .75f, .25f, .95f), 6f, .55f);
            Emit(glows, pos, Vector3.zero, new Color(1f, .7f, .2f, .9f), 5f, .3f);
            flashColor = new Color(1f, .65f, .15f);
            flashK = .8f;
            punch = Mathf.Max(punch, .9f);
        }

        public void FreezeBurst(Vector3 pos)
        {
            pos.z = -1.2f;
            for (int i = 0; i < 34; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                float speed = Random.Range(2.5f, 7f);
                Emit(sparks, pos, new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * .8f + 1f, 0f),
                    Color.Lerp(new Color(.4f, .9f, 1f), Color.white, Random.Range(0f, .6f)), Random.Range(.12f, .24f), Random.Range(.5f, .9f));
            }
            Emit(rings, pos, Vector3.zero, new Color(.5f, .95f, 1f, .95f), 5.5f, .6f);
            Emit(glows, pos, Vector3.zero, new Color(.4f, .9f, 1f, .85f), 4.5f, .3f);
            flashColor = new Color(.4f, .9f, 1f);
            flashK = .6f;
            punch = Mathf.Max(punch, .5f);
        }

        public void ComboMilestone(int combo, float multiplier, string praise = null)
        {
            if (milestone != null && praise != "") // "" = confetti only (levels show the words in their own banner)
            {
                float k = Mathf.InverseLerp(1f, 4f, multiplier);
                milestone.text = string.IsNullOrEmpty(praise) ? "COMBO " + combo + "!" : praise;
                milestone.color = Color.Lerp(new Color(1f, .87f, .4f), new Color(1f, .45f, .25f), k);
                milestone.gameObject.SetActive(true);
                milestoneT = 0f;
            }
            flashColor = new Color(1f, .85f, .35f);
            flashK = Mathf.Max(flashK, .35f);
            int pieces = 24 + Mathf.Min(combo, 40);
            for (int i = 0; i < pieces; i++)
            {
                Vector3 pos = new Vector3(Random.Range(-7f, 7f), Random.Range(4f, 5.2f), -1.2f);
                Vector3 v = new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(-3.5f, -1f), 0f);
                Emit(sparks, pos, v, Confetti[Random.Range(0, Confetti.Length)], Random.Range(.14f, .24f), Random.Range(.9f, 1.4f));
            }
        }

        /// <summary>Freeze the game for a moment so a heavy hit "lands".</summary>
        public void HitStop(float seconds)
        {
            if (!hitStopEnabled) return;
            Time.timeScale = .05f;
            hitStopEnd = Time.unscaledTime + seconds;
        }

        public void ResetAll()
        {
            if (hitStopEnd > 0f)
            {
                Time.timeScale = 1f;
                hitStopEnd = 0f;
            }
            punch = flashK = feverK = freezeK = urgentK = electricAcc = 0f;
            milestoneT = 9f;
            if (milestone != null) milestone.gameObject.SetActive(false);
            if (sparks != null) sparks.Clear();
            if (glows != null) glows.Clear();
            if (rings != null) rings.Clear();
            if (electric != null) electric.Clear();
            RestoreCamera();
        }

        private void RestoreCamera()
        {
            if (cam == null) return;
            if (cam.orthographic) cam.orthographicSize = baseOrtho;
            else cam.fieldOfView = baseFov;
        }

        private void OnDisable()
        {
            if (hitStopEnd > 0f) Time.timeScale = 1f;
            RestoreCamera();
        }

        // ================================================================ per frame
        private void Update()
        {
            if (hitStopEnd > 0f && Time.unscaledTime >= hitStopEnd)
            {
                Time.timeScale = 1f;
                hitStopEnd = 0f;
            }
            if (milestone != null && milestoneT < 1.2f)
            {
                milestoneT += Time.unscaledDeltaTime;
                float t = milestoneT;
                float pop = 1f + .7f * Mathf.Pow(1f - Mathf.Clamp01(t / .22f), 2f);
                milestone.rectTransform.localScale = new Vector3(pop, pop, 1f);
                milestone.rectTransform.anchoredPosition = new Vector2(0f, 130f + 50f * Mathf.Clamp01(t / 1.2f));
                Color c = milestone.color;
                c.a = t < .8f ? 1f : Mathf.Clamp01(1f - (t - .8f) / .4f);
                milestone.color = c;
                if (t >= 1.2f) milestone.gameObject.SetActive(false);
            }
        }

        /// <summary>Called by ArcadeGame every frame with the current state.</summary>
        public void Tick(float dt, bool fever, bool freeze, bool charging, float energy, float danger, bool urgent, bool hasCapacitor, Vector3 capacitorPos)
        {
            feverK = Mathf.MoveTowards(feverK, fever ? 1f : 0f, dt * 3f);
            freezeK = Mathf.MoveTowards(freezeK, freeze ? 1f : 0f, dt * 3f);
            urgentK = Mathf.MoveTowards(urgentK, urgent ? 1f : 0f, dt * 2f);
            flashK = Mathf.MoveTowards(flashK, 0f, dt * 2.6f);

            // ---- screen-edge vignette (one image, colour blended from the active states)
            float t = Time.time;
            float aFever = feverK * (.20f + .12f * Mathf.Sin(t * 9f));
            float aFreeze = freezeK * (.26f + .05f * Mathf.Sin(t * 4f));
            float aDanger = Mathf.Max(urgentK * (.20f + .16f * Mathf.Sin(t * 6f)),
                danger * (.22f + .3f * (.5f + .5f * Mathf.Sin(t * Mathf.Lerp(8f, 22f, danger)))));
            float aFlash = flashK * .85f;
            float total = aFever + aFreeze + aDanger + aFlash;
            if (vignette != null)
            {
                if (total < .004f) vignette.color = new Color(1f, 1f, 1f, 0f);
                else
                {
                    Color c = (new Color(1f, .5f, .1f) * aFever + new Color(.3f, .85f, 1f) * aFreeze +
                               new Color(1f, .15f, .1f) * aDanger + flashColor * aFlash) / total;
                    c.a = Mathf.Clamp01(total);
                    vignette.color = c;
                }
            }

            // ---- speed lines while fever is on
            if (linesRoot != null)
            {
                bool on = feverK > .01f;
                if (linesRoot.gameObject.activeSelf != on) linesRoot.gameObject.SetActive(on);
                if (on)
                {
                    float w = canvasRect != null ? canvasRect.rect.width : 1600f;
                    foreach (SpeedLine line in lines)
                    {
                        Vector2 p = line.rt.anchoredPosition;
                        p.x -= line.speed * dt * feverK;
                        if (p.x < -w * .5f - line.len) RespawnLine(line, false);
                        else line.rt.anchoredPosition = p;
                        line.image.color = new Color(1f, .85f, .55f, feverK * .22f);
                    }
                }
            }

            // ---- electric sparks around the capacitor while charging
            if (charging && hasCapacitor && electric != null)
            {
                electricAcc += (10f + energy * 55f + danger * 70f) * dt;
                Color c = Color.Lerp(new Color(.55f, .9f, 1f), new Color(1f, .55f, .2f), Mathf.Clamp01(danger * 1.5f + (energy > .98f ? .4f : 0f)));
                while (electricAcc >= 1f)
                {
                    electricAcc -= 1f;
                    Vector3 p = capacitorPos + new Vector3(Random.Range(-.35f, .35f), Random.Range(-.1f, .9f), -.8f);
                    Vector3 v = new Vector3(Random.Range(-2.2f, 2.2f), Random.Range(1f, 3.5f), 0f);
                    Emit(electric, p, v, c, Random.Range(.06f, .12f), Random.Range(.18f, .35f));
                }
            }
            else electricAcc = 0f;

            // ---- camera punch (zoom in a little on heavy hits)
            punch = Mathf.MoveTowards(punch, 0f, dt * 4.5f);
            if (cam != null && cameraPunchEnabled)
            {
                float k = punch * punch;
                if (cam.orthographic) cam.orthographicSize = baseOrtho * (1f - .022f * k);
                else cam.fieldOfView = baseFov * (1f - .03f * k);
            }
        }
    }
}
