using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  LEVEL TUTORIALS
    //  Mobile-game style: the screen goes dark except a soft spotlight on the thing being explained,
    //  the camera eases in on it, one short line at a time (key words in amber), and the player only
    //  ever does one thing per step. Slow motion is used at the moment that matters (release / impact).
    //  Space / Enter / click = next line. Esc = back to the menu (handled by ArcadeGame).
    // ======================================================================================
    public sealed class ArcadeTutorial : MonoBehaviour
    {
        private enum Pos { Top, Bottom, Center, Left, Right }

        private const string A = "<color=#FFCB37>";   // amber key word
        private const string E = "</color>";
        /// <summary>Beats in front of the hammer: inside the strike zone, clear of the resting hammer head.</summary>
        private const float UnderHammer = .3f;

        private ArcadeGame game;
        private ArcadeLevelDef def;
        private Coroutine routine;

        // overlay
        private Canvas canvas;
        private RectTransform root, dimRoot, hole, dimT, dimB, dimL, dimR;
        private CanvasGroup dimGroup;
        private float dimAlpha, dimTarget;
        private Vector2 holeC, holeS, holeTargetC, holeTargetS;
        private Func<Rect?> spot;   // spotlight target in canvas coordinates (null = no hole)
        private bool holeSnap;

        // caption
        private RectTransform capRoot;
        private CanvasGroup capGroup;
        private Text capText, capHint;
        private Image capStripe;
        private float capT, capTarget;
        private Vector2 capPos, capPosTarget;

        // title card
        private RectTransform titleRoot;
        private CanvasGroup titleGroup;
        private Text titleBig, titleSmall;
        private Image titleLogo;
        private float titleTarget;

        // practice chip
        private RectTransform chipRoot;
        private CanvasGroup chipGroup;
        private Text chipText;
        private float chipTarget;

        private string lastImpact;
        private int impactCount;

        public bool Running => routine != null;
        /// <summary>Automation hook (tests / editor scripts): acts like one press of Space on a "next" prompt.</summary>
        [System.NonSerialized] public bool debugTap;
        public string CurrentCaption => capText != null && capTarget > 0f ? capText.text : (titleGroup != null && titleTarget > 0f ? titleBig.text + " " + titleSmall.text : "");

        // ================================================================ lifecycle
        public void Run(ArcadeGame g, ArcadeLevelDef d)
        {
            Stop();
            game = g;
            def = d;
            if (canvas == null) Build();
            canvas.enabled = true;
            game.LevelImpactEvent -= OnImpact;
            game.LevelImpactEvent += OnImpact;
            routine = StartCoroutine(Script());
        }

        public void Stop()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            if (game != null)
            {
                game.LevelImpactEvent -= OnImpact;
                game.TutDemoHold(false);
                game.TutUnfocus();
            }
            ArcadeSpaceKeyHud.ForceHidden = false;
            ArcadeSpaceKeyHud.HintPulse = false;
            ArcadeSpaceKeyHud.Emphasis = 0f;
            Time.timeScale = 1f;
            dimTarget = dimAlpha = 0f;
            capTarget = capT = 0f;
            titleTarget = 0f;
            chipTarget = 0f;
            spot = null;
            if (dimGroup != null) dimGroup.alpha = 0f;
            if (capGroup != null) capGroup.alpha = 0f;
            if (titleGroup != null) titleGroup.alpha = 0f;
            if (chipGroup != null) chipGroup.alpha = 0f;
        }

        private void OnDestroy() { if (game != null) game.LevelImpactEvent -= OnImpact; }

        private void OnImpact(string kind, ArcadeObjectType type)
        {
            lastImpact = kind;
            impactCount++;
        }

        // ================================================================ the scripts
        private IEnumerator Script()
        {
            game.TutLockInput(true);
            game.TutFreezeBelt(true);
            game.TutPercent(def.tutorial != ArcadeTutorialKind.None && def.tutorial != ArcadeTutorialKind.ObjectiveOnly && def.tutorial != ArcadeTutorialKind.FirstTimer); // the % labels help while learning; off for real play
            ArcadeSpaceKeyHud.ForceHidden = true;
            if (game.LevelHud != null) game.LevelHud.SetVisible(false);
            yield return null;

            switch (def.tutorial)
            {
                case ArcadeTutorialKind.Basics: yield return Basics(); break;
                case ArcadeTutorialKind.NewCan: yield return NewObject(ArcadeObjectType.Medium, 1); break;
                case ArcadeTutorialKind.NewGem: yield return NewObject(ArcadeObjectType.Hard, 2); break;
                case ArcadeTutorialKind.Combined: yield return Combined(); break;
                case ArcadeTutorialKind.NewFreeze: yield return NewBuff(ArcadeObjectType.Freeze); break;
                case ArcadeTutorialKind.NewFever: yield return NewBuff(ArcadeObjectType.Frenzy); break;
                case ArcadeTutorialKind.NewHazard: yield return NewHazard(); break;
                default: yield return LevelTitle(); break;
            }

            if (def.practiceSeconds > 0f) yield return Practice(def.practiceSeconds, def.practiceGapSeconds);
            yield return ObjectiveReveal();

            // go!
            Dim(0f);
            HideCaption();
            ArcadeSpaceKeyHud.ForceHidden = false;
            ArcadeSpaceKeyHud.Emphasis = 0f;
            game.TutUnfocus();
            game.TutBeginPlay();
            if (game.LevelHud != null) game.LevelHud.ShowBanner("BẮT ĐẦU!", "Giữ SPACE để nạp • thả ra để đập", ArcadeHudKit.Amber, 1.6f);
            routine = null;
            canvas.enabled = false;
        }

        // ---------------------------------------------------------------- level 1
        private IEnumerator Basics()
        {
            Dim(.86f);
            SpotNone();
            yield return Title("WELCOME TO\nCHARGE & SMASH", "", true);
            yield return Title("", $"Đã đến lúc chúng ta tận dụng sức mạnh của\n{A}Nguyên lý Nạp và Xả{E}!", false);
            HideTitle();

            // the power supply
            Dim(.78f);
            game.TutFocus(game.BatteryWorld, .35f);
            SpotWorld(() => game.BatteryWorld, 220f, 230f);
            yield return Say($"Đây là {A}nguồn điện{E}, thứ cung cấp năng lượng\nđể bạn vận hành các cỗ máy.", Pos.Right);

            // the capacitor: charging
            game.TutFocus(game.CapacitorWorld, .45f);
            SpotWorld(() => game.CapacitorWorld, 300f, 470f);
            yield return Say($"Còn đây là {A}tụ điện{E}.", Pos.Right);
            yield return Say($"Tụ điện có thể {A}tích trữ{E} và {A}giải phóng{E} năng lượng\ndưới dạng điện trường.", Pos.Right, false);
            Time.timeScale = .7f;
            game.TutDemoHold(true);
            yield return WaitUntil(() => game.Energy >= .6f, 4f);
            game.TutFreezeCharge(true);
            Time.timeScale = 1f;
            yield return WaitTap();

            yield return Say($"Khi nối với nguồn điện, tụ tích trữ năng lượng\nqua quá trình {A}nạp điện{E}…", Pos.Right);
            yield return Say($"…và giải phóng năng lượng qua quá trình {A}xả điện{E}.", Pos.Right, false);
            // discharge: the charge drains out of the capacitor and into the hammer, which rises and stays up
            game.TutUnfocus();
            SpotWorld(() => Vector3.Lerp(game.CapacitorWorld, game.HammerHeadWorld, .5f), 900f, 560f);
            game.TutHoldHammer(true);
            game.TutFreezeCharge(false);
            game.TutDemoHold(false);
            Time.timeScale = .45f;
            yield return WaitUntil(() => game.CurrentPhase == ArcadeGame.Phase.Armed, 4f);
            Time.timeScale = 1f;
            yield return WaitTap();

            // the hammer
            game.TutFocus(game.HammerHeadWorld, .4f);
            SpotWorld(() => game.HammerHeadWorld, 380f, 380f);
            yield return Say($"Năng lượng từ tụ điện cung cấp cho {A}cơ cấu nâng búa{E},\ngiúp búa được nâng lên và giữ ở trên cao.", Pos.Right);
            yield return Say($"Khi tụ điện xả hết năng lượng, búa sẽ {A}rơi xuống{E}\ndưới tác dụng của trọng lực.", Pos.Right);
            game.TutSpawn(ArcadeObjectType.Soft, UnderHammer);
            SpotWorld(() => Vector3.Lerp(game.HammerHeadWorld, game.HammerWorld, .5f), 400f, 520f);
            yield return Say($"Và bất kỳ vật nào nằm ngay bên dưới sẽ hứng chịu\nmột {A}cú giáng đầy uy lực{E}!", Pos.Right);
            Time.timeScale = .3f;
            impactCount = 0;
            game.TutHoldHammer(false);
            yield return WaitUntil(() => impactCount > 0, 3f);
            yield return WaitReal(1.1f);
            Time.timeScale = 1f;
            yield return WaitTap();
            game.TutResetMachine();

            // the SPACE key
            game.TutUnfocus();
            ArcadeSpaceKeyHud.ForceHidden = false;
            ArcadeSpaceKeyHud.Emphasis = .18f;
            yield return WaitReal(.25f);
            SpotRect(() => ArcadeSpaceKeyHud.KeyRect, 40f);
            yield return Say($"Còn đây là nút {A}SPACE{E}, công cụ đắc lực\nsẽ giúp bạn thực hiện quá trình này!", Pos.Top);
            ArcadeSpaceKeyHud.Emphasis = 0f;

            yield return GuidedSmash(ArcadeObjectType.Soft, 0, .30f);

            yield return Say("Giờ bạn hãy thử vận dụng nguyên lý\nđể đập thêm hoa quả xem!", Pos.Top);
            yield return OverloadNote();
        }

        // ---------------------------------------------------------------- level 3 / 4: one new object
        private IEnumerator NewObject(ArcadeObjectType type, int mark)
        {
            string name = type == ArcadeObjectType.Medium ? "lon" : "đá quý";
            int pct = mark == 1 ? 50 : 70;
            Dim(.86f);
            SpotNone();
            yield return Title($"LEVEL {def.number}", def.title, false);
            HideTitle();

            Dim(.78f);
            game.TutSpawn(type, UnderHammer);
            yield return WaitReal(.2f);
            game.TutFocus(game.HammerWorld, .5f);
            SpotWorld(() => game.HammerWorld, 320f, 300f);
            Time.timeScale = .4f;
            yield return Say(type == ArcadeObjectType.Medium
                ? $"Đây là {A}lon{E}, cứng hơn hoa quả!"
                : $"Đây là {A}đá quý{E}, vật cứng nhất!", Pos.Right);
            Time.timeScale = 1f;

            game.TutFocus(game.CapacitorWorld, .45f);
            game.PulseCapacitorMark(mark, 6f);
            SpotWorld(() => game.CapacitorMarkWorld(mark), 360f, 200f);
            yield return Say($"Cần nạp tới vạch {A}{pct}%{E} mới đập vỡ được {name}.", Pos.Right);
            game.TutUnfocus();

            yield return GuidedSmash(type, mark, mark == 1 ? .5f : .7f, false);
            yield return Say($"Giờ thử đập thêm {name} nhé!", Pos.Top);
        }

        // ---------------------------------------------------------------- level 8 / 9: Tụ Băng (slow-mo) and Pin Vàng (fever)
        private IEnumerator NewBuff(ArcadeObjectType type)
        {
            bool freeze = type == ArcadeObjectType.Freeze;
            int mark = freeze ? 1 : 0;
            float need = freeze ? .5f : .3f;
            Dim(.86f);
            SpotNone();
            yield return Title($"LEVEL {def.number}", def.title, false);
            HideTitle();

            Dim(.78f);
            game.TutSpawn(type, UnderHammer);
            yield return WaitReal(.2f);
            game.TutFocus(game.HammerWorld, .5f);
            SpotWorld(() => game.HammerWorld, 320f, 300f);
            yield return Say(freeze ? $"Đây là {A}Tụ Băng{E}!" : $"Đây là {A}Pin Vàng{E}!", Pos.Right);
            yield return Say(freeze
                ? $"Nạp tới vạch {A}50%{E} rồi đập vỡ nó, băng chuyền sẽ\n{A}chậm lại một nửa trong 6 giây{E}."
                : $"Nạp tới vạch {A}30%{E} rồi đập vỡ nó để vào {A}FEVER 8 giây{E}:\nbúa luôn đầy điện, cứ bấm SPACE là đập!", Pos.Right);
            game.TutUnfocus();
            yield return GuidedSmash(type, mark, need, false);

            // the buff is running: let the player feel it
            Dim(0f);
            SpotNone();
            ArcadeSpaceKeyHud.ForceHidden = false;
            if (freeze)
            {
                game.TutSpawn(ArcadeObjectType.Hard, 2.2f);
                game.TutSpawn(ArcadeObjectType.Hard, 4.2f);
            }
            Show(freeze ? $"Băng chuyền đang chậm: {A}nạp cho đá quý{E} nào!" : $"Bấm {A}SPACE liên tục{E}!", Pos.Top);
            game.TutFreezeBelt(false);
            game.TutLockInput(false);
            yield return WaitUntil(() => !game.TutBuffActive, 12f);
            yield return WaitUntil(() => game.CurrentPhase == ArcadeGame.Phase.Idle, 2f);
            game.TutLockInput(true);
            game.TutFreezeBelt(true);
            game.TutClearBuffs();
            game.TutClearItems();
            game.TutResetMachine();
            HideCaption();
        }

        // ---------------------------------------------------------------- level 11: Pin Nổ, the object you must not hit
        private IEnumerator NewHazard()
        {
            Dim(.86f);
            SpotNone();
            yield return Title($"LEVEL {def.number}", def.title, false);
            HideTitle();

            Dim(.78f);
            const float ahead = 1.7f;
            game.TutSpawn(ArcadeObjectType.Hazard, ahead);
            yield return WaitReal(.2f);
            Vector3 at = game.BeltWorld(game.HammerWorld.x + ahead * game.BeltUnitsPerBeat);
            game.TutFocus(at, .45f);
            SpotWorld(() => at, 320f, 300f);
            yield return Say($"Đây là {A}Pin Nổ{E}. Đừng đập nó!", Pos.Right);
            yield return Say($"Đập trúng là tụ nổ: búa bị {A}khoá 2 giây{E}\nvà mất hết combo.", Pos.Right);
            yield return Say($"Chỉ cần {A}để nó trôi qua{E}, bạn được {A}+200 điểm{E}.", Pos.Right);
            game.TutUnfocus();
            HideCaption();
            Dim(0f);
            SpotNone();
            impactCount = 0;
            lastImpact = null;
            game.TutFreezeBelt(false);
            yield return WaitUntil(() => lastImpact == "dodge", 8f);
            yield return WaitReal(.5f);
            game.TutFreezeBelt(true);
            Dim(.7f);
            yield return Say("Né đẹp lắm! Nhịn tay đúng lúc cũng là một kỹ năng.", Pos.Top);
            game.TutClearItems();
        }

        // ---------------------------------------------------------------- level 5: all three together
        private IEnumerator Combined()
        {
            Dim(.86f);
            SpotNone();
            yield return Title($"LEVEL {def.number}", def.title, false);
            HideTitle();

            Dim(.78f);
            float upb = game.BeltUnitsPerBeat;
            game.TutSpawn(ArcadeObjectType.Soft, 1.1f);
            game.TutSpawn(ArcadeObjectType.Medium, 2.3f);
            game.TutSpawn(ArcadeObjectType.Hard, 3.5f);
            Vector3 mid = game.BeltWorld(game.HammerWorld.x + 2.3f * upb);
            SpotWorld(() => mid, 1100f, 330f);
            yield return Say($"Giờ cả {A}3 loại{E} sẽ cùng xuất hiện!", Pos.Top);

            game.TutFocus(game.CapacitorWorld, .45f);
            for (int i = 0; i < 3; i++) game.PulseCapacitorMark(i, 5f);
            SpotWorld(() => game.CapacitorWorld, 320f, 480f);
            yield return Say($"Nhìn vạch trên tụ:\n{A}30%{E} hoa quả  •  {A}50%{E} lon  •  {A}70%{E} đá quý", Pos.Right);
            game.TutUnfocus();
            game.TutClearItems();
            yield return Say("Chọn đúng mức năng lượng cho từng vật nhé!", Pos.Top);
        }

        // ---------------------------------------------------------------- the other levels: no tutorial, just the title
        private IEnumerator LevelTitle()
        {
            Dim(.8f);
            SpotNone();
            yield return Title($"LEVEL {def.number}", def.title, false, 1.4f);
            HideTitle();
        }

        // ---------------------------------------------------------------- shared steps
        /// <summary>An object under the hammer, only one mark on the capacitor: hold Space past it, release, smash. Repeats until it works.</summary>
        private IEnumerator GuidedSmash(ArcadeObjectType type, int mark, float need, bool firstTime = true)
        {
            game.TutResetMachine();
            if (game.TutItemsOnBelt == 0) game.TutSpawn(type, UnderHammer);
            ArcadeSpaceKeyHud.ForceHidden = false;
            int tries = 0;
            while (true)
            {
                tries++;
                if (game.TutItemsOnBelt == 0) game.TutSpawn(type, UnderHammer);
                Dim(.7f);
                SpotRect(() => ArcadeSpaceKeyHud.KeyRect, 40f);
                ArcadeSpaceKeyHud.HintPulse = true;
                Show(tries == 1 && firstTime ? $"{A}Giữ SPACE{E} để tụ nạp năng lượng từ nguồn điện" : $"{A}Giữ SPACE{E} để nạp điện", Pos.Top);
                game.TutLockInput(false);
                yield return WaitUntil(() => game.CurrentPhase == ArcadeGame.Phase.Charging, 999f);
                ArcadeSpaceKeyHud.HintPulse = false;

                // charging: follow the capacitor and its mark
                game.PulseCapacitorMark(mark, 30f);
                SpotWorld(() => game.CapacitorMarkWorld(mark), 380f, 520f);
                Show($"Nạp tới vạch {A}{Mathf.RoundToInt(need * 100f)}%{E}…", Pos.Right);
                yield return WaitUntil(() => game.CurrentPhase != ArcadeGame.Phase.Charging || game.Energy >= need, 999f);
                if (game.CurrentPhase == ArcadeGame.Phase.Charging)
                {
                    Time.timeScale = .3f; // slow motion: the moment to let go
                    Show(firstTime && tries == 1
                        ? $"Khi đã nạp đủ, {A}THẢ SPACE{E} để tụ xả năng lượng cho búa nâng lên!"
                        : $"{A}THẢ SPACE{E} ngay!", Pos.Right);
                    yield return WaitUntil(() => game.CurrentPhase != ArcadeGame.Phase.Charging, 999f);
                }
                Time.timeScale = 1f;
                game.PulseCapacitorMark(mark, 0f);
                game.TutLockInput(true);
                impactCount = 0;
                lastImpact = null;
                SpotWorld(() => Vector3.Lerp(game.HammerHeadWorld, game.HammerWorld, .5f), 420f, 560f);
                HideCaption();
                if (game.CurrentPhase != ArcadeGame.Phase.Idle)
                {
                    Time.timeScale = .5f;
                    yield return WaitUntil(() => impactCount > 0, 4f);
                    Time.timeScale = 1f;
                }
                yield return WaitReal(.7f);

                if (lastImpact == "smash")
                {
                    yield return Say("Tuyệt vời!", Pos.Top, true, .5f);
                    break;
                }
                if (lastImpact == "overload")
                {
                    yield return WaitUntil(() => game.CurrentPhase != ArcadeGame.Phase.Locked, 3f);
                    yield return Say("Quá tay rồi! Thả sớm hơn nhé.", Pos.Top, true, .4f);
                }
                else if (lastImpact == "whiff") yield return Say("Trượt rồi! Thử lại nhé.", Pos.Top, true, .4f);
                else yield return Say($"Chưa tới vạch {Mathf.RoundToInt(need * 100f)}%! Thử lại nhé.", Pos.Top, true, .4f);
                game.TutResetMachine();
            }
            game.TutResetMachine();
        }

        private IEnumerator OverloadNote()
        {
            ArcadeSpaceKeyHud.ForceHidden = true;
            game.TutClearItems();
            game.TutResetMachine();
            game.TutFocus(game.CapacitorWorld, .45f);
            SpotWorld(() => game.CapacitorWorld, 320f, 480f);
            Dim(.78f);
            yield return Say($"Thêm một lưu ý nữa: tụ chạm {A}100%{E} là nổ ngay,\nbúa bị {A}khoá 2 giây{E} không dùng được. Nhớ thả SPACE sớm nha!", Pos.Right, false);
            impactCount = 0;
            lastImpact = null;
            Time.timeScale = 1.8f;
            game.TutDemoHold(true);
            yield return WaitUntil(() => lastImpact == "overload", 6f);
            game.TutDemoHold(false);
            Time.timeScale = 1f;
            yield return WaitReal(1.2f);
            yield return WaitTap();
            yield return WaitUntil(() => game.CurrentPhase != ArcadeGame.Phase.Locked, 3f);
            game.TutResetMachine();
            game.TutUnfocus();
        }

        private IEnumerator Practice(float seconds, float gap)
        {
            HideCaption();
            Dim(0f);
            SpotNone();
            ArcadeSpaceKeyHud.ForceHidden = false;
            if (game.LevelHud != null) game.LevelHud.SetVisible(true);
            game.TutClearItems();
            game.TutResetMachine();
            game.TutBeginPractice(gap);
            chipTarget = 1f;
            float t = seconds;
            while (t > 0f)
            {
                t -= Time.unscaledDeltaTime;
                chipText.text = $"LUYỆN TẬP  •  <color=#FFCB37>{Mathf.CeilToInt(Mathf.Max(0f, t))}s</color>";
                yield return null;
            }
            chipTarget = 0f;
            // let the hammer finish its swing before freezing everything
            yield return WaitUntil(() => game.CurrentPhase == ArcadeGame.Phase.Idle, 3f);
        }

        private IEnumerator ObjectiveReveal()
        {
            game.TutFreezeBelt(true);
            game.TutLockInput(true);
            game.TutClearItems();
            game.TutResetMachine();
            ArcadeLevelHud hud = game.LevelHud;
            if (hud == null) yield break;
            hud.SetVisible(true);
            ArcadeSpaceKeyHud.ForceHidden = true;
            yield return WaitReal(.35f);

            Dim(.75f);
            if (def.alwaysThreeStars)
            {
                // level 1: free play, no clock, always 3 stars
                SpotRect(() => hud.LevelRect, 26f);
                yield return Say($"Hãy đập thật nhiều {A}hoa quả{E} trong {A}1 phút{E}!\nLevel này luôn được {A}3 sao{E}, cứ thoải mái làm quen nhé.", Pos.Bottom);
            }
            else if (def.GoalLevel)
            {
                SpotRect(() => hud.ScoreRect, 26f);
                yield return Say(def.number == 2
                    ? $"Đạt {A}{def.ScoreGoal:N0}{E} điểm là qua màn, {A}không giới hạn thời gian{E}.\nMắc nhiều nhất {A}{def.starMistakes[1]} lỗi{E} thì được trọn {A}3 sao{E}!"
                    : $"Đạt {A}{def.ScoreGoal:N0}{E} điểm để qua màn.", Pos.Bottom);
            }
            else
            {
                if (def.tutorial == ArcadeTutorialKind.FirstTimer)
                {
                    SpotRect(() => hud.LevelRect, 26f);
                    yield return Say($"Từ level này có {A}đồng hồ{E}: bạn có {A}{ArcadeLevels.TimeText(def.timeLimitSeconds)}{E} để kiếm điểm.\nHết giờ mà chưa được sao nào là {A}thua{E}!", Pos.Bottom);
                }
                SpotRect(() => hud.ScoreRect, 26f);
                yield return Say($"{A}{ArcadeLevels.TimeText(def.timeLimitSeconds)}{E}  •  {A}{def.starScores[0]:N0}{E} điểm để qua màn, {A}{def.starScores[2]:N0}{E} điểm để được {A}3 sao{E}.", Pos.Bottom);
            }
            if (def.objectives.Count > 0)
            {
                hud.RevealObjectives();
                yield return WaitReal(.35f);
                SpotRect(() => CardsRect(hud), 26f);
                yield return Say(def.tutorial == ArcadeTutorialKind.ObjectiveOnly
                    ? $"Từ level này có thêm {A}nhiệm vụ phụ{E}: {ObjectiveWords()}.\nKhông bắt buộc để qua màn, nhưng cần để được {A}sao thứ 3{E}!"
                    : $"Nhiệm vụ phụ: {ObjectiveWords()}.", Pos.Bottom);
            }
        }

        private string ObjectiveWords()
        {
            string s = "";
            for (int i = 0; i < def.objectives.Count; i++)
            {
                ArcadeObjective o = def.objectives[i];
                if (i > 0) s += i == def.objectives.Count - 1 ? " và " : ", ";
                string t = ArcadeLevels.ObjectiveText(o, def.forcedFruitVariant == 0);
                s += A + char.ToLowerInvariant(t[0]) + t.Substring(1) + E;
            }
            return s;
        }

        private static Rect? CardsRect(ArcadeLevelHud hud)
        {
            Rect? r = null;
            for (int i = 0; i < hud.CardCount; i++)
            {
                Rect? c = ScreenRect(hud.CardRect(i));
                if (c == null) continue;
                r = r == null ? c : Union(r.Value, c.Value);
            }
            return r;
        }

        // ================================================================ step primitives
        private IEnumerator Title(string big, string small, bool logo, float autoSeconds = 0f)
        {
            HideCaption();
            titleBig.text = big;
            titleSmall.text = small;
            titleLogo.gameObject.SetActive(logo && titleLogo.sprite != null);
            titleBig.rectTransform.anchoredPosition = new Vector2(0f, logo ? -110f : (string.IsNullOrEmpty(small) ? 0f : 70f));
            titleSmall.rectTransform.anchoredPosition = new Vector2(0f, string.IsNullOrEmpty(big) ? 0f : -90f);
            titleRoot.localScale = Vector3.one * .9f;
            titleTarget = 1f;
            capHint.text = "";
            if (autoSeconds > 0f) yield return WaitReal(autoSeconds);
            else yield return WaitTap(.8f);
        }

        private void HideTitle() { titleTarget = 0f; }

        /// <summary>Shows a caption. tap = wait for Space / Enter / click before going on.</summary>
        private IEnumerator Say(string text, Pos pos, bool tap = true, float minSeconds = .7f)
        {
            Show(text, pos, tap);
            if (tap) yield return WaitTap(minSeconds);
        }

        /// <summary>Shows a caption and returns at once (the step waits for something else).</summary>
        private void Show(string text, Pos pos, bool tapHint = false)
        {
            capText.text = text;
            capHint.text = "SPACE  ›";
            capHint.gameObject.SetActive(tapHint);
            float h = Mathf.Max(110f, capText.preferredHeight + 70f);
            capRoot.sizeDelta = new Vector2(capRoot.sizeDelta.x, h);
            capPosTarget = PosFor(pos, h);
            if (capT < .05f) capPos = capPosTarget + new Vector2(0f, -30f);
            capT = Mathf.Min(capT, .35f); // re-pop
            capTarget = 1f;
        }

        private void HideCaption() { capTarget = 0f; }

        private Vector2 PosFor(Pos p, float h)
        {
            switch (p)
            {
                case Pos.Bottom: return new Vector2(0f, -330f);
                case Pos.Center: return Vector2.zero;
                case Pos.Left: return new Vector2(-330f, 120f);
                case Pos.Right: return new Vector2(330f, 40f);
                default: return new Vector2(0f, 230f);
            }
        }

        private IEnumerator WaitTap(float minSeconds = .5f)
        {
            float t = 0f;
            yield return null;
            while (true)
            {
                t += Time.unscaledDeltaTime;
                if (t >= minSeconds && (ArcadeHudKit.ContinuePressed() || debugTap)) { debugTap = false; break; }
                yield return null;
            }
            ArcadeAudio.PlayUi(ArcadeAudio.Id.UiClick);
            yield return null; // the same key press must not start a charge
        }

        private static IEnumerator WaitReal(float s)
        {
            float t = 0f;
            while (t < s) { t += Time.unscaledDeltaTime; yield return null; }
        }

        private static IEnumerator WaitUntil(Func<bool> cond, float timeout)
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
        }

        // ---- spotlight targets
        private void Dim(float a) { dimTarget = a; }
        private void SpotNone() { spot = null; }

        private void SpotWorld(Func<Vector3> world, float w, float h)
        {
            spot = () =>
            {
                Camera c = game != null ? game.GameCamera : null;
                if (c == null) return null;
                Vector3 sp = c.WorldToScreenPoint(world());
                if (sp.z < 0f) return null;
                Vector2 local;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out local)) return null;
                return new Rect(local - new Vector2(w, h) * .5f, new Vector2(w, h));
            };
        }

        private void SpotRect(Func<RectTransform> rt, float pad) { SpotRect(() => ScreenRect(rt()), pad); }

        private void SpotRect(Func<Rect?> screenRect, float pad)
        {
            spot = () =>
            {
                Rect? s = screenRect();
                if (s == null) return null;
                Vector2 a, b;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, s.Value.min, null, out a);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, s.Value.max, null, out b);
                Rect r = Rect.MinMaxRect(a.x - pad, a.y - pad, b.x + pad, b.y + pad);
                return r;
            };
        }

        private static readonly Vector3[] corners = new Vector3[4];

        private static Rect? ScreenRect(RectTransform rt)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return null;
            rt.GetWorldCorners(corners); // overlay canvases: world = screen pixels
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

        // ================================================================ build
        private void Build()
        {
            canvas = ArcadeHudKit.MakeCanvas("Tutorial Canvas", 4000);
            root = (RectTransform)canvas.transform;
            canvas.GetComponent<CanvasGroup>().alpha = 1f;

            dimRoot = ArcadeHudKit.Stretch(root, "Dim");
            dimGroup = dimRoot.gameObject.AddComponent<CanvasGroup>();
            dimGroup.blocksRaycasts = false;
            dimGroup.alpha = 0f;
            Color black = new Color(0f, 0f, 0f, 1f);
            dimT = DimRect("Top", black);
            dimB = DimRect("Bottom", black);
            dimL = DimRect("Left", black);
            dimR = DimRect("Right", black);
            hole = ArcadeHudKit.Rect(dimRoot, "Spotlight", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            Image hi = hole.gameObject.AddComponent<Image>();
            hi.sprite = ArcadeHudKit.SoftHole();
            hi.raycastTarget = false;
            holeSnap = true;

            // caption (Figma feedback panel with an amber stripe)
            capRoot = ArcadeHudKit.Rect(root, "Caption", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0f, 230f), new Vector2(1000f, 140f));
            capGroup = capRoot.gameObject.AddComponent<CanvasGroup>();
            capGroup.blocksRaycasts = false;
            capGroup.alpha = 0f;
            ArcadeHudKit.SpriteImage(capRoot, "ui_feedback_panel", ArcadeHudKit.Panel);
            RectTransform stripe = ArcadeHudKit.Rect(capRoot, "Stripe", new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(26f, 0f), new Vector2(7f, 0f));
            stripe.anchorMin = new Vector2(0f, .18f);
            stripe.anchorMax = new Vector2(0f, .82f);
            stripe.sizeDelta = new Vector2(7f, 0f);
            capStripe = ArcadeHudKit.Fill(stripe, ArcadeHudKit.Amber);
            capText = ArcadeHudKit.StretchText(capRoot, "Text", ArcadeHudKit.Body, 38, ArcadeHudKit.Cream, TextAnchor.MiddleCenter, new Vector2(56f, 30f), new Vector2(-36f, -24f));
            capText.horizontalOverflow = HorizontalWrapMode.Wrap;
            capText.lineSpacing = 1.05f;
            capHint = ArcadeHudKit.Text(capRoot, "Hint", ArcadeHudKit.Label, 18, ArcadeHudKit.Amber, TextAnchor.LowerRight, new Vector2(1f, 0f), new Vector2(-22f, 10f), new Vector2(200f, 26f), false);
            capHint.rectTransform.pivot = new Vector2(1f, 0f);

            // title card
            titleRoot = ArcadeHudKit.Stretch(root, "Title card");
            titleGroup = titleRoot.gameObject.AddComponent<CanvasGroup>();
            titleGroup.blocksRaycasts = false;
            titleGroup.alpha = 0f;
            RectTransform logo = ArcadeHudKit.Rect(titleRoot, "Logo", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0f, 250f), new Vector2(560f, 324f));
            titleLogo = ArcadeHudKit.SpriteImage(logo, "ui_logo", Color.clear);
            titleLogo.preserveAspect = true;
            titleBig = ArcadeHudKit.Text(titleRoot, "Big", ArcadeHudKit.Display, 112, ArcadeHudKit.Amber, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), Vector2.zero, new Vector2(1600f, 260f));
            ArcadeHudKit.Glow(titleBig, ArcadeHudKit.Amber, 4f);
            titleSmall = ArcadeHudKit.Text(titleRoot, "Small", ArcadeHudKit.Body, 50, ArcadeHudKit.Cream, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0f, -90f), new Vector2(1600f, 160f));
            Text tap = ArcadeHudKit.Text(titleRoot, "Tap", ArcadeHudKit.Label, 22, new Color(1f, .8f, .2f, .8f), TextAnchor.MiddleCenter, new Vector2(.5f, 0f), new Vector2(0f, 90f), new Vector2(800f, 40f), false);
            tap.text = "SPACE / CLICK ĐỂ TIẾP TỤC";

            // practice chip
            chipRoot = ArcadeHudKit.Rect(root, "Practice chip", new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -215f), new Vector2(420f, 70f));
            chipGroup = chipRoot.gameObject.AddComponent<CanvasGroup>();
            chipGroup.alpha = 0f;
            chipGroup.blocksRaycasts = false;
            ArcadeHudKit.SpriteImage(chipRoot, "ui_feedback_panel", ArcadeHudKit.Panel);
            chipText = ArcadeHudKit.StretchText(chipRoot, "Text", ArcadeHudKit.Label, 28, ArcadeHudKit.Cream, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
        }

        private RectTransform DimRect(string name, Color c)
        {
            RectTransform r = ArcadeHudKit.Rect(dimRoot, name, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            ArcadeHudKit.Fill(r, c);
            return r;
        }

        // ================================================================ per frame
        private void Update()
        {
            if (canvas == null || !canvas.enabled) return;
            float dt = Time.unscaledDeltaTime;

            // dim + spotlight
            dimAlpha = Mathf.MoveTowards(dimAlpha, dimTarget, dt * 2.4f);
            // linear colour space: map the wanted (perceived) darkness to the blend alpha
            dimGroup.alpha = QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f - Mathf.Pow(1f - dimAlpha, 2.2f) : dimAlpha;
            Rect? r = spot != null ? spot() : null;
            if (r != null) { holeTargetC = r.Value.center; holeTargetS = r.Value.size; }
            else { holeTargetS = Vector2.zero; }
            if (holeSnap || holeS.sqrMagnitude < 1f) { holeC = holeTargetC; holeSnap = false; }
            float k = 1f - Mathf.Exp(-dt * 7f);
            holeC = Vector2.Lerp(holeC, holeTargetC, k);
            holeS = Vector2.Lerp(holeS, holeTargetS, k);
            LayoutDim();

            // caption
            capT = Mathf.MoveTowards(capT, capTarget, dt * 4f);
            capGroup.alpha = Mathf.SmoothStep(0f, 1f, capT);
            capPos = Vector2.Lerp(capPos, capPosTarget, 1f - Mathf.Exp(-dt * 10f));
            capRoot.anchoredPosition = capPos;
            float cs = capTarget > 0f ? Mathf.Lerp(.92f, 1f, Mathf.SmoothStep(0f, 1f, capT)) : 1f;
            capRoot.localScale = new Vector3(cs, cs, 1f);
            if (capHint.gameObject.activeSelf) capHint.color = new Color(1f, .8f, .2f, .45f + .45f * Mathf.Sin(Time.unscaledTime * 5f));

            // title
            titleGroup.alpha = Mathf.MoveTowards(titleGroup.alpha, titleTarget, dt * 3f);
            titleRoot.localScale = Vector3.Lerp(titleRoot.localScale, Vector3.one, 1f - Mathf.Exp(-dt * 6f));

            chipGroup.alpha = Mathf.MoveTowards(chipGroup.alpha, chipTarget, dt * 4f);
        }

        private void LayoutDim()
        {
            Rect full = root.rect;
            // the hole picture is bigger than the clear area (soft edge)
            Vector2 hs = holeS * 1.5f;
            Rect h = new Rect(holeC - hs * .5f, hs);
            if (hs.x < 2f || hs.y < 2f) h = new Rect(full.center, Vector2.zero);
            hole.anchoredPosition = h.center;
            hole.sizeDelta = h.size;
            hole.gameObject.SetActive(h.width > 2f);
            Place(dimT, Rect.MinMaxRect(full.xMin, h.yMax, full.xMax, full.yMax));
            Place(dimB, Rect.MinMaxRect(full.xMin, full.yMin, full.xMax, h.yMin));
            Place(dimL, Rect.MinMaxRect(full.xMin, h.yMin, h.xMin, h.yMax));
            Place(dimR, Rect.MinMaxRect(h.xMax, h.yMin, full.xMax, h.yMax));
        }

        private static void Place(RectTransform rt, Rect r)
        {
            rt.anchoredPosition = r.center;
            rt.sizeDelta = new Vector2(Mathf.Max(0f, r.width), Mathf.Max(0f, r.height));
        }
    }
}
