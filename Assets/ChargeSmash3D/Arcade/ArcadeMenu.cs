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
    //  MAIN MENU + SETTINGS + FIRST-TIME TUTORIAL (built from code, same look as the in-game HUD)
    //
    //  * Main:      CHƠI / HƯỚNG DẪN / CÀI ĐẶT
//  * Settings:  bật / tắt hiện % trên vật và tụ điện (mặc định TẮT)
    //  * Tutorial:  chạy tự động ở lần chơi đầu tiên (PlayerPrefs), có thể xem lại ở nút HƯỚNG DẪN.
    //               Các trang 2 và 3 cho tập sạc / đập thật ngay trên máy.
    //  Điều khiển: chuột, hoặc phím lên / xuống + Enter, Esc để quay lại.
    // ======================================================================================
    public sealed class ArcadeMenu : MonoBehaviour
    {
        public const string PercentKey = "ChargeSmash_ShowPercent";
        public const string TutorialKey = "ChargeSmash_TutorialDone";
        private const string HighScoreKey = "ChargeSmash_Arcade_HighScore";

        private enum View { Hidden, Main, Settings, Tutorial }

        private sealed class Btn
        {
            public RectTransform rt;
            public Image border, fill;
            public Text label;
            public System.Action click;
            public float hover;
            public bool primary;
            public int slider = -1; // 0 master, 1 music, 2 sfx (volume rows in Settings)
            public RectTransform track, bar, knob;
            public Text valueText;
        }

        private sealed class Page
        {
            public string title, body;
            public bool keys, jKey;
            public string keyA, keyB;
        }

        private static readonly Vector2 C = new Vector2(.5f, .5f);
        private static readonly Color Orange = new Color(1f, .55f, .12f);
        private static readonly Color KeyFace = new Color(.13f, .17f, .22f);

        private ArcadeGame game;
        private Font font;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform canvasRect, mainRoot, settingsRoot, tutorialRoot, keyRow, jGroup;
        private Image dim, fKeyFace, jKeyFace;
        private Text splashText;
        private Image logoImage;
        private ArcadeLevelSelect levelSelect;
        private static Sprite btnDefault, btnSelected;
        private const float BtnPpu = 1.8f; // Figma 2x sprites on the 1600 x 900 menu canvas
        // key face inside ui_btn_*.png: 58 / 70 / 44 sprite px from the sides / bottom / top, on this canvas
        private const float FaceSide = 58f / BtnPpu, FaceBottom = 70f / BtnPpu, FaceTop = 44f / BtnPpu;
        private Text titleText, highScoreText, settingsValue, settingsDesc, tutTitle, tutBody, tutPageText, keyLabelA, keyLabelB;
        private Btn toggleBtn, skipBtn, prevBtn, nextBtn;

        private readonly List<Btn> mainButtons = new List<Btn>();
        private readonly List<Btn> settingsButtons = new List<Btn>();
        private readonly List<Btn> tutorialButtons = new List<Btn>();
        private readonly List<Page> pages = new List<Page>();

        private View view = View.Hidden;
        private int selected, pageIndex;
        private bool replay;
        private float showT, jFlash;
        private Vector2 lastPointer;
        private View soundView;
        private int dragRow = -1;
        private float volSoundT;
        private int soundSel;

        public bool IsOpen => view != View.Hidden;

        // ================================================================ setup
        public void Init(ArcadeGame g, Font f)
        {
            game = g;
            font = f;

            GameObject go = new GameObject("Arcade Menu", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = .5f;
            group = go.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            canvasRect = (RectTransform)go.transform;

            BuildPages();
            dim = ArcadeUi.Fill(ArcadeUi.Stretch(canvasRect, "Dim"), new Color(0f, 0f, 0f, .55f));
            BuildMain();
            BuildSettings();
            BuildTutorial();
            levelSelect = ArcadeLevelSelect.Create(game, this);
            SetView(View.Hidden);
        }

        private static string Num(float value) => value.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');

        private void BuildPages()
        {
            string hold = Num(game.thermalSeconds);
            string lockTime = Num(game.paralysisSeconds);
            pages.Clear();
            pages.Add(new Page
            {
                title = "CÁC ĐỒ VẬT TRÊN BĂNG CHUYỀN",
                body = "Mỗi vật cần <color=#FFD966>ĐỦ ĐIỆN</color> mới đập vỡ: <color=#FFD966>HOA QUẢ</color> (táo, dưa hấu, chuối) 30%, <color=#FFD966>LON</color> (nước ngọt, đồ hộp) 50%, <color=#FFD966>ĐÁ QUÝ</color> (ruby, kim cương, ngọc lục bảo) 70%.\n" +
                       "<color=#FFD966>PIN VÀNG</color> (30%) bật chế độ FEVER, bấm SPACE liên tục. <color=#7FE3FF>TỤ BĂNG</color> (50%) làm chậm băng chuyền. <color=#D9A0FF>PIN NỔ</color> thì ĐỪ NG ĐẬP, cứ để nó trôi qua.\n" +
                       "Vật nào không đập vỡ sẽ chạy hết băng chuyền rồi rơi vào thùng rác, không bị trừ gì."
            });
            pages.Add(new Page
            {
                title = "SẠC ĐIỆN VÀ ĐẬP",
                body = "<color=#FFD966>GIỮ SPACE</color> để sạc tụ điện: nhìn cột sáng trong cửa sổ của tụ lớn, giữ càng lâu điện càng nhiều.\n" +
                       "<color=#FFD966>THẢ SPACE</color>: tụ xả điện sang búa, búa tự nâng lên, dừng một nhịp rồi tự đập xuống.\n" +
                       "Vạch <color=#FFD966>30 / 50 / 70%</color> trên thân tụ giúp bạn căn mức điện. Thử ngay trên máy!",
                keys = true,
                keyA = "GIỮ SPACE  =  SẠC TỤ\nTHẢ SPACE  =  BÚA TỰ ĐẬP"
            });
            pages.Add(new Page
            {
                title = "TỤ ĐẦY 100% THÌ SAO?",
                body = "Giữ SPACE ở mức 100% quá <color=#FF8A6A>" + hold + " giây</color> là <color=#FF8A6A>NỔ TỤ</color>: " +
                       "búa tê liệt " + lockTime + " giây và mất combo.\n" +
                       "Đập trúng PIN NỔ cũng bị y hệt. Tụ chớp đỏ cam và rung lên nghĩa là sắp nổ, thả SPACE ngay!\n" +
                       "Cứ thử giữ SPACE thật lâu để xem tụ báo động (ở đây không sao đâu).",
                keys = true,
                keyA = "GIỮ SPACE Ở 100% QUÁ LÂU  =  NỔ TỤ\n<color=#FF8A6A>TÊ LIỆT " + lockTime + "s  •  MẤT COMBO</color>"
            });
            pages.Add(new Page
            {
                title = "SẴN SÀNG!",
                body = "Đập liên tiếp để tăng <color=#FFD966>COMBO</color> (tối đa ×4). Hết 120 giây là kết thúc, không có thua sớm.\n" +
                       "Game mặc định không hiện %: hãy nhìn cột sáng và các vạch 30 / 50 / 70 trên tụ, độ cao của búa. Combo càng dài, tiếng \"ting\" càng cao (lên đến lần thứ 5).\n" +
                       "Muốn xem % thì bật trong CÀI ĐẶT ở menu chính."
            });
        }

        private Btn MakeBtn(Transform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, bool primary, System.Action click)
        {
            RectTransform rt = ArcadeUi.Rect(parent, "Btn " + text, anchor, anchor, pos, size);
            Image border = ArcadeUi.Fill(rt, ArcadeUi.Gold);
            RectTransform inner = ArcadeUi.Stretch(rt, "Fill");
            inner.offsetMin = new Vector2(3f, 3f);
            inner.offsetMax = new Vector2(-3f, -3f);
            Image fill = ArcadeUi.Fill(inner, primary ? new Color(1f, .72f, .2f, .95f) : ArcadeUi.Panel);
            if (btnDefault == null) btnDefault = ArcadeHudKit.Sprite("ui_btn_default");
            if (btnSelected == null) btnSelected = ArcadeHudKit.Sprite("ui_btn_selected");
            bool skin = btnDefault != null && btnSelected != null;
            if (skin)
            {
                // Figma "Menu / Mechanical key": the sprite is the whole button, the old flat fill goes away
                border.sprite = btnDefault;
                border.type = Image.Type.Sliced;
                border.pixelsPerUnitMultiplier = BtnPpu;
                border.color = Color.white;
                fill.color = new Color(0f, 0f, 0f, 0f);
                // the key needs its Figma proportions: below ~100 px the rims eat the face and the text spills over
                rt.sizeDelta = new Vector2(Mathf.Max(size.x, 480f), Mathf.Max(size.y, 96f));
                // content (label, slider) sits on the key face only, not on the rims and the shadow
                inner.offsetMin = new Vector2(FaceSide, FaceBottom);
                inner.offsetMax = new Vector2(-FaceSide, -FaceTop);
            }
            Text label = ArcadeUi.StretchLabel(inner, "Label", fontSize, TextAnchor.MiddleCenter,
                skin ? ArcadeHudKit.Cream : (primary ? new Color(.1f, .07f, .02f) : Color.white), skin ? ArcadeHudKit.Value : font, !primary && !skin);
            label.text = text;
            if (skin)
            {
                // one line, centred on the face; ArcadeHudKit.FitWidth shrinks it only if it is too wide
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                ArcadeHudKit.FitWidth(label, rt.sizeDelta.x - 2f * FaceSide - 20f);
            }
            return new Btn { rt = rt, border = border, fill = fill, label = label, click = click, primary = primary && !skin };
        }

        private void BuildMain()
        {
            mainRoot = ArcadeUi.Stretch(canvasRect, "Main");

            titleText = ArcadeUi.Label(mainRoot, "Title", C, new Vector2(0f, 235f), new Vector2(1500f, 150f), 118,
                TextAnchor.MiddleCenter, ArcadeUi.Gold, font, true);
            titleText.text = "CHARGE & SMASH";
            Sprite logo = ArcadeHudKit.Sprite("ui_logo");
            if (logo != null)
            {
                // Figma "07 Brand / Charge&Smash logo" replaces the text title
                RectTransform lr = ArcadeUi.Rect(mainRoot, "Logo", C, C, new Vector2(0f, 262f), new Vector2(620f, 358f));
                logoImage = lr.gameObject.AddComponent<Image>();
                logoImage.sprite = logo;
                logoImage.preserveAspect = true;
                logoImage.raycastTarget = false;
                titleText.gameObject.SetActive(false);
            }
            Outline outline = titleText.GetComponent<Outline>();
            outline.effectDistance = new Vector2(4f, -4f);
            outline.effectColor = new Color(.25f, .08f, 0f, .95f);
            Shadow shadow = titleText.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .55f);
            shadow.effectDistance = new Vector2(0f, -9f);

            Text sub = ArcadeUi.Label(mainRoot, "Subtitle", C, new Vector2(0f, 142f), new Vector2(700f, 40f), 30,
                TextAnchor.MiddleCenter, ArcadeUi.GoldText, font, true);
            sub.text = "CHẾ ĐỘ LEVEL  •  " + ArcadeLevels.Count + " MÀN";
            sub.font = ArcadeHudKit.Label;
            sub.fontSize = 24;
            sub.rectTransform.anchoredPosition = new Vector2(0f, 68f);
            ArcadeUi.Fill(ArcadeUi.Rect(mainRoot, "Bar L", C, C, new Vector2(-300f, 68f), new Vector2(150f, 3f)), ArcadeUi.Gold);
            ArcadeUi.Fill(ArcadeUi.Rect(mainRoot, "Bar R", C, C, new Vector2(300f, 68f), new Vector2(150f, 3f)), ArcadeUi.Gold);

            mainButtons.Clear();
            mainButtons.Add(MakeBtn(mainRoot, "CHƠI", C, new Vector2(0f, -10f), new Vector2(480f, 108f), 38, true, OnPlay));
            mainButtons.Add(MakeBtn(mainRoot, "HƯỚNG DẪN", C, new Vector2(0f, -126f), new Vector2(480f, 108f), 34, false, OnTutorialButton));
            mainButtons.Add(MakeBtn(mainRoot, "CÀI ĐẶT", C, new Vector2(0f, -242f), new Vector2(480f, 108f), 34, false, OnSettingsButton));
            if (Application.platform != RuntimePlatform.WebGLPlayer) // a browser tab cannot be closed from the game
                mainButtons.Add(MakeBtn(mainRoot, "THOÁT GAME", C, new Vector2(0f, -358f), new Vector2(480f, 108f), 34, false, OnQuit));

            highScoreText = ArcadeUi.Label(mainRoot, "High score", C, new Vector2(0f, -258f), new Vector2(700f, 36f), 26,
                TextAnchor.MiddleCenter, ArcadeUi.Cream, font, true);
            // Minecraft-style splash next to the logo: tilted, bouncing, shows the record
            highScoreText.gameObject.SetActive(false);
            splashText = ArcadeUi.Label(mainRoot, "Splash", C, new Vector2(515f, 208f), new Vector2(760f, 60f), 40,
                TextAnchor.MiddleCenter, new Color(1f, .96f, .25f), font, true);
            Outline splashOutline = splashText.GetComponent<Outline>();
            splashOutline.effectDistance = new Vector2(2.5f, -2.5f);
            splashOutline.effectColor = new Color(.25f, .12f, 0f, .95f);
            splashText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 14f);
            Text hint = ArcadeUi.Label(mainRoot, "Hint", C, new Vector2(0f, -428f), new Vector2(1200f, 30f), 20,
                TextAnchor.MiddleCenter, new Color(.8f, .9f, 1f, .75f), font, true);
            hint.text = "SPACE: GIỮ ĐỂ SẠC, THẢ ĐỂ ĐẬP   •   ESC: VỀ MENU   |   CHUỘT HOẶC PHÍM LÊN / XUỐNG + ENTER";
        }

