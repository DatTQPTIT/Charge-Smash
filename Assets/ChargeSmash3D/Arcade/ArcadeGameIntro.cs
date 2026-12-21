using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ArcadeGame - run intro ("Bạn đã sẵn sàng chưa?" -> 3, 2, 1 -> "Bắt đầu!") and combo praise words (partial class).
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        // time between pressing CHƠI and the belt starting: ready line 1.3 s, then 3 / 2 / 1 at 0.8 s each
        private const float IntroSeconds = 3.7f;

        private Text introText;
        private int introPhase = -1;

        private static readonly int[] PraiseCombos = { 3, 5, 8, 10, 15, 20, 30 };
        private static readonly string[] PraiseWords =
        {
            "TỐT LẮM!", "TUYỆT VỜI!", "XUẤT SẮC!", "SIÊU CHUẨN!", "HOÀN HẢO!", "ĐỈNH CỦA CHÓP!", "HUYỀN THOẠI!"
        };

        /// <summary>The praise word shown when the combo reaches this value, or null.</summary>
        private static string PraiseFor(int comboValue)
        {
            for (int i = 0; i < PraiseCombos.Length; i++)
                if (comboValue == PraiseCombos[i]) return PraiseWords[i];
            if (comboValue > 30 && comboValue % 10 == 0) return PraiseWords[PraiseWords.Length - 1];
            return null;
        }

        private void UpdateIntro(double now)
        {
            if (hudCanvas == null) return;
            bool running = !holdForMenu && !gameOver && !levelMode; // levels open with their own tutorial / banner
            int ph = -1;
            double local = 0;
            float dur = 1f;

            if (running && !began && now < startAt)
            {
                double t = IntroSeconds - (startAt - now);
                if (t < 0) t = 0;
                if (t < 1.3) { ph = 0; local = t; dur = 1.3f; }
                else if (t < 2.1) { ph = 1; local = t - 1.3; dur = .8f; }
                else if (t < 2.9) { ph = 2; local = t - 2.1; dur = .8f; }
                else { ph = 3; local = t - 2.9; dur = .8f; }
            }
            else if (running && began && sessionElapsed < .9)
            {
                ph = 4;
                local = sessionElapsed;
                dur = .9f;
            }

            if (ph < 0)
            {
                introPhase = -1;
                if (introText != null && introText.gameObject.activeSelf) introText.gameObject.SetActive(false);
                return;
            }

            if (introText == null)
            {
                introText = ArcadeUi.Label(hudCanvas.transform, "Arcade Intro", new Vector2(.5f, .5f), new Vector2(0f, 40f),
                    new Vector2(1300f, 220f), 100, TextAnchor.MiddleCenter, Color.white, hudFont, true);
                Outline o = introText.GetComponent<Outline>();
                if (o != null) o.effectDistance = new Vector2(4f, -4f);
                introText.transform.SetAsLastSibling();
            }

            if (ph != introPhase)
            {
                introPhase = ph;
                introText.gameObject.SetActive(true);
                switch (ph)
                {
                    case 0: introText.text = "BẠN ĐÃ SẴN SÀNG CHƯA?"; introText.fontSize = 78; break;
                    case 1: introText.text = "3"; introText.fontSize = 190; break;
                    case 2: introText.text = "2"; introText.fontSize = 190; break;
                    case 3: introText.text = "1"; introText.fontSize = 190; break;
                    default: introText.text = "BẮT ĐẦU!"; introText.fontSize = 130; break;
                }
                if (ph >= 1 && ph <= 3) PlaySfx(ArcadeAudio.Id.CountTick, .9f, ph == 1 ? .9f : (ph == 2 ? 1f : 1.12f));
                if (ph == 4) PlaySfx(ArcadeAudio.Id.Go, 1f);
            }

            Color color;
            switch (ph)
            {
                case 0: color = new Color(1f, .93f, .7f); break;
                case 1: color = new Color(1f, .87f, .4f); break;
                case 2: color = new Color(1f, .65f, .25f); break;
                case 3: color = new Color(1f, .4f, .25f); break;
                default: color = new Color(.6f, 1f, .45f); break;
            }
            float pop = 1f + .5f * Mathf.Pow(1f - Mathf.Clamp01((float)local / .3f), 2f);
            introText.rectTransform.localScale = new Vector3(pop, pop, 1f);
            color.a = Mathf.Clamp01((dur - (float)local) / .18f);
            introText.color = color;
        }
    }
}
