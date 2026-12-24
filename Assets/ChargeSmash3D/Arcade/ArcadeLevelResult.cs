using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL RESULT - "04 Round complete" of the Figma file (metal chassis popup).
    //  Stars (score thresholds), score, objects smashed, best score, max combo, WIN / LOSE headline,
    //  and NEXT LEVEL / REPLAY. Left / right + Enter (or Space, or a click) to choose, Esc = menu.
    // ======================================================================================
    public sealed class ArcadeLevelResult : MonoBehaviour
    {
        private ArcadeGame game;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform root, chassis, objectiveRow;
        private Image backdrop;
        private Text smashLabel, label, headline, scoreValue, timeValue, comboValue, smashValue, objectiveHint, footer;
        private readonly Image[] stars = new Image[3];
        private readonly Text[] starNotes = new Text[3];
        private readonly List<ArcadeHudKit.KeyButton> buttons = new List<ArcadeHudKit.KeyButton>();
        private ArcadeHudKit.KeyButton nextBtn, replayBtn;
        private float t, shownScore;
        private int finalScore, starCount, selected;
        private bool open, won;
        private int starsPlayed;

        public bool IsOpen => open;

        public static ArcadeLevelResult Create(ArcadeGame owner)
        {
            Canvas c = ArcadeHudKit.MakeCanvas("Level Result Canvas", 300);
            ArcadeLevelResult r = c.gameObject.AddComponent<ArcadeLevelResult>();
            r.game = owner;
            r.canvas = c;
            r.group = c.GetComponent<CanvasGroup>();
            r.Build();
            r.Hide();
            return r;
        }

        private void Build()
        {
            root = (RectTransform)canvas.transform;
            backdrop = ArcadeHudKit.Fill(ArcadeHudKit.Stretch(root, "Modal backdrop"), new Color(.08f, .05f, .03f, .62f));

            Vector2 size = ArcadeHudKit.NativeSize("ui_result_chassis", new Vector2(907f, 856f));
            chassis = ArcadeHudKit.Rect(root, "Result / Metal chassis", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0f, 10f), size);
            ArcadeHudKit.SpriteImage(chassis, "ui_result_chassis", ArcadeHudKit.Panel);
            Vector2 top = new Vector2(.5f, 1f);

            label = ArcadeHudKit.Text(chassis, "Label", ArcadeHudKit.Label, 26, ArcadeHudKit.Amber, TextAnchor.MiddleCenter, top, new Vector2(0f, -50f), new Vector2(800f, 40f), false);
            headline = ArcadeHudKit.Text(chassis, "Headline", ArcadeHudKit.Display, 92, ArcadeHudKit.Cream, TextAnchor.MiddleCenter, top, new Vector2(0f, -92f), new Vector2(820f, 110f));

            // stars
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * 150f;
                float y = -252f + (i == 1 ? -10f : 0f);
                RectTransform back = ArcadeHudKit.Rect(chassis, "Star slot " + i, top, new Vector2(.5f, .5f), new Vector2(x, y), new Vector2(92f, 92f));
                Image slot = back.gameObject.AddComponent<Image>();
                slot.sprite = ArcadeHudKit.Star();
                slot.color = new Color(0f, 0f, 0f, .45f);
                slot.raycastTarget = false;
                RectTransform sr = ArcadeHudKit.Rect(back, "Star", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(92f, 92f));
                stars[i] = sr.gameObject.AddComponent<Image>();
                stars[i].sprite = ArcadeHudKit.Star();
                stars[i].color = ArcadeHudKit.Amber;
                stars[i].raycastTarget = false;
                Shadow sh = sr.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(.4f, .2f, 0f, .8f);
                sh.effectDistance = new Vector2(0f, -4f);
                starNotes[i] = ArcadeHudKit.Text(chassis, "Star note " + i, ArcadeHudKit.Label, 16, ArcadeHudKit.LabelGrey, TextAnchor.MiddleCenter, top, new Vector2(x, -304f), new Vector2(170f, 24f), false);
            }

            // score well
            RectTransform well = ArcadeHudKit.Rect(chassis, "Score well", top, new Vector2(.5f, 1f), new Vector2(0f, -338f), new Vector2(768f, 150f));
            ArcadeHudKit.SpriteImage(well, "ui_well_score", ArcadeHudKit.Hex(0x232A27));
            Text sl = ArcadeHudKit.Text(well, "Score label", ArcadeHudKit.Label, 22, ArcadeHudKit.LabelGrey, TextAnchor.MiddleCenter, top, new Vector2(0f, -12f), new Vector2(700f, 30f), false);
            sl.text = "ĐIỂM CỦA BẠN";
            scoreValue = ArcadeHudKit.Text(well, "Score value", ArcadeHudKit.Display, 80, ArcadeHudKit.Amber, TextAnchor.MiddleCenter, top, new Vector2(0f, -40f), new Vector2(700f, 104f));
            ArcadeHudKit.Glow(scoreValue, ArcadeHudKit.Amber, 3f);

            // three stat wells: objective, time, max combo
            string[] names = { "ĐẬP TRÚNG", "KỶ LỤC", "MAX COMBO" };
            Text[] values = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                RectTransform w = ArcadeHudKit.Rect(chassis, "Stat " + i, top, new Vector2(.5f, 1f), new Vector2((i - 1) * 258f, -502f), new Vector2(246f, 112f));
                ArcadeHudKit.SpriteImage(w, "ui_well_stat", ArcadeHudKit.Hex(0x232A27));
                Text l = ArcadeHudKit.Text(w, "Label", ArcadeHudKit.Label, 18, ArcadeHudKit.LabelGrey, TextAnchor.MiddleCenter, top, new Vector2(0f, -10f), new Vector2(230f, 26f), false);
                l.text = names[i];
                if (i == 0) smashLabel = l;
                values[i] = ArcadeHudKit.Text(w, "Value", ArcadeHudKit.Value, 46, ArcadeHudKit.Cream, TextAnchor.MiddleCenter, top, new Vector2(0f, -40f), new Vector2(230f, 60f));
                if (i == 0) objectiveRow = ArcadeHudKit.Rect(w, "Objective row", top, new Vector2(.5f, .5f), new Vector2(0f, -70f), new Vector2(236f, 60f));
            }
            smashValue = values[0];
            timeValue = values[1];
            comboValue = values[2];
            objectiveHint = ArcadeHudKit.Text(chassis, "Objective hint", ArcadeHudKit.Label, 16, ArcadeHudKit.LabelGrey, TextAnchor.MiddleCenter, top, new Vector2(0f, -624f), new Vector2(820f, 24f), false);

            // buttons
            nextBtn = ArcadeHudKit.MakeKeyButton(chassis, "Next", "LEVEL TIẾP", new Vector2(.5f, 0f), new Vector2(180f, 112f), new Vector2(350f, 116f), 34, () => game.LevelNext());
            replayBtn = ArcadeHudKit.MakeKeyButton(chassis, "Replay", "CHƠI LẠI", new Vector2(.5f, 0f), new Vector2(-180f, 112f), new Vector2(350f, 116f), 34, () => game.LevelRestart());
            footer = ArcadeHudKit.Text(root, "Footer", ArcadeHudKit.Label, 20, new Color(1f, 1f, 1f, .7f), TextAnchor.MiddleCenter, new Vector2(.5f, 0f), new Vector2(0f, 40f), new Vector2(1200f, 30f), false);
            footer.text = "←  →  CHỌN   •   ENTER / SPACE / CLICK   •   ESC: MENU";
        }

        public void Show(ArcadeLevelDef def, bool didWin, int starsWon, int previousStars, int score, float seconds, int maxCombo, int smashed, int[] counts, int mistakes)
        {
            open = true;
            won = didWin;
            canvas.enabled = true;
            t = 0f;
            starsPlayed = 0;
            finalScore = score;
            shownScore = 0f;
            starCount = starsWon;
            label.text = $"LEVEL {def.number}   /   KẾT QUẢ";
            headline.text = didWin ? (starsWon == 3 ? "HOÀN HẢO!" : "CHIẾN THẮNG!") : "THUA RỒI!";
            headline.color = didWin ? ArcadeHudKit.Cream : ArcadeHudKit.Red;
            scoreValue.text = "0";
            timeValue.text = ArcadeLevels.BestScore(def.number).ToString("N0");
            bool hasObjectives = def.objectives.Count > 0;
            smashLabel.text = hasObjectives ? "NHIỆM VỤ PHỤ" : "ĐẬP TRÚNG";
            smashValue.text = hasObjectives ? "" : smashed.ToString();
            comboValue.text = maxCombo.ToString();

            for (int i = 0; i < 3; i++) starNotes[i].text = def.alwaysThreeStars ? "" : (def.GoalLevel ? (i == 0 ? "QUA MÀN" : $"≤ {def.starMistakes[i - 1]} LỖI") : $"{def.starScores[i]:N0} ĐIỂM");
            for (int i = 0; i < 3; i++)
            {
                stars[i].rectTransform.localScale = Vector3.zero;
                starNotes[i].color = i < starsWon ? ArcadeHudKit.Amber : ArcadeHudKit.LabelGrey;
            }

            // objective row: [icon] 9/12 for each objective
            for (int i = objectiveRow.childCount - 1; i >= 0; i--) Destroy(objectiveRow.GetChild(i).gameObject);
            int n = def.objectives.Count;
            float slot = 236f / Mathf.Max(1, n);
            for (int i = 0; i < n; i++)
            {
                ArcadeObjective o = def.objectives[i];
                int have = Mathf.Min(i < counts.Length ? counts[i] : 0, o.count);
                float cx = -118f + slot * (i + .5f);
                float iconSize = n == 1 ? 56f : (n == 2 ? 38f : 28f);
                int font = n == 1 ? 40 : (n == 2 ? 24 : 17);
                RectTransform ic = ArcadeHudKit.Rect(objectiveRow, "Icon " + i, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(cx - slot * .24f, 0f), new Vector2(iconSize, iconSize));
                Image im = ArcadeHudKit.SpriteImage(ic, ArcadeHudKit.IconFor(o.type, def.forcedFruitVariant == 0), ArcadeHudKit.Amber);
                if (o.kind == ArcadeObjectiveKind.Combo) { im.sprite = ArcadeHudKit.Star(); im.color = ArcadeHudKit.Amber; }
                im.type = Image.Type.Simple;
                im.preserveAspect = true;
                Text tx = ArcadeHudKit.Text(objectiveRow, "Count " + i, ArcadeHudKit.Value, font, have >= o.count ? ArcadeHudKit.Green : ArcadeHudKit.Cream,
                    TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(cx + slot * .2f, 0f), new Vector2(slot * .56f, 50f));
                tx.text = $"{have}/{o.count}";
            }
            bool objectivesOk = true;
            for (int i = 0; i < n; i++) if ((i < counts.Length ? counts[i] : 0) < def.objectives[i].count) objectivesOk = false;
            objectiveHint.text = !didWin ? $"CẦN {def.starScores[0]:N0} ĐIỂM ĐỂ ĐƯỢC 1 SAO VÀ QUA MÀN" :
                (!objectivesOk ? "HOÀN THÀNH NHIỆM VỤ PHỤ ĐỂ ĐƯỢC SAO THỨ 3" :
                (previousStars > 0 && starsWon > previousStars ? $"KỶ LỤC MỚI: {starsWon} SAO!" : (def.GoalLevel ? $"SỐ LỖI: {mistakes}" : "")));

            bool last = def.number >= ArcadeLevels.Count;
            nextBtn.label.text = last ? "VỀ MENU" : "LEVEL TIẾP";
            nextBtn.locked = !didWin && !last;
            buttons.Clear();
            buttons.Add(replayBtn);
            buttons.Add(nextBtn);
            nextBtn.root.gameObject.SetActive(didWin || last);
            selected = didWin ? 1 : 0;
            chassis.anchoredPosition = new Vector2(0f, 600f);
        }

        public void Hide()
        {
            open = false;
            if (canvas != null) canvas.enabled = false;
            if (group != null) group.alpha = 0f;
        }

        private void Update()
        {
            if (!open) return;
            float dt = Time.unscaledDeltaTime;
            t += dt;
            group.alpha = Mathf.Clamp01(t * 4f);

            // the chassis drops in with a small bounce
            float d = Mathf.Clamp01(t / .55f);
            float bounce = 1f - Mathf.Pow(1f - d, 3f) * Mathf.Cos(d * Mathf.PI * 1.5f);
            chassis.anchoredPosition = new Vector2(0f, Mathf.Lerp(600f, 10f, bounce));

            // score counts up, then the stars pop one by one
            if (t > .45f) shownScore = Mathf.MoveTowards(shownScore, finalScore, Mathf.Max(400f, finalScore * 1.6f) * dt);
            scoreValue.text = Mathf.RoundToInt(shownScore).ToString("N0");
            for (int i = 0; i < 3; i++)
            {
                float st = t - (1.0f + i * .32f);
                if (i < starCount)
                {
                    if (st > 0f && starsPlayed <= i)
                    {
                        starsPlayed = i + 1;
                        ArcadeAudio.PlayUi(ArcadeAudio.Id.UiStart);
                    }
                    float p = Mathf.Clamp01(st / .3f);
                    float s = p <= 0f ? 0f : 1f + .35f * Mathf.Sin(p * Mathf.PI) * (1f - p) + (p < 1f ? 0f : 0f);
                    stars[i].rectTransform.localScale = Vector3.one * (p <= 0f ? 0f : Mathf.Lerp(.2f, 1f, p) * s);
                    stars[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, (1f - p) * 40f);
                }
                else stars[i].rectTransform.localScale = Vector3.zero;
            }

            // buttons
            if (t < .8f) { foreach (ArcadeHudKit.KeyButton b in buttons) ArcadeHudKit.AnimateKey(b, false, dt); return; }
            List<ArcadeHudKit.KeyButton> live = buttons.FindAll(b => b.root.gameObject.activeSelf);
            if (live.Count == 0) return;
            selected = Mathf.Clamp(selected, 0, buttons.Count - 1);
            if (!buttons[selected].root.gameObject.activeSelf) selected = buttons.IndexOf(live[0]);
            if (ArcadeHudKit.KeyDown("left")) selected = buttons.IndexOf(live[0]);
            if (ArcadeHudKit.KeyDown("right")) selected = buttons.IndexOf(live[live.Count - 1]);
            Vector2 p2 = ArcadeHudKit.PointerScreen();
            for (int i = 0; i < buttons.Count; i++)
                if (buttons[i].root.gameObject.activeSelf && ArcadeHudKit.Hit(buttons[i].root, p2))
                {
                    if (selected != i) ArcadeAudio.PlayUi(ArcadeAudio.Id.UiHover);
                    selected = i;
                    if (ArcadeHudKit.PointerClicked()) { Activate(buttons[i]); return; }
                }
            for (int i = 0; i < buttons.Count; i++) ArcadeHudKit.AnimateKey(buttons[i], i == selected, dt);
            if (ArcadeHudKit.KeyDown("confirm")) Activate(buttons[selected]);
        }

        private void Activate(ArcadeHudKit.KeyButton b)
        {
            if (b == null || b.locked || b.click == null) return;
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiClick);
            Hide();
            b.click();
        }
    }
}