private void BuildSettings()
        {
            settingsRoot = ArcadeUi.Stretch(canvasRect, "Settings");
            RectTransform inner;
            ArcadeUi.Frame(settingsRoot, "Panel", C, new Vector2(0f, -10f), new Vector2(920f, 720f), out inner);

            Text title = ArcadeUi.Label(settingsRoot, "Title", C, new Vector2(0f, 285f), new Vector2(800f, 70f), 56,
                TextAnchor.MiddleCenter, ArcadeUi.Gold, font, true);
            title.text = "CÀI ĐẶT";

            toggleBtn = MakeBtn(settingsRoot, "HIỆN % TRÊN VẬT VÀ TỤ", C, new Vector2(0f, 196f), new Vector2(820f, 98f), 30, false, TogglePercent);
            toggleBtn.label.alignment = TextAnchor.MiddleLeft;
            RectTransform labelRt = toggleBtn.label.rectTransform;
            labelRt.offsetMin = new Vector2(34f, 0f);
            RectTransform fillRt = (RectTransform)toggleBtn.rt.Find("Fill");
            settingsValue = ArcadeUi.StretchLabel(fillRt, "Value", 30, TextAnchor.MiddleRight, Color.white, font, true, 0f, 34f);

            settingsDesc = ArcadeUi.Label(settingsRoot, "Desc", C, new Vector2(0f, 116f), new Vector2(800f, 56f), 22,
                TextAnchor.UpperCenter, ArcadeUi.Cream, font, true, true);

            settingsButtons.Clear();
            settingsButtons.Add(toggleBtn);
            settingsButtons.Add(MakeSlider(settingsRoot, "ÂM LƯỢNG TỔNG", new Vector2(0f, 36f), 0));
            settingsButtons.Add(MakeSlider(settingsRoot, "NHẠC NỀN", new Vector2(0f, -62f), 1));
            settingsButtons.Add(MakeSlider(settingsRoot, "HIỆU ỨNG (SFX)", new Vector2(0f, -160f), 2));
            settingsButtons.Add(MakeBtn(settingsRoot, "QUAY LẠI", C, new Vector2(0f, -262f), new Vector2(480f, 98f), 34, true, ShowMain));

            Text hint = ArcadeUi.Label(settingsRoot, "Hint", C, new Vector2(0f, -340f), new Vector2(800f, 24f), 18,
                TextAnchor.MiddleCenter, new Color(.8f, .9f, 1f, .75f), font, true);
            hint.text = "KÉO CHUỘT TRÊN THANH, HOẶC CHỌN HÀNG RỒI BẤM ← / → ĐỂ CHỈNH ÂM LƯỢNG";
        }

        private void BuildTutorial()
        {
            tutorialRoot = ArcadeUi.Stretch(canvasRect, "Tutorial");
            RectTransform inner;
            RectTransform panel = ArcadeUi.Frame(tutorialRoot, "Panel", new Vector2(.5f, 1f), new Vector2(60f, -24f), new Vector2(1000f, 330f), out inner);

            tutTitle = ArcadeUi.Label(panel, "Title", new Vector2(.5f, 1f), new Vector2(0f, -14f), new Vector2(940f, 50f), 38,
                TextAnchor.MiddleCenter, ArcadeUi.GoldText, font, true);
            tutBody = ArcadeUi.Label(panel, "Body", new Vector2(.5f, 1f), new Vector2(0f, -72f), new Vector2(920f, 180f), 24,
                TextAnchor.UpperCenter, Color.white, font, true, true);
            tutPageText = ArcadeUi.Label(panel, "Page", new Vector2(.5f, 0f), new Vector2(-130f, 44f), new Vector2(160f, 30f), 24,
                TextAnchor.MiddleCenter, new Color(.8f, .9f, 1f, .8f), font, true);

            skipBtn = MakeBtn(panel, "BỎ QUA", new Vector2(.5f, 0f), new Vector2(-385f, 16f), new Vector2(200f, 56f), 26, false, FinishTutorial);
            prevBtn = MakeBtn(panel, "TRƯỚC", new Vector2(.5f, 0f), new Vector2(90f, 16f), new Vector2(200f, 56f), 26, false, PrevPage);
            nextBtn = MakeBtn(panel, "TIẾP TỤC", new Vector2(.5f, 0f), new Vector2(355f, 16f), new Vector2(260f, 56f), 28, true, NextPage);
            foreach (Btn b in new[] { skipBtn, prevBtn, nextBtn })
            {
                b.rt.pivot = new Vector2(.5f, 0f);
                b.rt.anchoredPosition = b.rt.anchoredPosition; // keep the position, pivot only changes the origin
            }
            tutorialButtons.Clear();
            tutorialButtons.Add(skipBtn);
            tutorialButtons.Add(prevBtn);
            tutorialButtons.Add(nextBtn);

            // key cap that mirrors the real SPACE key (pages 2 and 3)
            keyRow = ArcadeUi.Rect(tutorialRoot, "Key Row", new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(60f, -376f), new Vector2(940f, 120f));
            ArcadeUi.Fill(keyRow, new Color(0f, 0f, 0f, .5f));
            MakeKeyCap(keyRow, "SPACE", new Vector2(-330f, 0f), 250f, out fKeyFace);
            keyLabelA = ArcadeUi.Label(keyRow, "Key A", C, new Vector2(110f, 0f), new Vector2(620f, 90f), 25,
                TextAnchor.MiddleLeft, Color.white, font, true);
            jGroup = ArcadeUi.Rect(keyRow, "Unused", C, C, Vector2.zero, Vector2.zero); // (the second key cap is gone: Space is the only key)
        }

        private void MakeKeyCap(RectTransform parent, string letter, Vector2 pos, float width, out Image face)
        {
            RectTransform outer = ArcadeUi.Rect(parent, "Key " + letter, C, C, pos, new Vector2(width, 88f));
            ArcadeUi.Fill(outer, new Color(.86f, .9f, .92f));
            RectTransform faceRt = ArcadeUi.Stretch(outer, "Face");
            faceRt.offsetMin = new Vector2(5f, 11f);
            faceRt.offsetMax = new Vector2(-5f, -4f);
            face = ArcadeUi.Fill(faceRt, KeyFace);
            Text text = ArcadeUi.StretchLabel(faceRt, "Letter", letter.Length > 1 ? 40 : 54, TextAnchor.MiddleCenter, ArcadeUi.GoldText, font, true);
            text.text = letter;
        }


        // ================================================================ views
        public void ShowMain() { SetView(View.Main); }

        public void Hide() { SetView(View.Hidden); }

        private void SetView(View v)
        {
            view = v;
            dragRow = -1;
            ArcadeAudio.SaveVolumes();
            selected = 0;
            showT = 0f;
            canvas.enabled = v != View.Hidden;
            group.alpha = 0f;
            dim.gameObject.SetActive(v == View.Main || v == View.Settings);
            mainRoot.gameObject.SetActive(v == View.Main);
            settingsRoot.gameObject.SetActive(v == View.Settings);
            tutorialRoot.gameObject.SetActive(v == View.Tutorial);
            if (v == View.Main) RefreshMain();
            if (v == View.Settings) RefreshSettings();
        }

