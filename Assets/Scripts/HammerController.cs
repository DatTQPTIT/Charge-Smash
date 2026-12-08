using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash
{
    public class HammerController : MonoBehaviour
    {
        public static HammerController Instance { get; private set; }

        [Header("Hammer Transform & Pivot")]
        public Transform hammerPivot;
        public float restAngle = 30f;
        public float maxChargeAngle = 95f;
        public float smashAngle = -20f;

        [Header("Charge Energy State (0.0 to 1.0+)")]
        public bool isCharging = false;
        public float currentEnergyPercent = 0f;
        public float chargeSpeed = 0.85f; // Seconds to fill bar

        [Header("Visual Effects")]
        public SpriteRenderer hammerRenderer;
        public ParticleSystem sparkParticles;
        public ParticleSystem smashDebrisPrefab;

        private float currentAngle = 30f;
        private bool isSmashing = false;
        private float smashTimer = 0f;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            if (sparkParticles != null)
            {
                ParticleSystemRenderer psr = sparkParticles.GetComponent<ParticleSystemRenderer>();
                if (psr != null && (psr.sharedMaterial == null || psr.sharedMaterial.name.Contains("Default")))
                {
                    Material defMat = Canvas.GetDefaultCanvasMaterial();
                    if (defMat != null) psr.material = defMat;
                }
            }
        }

        private void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.currentState != GameState.Playing)
                return;

            bool spaceDown = false;
            bool spaceHeld = false;
            bool spaceUp = false;

            #if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                spaceDown = Keyboard.current.spaceKey.wasPressedThisFrame;
                spaceHeld = Keyboard.current.spaceKey.isPressed;
                spaceUp = Keyboard.current.spaceKey.wasReleasedThisFrame;
            }
            #else
            spaceDown = Input.GetKeyDown(KeyCode.Space);
            spaceHeld = Input.GetKey(KeyCode.Space);
            spaceUp = Input.GetKeyUp(KeyCode.Space);
            #endif

            if (spaceDown)
            {
                StartCharging();
            }

            if (spaceHeld && isCharging)
            {
                UpdateCharging();
            }

            if (spaceUp && isCharging)
            {
                ReleaseChargeAndSmash();
            }

            AnimateHammer();
        }

        public void StartCharging()
        {
            if (isSmashing || isCharging) return;

            ConveyorItem itemInRange = ConveyorBelt.Instance != null ? ConveyorBelt.Instance.GetItemInTargetZone() : null;
            if (itemInRange == null)
            {
                // No item inside target zone -> cannot charge or lock item
                return;
            }

            isCharging = true;
            currentEnergyPercent = 0f;
            ConveyorBelt.Instance.LockTargetItem(itemInRange);

            if (sparkParticles != null) sparkParticles.Play();
            if (SoundManager.Instance) SoundManager.Instance.StartChargeSound();
        }

        public void UpdateCharging()
        {
            if (!isCharging) return;

            currentEnergyPercent += Time.deltaTime * chargeSpeed;

            // Overcharge explosion threshold (> 1.12 of bar)
            if (currentEnergyPercent > 1.12f)
            {
                isCharging = false;
                if (sparkParticles != null) sparkParticles.Stop();
                if (SoundManager.Instance) SoundManager.Instance.StopChargeSound();

                ConveyorItem targetItem = ConveyorBelt.Instance != null ? ConveyorBelt.Instance.lockedItem : null;
                if (targetItem != null)
                {
                    targetItem.wasHit = true;
                    ConveyorBelt.Instance.RemoveItem(targetItem);
                }
                ConveyorBelt.Instance?.ClearLockedItem();

                GameManager.Instance.RegisterHit(HitQuality.Overcharge, 0);
                TriggerSmashAnimation();
            }
        }

        public void ReleaseChargeAndSmash()
        {
            if (!isCharging) return;
            isCharging = false;

            if (sparkParticles != null) sparkParticles.Stop();
            if (SoundManager.Instance) SoundManager.Instance.StopChargeSound();

            EvaluateHit();
            TriggerSmashAnimation();
        }

        private void EvaluateHit()
        {
            ConveyorItem targetItem = ConveyorBelt.Instance != null ? ConveyorBelt.Instance.lockedItem : null;
            ConveyorBelt.Instance?.ClearLockedItem();

            if (targetItem == null)
            {
                GameManager.Instance.RegisterMiss();
                return;
            }

            targetItem.wasHit = true;

            float targetPercent = targetItem.targetEnergyPercent;
            float diff = Mathf.Abs(currentEnergyPercent - targetPercent);

            float perfectTolerance = 0.035f; // ~3.5% on black center line
            float greenZoneHalfWidth = 0.11f; // 11% half width (22% green zone)

            if (diff <= perfectTolerance)
            {
                // PERFECT HIT on black center line!
                GameManager.Instance.RegisterHit(HitQuality.Perfect, targetItem.baseScore);
                SpawnDebris(targetItem.transform.position, targetItem.itemColor);
            }
            else if (diff <= greenZoneHalfWidth)
            {
                // Inside green zone
                HitQuality q = diff < 0.06f ? HitQuality.Good : (diff < 0.09f ? HitQuality.Nice : HitQuality.Broken);
                GameManager.Instance.RegisterHit(q, targetItem.baseScore);
                SpawnDebris(targetItem.transform.position, targetItem.itemColor);
            }
            else
            {
                // Missed outside green zone
                GameManager.Instance.RegisterHit(HitQuality.Miss, 0);
            }

            ConveyorBelt.Instance.RemoveItem(targetItem);
        }

        private void TriggerSmashAnimation()
        {
            isSmashing = true;
            smashTimer = 0.12f;
        }

        private void AnimateHammer()
        {
            if (hammerPivot == null) return;

            if (isSmashing)
            {
                smashTimer -= Time.deltaTime;
                currentAngle = smashAngle;
                if (smashTimer <= 0f)
                {
                    isSmashing = false;
                }
            }
            else if (isCharging)
            {
                float t = Mathf.Clamp01(currentEnergyPercent);
                currentAngle = Mathf.Lerp(restAngle, maxChargeAngle, t);
                currentAngle += Random.Range(-2f, 2f); // Electric charging shake
            }
            else
            {
                currentAngle = Mathf.Lerp(currentAngle, restAngle, Time.deltaTime * 15f);
            }

            hammerPivot.localRotation = Quaternion.Euler(0, 0, currentAngle);
        }

        private void SpawnDebris(Vector3 position, Color color)
        {
            if (smashDebrisPrefab != null)
            {
                ParticleSystem ps = Instantiate(smashDebrisPrefab, position, Quaternion.identity);
                var main = ps.main;
                main.startColor = color;

                ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    Material defMat = Canvas.GetDefaultCanvasMaterial();
                    if (defMat != null) psr.material = defMat;
                }

                ps.Play();
                Destroy(ps.gameObject, 1.5f);
            }
        }
    }
}
