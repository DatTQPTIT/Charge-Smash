using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL HUD - the "02 Gameplay / ACTIVE" frame of the Figma file.
    //  top-left SCORE (power line = progress to the 3rd star, with the 3 star marks), top-centre LEVEL n + the
    //  countdown (level 1 has no clock), top-right COMBO, feedback banner in the middle.
    // ======================================================================================
    public sealed class ArcadeLevelHud : MonoBehaviour
    {
        private const float M = 28f * ArcadeHudKit.F; // Figma margin 28 px

        private ArcadeGame game;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform root;
        private ArcadeHudKit.Meter scoreMeter, levelMeter, comboMeter;
        private ArcadeHudKit.Banner banner;
        private Image scrim;
        private readonly Image[] starTick = new Image[3];
        private readonly Image[] starGlow = new Image[3];
        private readonly bool[] starLit = new bool[3];
        private readonly float[] starAnim = new float[3];
        private readonly List<ArcadeHudKit.ObjectiveCard> cards = new List<ArcadeHudKit.ObjectiveCard>();
        private readonly List<float> cardReveal = new List<float>();
        private ArcadeLevelDef def;
        private float shownScore, scorePop, comboPop, bannerT, bannerHold, visible, visibleTarget;
        private int lastCombo;
        private bool objectivesShown;
        private string scoreLabel = "SCORE";

        public RectTransform ScoreRect => scoreMeter != null ? scoreMeter.root : null;
        public RectTransform LevelRect => levelMeter != null ? levelMeter.root : null;
        public RectTransform ComboRect => comboMeter != null ? comboMeter.root : null;
        public RectTransform BannerRect => banner != null ? banner.root : null;
        private float CardScale => def != null && def.objectives.Count > 2 ? .8f : 1f; // three cards must not reach the belt
        public int CardCount => cards.Count;
        public RectTransform CardRect(int i) => i >= 0 && i < cards.Count ? cards[i].root : null;

        public static ArcadeLevelHud Create(ArcadeGame owner)
        {
            Canvas c = ArcadeHudKit.MakeCanvas("Level HUD Canvas", 60);
            ArcadeLevelHud hud = c.gameObject.AddComponent<ArcadeLevelHud>();
            hud.game = owner;
            hud.canvas = c;
            hud.group = c.GetComponent<CanvasGroup>();
            hud.Build();
            return hud;
        }

        private void Build()
        {
            root = (RectTransform)canvas.transform;
            // "Top readability scrim"
            RectTransform s = ArcadeHudKit.Rect(root, "Top readability scrim", new Vector2(.5f, 1f), new Vector2(.5f, 1f), Vector2.zero, new Vector2(0f, 150f * ArcadeHudKit.F));
            s.anchorMin = new Vector2(0f, 1f);
            s.anchorMax = new Vector2(1f, 1f);
            s.sizeDelta = new Vector2(0f, 150f * ArcadeHudKit.F);
            scrim = ArcadeHudKit.Fill(s, new Color(0f, 0f, 0f, .22f));

            scoreMeter = ArcadeHudKit.MakeMeter(root, "Meter / Score", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(M, -M + 6f), 248f, "SCORE");
            scoreMeter.label.color = ArcadeHudKit.LabelGrey;
            scoreMeter.label.alignment = TextAnchor.UpperLeft;
            scoreMeter.value.alignment = TextAnchor.LowerLeft;
            ArcadeHudKit.EnableProgress(scoreMeter);
            // the three star marks along the power line
            for (int i = 0; i < 3; i++)
            {
                RectTransform gr = ArcadeHudKit.Rect(scoreMeter.root, "Star glow " + i, Vector2.zero, new Vector2(.5f, 1f), Vector2.zero, new Vector2(58f, 58f));
                starGlow[i] = gr.gameObject.AddComponent<Image>();
                starGlow[i].sprite = ArcadeHudKit.Star();
                starGlow[i].raycastTarget = false;
                starGlow[i].color = new Color(1f, .8f, .2f, 0f);
                RectTransform r = ArcadeHudKit.Rect(scoreMeter.root, "Star mark " + i, Vector2.zero, new Vector2(.5f, 1f), Vector2.zero, new Vector2(30f, 30f));
                starTick[i] = r.gameObject.AddComponent<Image>();
                starTick[i].sprite = ArcadeHudKit.Star();
                starTick[i].raycastTarget = false;
                starTick[i].color = new Color(1f, 1f, 1f, .35f);
            }

            levelMeter = ArcadeHudKit.MakeMeter(root, "Meter / Level", new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -M + 6f), 282f, "LEVEL 1");
            comboMeter = ArcadeHudKit.MakeMeter(root, "Meter / Combo", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-M, -M + 6f), 282f, "COMBO");

            banner = ArcadeHudKit.MakeBanner(root, "Feedback", new Vector2(.5f, 1f), new Vector2(0f, -(220f + 70f) * ArcadeHudKit.F));
            banner.group.alpha = 0f;
            group.alpha = 0f;
        }

        // ---------------------------------------------------------------- setup per level
        public void SetLevel(ArcadeLevelDef d)
        {
            def = d;
            foreach (ArcadeHudKit.ObjectiveCard c in cards) if (c.root != null) Destroy(c.root.gameObject);
            cards.Clear();
            cardReveal.Clear();
            float y = -M + 6f - comboMeter.root.sizeDelta.y + 8f;
            for (int i = 0; i < d.objectives.Count; i++)
            {
                ArcadeObjective o = d.objectives[i];
                ArcadeHudKit.ObjectiveCard c = ArcadeHudKit.MakeObjectiveCard(root, "Objective " + i, new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-M + 4f, y), o, d.forcedFruitVariant == 0);
                y -= (c.root.sizeDelta.y - 14f) * CardScale;
                c.root.gameObject.SetActive(false);
                cards.Add(c);
                cardReveal.Add(0f);
            }
            objectivesShown = false;
            levelMeter.label.text = $"LEVEL {d.number}";
            // place the star marks: 1st / 2nd / 3rd star score as a share of the 3rd one
            float w = scoreMeter.root.rect.width;
            float start = 54f * ArcadeHudKit.SpriteUnit, end = w - 54f * ArcadeHudKit.SpriteUnit;
            for (int i = 0; i < 3; i++)
            {
                bool on = !d.alwaysThreeStars && d.starScores[2] > 0;
                starTick[i].gameObject.SetActive(on);
                starGlow[i].gameObject.SetActive(on);
                starLit[i] = false;
                starAnim[i] = 0f;
                starTick[i].color = StarDim;
                starTick[i].rectTransform.localScale = Vector3.one;
                starGlow[i].color = new Color(1f, .8f, .2f, 0f);
                if (!on) continue;
                // no clock: the marks sit together at the end of the line and go out when the player makes too many mistakes
                float frac = d.GoalLevel ? .7f + .15f * i : d.starScores[i] / (float)d.starScores[2];
                Vector2 sp = new Vector2(Mathf.Lerp(start, end, frac), 40f * ArcadeHudKit.SpriteUnit);
                starTick[i].rectTransform.anchoredPosition = sp;
                starGlow[i].rectTransform.anchoredPosition = sp;
            }
            shownScore = 0f;
            lastCombo = 0;
            HideBanner();
            Refresh(true);
        }

        public void SetVisible(bool on) { visibleTarget = on ? 1f : 0f; }

        public void SetScoreLabel(string label) { scoreLabel = label; if (scoreMeter != null) scoreMeter.label.text = label; }

        public void ResetScore() { shownScore = 0f; lastCombo = 0; }

        /// <summary>Shows the objective cards (with a pop) - the tutorial reveals them, the other levels at the start.</summary>
        public void RevealObjectives(bool instant = false)
        {
            objectivesShown = true;
            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].root.gameObject.SetActive(true);
                cardReveal[i] = instant ? 1f : -.12f * i; // staggered
            }
        }

        public void PulseObjective(int i)
        {
            if (i >= 0 && i < cards.Count) cards[i].pulse = 1f;
        }

        // ---------------------------------------------------------------- feedback banner ("BẮT ĐẦU!", "CHÍNH XÁC!", "TRƯỢT!")
        public void ShowBanner(string headline, string subline, Color color, float seconds)
        {
            banner.headline.text = headline;
            banner.headline.color = color;
            Outline o = banner.headline.GetComponent<Outline>();
            if (o != null) o.effectColor = new Color(color.r, color.g, color.b, .35f);
            banner.stripe.color = color;
            banner.subline.text = subline;
            bannerT = 0f;
            bannerHold = Mathf.Max(.4f, seconds);
        }

        /// <summary>Changes the words of the banner that is on screen (combo praise).</summary>
        public void SetHeadline(string text)
        {
            if (banner != null && bannerHold > 0f) banner.headline.text = text.ToUpperInvariant();
        }

        public void HideBanner()
        {
            bannerHold = 0f;
            bannerT = 99f;
            if (banner != null) banner.group.alpha = 0f;
        }

        /// <summary>Turns the game's one-line messages into the Figma feedback banner (headline + short sub line).</summary>
        public void ShowFeedback(string message, Color tint, float seconds)
        {
            if (string.IsNullOrEmpty(message)) return;
            string m = message.ToUpperInvariant();
            if (m.StartsWith("GIỮ SPACE")) return; // the old start hint: levels have their own tutorial
            if (m.Contains("TRÚNG PIN NỔ")) { ShowBanner("NỔ RỒI!", "Gặp Pin Nổ thì đừng đập • búa khoá 2 giây", ArcadeHudKit.Red, 1.4f); return; }
            if (m.StartsWith("NÉ PIN NỔ")) { ShowBanner("NÉ ĐẸP!", "+200 ĐIỂM", ArcadeHudKit.Green, .8f); return; }
            if (m.StartsWith("FEVER FRENZY")) return; // the fever HUD already says it
            if (m.StartsWith("TỤ BĂNG!")) { ShowBanner("CHẬM LẠI!", "Băng chuyền chậm một nửa trong 6 giây", ArcadeHudKit.Active, 1.2f); return; }
            if (m.StartsWith("FEVER XONG") || m.StartsWith("SLOW-MO")) return;
            if (m.Contains("KHÔNG ĐỦ LỰC")) { ShowBanner("CHƯA ĐỦ LỰC!", "Giữ SPACE lâu hơn một chút", ArcadeHudKit.Red, 1.1f); return; }
            if (m.StartsWith("TRƯỢT")) { ShowBanner("TRƯỢT!", "Thả SPACE khi vật nằm dưới búa", ArcadeHudKit.Red, .9f); return; }
            if (m.Contains("QUÁ NHIỆT") || m.Contains("NỔ TỤ")) { ShowBanner("QUÁ TẢI!", "Tụ đầy 100% • hãy thả sớm hơn", ArcadeHudKit.Red, 1.4f); return; }
            int plus = message.LastIndexOf('+');
            if (plus >= 0 && tint.g > .9f)
            {
                string pts = message.Substring(plus).Trim();
                string sub = game != null && game.Combo > 1 ? $"{pts}  •  COMBO ×{game.Multiplier:0.0}" : pts + " ĐIỂM";
                ShowBanner("CHÍNH XÁC!", sub, ArcadeHudKit.Green, .8f);
                return;
            }
            ShowBanner(message, "", tint, seconds);
        }

        // ---------------------------------------------------------------- per frame
        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            visible = Mathf.MoveTowards(visible, visibleTarget, dt * 5f);
            group.alpha = visible;
            if (canvas.enabled != visible > .001f) canvas.enabled = visible > .001f;
            if (visible <= .001f || game == null) return;
            Refresh(false);

            // banner: pop in, hold, fade out
            if (bannerHold > 0f)
            {
                bannerT += dt;
                float a = bannerT < .12f ? bannerT / .12f : (bannerT > bannerHold ? Mathf.Clamp01(1f - (bannerT - bannerHold) / .25f) : 1f);
                banner.group.alpha = a;
                float pop = bannerT < .18f ? 1f + .18f * Mathf.Sin(bannerT / .18f * Mathf.PI) : 1f;
                banner.root.localScale = new Vector3(pop, pop, 1f);
                if (bannerT > bannerHold + .25f) bannerHold = 0f;
            }

            // objective cards: elastic pop-in, then a pulse when they count up
            for (int i = 0; i < cards.Count; i++)
            {
                ArcadeHudKit.ObjectiveCard c = cards[i];
                if (!objectivesShown) continue;
                cardReveal[i] = Mathf.Min(1f, cardReveal[i] + dt * 2.6f);
                float t = Mathf.Clamp01(cardReveal[i]);
                float back = t <= 0f ? 0f : 1f + 2.2f * Mathf.Pow(t - 1f, 3f) + 1.2f * Mathf.Pow(t - 1f, 2f);
                c.pulse = Mathf.MoveTowards(c.pulse, 0f, dt * 3f);
                float s = back * (1f + .12f * c.pulse) * CardScale;
                c.root.localScale = new Vector3(s, s, 1f);
            }
        }

        private static readonly Color StarDim = new Color(1f, 1f, 1f, .35f);

        // 0..1: a lamp that stutters on (spark, dark, spark, dark, flicker) and then stays lit
        private static float FlickerBrightness(float t)
        {
            if (t < .10f) return 1f;
            if (t < .20f) return .1f;
            if (t < .30f) return 1f;
            if (t < .38f) return .15f;
            if (t < .46f) return .9f;
            if (t < .52f) return .2f;
            return 1f;
        }

        private void UpdateStar(int i, float dt)
        {
            if (!starLit[i])
            {
                starTick[i].color = StarDim;
                starGlow[i].color = new Color(1f, .8f, .2f, 0f);
                starTick[i].rectTransform.localScale = Vector3.one;
                return;
            }
            starAnim[i] = Mathf.Min(1f, starAnim[i] + dt / 1.1f);
            float t = starAnim[i];
            float b = FlickerBrightness(t);
            Color c = Color.Lerp(StarDim, ArcadeHudKit.Amber, b);
            // right after the last flicker the lamp is white-hot, then settles to amber
            if (t >= .52f && t < .8f) c = Color.Lerp(c, Color.white, .75f * (1f - (t - .52f) / .28f));
            starTick[i].color = c;
            float pop = t > .5f ? Mathf.Sin(Mathf.Clamp01((t - .5f) / .5f) * Mathf.PI) : 0f;
            float sc = 1f + .4f * pop;
            starTick[i].rectTransform.localScale = new Vector3(sc, sc, 1f);
            float glow = b * (t < .52f ? .35f : .3f + .5f * pop);
            starGlow[i].color = new Color(1f, .8f, .2f, glow);
        }

        private void Refresh(bool instant)
        {
            if (game == null || def == null) return;
            int score = game.Score;
            if (instant || score < shownScore) shownScore = score;
            shownScore = Mathf.MoveTowards(shownScore, score, Mathf.Max(80f, (score - shownScore) * 8f) * Time.unscaledDeltaTime);
            scoreMeter.value.text = Mathf.RoundToInt(shownScore).ToString("N0");
            scoreMeter.label.text = scoreLabel;
            bool starred = !def.alwaysThreeStars && def.starScores[2] > 0;
            scoreMeter.SetProgress(starred && game.LevelScoring ? shownScore / def.starScores[2] : 0f);
            for (int i = 0; i < 3; i++)
            {
                if (!starTick[i].gameObject.activeSelf) continue;
                if (def.GoalLevel)
                {
                    bool lit = i < def.StarsForMistakes(game.LevelScoring ? game.LevelMistakes : 0);
                    if (lit && !starLit[i]) starAnim[i] = 1f;
                    starLit[i] = lit;
                }
                else if (game.LevelScoring && shownScore >= def.starScores[i] && !starLit[i]) { starLit[i] = true; starAnim[i] = instant ? 1f : 0f; }
                UpdateStar(i, Time.unscaledDeltaTime);
            }
            float sp = 1f + .1f * Mathf.Clamp01((score - shownScore) / 300f);
            scoreMeter.value.rectTransform.localScale = new Vector3(sp, sp, 1f);

            if (def.Timed)
            {
                bool playing = game.Stage == ArcadeGame.LevelStage.Play;
                float left = playing ? game.LevelTimeLeft : (game.Stage == ArcadeGame.LevelStage.Won || game.Stage == ArcadeGame.LevelStage.Lost ? 0f : def.timeLimitSeconds);
                int sec = Mathf.CeilToInt(left);
                levelMeter.value.text = $"{sec / 60}:{sec % 60:00}";
                bool urgent = playing && left <= 10f;
                levelMeter.value.color = urgent ? ArcadeHudKit.Red : ArcadeHudKit.Cream;
            }
            else if (def.GoalLevel)
            {
                int bad = game.LevelScoring ? game.LevelMistakes : 0;
                levelMeter.value.text = $"{bad} LỖI";
                levelMeter.value.color = bad <= def.starMistakes[1] ? ArcadeHudKit.Cream : (bad <= def.starMistakes[0] ? ArcadeHudKit.Amber : ArcadeHudKit.Red);
            }
            else
            {
                levelMeter.value.text = "TỰ DO";
                levelMeter.value.color = ArcadeHudKit.Cream;
            }

            int combo = game.Combo;
            if (combo > lastCombo) comboPop = 1f;
            lastCombo = combo;
            comboPop = Mathf.MoveTowards(comboPop, 0f, Time.unscaledDeltaTime * 4f);
            comboMeter.value.text = $"{combo}   <color=#FFCB37>×{game.Multiplier:0.0}</color>";
            float cs = 1f + .2f * comboPop * comboPop;
            comboMeter.value.rectTransform.localScale = new Vector3(cs, cs, 1f);
            comboMeter.value.color = combo == 0 ? new Color(ArcadeHudKit.Cream.r, ArcadeHudKit.Cream.g, ArcadeHudKit.Cream.b, .6f) : ArcadeHudKit.Cream;

            for (int i = 0; i < cards.Count; i++)
            {
                ArcadeObjective o = def.objectives[i];
                int have = Mathf.Min(game.ObjectiveCount(i), o.count);
                bool done = have >= o.count;
                cards[i].progress.text = done ? $"<color=#A5E77B>{have}/{o.count}</color>" : $"{have}/{o.count}";
                cards[i].label.text = done ? "<color=#A5E77B>XONG</color>" : cards[i].title;
            }
        }
    }
}
