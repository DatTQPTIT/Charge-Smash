using UnityEngine;

namespace ChargeAndSmash.RhythmMode
{
    public enum RockType
    {
        Iron,       // Sắt: T1 = 0.8 Beat, T2 = 2.2 Beat
        Gold,       // Vàng: T1 = 1.4 Beat, T2 = 1.6 Beat
        Diamond     // Kim Cương: T1 = 2.0 Beat, T2 = 1.0 Beat
    }

    public enum RockState
    {
        Active,
        Cracked,
        PassedSafe,
        Missed,
        Smashed
    }

    public class RhythmItem : MonoBehaviour
    {
        [Header("Rock Properties")]
        public RockType rockType = RockType.Iron;
        public RockState currentState = RockState.Active;
        public bool isResolved = false;

        [Header("Rhythm Timing (in Beats)")]
        public float T0_Beats = 3.0f; // Tổng thời gian di chuyển từ spawn đến búa
        public float T1_Beats = 0.8f; // Thời gian Hold Perfect
        public float T2_Beats => T0_Beats - T1_Beats; // Thời gian Charge Circle thu nhỏ về 0

        public float T1_Seconds => T1_Beats * (RhythmGameManager.Instance != null ? RhythmGameManager.Instance.BeatDuration : 0.6f);
        public float T2_Seconds => T2_Beats * (RhythmGameManager.Instance != null ? RhythmGameManager.Instance.BeatDuration : 0.6f);

        public int baseScore = 100;
        public Color rockColor = Color.white;

        [Header("Visual Components")]
        public SpriteRenderer rockRenderer;
        public Sprite normalSprite;
        public Sprite crackedSprite;
        public TextMesh labelText;

        [Header("Charge Circle Component")]
        public GameObject chargeCircleObj;
        public SpriteRenderer chargeCircleRenderer;
        public float maxCircleScale = 2.6f;

        [Header("Runtime Timing")]
        public float spawnTime;
        public float elapsedBeats => (Time.time - spawnTime) / (RhythmGameManager.Instance != null ? RhythmGameManager.Instance.BeatDuration : 0.6f);
        public float elapsedSeconds => Time.time - spawnTime;

        public void Initialize(RockType type, Sprite normal, Sprite cracked, Sprite circleSprite)
        {
            rockType = type;
            normalSprite = normal;
            crackedSprite = cracked;
            currentState = RockState.Active;
            isResolved = false;
            spawnTime = Time.time;

            T0_Beats = 3.0f;

            switch (type)
            {
                case RockType.Iron:
                    T1_Beats = 0.8f;
                    baseScore = 100;
                    rockColor = new Color(0.72f, 0.76f, 0.82f); // Slate gray / metallic iron
                    if (labelText != null) labelText.text = "SẮT\n0.8b";
                    break;

                case RockType.Gold:
                    T1_Beats = 1.4f;
                    baseScore = 250;
                    rockColor = new Color(1.0f, 0.82f, 0.18f); // Gold yellow
                    if (labelText != null) labelText.text = "VÀNG\n1.4b";
                    break;

                case RockType.Diamond:
                    T1_Beats = 2.0f;
                    baseScore = 500;
                    rockColor = new Color(0.15f, 0.85f, 1.0f); // Bright cyan diamond
                    if (labelText != null) labelText.text = "KIM CƯƠNG\n2.0b";
                    break;
            }

            if (rockRenderer != null)
            {
                rockRenderer.sprite = normalSprite;
                rockRenderer.color = rockColor;
            }

            if (chargeCircleRenderer != null && circleSprite != null)
            {
                chargeCircleRenderer.sprite = circleSprite;
                chargeCircleRenderer.color = new Color(rockColor.r, rockColor.g, rockColor.b, 0.95f);
            }

            if (chargeCircleObj != null)
            {
                chargeCircleObj.transform.localScale = Vector3.one * maxCircleScale;
                chargeCircleObj.SetActive(true);
            }
        }

        private void Update()
        {
            UpdateChargeCircle();
        }

        private void UpdateChargeCircle()
        {
            if (chargeCircleObj == null || isResolved) return;

            // Charge Circle thu hẹp dần về 0 với thời gian T2 = T0 - T1
            float beats = elapsedBeats;
            if (beats <= T2_Beats)
            {
                float progress = Mathf.Clamp01(beats / T2_Beats);
                float currentScale = Mathf.Lerp(maxCircleScale, 0f, progress);
                chargeCircleObj.transform.localScale = Vector3.one * currentScale;

                // Tăng độ sáng khi tiến gần về 0
                if (chargeCircleRenderer != null)
                {
                    float alpha = Mathf.Lerp(0.6f, 1.0f, progress);
                    chargeCircleRenderer.color = new Color(rockColor.r, rockColor.g, rockColor.b, alpha);
                }
            }
            else
            {
                // Khi t >= T2, vòng tròn đã thu hẹp về 0 hoàn toàn
                chargeCircleObj.transform.localScale = Vector3.zero;
                chargeCircleObj.SetActive(false);
            }
        }

        /// <summary>
        /// Hành vi 2: Thả sớm (Undercharge)
        /// Đá chỉ bị nứt, tiếp tục trôi theo băng chuyền ra ngoài.
        /// </summary>
        public void SetCracked()
        {
            currentState = RockState.Cracked;
            isResolved = true;

            if (rockRenderer != null && crackedSprite != null)
            {
                rockRenderer.sprite = crackedSprite;
                // Giữ màu đá nhưng hơi tối đi chút biểu thị đã nứt
                rockRenderer.color = rockColor * 0.85f;
            }

            if (chargeCircleObj != null) chargeCircleObj.SetActive(false);
        }

        /// <summary>
        /// Hành vi 3: Giữ quá lâu (Overcharge)
        /// Búa chập điện, khối đá an toàn trôi qua.
        /// </summary>
        public void SetPassedSafe()
        {
            currentState = RockState.PassedSafe;
            isResolved = true;
            if (chargeCircleObj != null) chargeCircleObj.SetActive(false);
        }

        /// <summary>
        /// Hành vi 4: Bỏ lỡ (Miss)
        /// Khối đá rớt khỏi băng chuyền.
        /// </summary>
        public void SetMissed()
        {
            currentState = RockState.Missed;
            isResolved = true;
            if (chargeCircleObj != null) chargeCircleObj.SetActive(false);
        }

        public void ShatterAndDestroy()
        {
            currentState = RockState.Smashed;
            isResolved = true;
            if (chargeCircleObj != null) chargeCircleObj.SetActive(false);
            Destroy(gameObject);
        }
    }
}
