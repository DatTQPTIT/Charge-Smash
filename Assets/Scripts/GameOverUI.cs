using UnityEngine;
using UnityEngine.UI;
using System.Collections;

namespace ChargeAndSmash
{
    public class GameOverUI : MonoBehaviour
    {
        [Header("Modal Canvas & Panel")]
        public GameObject modalPanel;
        public Text titleText;
        public Text subtitleText;

        [Header("Stats Displays")]
        public Text scoreText;
        public Text comboText;
        public Text timeText;
        public Text percentileText;

        [Header("Buttons")]
        public Button restartButton;
        public Button changeModeButton;

        [Header("HUD Header & Floating Feedback")]
        public Text timeHudText;
        public Text scoreHudText;
        public Text comboHudText;
        public GameObject[] heartObjects;
        public Text floatingFeedbackText;

        private Coroutine floatingTextCoroutine;

        private void Start()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLivesChanged += UpdateLivesUI;
                GameManager.Instance.OnScoreComboChanged += UpdateScoreComboUI;
                GameManager.Instance.OnHitFeedback += ShowFloatingFeedback;
                GameManager.Instance.OnGameOver += ShowGameOverModal;
            }

            if (restartButton != null)
                restartButton.onClick.AddListener(OnRestartClicked);

            if (changeModeButton != null)
                changeModeButton.onClick.AddListener(OnChangeModeClicked);

            if (modalPanel != null)
                modalPanel.SetActive(false);

            if (floatingFeedbackText != null)
                floatingFeedbackText.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLivesChanged -= UpdateLivesUI;
                GameManager.Instance.OnScoreComboChanged -= UpdateScoreComboUI;
                GameManager.Instance.OnHitFeedback -= ShowFloatingFeedback;
                GameManager.Instance.OnGameOver -= ShowGameOverModal;
            }
        }

        private void Update()
        {
            if (GameManager.Instance != null && GameManager.Instance.currentState == GameState.Playing)
            {
                if (timeHudText != null)
                {
                    timeHudText.text = $"TIME\n{(int)GameManager.Instance.timeSurvived}";
                }
            }
        }

        public void UpdateLivesUI(int currentLives)
        {
            if (heartObjects == null) return;
            for (int i = 0; i < heartObjects.Length; i++)
            {
                if (heartObjects[i] != null)
                {
                    heartObjects[i].SetActive(i < currentLives);
                }
            }
        }

        public void UpdateScoreComboUI(int score, int combo)
        {
            if (scoreHudText != null) scoreHudText.text = $"SCORE\n{score}";
            if (comboHudText != null) comboHudText.text = combo > 1 ? $"COMBO x{combo}" : "";
        }

        public void ShowFloatingFeedback(string text, Color color)
        {
            if (floatingFeedbackText == null) return;

            if (floatingTextCoroutine != null) StopCoroutine(floatingTextCoroutine);
            floatingTextCoroutine = StartCoroutine(AnimateFloatingText(text, color));
        }

        private IEnumerator AnimateFloatingText(string text, Color color)
        {
            floatingFeedbackText.gameObject.SetActive(true);
            floatingFeedbackText.text = text;
            floatingFeedbackText.color = color;

            Vector3 startPos = new Vector3(0, 50f, 0);
            Vector3 endPos = new Vector3(0, 120f, 0);
            RectTransform rect = floatingFeedbackText.rectTransform;
            rect.anchoredPosition = startPos;

            float elapsed = 0f;
            float duration = 0.6f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                rect.anchoredPosition = Vector3.Lerp(startPos, endPos, t);
                Color c = color;
                c.a = Mathf.Lerp(1f, 0f, t * t);
                floatingFeedbackText.color = c;
                yield return null;
            }

            floatingFeedbackText.gameObject.SetActive(false);
        }

        public void ShowGameOverModal()
        {
            if (modalPanel == null) return;

            modalPanel.SetActive(true);

            if (scoreText != null) scoreText.text = GameManager.Instance.score.ToString();
            if (comboText != null) comboText.text = GameManager.Instance.maxCombo.ToString();
            if (timeText != null) timeText.text = $"{(int)GameManager.Instance.timeSurvived}s";

            int percentile = GameManager.Instance.CalculatePercentile();
            if (percentileText != null)
            {
                percentileText.text = $"Bạn đã vượt qua <color=#2e7d32><b>{percentile}%</b></color> người chơi";
            }
        }

        public void OnRestartClicked()
        {
            if (modalPanel != null) modalPanel.SetActive(false);
            if (ConveyorBelt.Instance != null) ConveyorBelt.Instance.ClearAllItems();
            if (GameManager.Instance != null) GameManager.Instance.ResetGame();
        }

        public void OnChangeModeClicked()
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene("ChargeAndSmash_BeatRhythmMode");
        }
    }
}
