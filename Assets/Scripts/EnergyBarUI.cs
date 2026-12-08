using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ChargeAndSmash
{
    public class EnergyBarUI : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public static EnergyBarUI Instance { get; private set; }

        [Header("UI Elements")]
        public RectTransform barTrack;
        public RectTransform greenZone;
        public RectTransform perfectBlackLine;
        public RectTransform currentFill;

        public Text energyTitleText;
        public Text beatText;
        public Text buttonText;

        [Header("Energy Fill State (0.0 to 1.0)")]
        public float currentFillPercent = 0f;
        public float activeTargetPercent = 0.5f;
        public float greenZoneWidthPercent = 0.20f; // 20% of total bar track width

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            SetupRectTransforms();
        }

        public void SetupRectTransforms()
        {
            if (barTrack == null) return;

            // Ensure CurrentFill is anchored to LEFT edge of BarTrack
            if (currentFill != null)
            {
                currentFill.SetParent(barTrack, false);
                currentFill.anchorMin = new Vector2(0f, 0f);
                currentFill.anchorMax = new Vector2(0f, 1f);
                currentFill.pivot = new Vector2(0f, 0.5f); // Left pivot!
                currentFill.anchoredPosition = Vector2.zero;
            }

            // Ensure GreenZone is anchored relative to BarTrack
            if (greenZone != null)
            {
                greenZone.SetParent(barTrack, false);
                greenZone.anchorMin = new Vector2(0f, 0f);
                greenZone.anchorMax = new Vector2(0f, 1f);
                greenZone.pivot = new Vector2(0f, 0.5f); // Left pivot!
            }

            // Ensure PerfectBlackLine is anchored to EXACT CENTER of GreenZone
            if (perfectBlackLine != null && greenZone != null)
            {
                perfectBlackLine.SetParent(greenZone, false);
                perfectBlackLine.anchorMin = new Vector2(0.5f, 0f);
                perfectBlackLine.anchorMax = new Vector2(0.5f, 1f);
                perfectBlackLine.pivot = new Vector2(0.5f, 0.5f); // Center pivot!
                perfectBlackLine.anchoredPosition = Vector2.zero;
                perfectBlackLine.sizeDelta = new Vector2(4f, 0f); // 4px black line
            }
        }

        private void Update()
        {
            if (GameManager.Instance == null) return;

            // Fetch target percent from closest item on conveyor belt
            ConveyorItem targetItem = ConveyorBelt.Instance != null ? ConveyorBelt.Instance.GetClosestTargetItem() : null;
            if (targetItem != null)
            {
                activeTargetPercent = targetItem.targetEnergyPercent;
            }

            UpdateVisuals();
        }

        public void UpdateVisuals()
        {
            if (barTrack == null) return;

            float trackWidth = barTrack.rect.width;
            if (trackWidth <= 0) trackWidth = 600f; // fallback width

            // 1. Position Green Zone (Target Zone)
            // Center of green zone is at activeTargetPercent * trackWidth
            if (greenZone != null)
            {
                float zoneWidth = greenZoneWidthPercent * trackWidth;
                float centerPosX = activeTargetPercent * trackWidth;
                float leftPosX = centerPosX - (zoneWidth * 0.5f);

                greenZone.anchorMin = new Vector2(0f, 0f);
                greenZone.anchorMax = new Vector2(0f, 1f);
                greenZone.pivot = new Vector2(0f, 0.5f);
                greenZone.anchoredPosition = new Vector2(leftPosX, 0);
                greenZone.sizeDelta = new Vector2(zoneWidth, 0);
            }

            // 2. Perfect Black Line (child of GreenZone, anchored at center)
            if (perfectBlackLine != null)
            {
                perfectBlackLine.anchorMin = new Vector2(0.5f, 0f);
                perfectBlackLine.anchorMax = new Vector2(0.5f, 1f);
                perfectBlackLine.pivot = new Vector2(0.5f, 0.5f);
                perfectBlackLine.anchoredPosition = Vector2.zero;
            }

            // 3. Current Energy Fill (Blue Bar)
            // Starts EXACTLY at left edge of BarTrack (x = 0) and grows rightwards to fillWidth
            if (HammerController.Instance != null)
            {
                currentFillPercent = HammerController.Instance.currentEnergyPercent;
            }

            if (currentFill != null)
            {
                float clampedPercent = Mathf.Clamp01(currentFillPercent);
                float fillWidth = clampedPercent * trackWidth;

                currentFill.anchorMin = new Vector2(0f, 0f);
                currentFill.anchorMax = new Vector2(0f, 1f);
                currentFill.pivot = new Vector2(0f, 0.5f);
                currentFill.anchoredPosition = Vector2.zero;
                currentFill.sizeDelta = new Vector2(fillWidth, 0);
            }

            // 4. Update Readout Text
            if (beatText != null)
            {
                float currentVal = currentFillPercent * 2.0f;
                float targetVal = activeTargetPercent * 2.0f;
                beatText.text = $"{currentVal:0.0} / {targetVal:0.0} beat";
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (HammerController.Instance != null && GameManager.Instance != null && GameManager.Instance.currentState == GameState.Playing)
            {
                HammerController.Instance.StartCharging();
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (HammerController.Instance != null && GameManager.Instance != null && GameManager.Instance.currentState == GameState.Playing)
            {
                HammerController.Instance.ReleaseChargeAndSmash();
            }
        }
    }
}