private void RefreshMain()
        {
            int best = PlayerPrefs.GetInt(HighScoreKey, 0);
            string line = best > 0 ? "Kỷ lục: " + best.ToString("N0", CultureInfo.InvariantCulture) + "!" : "Chơi để lập kỷ lục!";
            highScoreText.text = line;
            if (splashText != null) splashText.text = line;
        }

private void RefreshSettings()
        {
            ArcadeAudio.LoadVolumes();
            bool on = game.showPercentSetting;
            settingsValue.text = on ? "BẬT" : "TẮT";
            settingsValue.color = on ? new Color(.55f, 1f, .45f) : new Color(1f, .5f, .4f);
            settingsDesc.text = on
                ? "Đang hiện % điện cần để đập trên từng vật, trên tụ điện và trong thông báo."
                : "Mặc định không hiện %. Hãy nhìn cột sáng và các vạch 30 / 50 / 70 trên thân tụ, độ cao của búa và tiếng \"ting\" ở mỗi mốc.";
            foreach (Btn b in settingsButtons)
                if (b.slider >= 0) SetSliderVisual(b, GetVol(b.slider));
        }

        private List<Btn> Current()
        {
            switch (view)
            {
                case View.Main: return mainButtons;
                case View.Settings: return settingsButtons;
                case View.Tutorial: return tutorialButtons;
                default: return null;
            }
        }

        // ================================================================ actions
        // CHƠI opens the level select (the endless Arcade is a button there); HƯỚNG DẪN replays level 1, which is the tutorial.
        private void OnPlay()
        {
            replay = false;
            if (levelSelect != null) { Hide(); levelSelect.Open(); return; }
            if (PlayerPrefs.GetInt(TutorialKey, 0) == 0) BeginTutorial();
            else StartGame();
        }

        private void OnTutorialButton()
        {
            replay = true;
            if (levelSelect != null) { Hide(); game.StartLevel(1); return; }
            BeginTutorial();
        }

        private void OnSettingsButton() { SetView(View.Settings); }

        private void OnQuit()
        {
            ArcadeAudio.SaveVolumes();
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---- volume sliders (Settings)
        private Btn MakeSlider(Transform parent, string text, Vector2 pos, int index)
        {
            Btn b = MakeBtn(parent, text, C, pos, new Vector2(820f, 94f), 28, false, null);
            b.label.alignment = TextAnchor.MiddleLeft;
            b.label.rectTransform.offsetMin = new Vector2(34f, 0f);
            RectTransform fillRt = (RectTransform)b.rt.Find("Fill");
            const float w = 340f;
            RectTransform track = ArcadeUi.Rect(fillRt, "Track", C, C, new Vector2(80f, 0f), new Vector2(w, 10f));
            ArcadeUi.Fill(track, new Color(1f, 1f, 1f, .2f));
            RectTransform bar = ArcadeUi.Rect(track, "Bar", new Vector2(0f, .5f), new Vector2(0f, .5f), Vector2.zero, new Vector2(0f, 12f));
            ArcadeUi.Fill(bar, ArcadeUi.Gold);
            RectTransform knob = ArcadeUi.Rect(track, "Knob", new Vector2(0f, .5f), C, Vector2.zero, new Vector2(16f, 26f));
            ArcadeUi.Fill(knob, new Color(1f, .95f, .75f));
            b.valueText = ArcadeUi.Label(fillRt, "Value", C, new Vector2(320f, 0f), new Vector2(100f, 40f), 26,
                TextAnchor.MiddleCenter, Color.white, font, true);
            b.slider = index;
            b.track = track;
            b.bar = bar;
            b.knob = knob;
            SetSliderVisual(b, GetVol(index));
            return b;
        }

        private static float GetVol(int i)
        {
            return i == 0 ? ArcadeAudio.Master : (i == 1 ? ArcadeAudio.Music : ArcadeAudio.Sfx);
        }

        private void SetVol(int i, float v)
        {
            v = Mathf.Clamp01(v);
            if (Mathf.Approximately(GetVol(i), v)) return;
            if (i == 0) ArcadeAudio.Master = v;
            else if (i == 1) ArcadeAudio.Music = v;
            else ArcadeAudio.Sfx = v;
            if (volSoundT > 0f) return;
            volSoundT = .12f; // preview sound while adjusting (the music is already audible)
            ArcadeAudio a = ArcadeAudio.Instance;
            if (i == 2 && a != null && a.Ready) a.PlayHit(1, 2, .9f);
            else if (i == 0) ArcadeAudio.PlayUi(ArcadeAudio.Id.UiClick);
        }

        private static void SetSliderVisual(Btn b, float v)
        {
            float w = b.track.rect.width;
            b.bar.sizeDelta = new Vector2(w * v, 12f);
            b.knob.anchoredPosition = new Vector2(w * v, 0f);
            bool off = v <= .001f;
            b.valueText.text = off ? "TẮT" : Mathf.RoundToInt(v * 100f) + "%";
            b.valueText.color = off ? new Color(1f, .5f, .4f) : Color.white;
        }

        private void UpdateSliders(List<Btn> list, int hover, Vector2 pointer)
        {
            if (list == null) return;
            volSoundT -= Time.unscaledDeltaTime;
            if (PointerClicked() && hover >= 0 && list[hover].slider >= 0) dragRow = hover;
            if (dragRow >= 0)
            {
                if (!PointerHeld()) { dragRow = -1; ArcadeAudio.SaveVolumes(); }
                else
                {
                    selected = dragRow;
                    Btn d = list[dragRow];
                    Vector2 local;
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(d.track, pointer, null, out local))
                    {
                        float w = d.track.rect.width;
                        SetVol(d.slider, Mathf.Round(Mathf.Clamp01((local.x + w * .5f) / w) * 20f) / 20f);
                    }
                }
            }
            else if (selected >= 0 && selected < list.Count && list[selected].slider >= 0)
            {
                int dir = (RightPressed() ? 1 : 0) - (LeftPressed() ? 1 : 0);
                if (dir != 0)
                {
                    int i = list[selected].slider;
                    SetVol(i, Mathf.Round((GetVol(i) + dir * .1f) * 20f) / 20f);
                    ArcadeAudio.SaveVolumes();
                }
            }
            foreach (Btn b in list)
                if (b.slider >= 0) SetSliderVisual(b, GetVol(b.slider));
        }

        private static bool PointerHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.isPressed;
