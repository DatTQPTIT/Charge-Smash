using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ChargeAndSmash.RhythmMode
{
    public class RhythmChargeBarUI : MonoBehaviour
    {
        public static RhythmChargeBarUI Instance { get; private set; }

        [Header("UI References")]
        public RectTransform barBackground;
        public RectTransform perfectZoneRect;
        public RectTransform perfectLineRect;
        public RectTransform currentFillRect;
        public Image currentFillImage;
        public Image barBackgroundImage;
        public Text rockTargetLabel;

        [Header("Visual Colors")]
        public Color normalFillColor = new Color(0.0f, 0.8f, 1.0f, 1.0f);     // Electric cyan
        public Color errorFlashColor = new Color(1.0f, 0.15f, 0.15f, 1.0f);    // Bright red
        public Color normalBgColor = new Color(0.15f, 0.17f, 0.22f, 0.9f);

        private float barTotalWidth = 360f;
        private Coroutine errorFlashCoroutine;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            if (barBackground != null)
            {
                barTotalWidth = barBackground.rect.width;
            }

            ResetFill();
        }

        /// <summary>
        /// Đồng bộ hiển thị vùng Perfect tương ứng với loại đá đang tiến tới.
        /// Vùng hoàn hảo = t1 của khối đó ± 0.1s, trên thanh dài tối đa T0.
        /// </summary>
        public void ConfigureForRock(RhythmItem rock)
        {
            if (rock == null || barBackground == null) return;

            barTotalWidth = barBackground.rect.width;
            float beatDuration = RhythmGameManager.Instance != null ? RhythmGameManager.Instance.BeatDuration : 0.6f;
            float totalSeconds = rock.T0_Beats * beatDuration; // T0 seconds
            float t1Seconds = rock.T1_Seconds;

            // Tỉ lệ vị trí Perfect tâm = T1 / T0
            float perfectRatio = Mathf.Clamp01(t1Seconds / totalSeconds);

            // Độ rộng tương ứng ±0.1s (tổng cộng 0.2s)
            float windowSeconds = 0.2f;
            float windowWidth = (windowSeconds / totalSeconds) * barTotalWidth;

            if (perfectZoneRect != null)
            {
                // Neo chính giữa vùng Perfect
                perfectZoneRect.anchorMin = new Vector2(0f, 0.5f);
                perfectZoneRect.anchorMax = new Vector2(0f, 0.5f);
                perfectZoneRect.pivot = new Vector2(0.5f, 0.5f);

                float posX = perfectRatio * barTotalWidth;
                perfectZoneRect.anchoredPosition = new Vector2(posX, 0f);
                perfectZoneRect.sizeDelta = new Vector2(windowWidth, barBackground.rect.height);
            }

            if (perfectLineRect != null)
            {
                perfectLineRect.anchorMin = new Vector2(0f, 0.5f);
                perfectLineRect.anchorMax = new Vector2(0f, 0.5f);
                perfectLineRect.pivot = new Vector2(0.5f, 0.5f);

                float posX = perfectRatio * barTotalWidth;
                perfectLineRect.anchoredPosition = new Vector2(posX, 0f);
                perfectLineRect.sizeDelta = new Vector2(3f, barBackground.rect.height);
            }

            if (rockTargetLabel != null)
            {
                string rockName = rock.rockType switch
                {
                    RockType.Iron => "SẮT (T1 = 0.8b)",
                    RockType.Gold => "VÀNG (T1 = 1.4b)",
                    RockType.Diamond => "KIM CƯƠNG (T1 = 2.0b)",
                    _ => "ĐÁ"
                };
                rockTargetLabel.text = rockName;
            }
        }

        public void UpdateHoldProgress(float currentHoldSeconds, float totalT0Seconds)
        {
            if (currentFillRect == null || barBackground == null) return;

            float ratio = Mathf.Clamp01(currentHoldSeconds / totalT0Seconds);
            float currentWidth = ratio * barTotalWidth;

            currentFillRect.sizeDelta = new Vector2(currentWidth, barBackground.rect.height);
        }

        public void ResetFill()
        {
            if (currentFillRect != null && barBackground != null)
            {
                currentFillRect.sizeDelta = new Vector2(0, barBackground.rect.height);
            }

            if (currentFillImage != null)
            {
                currentFillImage.color = normalFillColor;
            }

            if (barBackgroundImage != null)
            {
                barBackgroundImage.color = normalBgColor;
            }
        }

        /// <summary>
        /// Hành vi 3: Charge Bar chớp đỏ báo lỗi hệ thống khi Quá Tải (Overcharge)
        /// </summary>
        public void FlashRedError()
        {
            if (errorFlashCoroutine != null) StopCoroutine(errorFlashCoroutine);
            errorFlashCoroutine = StartCoroutine(DoErrorFlash());
        }

        private IEnumerator DoErrorFlash()
        {
            for (int i = 0; i < 4; i++)
            {
                if (barBackgroundImage != null) barBackgroundImage.color = errorFlashColor;
                if (currentFillImage != null) currentFillImage.color = errorFlashColor;
                yield return new WaitForSeconds(0.08f);

                if (barBackgroundImage != null) barBackgroundImage.color = normalBgColor;
                if (currentFillImage != null) currentFillImage.color = normalFillColor;
                yield return new WaitForSeconds(0.08f);
            }

            ResetFill();
            errorFlashCoroutine = null;
        }
    }
}
