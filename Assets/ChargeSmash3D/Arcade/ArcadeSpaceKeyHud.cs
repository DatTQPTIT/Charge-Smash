using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  SPACE KEY HUD
    //  An on-screen SPACE key that is visible during gameplay only (ready / 3-2-1 countdown and play), never in the menu.
    //  - Key not pressed  -> "SpaceKey_Up"   (left picture of the sprite sheet)
    //  - Key pressed      -> "SpaceKey_Down" (right picture: glowing key + finger)
    //  The change between the two states is animated: a damped spring pushes the key down
    //  (squash + small drop, a little overshoot on press and on release) while the two pictures cross-fade.
    //  It lives on its own overlay canvas (very high sorting order) so no other UI can cover or remove it.
    // ======================================================================================
    public sealed class ArcadeSpaceKeyHud : MonoBehaviour
    {
        private const string RootName = "Space Key HUD Canvas";
        private const float Width = 420f;      // reference pixels (canvas scaler 1920 x 1080)
        private const float Margin = 30f;

        private ArcadeGame game;
        private RectTransform keyRect;
        private Image upImage;
        private Image downImage;
        private Canvas canvas;
        private CanvasGroup group;
        private float shown;       // 0 = hidden, 1 = fully visible (fades with the game state)

        private float spring;      // 0 = released, 1 = fully pressed (overshoots a little while moving)
        private float velocity;
        private bool wasHeld;
        private float punch;       // short extra "pop" on press / release, decays by itself

        /// <summary>Tutorial: hide the key while another object is being introduced.</summary>
        public static bool ForceHidden;
        /// <summary>Tutorial: the hand hovers over the key and taps it, to say "press here".</summary>
        public static bool HintPulse;
        /// <summary>Tutorial: extra scale while the key is the highlighted object.</summary>
        public static float Emphasis;
        public static RectTransform KeyRect { get; private set; }

        public static ArcadeSpaceKeyHud Ensure(ArcadeGame owner)
        {
            GameObject existing = GameObject.Find(RootName);
            if (existing != null)
            {
                ArcadeSpaceKeyHud old = existing.GetComponent<ArcadeSpaceKeyHud>();
                if (old != null) { old.game = owner; return old; }
                Destroy(existing);
            }

            Sprite up = Resources.Load<Sprite>("Arcade/SpaceKey_Up");
            Sprite down = Resources.Load<Sprite>("Arcade/SpaceKey_Down");
            if (up == null || down == null) return null;

            GameObject root = new GameObject(RootName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;

            ArcadeSpaceKeyHud hud = root.AddComponent<ArcadeSpaceKeyHud>();
            hud.game = owner;
            hud.canvas = canvas;
            hud.group = root.AddComponent<CanvasGroup>();
            hud.group.alpha = 0f;
            hud.group.interactable = false;
            hud.group.blocksRaycasts = false;
            canvas.enabled = false; // stays hidden until a run starts

            float height = Width * up.rect.height / up.rect.width;
            GameObject keyGo = new GameObject("Space Key", typeof(RectTransform));
            hud.keyRect = keyGo.GetComponent<RectTransform>();
            hud.keyRect.SetParent(root.transform, false);
            hud.keyRect.anchorMin = hud.keyRect.anchorMax = new Vector2(.5f, 0f); // bottom centre, under the conveyor belt
            hud.keyRect.pivot = new Vector2(.5f, 0f);
            hud.keyRect.sizeDelta = new Vector2(Width, height);
            hud.keyRect.anchoredPosition = new Vector2(0f, Margin);

            KeyRect = hud.keyRect;
            hud.upImage = MakeLayer(hud.keyRect, "Up", up);
            hud.downImage = MakeLayer(hud.keyRect, "Down", down);
            hud.downImage.color = new Color(1f, 1f, 1f, 0f);
            return hud;
        }

        private static Image MakeLayer(RectTransform parent, string name, Sprite sprite)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private bool IsHeld()
        {
#if ENABLE_INPUT_SYSTEM
            bool real = Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
            bool real = Input.GetKey(KeyCode.Space);
#endif
            return real || (game != null && game.debugChargeHeld);
        }

        private void Update()
        {
            if (keyRect == null) return;

            // Only shown while a run is on screen (ready / 3-2-1 countdown and play); hidden in the menu, tutorial and result screen.
            if (keyRect != null) KeyRect = keyRect;
            bool visible = game != null && !game.IsInMenu && !game.IsGameOver && !ForceHidden;
            shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, Time.unscaledDeltaTime * 6f);
            bool on = shown > .001f;
            if (canvas != null && canvas.enabled != on) canvas.enabled = on;
            if (group != null) group.alpha = shown;
            if (!on)
            {
                spring = velocity = punch = 0f;
                wasHeld = false;
                return;
            }
            bool held = IsHeld();
            if (held != wasHeld)
            {
                punch = held ? 1f : -.6f;     // press: pushes down hard, release: small hop up
                wasHeld = held;
            }

            // damped spring (slightly under-damped -> tiny overshoot), sub-stepped so it stays stable on slow frames
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            float target = held ? 1f : 0f;
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / .008f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float accel = 620f * (target - spring) - 30f * velocity;
                velocity += accel * h;
                spring += velocity * h;
            }
            punch = Mathf.MoveTowards(punch, 0f, dt * 5f);

            float press = Mathf.Clamp01(spring);
            float fadeDown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .55f, spring));
            float fadeUp = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, .85f, spring));
            if (HintPulse && !held)
            {
                // the hand taps the key on its own: a slow press-and-lift loop
                float tap = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(Time.unscaledTime * 1.6f, 1f));
                fadeDown = Mathf.Max(fadeDown, .25f + .75f * tap);
                fadeUp = 1f - fadeDown * .85f;
                press = Mathf.Max(press, tap * .5f);
            }
            downImage.color = new Color(1f, 1f, 1f, fadeDown);
            upImage.color = new Color(1f, 1f, 1f, fadeUp);

            // squash + drop while the key goes down, plus a short pop
            float pop = (.8f + .2f * shown * shown) * (1f + Emphasis); // grows in when a run begins
            float sx = (1f + .035f * press + .05f * punch * punch * Mathf.Sign(punch) * -1f) * pop;
            float sy = (1f - .09f * spring + .06f * punch) * pop;
            keyRect.localScale = new Vector3(sx, sy, 1f);
            keyRect.anchoredPosition = new Vector2(0f, Margin - 10f * spring);
        }
    }
}
