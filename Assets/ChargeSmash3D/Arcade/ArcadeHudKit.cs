using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  HUD KIT - the "Industrial Arcade / HUD Kit" page of the Figma file, as Unity UI.
    //  Sprites (exported from Figma at 2x, text layers removed) live in Resources/Arcade/UI,
    //  fonts (Barlow Condensed, Chakra Petch, Barlow - SIL OFL) in Resources/Arcade/Fonts.
    //  Canvases built with this kit use a 1920 x 1080 reference = Figma 1440 x 810 x 4/3.
    // ======================================================================================
    public static class ArcadeHudKit
    {
        // ---- Figma "03 Color & type" ----
        public static readonly Color Steel = Hex(0x3D4440);
        public static readonly Color Copper = Hex(0x795037);
        public static readonly Color Cream = Hex(0xF5DFBA);
        public static readonly Color Amber = Hex(0xFFCB37);
        public static readonly Color Active = Hex(0xFFED81);
        public static readonly Color Green = Hex(0xA5E77B);
        public static readonly Color Red = Hex(0xF07852);
        public static readonly Color Panel = Hex(0x332B25);
        public static readonly Color LabelGrey = Hex(0xCDBFA6);

        /// <summary>Canvas units per Figma pixel (1920 / 1440).</summary>
        public const float F = 4f / 3f;
        /// <summary>The sprites are 2x exports: 1 sprite pixel = F / 2 canvas units.</summary>
        public const float SpriteUnit = F / 2f;

        public static Color Hex(int rgb, float a = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private static Font display, value, label, body;

        public static Sprite Sprite(string name)
        {
            if (sprites.TryGetValue(name, out Sprite s) && s != null) return s;
            s = Resources.Load<Sprite>("Arcade/UI/" + name);
            sprites[name] = s;
            return s;
        }

        private static Font LoadFont(ref Font cache, string name)
        {
            if (cache == null) cache = Resources.Load<Font>("Arcade/Fonts/" + name);
            if (cache == null) cache = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return cache;
        }

        /// <summary>Barlow Condensed ExtraBold - headlines ("BẮT ĐẦU!", "HOÀN THÀNH!").</summary>
        public static Font Display => LoadFont(ref display, "BarlowCondensed-ExtraBold");
        /// <summary>Barlow Condensed Bold - numbers on the meters.</summary>
        public static Font Value => LoadFont(ref value, "BarlowCondensed-Bold");
        /// <summary>Chakra Petch Bold - small caps labels ("SCORE", "MỤC TIÊU").</summary>
        public static Font Label => LoadFont(ref label, "ChakraPetch-Bold");
        /// <summary>Barlow SemiBold - sentences (tutorial captions, sub lines).</summary>
        public static Font Body => LoadFont(ref body, "Barlow-SemiBold");

        // ---------------------------------------------------------------- canvas & primitives
        public static Canvas MakeCanvas(string name, int sortingOrder)
        {
            GameObject old = GameObject.Find(name);
            if (old != null) Object.Destroy(old);
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            Canvas c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = sortingOrder;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            CanvasGroup g = go.GetComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            g.interactable = false;
            return c;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name, float pad = 0f)
        {
            RectTransform rt = Rect(parent, name, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
            return rt;
        }

        /// <summary>A sliced Figma sprite (falls back to a flat panel colour if the sprite is missing).</summary>
        public static Image SpriteImage(RectTransform rt, string sprite, Color fallback)
        {
            Image img = rt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            Sprite s = Sprite(sprite);
            if (s != null)
            {
                img.sprite = s;
                bool sliced = s.border.sqrMagnitude > 0f;
                img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = 1f / SpriteUnit; // borders keep their Figma size
                img.preserveAspect = !sliced;
            }
            else img.color = fallback;
            return img;
        }

        /// <summary>Native size of a 2x Figma sprite in canvas units.</summary>
        public static Vector2 NativeSize(string sprite, Vector2 fallback)
        {
            Sprite s = Sprite(sprite);
            return s != null ? s.rect.size * SpriteUnit : fallback;
        }

        public static Image Fill(RectTransform rt, Color color)
        {
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text Text(Transform parent, string name, Font font, int size, Color color, TextAnchor align,
                                Vector2 anchor, Vector2 pos, Vector2 box, bool shadow = true)
        {
            RectTransform rt = Rect(parent, name, anchor, anchor, pos, box);
            Text t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.lineSpacing = .95f;
            if (shadow)
            {
                Shadow sh = rt.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, .55f);
                sh.effectDistance = new Vector2(0f, -2.5f);
            }
            return t;
        }

        public static Text StretchText(Transform parent, string name, Font font, int size, Color color, TextAnchor align,
                                       Vector2 offsetMin, Vector2 offsetMax, bool shadow = true)
        {
            Text t = Text(parent, name, font, size, color, align, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, shadow);
            RectTransform rt = t.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return t;
        }

        /// <summary>Keeps a one-line label inside maxWidth by lowering its font size (never raising it).</summary>
        public static void FitWidth(Text t, float maxWidth)
        {
            if (t == null || maxWidth <= 0f) return;
            int guard = 0;
            while (t.fontSize > 14 && t.preferredWidth > maxWidth && guard++ < 40) t.fontSize -= 1;
        }

        public static void Glow(Text t, Color c, float size = 3f)
        {
            Outline o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(c.r, c.g, c.b, .35f);
            o.effectDistance = new Vector2(size, -size);
        }

        // ---------------------------------------------------------------- Figma components
        /// <summary>"Meter / Score · Timer · Combo": cast-metal frame, label on top, big value below.</summary>
        public sealed class Meter
        {
            public RectTransform root;
            public Image frame, lineMask;
            public Text label, value;
            public float progress = 1f;

            /// <summary>0..1: how much of the amber power line at the bottom is lit.</summary>
            public void SetProgress(float p)
            {
                progress = Mathf.Clamp01(p);
                if (lineMask == null) return;
                RectTransform m = lineMask.rectTransform;
                float w = root.rect.width;
                float start = 54f * SpriteUnit, end = w - 54f * SpriteUnit;
                float x1 = Mathf.Lerp(start, end, progress);
                m.anchoredPosition = new Vector2(x1, m.anchoredPosition.y);
                m.sizeDelta = new Vector2(Mathf.Max(0f, end - x1), m.sizeDelta.y);
            }
        }

        public static Meter MakeMeter(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, float figmaWidth, string labelText, bool critical = false)
        {
            Vector2 native = NativeSize("ui_meter", new Vector2(403f, 176f));
            float w = native.x - 376f + figmaWidth * F; // 20 px shadow padding on each side (2x sprite)
            Meter m = new Meter();
            m.root = Rect(parent, name, anchor, pivot, pos, new Vector2(w, native.y));
            m.frame = SpriteImage(m.root, critical ? "ui_meter_critical" : "ui_meter", Panel);
            // dark cover over the unlit part of the power line (bottom of the frame), see EnableProgress
            RectTransform mask = Rect(m.root, "Line mask", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            m.lineMask = Fill(mask, Hex(0x2B2420));
            m.lineMask.gameObject.SetActive(false);
            // "Inset meter face": 12 Figma px inside the frame, plus the shadow padding of the export
            RectTransform face = Rect(m.root, "Readout", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = new Vector2(46f * SpriteUnit, 60f * SpriteUnit);
            face.offsetMax = new Vector2(-46f * SpriteUnit, -36f * SpriteUnit);
            m.label = Text(face, "Label", Label, 21, Amber, TextAnchor.UpperCenter, new Vector2(.5f, 1f), new Vector2(0f, -4f), new Vector2(w - 76f, 30f), false);
            m.label.text = labelText;
            m.value = Text(face, "Value", Value, 58, Cream, TextAnchor.LowerCenter, new Vector2(.5f, 0f), new Vector2(0f, -2f), new Vector2(w - 76f, 70f));
            return m;
        }

        /// <summary>Uses the power line as a progress bar (score meter).</summary>
        public static void EnableProgress(Meter m)
        {
            if (m.lineMask == null) return;
            RectTransform mask = m.lineMask.rectTransform;
            mask.anchorMin = mask.anchorMax = Vector2.zero;
            mask.pivot = Vector2.zero;
            mask.anchoredPosition = new Vector2(54f * SpriteUnit, 44f * SpriteUnit);
            mask.sizeDelta = new Vector2(0f, 10f * SpriteUnit);
            m.lineMask.gameObject.SetActive(true);
            m.SetProgress(0f);
        }

        /// <summary>"Objective / Category target": sticker on the left, "MỤC TIÊU 4/15" on the right.</summary>
        public sealed class ObjectiveCard
        {
            public string title;
            public RectTransform root;
            public Image icon;
            public Text label, progress;
            public Image check;
            public float pulse;
        }

        public static string IconFor(ArcadeObjectType type, bool apples)
        {
            switch (type)
            {
                case ArcadeObjectType.Soft: return apples ? "icon_apple" : "icon_fruits";
                case ArcadeObjectType.Medium: return "icon_cans";
                case ArcadeObjectType.Frenzy: return "icon_fever";
                case ArcadeObjectType.Freeze: return "icon_freeze";
                case ArcadeObjectType.Hazard: return "icon_bomb";
                default: return "icon_gems";
            }
        }

        public static ObjectiveCard MakeObjectiveCard(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, ArcadeObjective objective, bool apples)
        {
            Vector2 native = NativeSize("ui_objective_card", new Vector2(397f, 136f)); // 282 x 86 Figma + shadow
            ObjectiveCard c = new ObjectiveCard();
            c.root = Rect(parent, name, anchor, pivot, pos, native);
            SpriteImage(c.root, "ui_objective_card", Panel);
            // the card art is 298 x 102 (Figma 282 x 86 plus shadow): sticker left of the separator, readout right of it
            RectTransform ic = Rect(c.root, "Icon", new Vector2(0f, .5f), new Vector2(.5f, .5f), new Vector2(native.x * .2f, native.y * .03f), new Vector2(native.x * .3f, native.y * .66f));
            bool comboGoal = objective.kind == ArcadeObjectiveKind.Combo;
            c.icon = SpriteImage(ic, IconFor(objective.type, apples), Amber);
            if (comboGoal) { c.icon.sprite = Star(); c.icon.color = Amber; }
            c.icon.preserveAspect = true;
            c.icon.type = Image.Type.Simple;
            c.label = Text(c.root, "Label", Label, 19, LabelGrey, TextAnchor.UpperRight, new Vector2(1f, 1f), new Vector2(-30f, -22f), new Vector2(220f, 26f), false);
            c.label.rectTransform.pivot = new Vector2(1f, 1f);
            c.title = objective.kind == ArcadeObjectiveKind.Dodge ? "NÉ PIN NỔ" : (comboGoal ? "COMBO" : "ĐẬP");
            c.label.text = c.title;
            c.progress = Text(c.root, "Progress", Value, 50, Cream, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-30f, 26f), new Vector2(230f, 56f));
            c.progress.rectTransform.pivot = new Vector2(1f, 0f);
            c.progress.text = "0/0";
            return c;
        }

        /// <summary>"Feedback / Ready · Perfect · Miss": dark backing, coloured stripe, headline and a short line.</summary>
        public sealed class Banner
        {
            public RectTransform root;
            public CanvasGroup group;
            public Image stripe;
            public Text headline, subline;
        }

        public static Banner MakeBanner(Transform parent, string name, Vector2 anchor, Vector2 pos, float figmaWidth = 412f, float figmaHeight = 140f)
        {
            Banner b = new Banner();
            b.root = Rect(parent, name, anchor, new Vector2(.5f, .5f), pos, new Vector2(figmaWidth * F, figmaHeight * F));
            b.group = b.root.gameObject.AddComponent<CanvasGroup>();
            b.group.blocksRaycasts = false;
            SpriteImage(b.root, "ui_feedback_panel", Panel);
            RectTransform stripe = Rect(b.root, "Indicator stripe", new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(22f * F, 0f), new Vector2(5f * F, figmaHeight * .64f * F));
            b.stripe = Fill(stripe, Amber);
            b.headline = StretchText(b.root, "Headline", Display, 70, Amber, TextAnchor.MiddleCenter, new Vector2(40f, figmaHeight * F * .32f), new Vector2(-20f, -6f));
            Glow(b.headline, Amber, 2.5f);
            b.subline = StretchText(b.root, "Subline", Body, 27, Cream, TextAnchor.MiddleCenter, new Vector2(40f, 14f), new Vector2(-20f, -figmaHeight * F * .64f), false);
            return b;
        }

        /// <summary>"Menu / Mechanical key" button (selected = olive face + amber rim, default = steel face).</summary>
        public sealed class KeyButton
        {
            public RectTransform root;
            public Image image;
            public Text label;
            public System.Action click;
            public float hover;
            public bool locked;
        }

        public const float KeyFaceSide = 58f * SpriteUnit, KeyFaceBottom = 70f * SpriteUnit, KeyFaceTop = 44f * SpriteUnit;
        /// <summary>Smallest key height that still leaves a readable face (the Figma key is ~125 high here).</summary>
        public const float KeyMinHeight = 112f;

        public static KeyButton MakeKeyButton(Transform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, System.Action click)
        {
            KeyButton k = new KeyButton();
            k.root = Rect(parent, name, anchor, new Vector2(.5f, .5f), pos, new Vector2(size.x, Mathf.Max(size.y, KeyMinHeight)));
            k.image = SpriteImage(k.root, "ui_btn_default", Steel);
            // the label sits on the key face only (58 / 70 / 44 sprite px in from the sides / bottom / top)
            k.label = StretchText(k.root, "Label", Value, fontSize, Cream, TextAnchor.MiddleCenter,
                new Vector2(KeyFaceSide, KeyFaceBottom), new Vector2(-KeyFaceSide, -KeyFaceTop));
            k.label.text = text;
            FitWidth(k.label, k.root.sizeDelta.x - 2f * KeyFaceSide - 20f);
            k.click = click;
            return k;
        }

        public static void AnimateKey(KeyButton k, bool selected, float dt)
        {
            k.hover = Mathf.MoveTowards(k.hover, selected ? 1f : 0f, dt * 9f);
            Sprite want = Sprite(k.hover > .5f ? "ui_btn_selected" : "ui_btn_default");
            if (want != null && k.image.sprite != want) k.image.sprite = want;
            float s = 1f + .05f * k.hover;
            k.root.localScale = new Vector3(s, s, 1f);
            Color baseC = k.locked ? new Color(Cream.r, Cream.g, Cream.b, .4f) : Cream;
            k.label.color = Color.Lerp(baseC, Active, k.hover);
            k.image.color = k.locked ? new Color(.65f, .65f, .65f, 1f) : Color.white;
        }

        // ---------------------------------------------------------------- generated sprites
        private static Sprite star, softHole;

        /// <summary>5-point star (white, tint it), drawn once.</summary>
        public static Sprite Star()
        {
            if (star != null) return star;
            const int N = 128;
            Texture2D tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            Vector2[] pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f;
                float r = (i % 2 == 0 ? .48f : .2f) * N;
                pts[i] = new Vector2(N * .5f + Mathf.Cos(a) * r, N * .52f + Mathf.Sin(a) * r);
            }
            Color32[] px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                            if (Inside(pts, new Vector2(x + (sx + .5f) / 3f, y + (sy + .5f) / 3f))) hits++;
                    byte a = (byte)(hits * 255 / 9);
                    px[y * N + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            star = UnityEngine.Sprite.Create(tex, new UnityEngine.Rect(0, 0, N, N), new Vector2(.5f, .5f), 100f);
            return star;
        }

        private static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if (((poly[i].y > p.y) != (poly[j].y > p.y)) && (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                    c = !c;
            return c;
        }

        /// <summary>Black square with a soft transparent ellipse in the middle (spotlight hole).</summary>
        public static Sprite SoftHole()
        {
            if (softHole != null) return softHole;
            const int N = 256;
            Texture2D tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            Color32[] px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + .5f) / N * 2f - 1f, dy = (y + .5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.62f, .98f, d));
                    px[y * N + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            softHole = UnityEngine.Sprite.Create(tex, new UnityEngine.Rect(0, 0, N, N), new Vector2(.5f, .5f), 100f);
            return softHole;
        }

        // ---------------------------------------------------------------- input (new Input System or legacy)
        public static bool ContinuePressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;
            return (k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame)) ||
                   (m != null && m.leftButton.wasPressedThisFrame) ||
                   (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                   Input.GetKeyDown(KeyCode.RightArrow) || Input.GetMouseButtonDown(0);
#endif
        }

        public static bool KeyDown(string which)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            if (k == null) return false;
            switch (which)
            {
                case "left": return k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame;
                case "right": return k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame;
                case "up": return k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame;
                case "down": return k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame;
                case "confirm": return k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame;
                case "back": return k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame;
            }
            return false;
#else
            switch (which)
            {
                case "left": return Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A);
                case "right": return Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D);
                case "up": return Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W);
                case "down": return Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S);
                case "confirm": return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
                case "back": return Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace);
            }
            return false;
#endif
        }

        public static Vector2 PointerScreen()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-9999f, -9999f);
#else
            return Input.mousePosition;
#endif
        }

        public static bool PointerClicked()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        public static bool Hit(RectTransform rt, Vector2 screen) => rt != null && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null);
    }
}
