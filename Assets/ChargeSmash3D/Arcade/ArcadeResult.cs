using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  RESULT POPUP (end of a 120 s run)
    //
    //  * "HET GIO!" panel, the score counts up with ticks, then lands with a punch.
    //  * Beating the record: "NEW HIGH SCORE!" slams in, sunburst rays, flash, UI confetti rain, fanfare.
    //  * Buttons: CHOI LAI (replay) and VE MENU. Keys: Left / Right + Enter, R = replay, Esc = menu (Esc is handled by the game).
    //  Built from code like the menu, drawn on its own overlay canvas.
    // ======================================================================================
    public sealed class ArcadeResult : MonoBehaviour
    {
        private sealed class Btn
        {
            public RectTransform rt;
            public Image border, fill;
            public Text label;
            public System.Action click;
            public float hover;
            public bool primary;
        }

        private sealed class Piece
        {
            public RectTransform rt;
            public Image img;
            public Vector2 pos, vel;
            public float rot, spin, phase, gravity;
            public bool on;
        }

        private static readonly Vector2 C = new Vector2(.5f, .5f);
        private static readonly Color[] Palette =
        {
            new Color(1f, .83f, .25f), new Color(1f, .45f, .25f), new Color(.45f, .9f, 1f),
            new Color(.68f, 1f, .46f), new Color(1f, .5f, .85f), Color.white
        };

        private const float CountStart = .45f, CountLen = 1.3f, ButtonsAt = .9f;
        private static readonly Vector2 ScorePos = new Vector2(0f, 112f);

        private ArcadeGame game;
        private Font font;
        private Canvas canvas;
        private CanvasGroup group, buttonsGroup;
        private RectTransform canvasRect, panel, rayRoot, confettiRoot;
        private Image dim, flash, border;
        private Text titleText, scoreLabel, scoreText, badgeText, statsText, bestText;
        private readonly List<Btn> buttons = new List<Btn>();
        private readonly List<Image> rays = new List<Image>();
        private readonly List<Piece> pieces = new List<Piece>();

        private bool visible, landed, isNew;
        private float t, landedT, punch, tickTimer, flashAlpha, rainDebt;
        private int score, previous, selected;
        private Vector2 lastPointer;

        public bool IsOpen => visible;

        // ================================================================ setup
        public void Init(ArcadeGame g, Font f)
        {
            game = g;
            font = f;

            GameObject go = new GameObject("Arcade Result", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 110;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = .5f;
            group = go.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            canvasRect = (RectTransform)go.transform;

            dim = ArcadeUi.Fill(ArcadeUi.Stretch(canvasRect, "Dim"), new Color(0f, 0f, 0f, .62f));

            RectTransform inner;
            panel = ArcadeUi.Frame(canvasRect, "Panel", C, Vector2.zero, new Vector2(820f, 640f), out inner);
            border = panel.GetComponent<Image>();

            // sunburst behind the score (only for a new record), clipped to the panel
            RectTransform mask = ArcadeUi.Stretch(panel, "Rays");
            mask.offsetMin = new Vector2(3f, 3f);
            mask.offsetMax = new Vector2(-3f, -3f);
            mask.gameObject.AddComponent<RectMask2D>();
            rayRoot = ArcadeUi.Rect(mask, "Ray Root", C, C, ScorePos, Vector2.zero);
            for (int i = 0; i < 10; i++)
            {
                RectTransform ray = ArcadeUi.Rect(rayRoot, "Ray", C, C, Vector2.zero, new Vector2(28f, 820f));
                ray.localRotation = Quaternion.Euler(0f, 0f, i * 18f);
                rays.Add(ArcadeUi.Fill(ray, new Color(1f, .8f, .25f, 0f)));
            }

            titleText = ArcadeUi.Label(panel, "Title", C, new Vector2(0f, 262f), new Vector2(760f, 80f), 64,
                TextAnchor.MiddleCenter, ArcadeUi.GoldText, font, true);
            titleText.text = "HẾT GIỜ!";
            scoreLabel = ArcadeUi.Label(panel, "Score label", C, new Vector2(0f, 196f), new Vector2(400f, 36f), 28,
                TextAnchor.MiddleCenter, ArcadeUi.Cream, font, true);
            scoreLabel.text = "ĐIỂM CỦA BẠN";
            scoreText = ArcadeUi.Label(panel, "Score", C, ScorePos, new Vector2(780f, 150f), 124,
                TextAnchor.MiddleCenter, Color.white, font, true);
            Outline so = scoreText.GetComponent<Outline>();
            so.effectDistance = new Vector2(3f, -3f);
            so.effectColor = new Color(.25f, .08f, 0f, .95f);

            badgeText = ArcadeUi.Label(panel, "Badge", C, new Vector2(0f, 18f), new Vector2(780f, 90f), 60,
                TextAnchor.MiddleCenter, ArcadeUi.Gold, font, true);
            Outline bo = badgeText.GetComponent<Outline>();
            bo.effectDistance = new Vector2(3f, -3f);
            bo.effectColor = new Color(.3f, .1f, 0f, .95f);

            statsText = ArcadeUi.Label(panel, "Stats", C, new Vector2(0f, -66f), new Vector2(790f, 40f), 26,
                TextAnchor.MiddleCenter, Color.white, font, true);
            bestText = ArcadeUi.Label(panel, "Best", C, new Vector2(0f, -114f), new Vector2(790f, 40f), 27,
                TextAnchor.MiddleCenter, ArcadeUi.Cream, font, true);

            RectTransform btnRoot = ArcadeUi.Stretch(panel, "Buttons");
            buttonsGroup = btnRoot.gameObject.AddComponent<CanvasGroup>();
            buttons.Add(MakeBtn(btnRoot, "CHƠI LẠI", new Vector2(-190f, -222f), new Vector2(340f, 82f), 40, true, Replay));
            buttons.Add(MakeBtn(btnRoot, "VỀ MENU", new Vector2(190f, -222f), new Vector2(340f, 82f), 36, false, ToMenu));
            Text hint = ArcadeUi.Label(btnRoot, "Hint", C, new Vector2(0f, -292f), new Vector2(790f, 24f), 18,
                TextAnchor.MiddleCenter, new Color(.8f, .9f, 1f, .75f), font, true);
            hint.text = "← →: ĐỔI NÚT   •   ENTER: CHỌN   •   R: CHƠI LẠI   •   ESC: VỀ MENU";

            // full-screen flash + confetti sit on top of everything
            flash = ArcadeUi.Fill(ArcadeUi.Stretch(canvasRect, "Flash"), new Color(1f, 1f, 1f, 0f));
            confettiRoot = ArcadeUi.Stretch(canvasRect, "Confetti");
            for (int i = 0; i < 150; i++)
            {
                RectTransform rt = ArcadeUi.Rect(confettiRoot, "Piece", C, C, Vector2.zero, new Vector2(14f, 9f));
                Image img = ArcadeUi.Fill(rt, Color.white);
                rt.gameObject.SetActive(false);
                pieces.Add(new Piece { rt = rt, img = img });
            }

            canvas.enabled = false;
        }

        private Btn MakeBtn(Transform parent, string text, Vector2 pos, Vector2 size, int fontSize, bool primary, System.Action click)
        {
            RectTransform rt = ArcadeUi.Rect(parent, "Btn " + text, C, C, pos, size);
            Image b = ArcadeUi.Fill(rt, ArcadeUi.Gold);
            RectTransform inner = ArcadeUi.Stretch(rt, "Fill");
            inner.offsetMin = new Vector2(3f, 3f);
            inner.offsetMax = new Vector2(-3f, -3f);
            Image fill = ArcadeUi.Fill(inner, primary ? new Color(1f, .72f, .2f, .95f) : ArcadeUi.Panel);
            Text label = ArcadeUi.StretchLabel(inner, "Label", fontSize, TextAnchor.MiddleCenter,
                primary ? new Color(.1f, .07f, .02f) : Color.white, font, !primary);
            label.text = text;
            return new Btn { rt = rt, border = b, fill = fill, label = label, click = click, primary = primary };
        }

        // ================================================================ show / hide
        public void Show(int finalScore, int previousHigh, bool newHigh, int maxCombo, int smashed, int dodges)
        {
            score = finalScore;
            previous = previousHigh;
            isNew = newHigh && finalScore > 0;
            t = 0f;
            landed = false;
            landedT = 0f;
            punch = 0f;
            tickTimer = 0f;
            flashAlpha = 0f;
            rainDebt = 0f;
            selected = 0;
            lastPointer = PointerPos();
            visible = true;
            canvas.enabled = true;
            group.alpha = 0f;
            buttonsGroup.alpha = 0f;
            foreach (Piece p in pieces) { p.on = false; p.rt.gameObject.SetActive(false); }
            rayRoot.gameObject.SetActive(false);

            titleText.text = "HẾT GIỜ!";
            scoreText.text = "0";
            scoreText.color = Color.white;
            badgeText.text = "";
            badgeText.rectTransform.localScale = Vector3.one;
            badgeText.rectTransform.localRotation = Quaternion.identity;
            statsText.text = "COMBO CAO NHẤT  <color=#FFD966>" + maxCombo + "</color>      ĐẬP VỠ  <color=#FFD966>" + smashed +
                             "</color>      NÉ PIN NỔ  <color=#FFD966>" + dodges + "</color>";
            if (isNew)
                bestText.text = previousHigh > 0 ? "KỶ LỤC CŨ  " + Fmt(previousHigh) : "KỶ LỤC ĐẦU TIÊN CỦA BẠN!";
            else
            {
                int best = Mathf.Max(previousHigh, 0);
                int gap = best - finalScore;
                bestText.text = best > 0 ? "KỶ LỤC  " + Fmt(best) + (gap > 0 ? "      CÒN THIẾU  <color=#FFD966>" + Fmt(gap) + "</color>  ĐIỂM" : "") : "";
            }
            border.color = ArcadeUi.Gold;
            for (int i = 0; i < buttons.Count; i++) buttons[i].hover = 0f;
        }

        public void Hide()
        {
            visible = false;
            if (canvas != null) canvas.enabled = false;
        }

        private static string Fmt(int v) { return v.ToString("N0", CultureInfo.InvariantCulture); }

        // ================================================================ actions
        private void Replay()
        {
            visible = false;
            canvas.enabled = false;
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiStart);
            game.RestartRound();
        }

        private void ToMenu()
        {
            visible = false;
            canvas.enabled = false;
            game.ReturnToMenu();
        }

        private void Activate(Btn b)
        {
            if (b == null || b.click == null) return;
            ArcadeAudio.PlayUi(b.primary ? ArcadeAudio.Id.UiClick : ArcadeAudio.Id.UiClick);
            b.click();
        }

        // ================================================================ per frame
        private void Update()
        {
            if (!visible) return;
            float dt = Time.unscaledDeltaTime;
            t += dt;
            group.alpha = Mathf.Clamp01(t / .22f);
            float pop = EaseOutBack(Mathf.Clamp01((t - .02f) / .4f));
            float ps = Mathf.Lerp(.82f, 1f, pop);
            panel.localScale = new Vector3(ps, ps, 1f);

            // ---- score count-up
            float cp = Mathf.Clamp01((t - CountStart) / CountLen);
            float eased = 1f - Mathf.Pow(1f - cp, 3f);
            if (!landed) scoreText.text = Fmt(Mathf.RoundToInt(score * eased));
            if (cp > 0f && cp < 1f)
            {
                tickTimer -= dt;
                if (tickTimer <= 0f)
                {
                    tickTimer = .055f;
                    PlayAt(ArcadeAudio.Id.CountTick, .32f, .85f + cp * .9f);
                }
            }
            if (!landed && cp >= 1f) Land();

            if (landed)
            {
                punch = Mathf.MoveTowards(punch, 0f, dt * 3.2f);
                float s = 1f + .3f * punch * punch;
                scoreText.rectTransform.localScale = new Vector3(s, s, 1f);
                scoreText.text = Fmt(score);
                scoreText.color = isNew
                    ? Color.Lerp(ArcadeUi.Gold, Color.white, .5f + .5f * Mathf.Sin(t * 8f))
                    : Color.Lerp(Color.white, ArcadeUi.GoldText, Mathf.Clamp01((t - landedT) * 3f));
                UpdateBadge();
            }

            // ---- record effects
            if (isNew && landed)
            {
                float u = t - landedT;
                rayRoot.gameObject.SetActive(true);
                rayRoot.localRotation = Quaternion.Euler(0f, 0f, t * 18f);
                float ra = Mathf.Clamp01(u / .5f) * .13f;
                for (int i = 0; i < rays.Count; i++) rays[i].color = new Color(1f, .8f, .25f, ra);
                border.color = Color.Lerp(ArcadeUi.Gold, Color.white, .5f + .5f * Mathf.Sin(t * 8f));

                if (u < 6f)
                {
                    rainDebt += dt * Mathf.Lerp(34f, 8f, Mathf.Clamp01(u / 6f));
                    while (rainDebt >= 1f)
                    {
                        rainDebt -= 1f;
                        Vector2 size = canvasRect.rect.size;
                        Spawn(new Vector2(Random.Range(-size.x * .5f, size.x * .5f), size.y * .5f + 20f),
                            new Vector2(Random.Range(-50f, 50f), Random.Range(-260f, -120f)), 160f);
                    }
                }
            }
            UpdatePieces(dt);
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, dt * 1.6f);
            flash.color = new Color(1f, .97f, .85f, flashAlpha);

            // ---- buttons + input
            buttonsGroup.alpha = Mathf.Clamp01((t - ButtonsAt) / .3f);
            UpdateInput(dt, cp);
            AnimateButtons(dt);
        }

        private void Land()
        {
            landed = true;
            landedT = t;
            punch = 1f;
            if (isNew)
            {
                flashAlpha = .6f;
                PlayAt(ArcadeAudio.Id.Go, .95f, 1f);
                PlayAt(ArcadeAudio.Id.Milestone, .9f, 1.1f);
                Vector2 size = canvasRect.rect.size;
                for (int i = 0; i < 45; i++)
                {
                    Spawn(new Vector2(-size.x * .5f + 20f, -size.y * .5f + 20f),
                        new Vector2(Random.Range(250f, 800f), Random.Range(800f, 1500f)), 1300f);
                    Spawn(new Vector2(size.x * .5f - 20f, -size.y * .5f + 20f),
                        new Vector2(Random.Range(-800f, -250f), Random.Range(800f, 1500f)), 1300f);
                }
                for (int i = 0; i < 30; i++)
                    Spawn(new Vector2(Random.Range(-size.x * .5f, size.x * .5f), size.y * .5f + 20f),
                        new Vector2(Random.Range(-80f, 80f), Random.Range(-300f, -100f)), 200f);
            }
            else PlayAt(ArcadeAudio.Id.Milestone, .65f, 1f);

            if (!isNew)
            {
                float ratio = previous > 0 ? (float)score / previous : 0f;
                badgeText.text = ratio >= .85f ? "SUÝT NỮA RỒI!" : (ratio >= .5f ? "KHÁ LẮM!" : "CỐ LÊN!");
                badgeText.fontSize = 46;
                badgeText.color = ArcadeUi.GoldText;
            }
            else
            {
                badgeText.text = "NEW HIGH SCORE!";
                badgeText.fontSize = 62;
            }
        }

        private void UpdateBadge()
        {
            float u = t - landedT;
            if (isNew)
            {
                float k = Mathf.Lerp(3f, 1f, EaseOutBack(Mathf.Clamp01(u / .45f)));
                float s = k * (1f + .06f * Mathf.Sin(t * 7f));
                badgeText.rectTransform.localScale = new Vector3(s, s, 1f);
                badgeText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 3f * Mathf.Sin(t * 4f));
                badgeText.color = Color.Lerp(ArcadeUi.Gold, Color.white, .5f + .5f * Mathf.Sin(t * 9f));
            }
            else
            {
                float k = Mathf.Lerp(.6f, 1f, EaseOutBack(Mathf.Clamp01(u / .35f)));
                badgeText.rectTransform.localScale = new Vector3(k, k, 1f);
            }
        }

        private void UpdateInput(float dt, float cp)
        {
            Vector2 pointer = PointerPos();
            bool moved = (pointer - lastPointer).sqrMagnitude > 4f;
            lastPointer = pointer;
            int hover = HoverIndex(pointer);
            int prevSel = selected;
            if (t > ButtonsAt)
            {
                if (moved && hover >= 0) selected = hover;
                if (LeftPressed() || RightPressed() || UpPressed() || DownPressed()) selected = (selected + 1) % buttons.Count;
                if (selected != prevSel) ArcadeAudio.PlayUi(ArcadeAudio.Id.UiHover);
            }

            if (ConfirmPressed() && cp < 1f) { t = CountStart + CountLen; return; } // skip the count-up
            if (t <= ButtonsAt) return;
            if (PointerClicked() && hover >= 0) { selected = hover; Activate(buttons[hover]); return; }
            if (RPressed()) { Activate(buttons[0]); return; }
            if (ConfirmPressed()) Activate(buttons[Mathf.Clamp(selected, 0, buttons.Count - 1)]);
        }

        private int HoverIndex(Vector2 pointer)
        {
            for (int i = 0; i < buttons.Count; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(buttons[i].rt, pointer, null)) return i;
            return -1;
        }

        private void AnimateButtons(float dt)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                Btn b = buttons[i];
                b.hover = Mathf.MoveTowards(b.hover, i == selected ? 1f : 0f, dt * 9f);
                Color baseFill = b.primary ? new Color(1f, .72f, .2f, .95f) : ArcadeUi.Panel;
                Color hotFill = b.primary ? new Color(1f, .84f, .42f, 1f) : new Color(.18f, .13f, .05f, .96f);
                b.fill.color = Color.Lerp(baseFill, hotFill, b.hover);
                b.border.color = Color.Lerp(ArcadeUi.Gold, Color.white, b.hover * .55f);
                float s = 1f + .06f * b.hover;
                b.rt.localScale = new Vector3(s, s, 1f);
                if (!b.primary) b.label.color = Color.Lerp(Color.white, ArcadeUi.GoldText, b.hover);
            }
        }

        // ================================================================ confetti
        private void Spawn(Vector2 pos, Vector2 vel, float gravity)
        {
            Piece p = null;
            for (int i = 0; i < pieces.Count; i++)
                if (!pieces[i].on) { p = pieces[i]; break; }
            if (p == null) return;
            p.on = true;
            p.pos = pos;
            p.vel = vel;
            p.gravity = gravity;
            p.rot = Random.Range(0f, 360f);
            p.spin = Random.Range(-420f, 420f);
            p.phase = Random.Range(0f, 6.28f);
            p.img.color = Palette[Random.Range(0, Palette.Length)];
            p.rt.sizeDelta = new Vector2(Random.Range(10f, 20f), Random.Range(7f, 13f));
            p.rt.gameObject.SetActive(true);
        }

        private void UpdatePieces(float dt)
        {
            float bottom = -canvasRect.rect.height * .5f - 40f;
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece p = pieces[i];
                if (!p.on) continue;
                p.vel.y = Mathf.Max(-430f, p.vel.y - p.gravity * dt);
                p.vel.x *= 1f - Mathf.Min(1f, dt * .9f);
                p.pos += p.vel * dt;
                p.pos.x += Mathf.Sin(t * 3f + p.phase) * 45f * dt;
                p.rot += p.spin * dt;
                if (p.pos.y < bottom) { p.on = false; p.rt.gameObject.SetActive(false); continue; }
                p.rt.anchoredPosition = p.pos;
                p.rt.localRotation = Quaternion.Euler(0f, 0f, p.rot);
                p.rt.localScale = new Vector3(1f, .3f + .7f * Mathf.Abs(Mathf.Cos(t * 8f + p.phase)), 1f);
            }
        }

        // ================================================================ helpers
        private static void PlayAt(ArcadeAudio.Id id, float volume, float pitch)
        {
            ArcadeAudio a = ArcadeAudio.Instance;
            if (a != null && a.Ready) a.Play(id, volume, pitch, 0f);
        }

        private static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = x - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        private static Vector2 PointerPos()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-9999f, -9999f);
