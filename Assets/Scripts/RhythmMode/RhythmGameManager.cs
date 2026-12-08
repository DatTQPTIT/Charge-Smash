using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChargeAndSmash.RhythmMode
{
    public enum RhythmGameState
    {
        Playing,
        GameOver
    }

    public class RhythmGameManager : MonoBehaviour
    {
        public static RhythmGameManager Instance { get; private set; }

        [Header("Beat & Rhythm Settings")]
        [Tooltip("Tempo in Beats Per Minute (Default 100 BPM => 0.6s per beat)")]
        public float bpm = 100f;
        public float BeatDuration => 60f / Mathf.Max(30f, bpm);
        public float TotalTravelBeats => 3.0f; // T0 = 3 Beats from spawn to hammer
        public float TotalTravelTime => TotalTravelBeats * BeatDuration;

        [Header("Player Game State")]
        public RhythmGameState currentState = RhythmGameState.Playing;
        public int maxLives = 3;
        public int currentLives = 3;
        public int score = 0;
        public int currentCombo = 0;
        public int maxCombo = 0;
        public float gameTime = 0f;
        public float currentBeatTime = 0f;

        // Events
        public event Action<int> OnLivesChanged;
        public event Action<int, int> OnScoreComboChanged;
        public event Action<string, Color> OnFeedbackText;
        public event Action OnGameOver;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            currentLives = maxLives;
            score = 0;
            currentCombo = 0;
            maxCombo = 0;
            gameTime = 0f;
            currentBeatTime = 0f;
            currentState = RhythmGameState.Playing;

            OnLivesChanged?.Invoke(currentLives);
            OnScoreComboChanged?.Invoke(score, currentCombo);
        }

        private void Update()
        {
            if (currentState != RhythmGameState.Playing) return;

            gameTime += Time.deltaTime;
            currentBeatTime = gameTime / BeatDuration;
        }

        public void RegisterPerfect(int baseScore)
        {
            if (currentState != RhythmGameState.Playing) return;

            currentCombo++;
            if (currentCombo > maxCombo) maxCombo = currentCombo;

            int earnedScore = baseScore * 2;
            score += earnedScore;

            OnScoreComboChanged?.Invoke(score, currentCombo);
            OnFeedbackText?.Invoke("PERFECT", new Color(1.0f, 0.88f, 0.2f, 1f));

            if (RhythmSoundManager.Instance != null)
            {
                RhythmSoundManager.Instance.PlayPerfect();
                RhythmSoundManager.Instance.PlaySmash();
            }
        }

        /// <summary>
        /// Hành vi 2: Thả sớm (Undercharge - Thiếu lực)
        /// Lực đập không đủ làm vỡ khối đá. Gọi trạng thái smashKind='weak'.
        /// Đá nứt, tiếp tục trôi ra ngoài. Đứt combo, hiện 'KHÔNG ĐỦ LỰC', KHÔNG bị trừ tim.
        /// </summary>
        public void RegisterWeakSmash()
        {
            if (currentState != RhythmGameState.Playing) return;

            currentCombo = 0;
            OnScoreComboChanged?.Invoke(score, currentCombo);
            OnFeedbackText?.Invoke("KHÔNG ĐỦ LỰC", new Color(1.0f, 0.6f, 0.2f, 1f));

            if (RhythmSoundManager.Instance != null)
            {
                RhythmSoundManager.Instance.PlayWeakSmash();
            }
        }

        /// <summary>
        /// Hành vi 3: Giữ quá lâu (Overcharge - Quá tải)
        /// Kích hoạt nổ ngay lập tức overcharge(). smashKind='over'.
        /// Charge Bar chớp đỏ, búa chập mạch, đá an toàn đi qua.
        /// Đứt Combo, TRỪ 1 TIM và hiển thị thông báo 'QUÁ NĂNG LƯỢNG!'.
        /// </summary>
        public void RegisterOvercharge()
        {
            if (currentState != RhythmGameState.Playing) return;

            currentCombo = 0;
            currentLives--;
            OnScoreComboChanged?.Invoke(score, currentCombo);
            OnLivesChanged?.Invoke(currentLives);
            OnFeedbackText?.Invoke("QUÁ NĂNG LƯỢNG!", new Color(1.0f, 0.25f, 0.25f, 1f));

            if (RhythmSoundManager.Instance != null)
            {
                RhythmSoundManager.Instance.PlayOvercharge();
            }

            if (currentLives <= 0)
            {
                TriggerGameOver();
            }
        }

        /// <summary>
        /// Hành vi 4: Bỏ lỡ (Miss / Ignore)
        /// Khối đá trôi qua khỏi vị trí búa đập mà không thao tác.
        /// Đứt combo, hiển thị 'BỎ LỠ', TRỪ 1 TIM.
        /// </summary>
        public void RegisterMiss()
        {
            if (currentState != RhythmGameState.Playing) return;

            currentCombo = 0;
            currentLives--;
            OnScoreComboChanged?.Invoke(score, currentCombo);
            OnLivesChanged?.Invoke(currentLives);
            OnFeedbackText?.Invoke("BỎ LỠ", new Color(0.7f, 0.75f, 0.8f, 1f));

            if (RhythmSoundManager.Instance != null)
            {
                RhythmSoundManager.Instance.PlayMiss();
            }

            if (currentLives <= 0)
            {
                TriggerGameOver();
            }
        }

        private void TriggerGameOver()
        {
            currentState = RhythmGameState.GameOver;
            OnGameOver?.Invoke();
        }

        public void RestartGame()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        public void SwitchToOriginalMode()
        {
            SceneManager.LoadScene("ChargeAndSmashPrototype");
        }
    }
}
