using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL SELECT - opened by CHƠI in the main menu.
    //  A grid of mechanical keys (Figma "Menu / Mechanical key"): LEVEL n, its name and the stars won.
    //  A level unlocks when the previous one has at least one star. The endless 120 s Arcade stays available.
    // ======================================================================================
    public sealed class ArcadeLevelSelect : MonoBehaviour
    {
        private sealed class Tile
        {
            public ArcadeHudKit.KeyButton key;
            public Text title;
            public Image[] stars = new Image[3];
            public int level;
        }

        private const int Cols = 5; // one row per phase: 4 phases x 5 levels
        private ArcadeGame game;
        private ArcadeMenu menu;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform root, panel;
        private readonly List<Tile> tiles = new List<Tile>();
        private readonly List<ArcadeHudKit.KeyButton> all = new List<ArcadeHudKit.KeyButton>();
        private ArcadeHudKit.KeyButton arcadeBtn, backBtn;
        private int selected;
        private float t;
        private bool open;
        private Vector2 lastPointer;

        public bool IsOpen => open;

        public static ArcadeLevelSelect Create(ArcadeGame g, ArcadeMenu m)
        {
            Canvas c = ArcadeHudKit.MakeCanvas("Level Select Canvas", 120);
            ArcadeLevelSelect s = c.gameObject.AddComponent<ArcadeLevelSelect>();
            s.game = g;
            s.menu = m;
            s.canvas = c;
            s.group = c.GetComponent<CanvasGroup>();
            s.Build();
            s.Close();
            return s;
        }

        private void Build()
        {
            root = (RectTransform)canvas.transform;
            ArcadeHudKit.Fill(ArcadeHudKit.Stretch(root, "Backdrop"), new Color(.05f, .035f, .03f, .86f));
            panel = ArcadeHudKit.Stretch(root, "Panel");

            Text title = ArcadeHudKit.Text(panel, "Title", ArcadeHudKit.Display, 72, ArcadeHudKit.Amber, TextAnchor.MiddleCenter, new Vector2(.5f, 1f), new Vector2(0f, -22f), new Vector2(1200f, 96f));
            ArcadeHudKit.Glow(title, ArcadeHudKit.Amber, 3f);
            title.text = "CHỌN LEVEL";
            Text sub = ArcadeHudKit.Text(panel, "Sub", ArcadeHudKit.Label, 24, ArcadeHudKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, 1f), new Vector2(0f, -126f), new Vector2(1500f, 30f), false);
            sub.text = "THẮNG LEVEL TRƯỚC ĐỂ MỞ LEVEL SAU  •  LEVEL CÓ ĐỒNG HỒ: HẾT GIỜ CẦN ÍT NHẤT 1 SAO";

            Vector2 size = new Vector2(312f, 150f);
            const float gridX = 116f, topY = 258f, stepX = 318f, stepY = 156f;
            for (int row = 0; row * Cols < ArcadeLevels.Count; row++)
            {
                Text phase = ArcadeHudKit.Text(panel, "Phase " + (row + 1), ArcadeHudKit.Value, 25, ArcadeHudKit.Amber, TextAnchor.MiddleRight, new Vector2(.5f, .5f),
                    new Vector2(gridX - 2f * stepX - size.x * .5f - 118f, topY - row * stepY + 8f), new Vector2(200f, 110f));
                phase.horizontalOverflow = HorizontalWrapMode.Wrap;
                phase.text = $"<size=16><color=#B9B2A3>GIAI ĐOẠN {row + 1}</color></size>\n{ArcadeLevelTable.PhaseNames[Mathf.Min(row, ArcadeLevelTable.PhaseNames.Length - 1)]}";
            }
            for (int i = 0; i < ArcadeLevels.Count; i++)
            {
                int n = i + 1;
                int col = i % Cols, row = i / Cols;
                Vector2 pos = new Vector2(gridX + (col - (Cols - 1) * .5f) * stepX, topY - row * stepY);
                Tile tile = new Tile { level = n };
                tile.key = ArcadeHudKit.MakeKeyButton(panel, "Level " + n, n.ToString(), new Vector2(.5f, .5f), pos, size, 46, () => Choose(n));
                RectTransform lr = tile.key.label.rectTransform;
                // inside the key face: the number on the left, the name and the stars on the right
                lr.offsetMin = new Vector2(ArcadeHudKit.KeyFaceSide - 4f, ArcadeHudKit.KeyFaceBottom);
                lr.offsetMax = new Vector2(-(size.x - ArcadeHudKit.KeyFaceSide - 62f), -ArcadeHudKit.KeyFaceTop);
                const float textX = 34f;
                tile.title = ArcadeHudKit.Text(tile.key.root, "Name", ArcadeHudKit.Label, 17, ArcadeHudKit.LabelGrey, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(textX, 26f), new Vector2(166f, 42f), false);
                tile.title.horizontalOverflow = HorizontalWrapMode.Wrap;
                tile.title.text = ArcadeLevels.Get(n).title;
                for (int s = 0; s < 3; s++)
                {
                    RectTransform sr = ArcadeHudKit.Rect(tile.key.root, "Star " + s, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(textX + (s - 1) * 30f, -9f), new Vector2(23f, 23f));
                    Image im = sr.gameObject.AddComponent<Image>();
                    im.sprite = ArcadeHudKit.Star();
                    im.raycastTarget = false;
                    tile.stars[s] = im;
                }
                tiles.Add(tile);
                all.Add(tile.key);
            }
            arcadeBtn = ArcadeHudKit.MakeKeyButton(panel, "Arcade", "ARCADE VÔ TẬN • 120s", new Vector2(.5f, .5f), new Vector2(280f, -396f), new Vector2(540f, 112f), 32, StartArcade);
            backBtn = ArcadeHudKit.MakeKeyButton(panel, "Back", "QUAY LẠI", new Vector2(.5f, .5f), new Vector2(-280f, -396f), new Vector2(540f, 112f), 32, Back);
            all.Add(backBtn);
            all.Add(arcadeBtn);
            Text hint = ArcadeHudKit.Text(root, "Hint", ArcadeHudKit.Label, 20, new Color(1f, 1f, 1f, .7f), TextAnchor.MiddleCenter, new Vector2(.5f, 0f), new Vector2(0f, 22f), new Vector2(1400f, 30f), false);
            hint.text = "PHÍM MŨI TÊN  •  ENTER / CLICK ĐỂ CHỌN  •  ESC: QUAY LẠI";
        }

        public void Open()
        {
            open = true;
            canvas.enabled = true;
            t = 0f;
            Refresh();
            selected = Mathf.Clamp(ArcadeLevels.NextToPlay() - 1, 0, tiles.Count - 1);
            lastPointer = ArcadeHudKit.PointerScreen();
        }

        public void Close()
        {
            open = false;
            if (canvas != null) canvas.enabled = false;
        }

        private void Refresh()
        {
            foreach (Tile tile in tiles)
            {
                bool unlocked = ArcadeLevels.Unlocked(tile.level);
                int stars = ArcadeLevels.Stars(tile.level);
                tile.key.locked = !unlocked;
                tile.title.text = unlocked ? ArcadeLevels.Get(tile.level).title : "ĐANG KHOÁ";
                for (int s = 0; s < 3; s++)
                    tile.stars[s].color = s < stars ? ArcadeHudKit.Amber : new Color(ArcadeHudKit.LabelGrey.r, ArcadeHudKit.LabelGrey.g, ArcadeHudKit.LabelGrey.b, unlocked ? .3f : .12f);
            }
        }

        private void Choose(int n)
        {
            if (!ArcadeLevels.Unlocked(n)) { ArcadeAudio.PlayUi(ArcadeAudio.Id.UiHover); return; }
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiStart);
            Close();
            game.StartLevel(n);
        }

        private void StartArcade()
        {
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiStart);
            Close();
            game.MenuStartGame();
        }

        private void Back()
        {
            Close();
            if (menu != null) menu.ShowMain();
        }

        private void Update()
        {
            if (!open) return;
            float dt = Time.unscaledDeltaTime;
            t += dt;
            group.alpha = Mathf.Clamp01(t * 5f);
            float s = Mathf.Lerp(.95f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 4f)));
            panel.localScale = new Vector3(s, s, 1f);

            int count = all.Count;
            int levels = tiles.Count;
            int prev = selected;
            if (ArcadeHudKit.KeyDown("right")) selected = selected < levels ? Mathf.Min(levels - 1, selected + 1) : count - 1;
            if (ArcadeHudKit.KeyDown("left")) selected = selected < levels ? Mathf.Max(0, selected - 1) : levels;
            if (ArcadeHudKit.KeyDown("down")) selected = selected + Cols < levels ? selected + Cols : (selected < levels ? (selected % Cols <= Cols / 2 ? levels : levels + 1) : selected);
            if (ArcadeHudKit.KeyDown("up")) selected = selected >= levels ? (selected == levels ? levels - Cols + 1 : levels - 2) : Mathf.Max(selected - Cols, selected % Cols);

            Vector2 p = ArcadeHudKit.PointerScreen();
            bool moved = (p - lastPointer).sqrMagnitude > 4f;
            lastPointer = p;
            for (int i = 0; i < count; i++)
                if (ArcadeHudKit.Hit(all[i].root, p))
                {
                    if (moved) selected = i;
                    if (ArcadeHudKit.PointerClicked() && t > .25f) { selected = i; Activate(all[i]); return; }
                }
            if (selected != prev) ArcadeAudio.PlayUi(ArcadeAudio.Id.UiHover);
            for (int i = 0; i < count; i++) ArcadeHudKit.AnimateKey(all[i], i == selected, dt);
            if (t > .25f && ArcadeHudKit.KeyDown("confirm")) { Activate(all[selected]); return; }
            if (ArcadeHudKit.KeyDown("back")) Back();
        }

        private static void Activate(ArcadeHudKit.KeyButton b)
        {
            if (b == null || b.click == null) return;
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiClick);
            b.click();
        }
    }
}