#else
            return Input.mousePosition;
#endif
        }

        private static bool PointerClicked()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        private static bool Pressed(KeyCode legacy
#if ENABLE_INPUT_SYSTEM
            , Key key
#endif
        )
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
#else
            return Input.GetKeyDown(legacy);
#endif
        }

        private static bool LeftPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(KeyCode.LeftArrow, Key.LeftArrow) || Pressed(KeyCode.A, Key.A);
#else
            return Pressed(KeyCode.LeftArrow) || Pressed(KeyCode.A);
#endif
        }

        private static bool RightPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(KeyCode.RightArrow, Key.RightArrow) || Pressed(KeyCode.D, Key.D);
#else
            return Pressed(KeyCode.RightArrow) || Pressed(KeyCode.D);
#endif
        }

        private static bool UpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(KeyCode.UpArrow, Key.UpArrow);
#else
            return Pressed(KeyCode.UpArrow);
#endif
        }

        private static bool DownPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(KeyCode.DownArrow, Key.DownArrow);
#else
            return Pressed(KeyCode.DownArrow);
#endif
        }

        private static bool RPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(KeyCode.R, Key.R);
#else
            return Pressed(KeyCode.R);
#endif
        }

        private static bool ConfirmPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Pressed(KeyCode.Return, Key.Enter) || Pressed(KeyCode.KeypadEnter, Key.NumpadEnter) || Pressed(KeyCode.Space, Key.Space);
#else
            return Pressed(KeyCode.Return) || Pressed(KeyCode.KeypadEnter) || Pressed(KeyCode.Space);
#endif
        }
    }
}
