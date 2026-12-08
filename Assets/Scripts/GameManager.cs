using UnityEngine;
using System;

namespace ChargeAndSmash
{
    public enum GameState
    {
        Playing,
        GameOver
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Game Settings")]
        public int maxLives = 3;
        public float bpm = 125f;

        [Header("Runtime State")]
        public int currentLives;
        public int score;
        public int combo;
        public int maxCombo;
        public float timeSurvived;
        public GameState currentState = GameState.Playing;

        // Events
        public event Action<int> OnLivesChanged;
        public event Action<int, int> OnScoreComboChanged; // score, combo
        public event Action<string, Color> OnHitFeedback; // text, color
        public event Action OnGameOver;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            ResetGame();
        }

        private void Update()
        {
            if (currentState == GameState.Playing)
            {
                timeSurvived += Time.deltaTime;
            }
        }

        public void ResetGame()
        {
            currentLives = maxLives;
            score = 0;
            combo = 0;
            maxCombo = 0;
            timeSurvived = 0f;
            currentState = GameState.Playing;

            OnLivesChanged?.Invoke(currentLives);
            OnScoreComboChanged?.Invoke(score, combo);
        }

        public void RegisterHit(HitQuality quality, int baseScore)
        {
            if (currentState != GameState.Playing) return;

            switch (quality)
            {
                case HitQuality.Perfect:
                    combo++;
                    if (combo > maxCombo) maxCombo = combo;
                    int addedScore = baseScore * 2 + (combo * 20);
                    score += addedScore;
                    OnHitFeedback?.Invoke("PERFECT!", new Color(1f, 0.84f, 0f)); // Gold
                    if (SoundManager.Instance) SoundManager.Instance.PlayPerfect();
                    break;

                case HitQuality.Good:
                case HitQuality.Nice:
                case HitQuality.Broken:
                    combo++;
                    if (combo > maxCombo) maxCombo = combo;
                    int goodScore = baseScore + (combo * 10);
                    score += goodScore;
                    string word = quality == HitQuality.Good ? "GOOD" : (quality == HitQuality.Nice ? "NICE" : "BROKEN");
                    OnHitFeedback?.Invoke(word, new Color(0.2f, 0.8f, 0.2f)); // Green
                    if (SoundManager.Instance) SoundManager.Instance.PlaySmash();
                    break;

                case HitQuality.Miss:
                case HitQuality.Overcharge:
                    RegisterMiss();
                    break;
            }

            OnScoreComboChanged?.Invoke(score, combo);
        }

        public void RegisterMiss()
        {
            if (currentState != GameState.Playing) return;

            combo = 0;
            currentLives--;
            if (currentLives < 0) currentLives = 0;

            OnHitFeedback?.Invoke("MISS", new Color(0.9f, 0.2f, 0.2f)); // Red
            OnLivesChanged?.Invoke(currentLives);
            OnScoreComboChanged?.Invoke(score, combo);

            if (SoundManager.Instance) SoundManager.Instance.PlayMiss();

            if (currentLives <= 0)
            {
                TriggerGameOver();
            }
        }

        private void TriggerGameOver()
        {
            currentState = GameState.GameOver;
            OnGameOver?.Invoke();
        }

        public int CalculatePercentile()
        {
            // Calculate a fun dynamic percentile based on score
            if (score <= 0) return 10;
            if (score < 500) return 30 + (score / 25);
            if (score < 1200) return 50 + ((score - 500) / 35);
            if (score < 3000) return 70 + ((score - 1200) / 90);
            return Mathf.Min(99, 90 + ((score - 3000) / 500));
        }
    }

    public enum HitQuality
    {
        Perfect,
        Good,
        Nice,
        Broken,
        Miss,
        Overcharge
    }
}
