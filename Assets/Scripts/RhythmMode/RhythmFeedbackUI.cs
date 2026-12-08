using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ChargeAndSmash.RhythmMode
{
    public class RhythmFeedbackUI : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [Header("HUD Elements")]
        public Text scoreText;
        public Text comboText;
        public Text timeText;
        public GameObject[] heartObjects;

        [Header("Floating Feedback Text")]
        public Text floatingText;
        private Coroutine floatingTextCoroutine;

        [Header("Touch/Mouse Hold Button")]
        public Button holdButton;
        public Text holdButtonLabel;

        [Header("Game Over Modal")]
        public GameObject gameOverPanel;
        public Text finalScoreText;
        public Text finalComboText;
        public Text finalTimeText;
        public Button restartButton;
        public Button changeModeButton;

        private void Start()
        {
            if (RhythmGameManager.Instance != null)
            {
                RhythmGameManager.Instance.OnLivesChanged += UpdateLivesUI;
                RhythmGameManager.Instance.OnScoreComboChanged += UpdateScoreComboUI;
                RhythmGameManager.Instance.OnFeedbackText += ShowFloatingText;
                RhythmGameManager.Instance.OnGameOver += ShowGameOverModal;
            }

            if (restartButton != null)
                restartButton.onClick.AddListener(() => RhythmGameManager.Instance.RestartGame());

            if (changeModeButton != null)
                changeModeButton.onClick.AddListener(() => RhythmGameManager.Instance.SwitchToOriginalMode());

            if (gameOverPanel != null)
                gameOverPanel.SetActive(false);

            if (floatingText != null)
                floatingText.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (RhythmGameManager.Instance != null)
            {
                RhythmGameManager.Instance.OnLivesChanged -= UpdateLivesUI;
                RhythmGameManager.Instance.OnScoreComboChanged -= UpdateScoreComboUI;
                RhythmGameManager.Instance.OnFeedbackText -= ShowFloatingText;
                RhythmGameManager.Instance.OnGameOver -= ShowGameOverModal;
            }
        }

        private void Update()
        {
            if (RhythmGameManager.Instance != null && RhythmGameManager.Instance.currentState == RhythmGameState.Playing)
            {
                if (timeText != null)
                {
                    timeText.text = $"TIME: {(int)RhythmGameManager.Instance.gameTime}s";
                }
            }
        }

        public void UpdateLivesUI(int lives)
        {
            if (heartObjects == null) return;
            for (int i = 0; i < heartObjects.Length; i++)
            {
                if (heartObjects[i] != null)
                {
                    heartObjects[i].SetActive(i < lives);
                }
            }
        }

        public void UpdateScoreComboUI(int score, int combo)
        {
            if (scoreText != null) scoreText.text = $"SCORE: {score}";
            if (comboText != null) comboText.text = combo > 1 ? $"COMBO x{combo}" : "";
        }

        public void ShowFloatingText(string message, Color color)
        {
            if (floatingText == null) return;

            if (floatingTextCoroutine != null) StopCoroutine(floatingTextCoroutine);
            floatingTextCoroutine = StartCoroutine(AnimateFloatingText(message, color));
        }

        private IEnumerator AnimateFloatingText(string message, Color color)
        {
            floatingText.gameObject.SetActive(true);
            floatingText.text = message;
            floatingText.color = color;

            RectTransform rt = floatingText.rectTransform;
            Vector2 originPos = new Vector2(0, 110);
            Vector3 originScale = Vector3.one;

            float duration = 0.8f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = elapsed / duration;

                // Nổi nhẹ lên trên
                rt.anchoredPosition = originPos + new Vector2(0, progress * 40f);

                // Nảy scale lúc đầu rồi mờ dần
                float scale = progress < 0.2f ? Mathf.Lerp(0.6f, 1.25f, progress / 0.2f) : Mathf.Lerp(1.25f, 1.0f, (progress - 0.2f) / 0.8f);
                rt.localScale = originScale * scale;

                // Mờ dần ở 30% thời gian cuối
                float alpha = progress > 0.7f ? Mathf.Lerp(1f, 0f, (progress - 0.7f) / 0.3f) : 1f;
                floatingText.color = new Color(color.r, color.g, color.b, alpha);

                yield return null;
            }

            floatingText.gameObject.SetActive(false);
            floatingTextCoroutine = null;
        }

        public void ShowGameOverModal()
        {
            if (gameOverPanel == null) return;

            gameOverPanel.SetActive(true);

            if (RhythmGameManager.Instance != null)
            {
                if (finalScoreText != null) finalScoreText.text = $"ĐIỂM: {RhythmGameManager.Instance.score}";
                if (finalComboText != null) finalComboText.text = $"MAX COMBO: x{RhythmGameManager.Instance.maxCombo}";
                if (finalTimeText != null) finalTimeText.text = $"THỜI GIAN: {(int)RhythmGameManager.Instance.gameTime}s";
            }
        }

        // Touch & UI Button input interface
        public void OnPointerDown(PointerEventData eventData)
        {
            if (RhythmHammer.Instance != null)
            {
                RhythmHammer.Instance.OnHoldStart();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (RhythmHammer.Instance != null)
            {
                RhythmHammer.Instance.OnHoldRelease();
            }
        }
    }
}
