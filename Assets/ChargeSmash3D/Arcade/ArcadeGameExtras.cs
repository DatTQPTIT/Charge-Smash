using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ArcadeGame - menu / tutorial / options / game feel glue (partial class).
    //  Everything here is created at runtime (Start), so re-running the Arcade scene builder keeps working.
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        public enum HudMode { Hidden, Tutorial, Game }

        [Header("Menu & options")]
        [Tooltip("Show the main menu (Play / Settings) when the scene starts. Turn it off for auto-play tests.")]
        public bool showMenuOnStart = true;
        [Tooltip("Player option (Settings): show the % on objects, on the battery and in messages. Off by default; saved in PlayerPrefs.")]
        public bool showPercentSetting = false;

        [Header("Fever")]
        [Tooltip("The belt runs this much faster during fever.")]
        [Range(1f, 2.5f)] public float feverBeltSpeed = 1.45f;

        private sealed class ShowItem
        {
            public GameObject visual;
            public Text tag;
            public ArcadeObjectSpec spec;
            public Vector3 baseScale = Vector3.one;
            public double born;
        }

        private bool holdForMenu, practiceMode, forcePercent;
        private HudMode hudMode = HudMode.Game;
        private Canvas hudCanvas;
        private CanvasGroup hudGroup;
        private ArcadeMenu menu;
        private ArcadeJuice juice;
        private RectTransform timeCardRoot, timeBarRoot, batteryRoot;
        private Vector2 batteryBasePos;
        private readonly List<RectTransform> tickMarks = new List<RectTransform>();
        private readonly List<ShowItem> showcase = new List<ShowItem>();
        private float shownScore, comboPulse, feedbackPunch;
        private int lastComboForPulse;
        private string lastFeedbackText = "";
        private bool wasFeverFx, wasFreezeFx;
        private ArcadeAudio audio;
        private bool suppressOverloadSfx;
        private ArcadeResult resultView;

        public bool PercentVisible => showPercentSetting || forcePercent;
        public bool IsInMenu => holdForMenu;

        private float BeltScale => (FreezeActive ? freezeSpeed : 1f) * (FeverActive ? feverBeltSpeed : 1f);

        // ================================================================ setup
        private void InitExtras()
        {
            holdForMenu = showMenuOnStart;
            showPercentSetting = PlayerPrefs.GetInt(ArcadeMenu.PercentKey, showPercentSetting ? 1 : 0) == 1;

            Canvas c = tagRoot != null ? tagRoot.GetComponentInParent<Canvas>() : null;
            hudCanvas = c != null ? c.rootCanvas : null;
            if (hudCanvas != null)
            {
                hudGroup = hudCanvas.GetComponent<CanvasGroup>();
                if (hudGroup == null) hudGroup = hudCanvas.gameObject.AddComponent<CanvasGroup>();
                timeCardRoot = hudCanvas.transform.Find("Arcade Time Card") as RectTransform;
                timeBarRoot = hudCanvas.transform.Find("Arcade Time Bar") as RectTransform;
                batteryRoot = hudCanvas.transform.Find("Battery HUD") as RectTransform;
                if (batteryRoot != null) batteryBasePos = batteryRoot.anchoredPosition;
            }

            // COMBO moves to the top-right corner (the time card sits in the top-centre).
            if (comboText != null)
            {
                RectTransform cr = comboText.rectTransform;
                cr.anchorMin = cr.anchorMax = new Vector2(1f, 1f);
                cr.pivot = new Vector2(1f, 1f);
                cr.anchoredPosition = new Vector2(-34f, -18f);
                cr.sizeDelta = new Vector2(520f, 70f);
                comboText.alignment = TextAnchor.MiddleRight;
                comboText.fontSize = 38;
                comboText.fontStyle = FontStyle.Bold;
                comboText.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (comboText.GetComponent<Outline>() == null)
                {
                    Outline o = comboText.gameObject.AddComponent<Outline>();
                    o.effectColor = new Color(0f, 0f, 0f, .85f);
                    o.effectDistance = new Vector2(1.5f, -1.5f);
                }
            }
            if (scoreText != null && scoreText.GetComponent<Outline>() == null)
            {
                scoreText.fontStyle = FontStyle.Bold;
                Outline o = scoreText.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, .85f);
                o.effectDistance = new Vector2(1.5f, -1.5f);
            }
            // The hint line used to wrap inside a 670 px box and got cut off after "THẢ F ĐỂ".
            if (feedbackText != null)
            {
                feedbackText.horizontalOverflow = HorizontalWrapMode.Overflow;
                feedbackText.verticalOverflow = VerticalWrapMode.Overflow;
                feedbackText.fontSize = 38;
                feedbackText.fontStyle = FontStyle.Bold;
                if (feedbackText.GetComponent<Outline>() == null)
                {
                    Outline o = feedbackText.gameObject.AddComponent<Outline>();
                    o.effectColor = new Color(0f, 0f, 0f, .85f);
                    o.effectDistance = new Vector2(1.5f, -1.5f);
                }
            }

            audio = gameObject.AddComponent<ArcadeAudio>();
            audio.Init(this);
            juice = gameObject.AddComponent<ArcadeJuice>();
            juice.Init(this, hudCanvas, hudFont, cam);
            menu = gameObject.AddComponent<ArcadeMenu>();
            menu.Init(this, hudFont);
            resultView = gameObject.AddComponent<ArcadeResult>();
            resultView.Init(this, hudFont);
        }

        private void AfterStartExtras()
        {
            if (holdForMenu)
            {
                SetHudMode(HudMode.Hidden);
                menu.ShowMain();
            }
            else SetHudMode(HudMode.Game);
        }

        private void ResetExtras()
        {
            shownScore = 0f;
            comboPulse = 0f;
            lastComboForPulse = 0;
            feedbackPunch = 0f;
            wasFeverFx = wasFreezeFx = false;
            Time.timeScale = 1f;
            if (juice != null) juice.ResetAll();
            if (resultView != null) resultView.Hide();
        }

        // ================================================================ result popup
        private void ShowResult(int previousHigh, bool newHigh)
        {
            if (resultView == null) return;
            resultView.Show(score, previousHigh, newHigh, stats.maxCombo, stats.smashed, stats.dodges);
        }

        // ================================================================ menu API
        public void SetHudMode(HudMode mode)
        {
            hudMode = mode;
            if (hudGroup != null) hudGroup.alpha = mode == HudMode.Hidden ? 0f : 1f;
            bool full = mode == HudMode.Game;
            if (scoreText != null) scoreText.gameObject.SetActive(full);
            if (comboText != null) comboText.gameObject.SetActive(full);
            if (feedbackText != null) feedbackText.gameObject.SetActive(full);
            if (timeCardRoot != null) timeCardRoot.gameObject.SetActive(full);
            if (timeBarRoot != null) timeBarRoot.gameObject.SetActive(full);
            if (!full && gameOverPanel != null) gameOverPanel.SetActive(false);
        }

        /// <summary>Back to the idle machine behind the main menu.</summary>
        public void MenuEnterMain()
        {
            holdForMenu = true;
            practiceMode = false;
            forcePercent = false;
            SetShowcase(false);
            SetHudMode(HudMode.Hidden);
            RestartRound();
        }

        /// <summary>Start a real 120 s run.</summary>
        public void MenuStartGame()
        {
            practiceMode = false;
            forcePercent = false;
            SetShowcase(false);
            holdForMenu = false;
            SetHudMode(HudMode.Game);
            RestartRound();
        }

        public void MenuEnterTutorial()
        {
            holdForMenu = true;
            SetHudMode(HudMode.Tutorial);
            RestartRound();
        }

        /// <summary>0 = the objects, 1 = charge and smash (practice), 2 = overload (practice), 3 = ready.</summary>
        public void MenuSetTutorialPage(int page)
        {
            forcePercent = page <= 2;
            practiceMode = page == 1 || page == 2;
            SetShowcase(page == 0);
            RestartRound(); // clears whatever the player practised on the previous page
        }

        /// <summary>Esc during a run / on the result screen.</summary>
        public void ReturnToMenu()
        {
            if (began && !gameOver) ArcadeTracking.EndRun(this, "quit_level");
            MenuEnterMain();
            if (menu != null) menu.ShowMain();
        }

        // ================================================================ tutorial showcase (real objects, frozen on the belt)
        private float ShowcaseX(int index) => -.9f + 1.8f * index;

        private static string ShowcaseLabel(ArcadeObjectSpec spec)
        {
            string second;
            if (spec.isHazard) second = "NÉ RA!";
            else if (spec.isFrenzy) second = "FEVER " + Mathf.RoundToInt(spec.powerReq * 100f) + "%";
            else if (spec.isFreeze) second = "SLOW-MO " + Mathf.RoundToInt(spec.powerReq * 100f) + "%";
            else second = Mathf.RoundToInt(spec.powerReq * 100f) + "%";
            return spec.name + "\n" + second;
        }

        private void SetShowcase(bool on)
        {
            foreach (ShowItem s in showcase)
            {
                if (s.visual != null) Destroy(s.visual);
                if (s.tag != null) Destroy(s.tag.gameObject);
            }
            showcase.Clear();
            if (!on || tagRoot == null) return;

            ArcadeObjectType[] types =
            {
                ArcadeObjectType.Soft, ArcadeObjectType.Medium, ArcadeObjectType.Hard,
                ArcadeObjectType.Frenzy, ArcadeObjectType.Freeze, ArcadeObjectType.Hazard
            };
            for (int i = 0; i < types.Length; i++)
            {
                ArcadeObjectType type = types[i];
                ArcadeObjectSpec spec = ArcadeSpecs.Get(type);
                GameObject go;
                bool usePrefab = (int)type <= 2 && itemPrefabs != null && itemPrefabs.Length > (int)type && itemPrefabs[(int)type] != null;
                if (usePrefab) go = Instantiate(itemPrefabs[(int)type], new Vector3(ShowcaseX(i), ObjectY, 0f), Quaternion.identity, spawnedItemsRoot);
                else
                {
                    go = BuildProceduralItem(type, false);
                    go.transform.SetParent(spawnedItemsRoot, false);
                }
                go.name = "Tutorial item - " + spec.type;

                Color tint = spec.isHazard ? new Color(.85f, .6f, 1f)
                    : spec.isFreeze ? new Color(.55f, .92f, 1f)
                    : spec.isFrenzy ? new Color(1f, .83f, .35f)
                    : new Color(.6f, 1f, .5f);
                Text tag = MakeText(tagRoot, "Tutorial tag", Vector2.zero, new Vector2(170f, 70f), 24, TextAnchor.MiddleCenter, tint, hudFont, true);
                RectTransform tr = tag.rectTransform;
                tr.anchorMin = tr.anchorMax = new Vector2(.5f, .5f);
                tr.pivot = new Vector2(.5f, .5f);
                tag.text = ShowcaseLabel(spec);
                showcase.Add(new ShowItem { visual = go, tag = tag, spec = spec, baseScale = go.transform.localScale, born = Now });
            }
        }

        private void UpdateShowcase(double now)
        {
            for (int i = 0; i < showcase.Count; i++)
            {
                ShowItem s = showcase[i];
                if (s.visual == null) continue;
                float x = ShowcaseX(i);
                float bob = .035f * Mathf.Sin((float)now * 2.2f + i * 1.3f);
                s.visual.transform.position = new Vector3(x, ObjectY + bob, 0f);
                float pop = EaseOutBack(Mathf.Clamp01((float)((now - s.born - i * .09) / .38)));
                float scale = pop;
                if (s.spec.isHazard) scale *= 1f + .06f * Mathf.Sin((float)now * 11f);
                s.visual.transform.localScale = s.baseScale * scale;
                if (s.spec.isFrenzy || s.spec.isFreeze) s.visual.transform.Rotate(0f, Time.deltaTime * 90f, 0f, Space.World);
                if (s.tag != null)
                {
                    Vector2 p;
                    bool ok = WorldToHud(new Vector3(x, ObjectY + 1.75f, 0f), out p);
                    s.tag.gameObject.SetActive(ok && pop > .6f);
                    if (ok) s.tag.rectTransform.anchoredPosition = p;
                }
            }
        }

        // ================================================================ percentages (hidden unless the setting or the tutorial asks)
        private static void SetActiveSafe(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        private void ApplyPercentVisibility()
        {
            bool visible = PercentVisible;
            for (int i = 0; i < tickLabels.Count; i++) SetActiveSafe(tickLabels[i] != null ? tickLabels[i].gameObject : null, visible);
            for (int i = 0; i < tickMarks.Count; i++) SetActiveSafe(tickMarks[i] != null ? tickMarks[i].gameObject : null, true); // the 30/50/70 lines are always visible
            if (batteryPercentText != null) SetActiveSafe(batteryPercentText.gameObject, visible || phase == Phase.Locked);
        }

        // ================================================================ per frame (called from UpdateFeel)
        private void UpdateExtras(double now)
        {
            float dt = Time.deltaTime;

            if (showcase.Count > 0) UpdateShowcase(now);
            UpdateIntro(now);

            // score counts up instead of jumping
            if (scoreText != null && hudMode == HudMode.Game)
            {
                if (score < shownScore) shownScore = score;
                shownScore = Mathf.MoveTowards(shownScore, score, Mathf.Max(60f, (score - shownScore) * 8f) * dt);
                scoreText.text = $"SCORE  {Mathf.RoundToInt(shownScore):N0}";
                float pop = 1f + .16f * Mathf.Clamp01((score - shownScore) / 300f);
                scoreText.rectTransform.localScale = new Vector3(pop, pop, 1f);
            }

            // combo pulses on every hit and warms up (yellow -> orange) as the multiplier grows
            comboPulse = Mathf.MoveTowards(comboPulse, 0f, dt * 4f);
            if (comboText != null)
            {
                float s = 1f + .35f * comboPulse * comboPulse;
                comboText.rectTransform.localScale = new Vector3(s, s, 1f);
                float m = Mathf.InverseLerp(1f, multiplierMax, Multiplier);
                Color c = Color.Lerp(new Color(1f, .83f, .33f), new Color(1f, .4f, .2f), m);
                if (combo == 0) c.a = .65f;
                comboText.color = Color.Lerp(c, Color.white, comboPulse * .6f);
            }

            // the message line punches in whenever its text changes
            if (feedbackText != null)
            {
                if (feedbackText.text != lastFeedbackText)
                {
                    lastFeedbackText = feedbackText.text;
                    if (!string.IsNullOrEmpty(lastFeedbackText)) feedbackPunch = 1f;
                }
                feedbackPunch = Mathf.MoveTowards(feedbackPunch, 0f, dt * 5f);
                float f = 1f + .18f * feedbackPunch * feedbackPunch;
                feedbackText.rectTransform.localScale = new Vector3(f, f, 1f);
            }

            // the battery trembles while it is about to blow
            float danger = phase == Phase.Charging && fullTimer > 0f ? Mathf.Clamp01(fullTimer / thermalSeconds) : 0f;
            if (batteryRoot != null)
                batteryRoot.anchoredPosition = batteryBasePos + (danger > 0f ? Random.insideUnitCircle * (1.5f + danger * 5f) : Vector2.zero);

            // sound: the buzz loop for charging, and the music (menu / play / result) follows the game state
            if (audio != null)
            {
                if (chargeHum != null && chargeHum.clip == null && audio.ChargeLoop != null) chargeHum.clip = audio.ChargeLoop;
                int mode = holdForMenu ? 0 : (gameOver ? 2 : 1);
                audio.Tick(Time.unscaledDeltaTime, mode, director != null ? (float)director.GetIntensity() : 0f,
                    FeverActive && !holdForMenu, FreezeActive && !holdForMenu, songBeat, began && !holdForMenu);
            }

            // hand the current state to the juice layer
            if (juice != null)
            {
                bool fever = FeverActive && !holdForMenu;
                bool freeze = FreezeActive && !holdForMenu;
                Vector3 hammerPos = new Vector3(HammerX, ObjectY + .5f, 0f);
                if (fever && !wasFeverFx) juice.FeverBurst(hammerPos);
                if (freeze && !wasFreezeFx) juice.FreezeBurst(hammerPos);
                wasFeverFx = fever;
                wasFreezeFx = freeze;
                bool urgent = began && !gameOver && !holdForMenu && sessionSeconds - sessionElapsed <= 10.0;
                bool hasCap = capacitorLamp != null;
                juice.Tick(dt, fever, freeze, phase == Phase.Charging && !gameOver, energy, danger, urgent, hasCap,
                    hasCap ? capacitorLamp.position : Vector3.zero);
            }
        }

        // ================================================================ juice hooks
        private void OnSmashSuccessFx(Vector3 pos, int tier)
        {
            if (juice == null) return;
            juice.Hit(pos + Vector3.up * .45f, tier, combo);
            if (tier >= 1) juice.HitStop(tier >= 2 ? .07f : .045f);
        }

        private void OnFeverHitFx(Vector3 pos) { if (juice != null) juice.MiniHit(pos); }

        private void OnWeakFx(Vector3 pos) { if (juice != null) juice.Weak(pos); }

        private void OnExplosionFx(Vector3 pos, bool big) { if (juice != null) juice.Explosion(pos, big); }

        // ================================================================ sound helpers
        private static readonly int[] FeverLadder = { 0, 2, 4, 7, 9, 12 };

        private void PlaySfx(ArcadeAudio.Id id, float volume = 1f, float pitch = 1f)
        {
            if (!feedbackSounds || audio == null) return;
            audio.Play(id, volume, pitch, .03f);
        }

        private void PlayTickSfx(int tier)
        {
            PlaySfx(tier <= 0 ? ArcadeAudio.Id.Tick0 : (tier == 1 ? ArcadeAudio.Id.Tick1 : ArcadeAudio.Id.Tick2));
        }

        // every object has its own impact sound
// every object has its own impact sound; the "ting" on top climbs with the streak (combo 1 -> 5, then stays at the top)
        private void PlayHitSfx(ArcadeObjectType type)
        {
            if (!feedbackSounds || audio == null) return;
            int t;
            switch (type)
            {
                case ArcadeObjectType.Soft: t = 0; break;
                case ArcadeObjectType.Medium: t = 1; break;
                case ArcadeObjectType.Hard: t = 2; break;
                case ArcadeObjectType.Frenzy: t = 3; break;
                case ArcadeObjectType.Freeze: t = 4; break;
                default: t = 2; break;
            }
            int level = Mathf.Clamp(combo, 1, 5) - 1;
            audio.PlayHit(t, level, .85f + .03f * level);
        }

        // golden hits during fever climb a major scale, so mashing J plays a little riff
// golden hits in fever follow the same streak ladder as normal hits
        private void FeverZapSfx(int hits)
        {
            if (!feedbackSounds || audio == null) return;
            int level = Mathf.Clamp(combo, 1, 5) - 1;
            audio.PlayHit(3, level, .8f + .03f * level);
        }

        private void PlayTransferSfx(float energyValue)
        {
            PlaySfx(ArcadeAudio.Id.Transfer, .8f, .85f + .5f * Mathf.Clamp01(energyValue));
        }

        private void MilestoneSfx(int comboValue)
        {
            PlaySfx(ArcadeAudio.Id.Milestone, .8f, 1f + Mathf.Min(.2f, (comboValue / 5 - 1) * .025f));
        }

        // ================================================================ misc helpers
        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        private static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }
    }
}