#else
            return Input.GetMouseButton(0);
#endif
        }

        private void TogglePercent()
        {
            bool value = !game.showPercentSetting;
            game.showPercentSetting = value;
            PlayerPrefs.SetInt(PercentKey, value ? 1 : 0);
            PlayerPrefs.Save();
            RefreshSettings();
        }

        private void StartGame()
        {
            Hide();
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiStart);
            game.MenuStartGame();
        }

        private void BeginTutorial()
        {
            game.MenuEnterTutorial();
            SetView(View.Tutorial);
            SetPage(0);
        }

        private void SetPage(int index)
        {
            pageIndex = Mathf.Clamp(index, 0, pages.Count - 1);
            Page page = pages[pageIndex];
            bool last = pageIndex == pages.Count - 1;
            tutTitle.text = page.title;
            tutBody.text = page.body;
            tutPageText.text = (pageIndex + 1) + " / " + pages.Count;
            nextBtn.label.text = last ? "BẮT ĐẦU CHƠI" : "TIẾP TỤC";
            skipBtn.label.text = replay ? "THOÁT" : "BỎ QUA";
            prevBtn.rt.gameObject.SetActive(pageIndex > 0);
            keyRow.gameObject.SetActive(page.keys);
            keyLabelA.text = page.keyA ?? "";
            selected = tutorialButtons.IndexOf(nextBtn);
            showT = Mathf.Min(showT, .6f);
            game.MenuSetTutorialPage(pageIndex);
        }

        private void NextPage()
        {
            if (pageIndex >= pages.Count - 1) FinishTutorial();
            else SetPage(pageIndex + 1);
        }

        private void PrevPage()
        {
            if (pageIndex > 0) SetPage(pageIndex - 1);
        }

        private void FinishTutorial()
        {
            PlayerPrefs.SetInt(TutorialKey, 1);
            PlayerPrefs.Save();
            if (replay) LeaveToMain();
            else StartGame();
        }

        private void LeaveToMain()
        {
            game.MenuEnterMain();
            ShowMain();
        }

        // ================================================================ per-frame
        private void Update()
        {
            if (view == View.Hidden) return;
            float dt = Time.unscaledDeltaTime;
            showT = Mathf.MoveTowards(showT, 1f, dt * 4.5f);
            group.alpha = showT;
            float ease = 1f - Mathf.Pow(1f - showT, 3f);
            if (view == View.Main || view == View.Settings)
            {
                RectTransform active = view == View.Main ? mainRoot : settingsRoot;
                float s = Mathf.Lerp(.94f, 1f, ease);
                active.localScale = new Vector3(s, s, 1f);
            }

            List<Btn> list = Current();
            Vector2 pointer = PointerPos();
            bool moved = (pointer - lastPointer).sqrMagnitude > 4f;
            lastPointer = pointer;
            int hover = HoverIndex(list, pointer);
            if (moved && hover >= 0) selected = hover;

            if (view == View.Tutorial) UpdateTutorial(dt, hover);
            else
            {
                if (view == View.Settings) UpdateSliders(list, hover, pointer);
                if (UpPressed()) selected = (selected - 1 + list.Count) % list.Count;
                if (DownPressed()) selected = (selected + 1) % list.Count;
                if (PointerClicked() && hover >= 0)
                {
                    selected = hover;
                    Activate(list[hover]);
                }
                else if (ConfirmPressed()) Activate(list[Mathf.Clamp(selected, 0, list.Count - 1)]);
                else if (BackPressed() && view == View.Settings) ShowMain();
            }

            // soft tick whenever the highlighted button (or tutorial page) changes
            if (view != soundView) { soundView = view; soundSel = selected; }
            else if (selected != soundSel)
            {
                soundSel = selected;
                if (showT > .3f) ArcadeAudio.PlayUi(ArcadeAudio.Id.UiHover);
            }

            List<Btn> now = Current();
            if (now != null) AnimateButtons(now, dt);
            if (view == View.Main && logoImage != null)
            {
                float lp = 1f + .018f * Mathf.Sin(Time.unscaledTime * 2.2f);
                logoImage.rectTransform.localScale = new Vector3(lp, lp, 1f);
            }
            if (view == View.Main && titleText != null)
            {
                float pulse = 1f + .025f * Mathf.Sin(Time.unscaledTime * 2.2f);
                titleText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
                titleText.color = Color.Lerp(ArcadeUi.Gold, new Color(1f, .9f, .55f), .5f + .5f * Mathf.Sin(Time.unscaledTime * 1.6f));
            }
            if (view == View.Main && splashText != null)
            {
                float bounce = 1f + .09f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5.2f));
                splashText.rectTransform.localScale = new Vector3(bounce, bounce, 1f);
            }
        }

        private void UpdateTutorial(float dt, int hover)
        {
            if (LeftPressed() && pageIndex > 0) { PrevPage(); return; }
            bool practice = pageIndex == 1 || pageIndex == 2; // Space is the game key on those pages, so only Enter turns the page
            if (RightPressed() || (practice ? EnterPressed() : ConfirmPressed())) { NextPage(); return; }
            if (PointerClicked() && hover >= 0) { Activate(tutorialButtons[hover]); return; }
            if (BackPressed()) { LeaveToMain(); return; }

            if (keyRow.gameObject.activeSelf) fKeyFace.color = SpaceHeld() ? Orange : KeyFace;
        }

        private static void Activate(Btn b)
        {
            if (b == null || b.click == null) return;
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiClick);
            b.click();
        }

        private static int HoverIndex(List<Btn> list, Vector2 pointer)
        {
            if (list == null) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].rt.gameObject.activeInHierarchy) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(list[i].rt, pointer, null)) return i;
            }
            return -1;
        }

        private void AnimateButtons(List<Btn> list, float dt)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Btn b = list[i];
                float target = i == selected ? 1f : 0f;
                b.hover = Mathf.MoveTowards(b.hover, target, dt * 9f);
                if (b.border != null && b.border.sprite != null && btnSelected != null)
                {
                    b.border.sprite = b.hover > .5f ? btnSelected : btnDefault;
                    b.border.color = Color.white;
                    b.label.color = Color.Lerp(ArcadeHudKit.Cream, ArcadeHudKit.Active, b.hover);
                    float ks = 1f + .05f * b.hover;
                    b.rt.localScale = new Vector3(ks, ks, 1f);
                    continue;
                }
                Color baseFill = b.primary ? new Color(1f, .72f, .2f, .95f) : ArcadeUi.Panel;
                Color hotFill = b.primary ? new Color(1f, .84f, .42f, 1f) : new Color(.18f, .13f, .05f, .96f);
                b.fill.color = Color.Lerp(baseFill, hotFill, b.hover);
                b.border.color = Color.Lerp(ArcadeUi.Gold, Color.white, b.hover * .55f);
                float s = 1f + .06f * b.hover;
                b.rt.localScale = new Vector3(s, s, 1f);
                if (!b.primary) b.label.color = Color.Lerp(Color.white, ArcadeUi.GoldText, b.hover);
            }
        }

        // ================================================================ input helpers (new Input System or legacy)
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

        private static bool UpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W);
#endif
        }

        private static bool DownPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.sKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S);
#endif
        }

        private static bool LeftPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.leftArrowKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.LeftArrow);
#endif
        }

        private static bool RightPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rightArrowKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.RightArrow);
#endif
        }

        private static bool ConfirmPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame ||
                                                Keyboard.current.numpadEnterKey.wasPressedThisFrame ||
                                                Keyboard.current.spaceKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
#endif
        }

        private static bool BackPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        private static bool SpaceHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.isPressed;
#else
            return Input.GetKey(KeyCode.Space);
#endif
        }

        // Enter only: on the practice pages Space is the game key, so it must not turn the page
        private static bool EnterPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
#endif
        }
    }
}
