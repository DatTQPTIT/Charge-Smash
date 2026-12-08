using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ChargeAndSmash.RhythmMode
{
    public class RhythmHammer : MonoBehaviour
    {
        public static RhythmHammer Instance { get; private set; }

        [Header("Hammer Pivot & Visuals")]
        public Transform hammerPivot;
        public float restAngle = 30f;
        public float maxChargeAngle = 95f;
        public float smashAngle = -20f;
        public SpriteRenderer hammerRenderer;

        [Header("Particle Systems")]
        public ParticleSystem sparkParticles;
        public ParticleSystem smashDebrisPrefab;

        [Header("Runtime State")]
        public bool isCharging = false;
        public float currentHoldDuration = 0f;
        private bool hasOvercharged = false;
        private bool isSmashing = false;
        private Coroutine smashAnimationCoroutine;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);
        }

        private void Start()
        {
            if (hammerPivot != null)
            {
                hammerPivot.localRotation = Quaternion.Euler(0, 0, restAngle);
            }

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
            if (RhythmGameManager.Instance == null || RhythmGameManager.Instance.currentState != RhythmGameState.Playing)
                return;

            CheckMissedRocks();
            HandleInput();

            if (isCharging && !hasOvercharged)
            {
                UpdateCharging();
            }
        }

        private void HandleInput()
        {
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
                OnHoldStart();
            }

            if (spaceUp && isCharging)
            {
                OnHoldRelease();
            }
        }

        /// <summary>
        /// Bắt đầu nhấn giữ.
        /// Hành vi 1 (Early Hold): Nếu t < T2, KHÔNG BLOCK INPUT, Charge Bar vẫn sạc ngay.
        /// </summary>
        public void OnHoldStart()
        {
            if (isSmashing) return;

            isCharging = true;
            hasOvercharged = false;
            currentHoldDuration = 0f;

            if (sparkParticles != null) sparkParticles.Play();
            if (RhythmSoundManager.Instance != null) RhythmSoundManager.Instance.StartChargeSound();
        }

        private void UpdateCharging()
        {
            currentHoldDuration += Time.deltaTime;

            RhythmItem targetRock = RhythmConveyor.Instance != null ? RhythmConveyor.Instance.ActiveRock : null;
            float totalT0 = RhythmGameManager.Instance != null ? RhythmGameManager.Instance.TotalTravelTime : 1.8f;

            // Cập nhật góc ngửa búa
            float chargeProgress = Mathf.Clamp01(currentHoldDuration / (targetRock != null ? targetRock.T1_Seconds * 1.5f : totalT0));
            float targetAngle = Mathf.Lerp(restAngle, maxChargeAngle, chargeProgress);
            if (hammerPivot != null)
            {
                hammerPivot.localRotation = Quaternion.Euler(0, 0, targetAngle);
            }

            // Cập nhật UI thanh năng lượng
            if (RhythmChargeBarUI.Instance != null)
            {
                RhythmChargeBarUI.Instance.UpdateHoldProgress(currentHoldDuration, totalT0);
            }

            // Cập nhật âm thanh sạc
            if (RhythmSoundManager.Instance != null)
            {
                RhythmSoundManager.Instance.UpdateChargePitch(chargeProgress);
            }

            // =========================================================================
            // Hành vi 3: Giữ quá lâu (Overcharge - Quá tải)
            // Trigger: currentHoldDuration > T1 + 0.1s
            // Action: Kích hoạt hàm nổ ngay lập tức overcharge(), không cần đợi nhả phím!
            // =========================================================================
            if (targetRock != null && currentHoldDuration > (targetRock.T1_Seconds + 0.1f))
            {
                TriggerOvercharge(targetRock);
            }
        }

        /// <summary>
        /// Xử lý Hành vi 3: Quá tải (Overcharge)
        /// Charge Bar chớp đỏ, búa chập mạch không thể giáng xuống, đá an toàn đi qua.
        /// </summary>
        private void TriggerOvercharge(RhythmItem rock)
        {
            hasOvercharged = true;
            isCharging = false;

            if (sparkParticles != null) sparkParticles.Stop();
            if (RhythmSoundManager.Instance != null) RhythmSoundManager.Instance.StopChargeSound();

            // Khối đá an toàn trôi qua
            if (rock != null)
            {
                rock.SetPassedSafe();
            }

            // Charge Bar chớp đỏ báo lỗi hệ thống
            if (RhythmChargeBarUI.Instance != null)
            {
                RhythmChargeBarUI.Instance.FlashRedError();
            }

            // Búa chập mạch (rung giật, khói/sốc điện, không thể giáng xuống)
            StartCoroutine(OverchargeHammerGlitch());

            // Thông báo game manager: Đứt Combo, TRỪ 1 TIM, hiển thị 'QUÁ NĂNG LƯỢNG!'
            if (RhythmGameManager.Instance != null)
            {
                RhythmGameManager.Instance.RegisterOvercharge();
            }
        }

        private IEnumerator OverchargeHammerGlitch()
        {
            // Búa bị giật/chập mạch không đập xuống được, giật vài nhịp rồi hồi về restAngle
            float timer = 0f;
            while (timer < 0.4f)
            {
                timer += Time.deltaTime;
                float shake = Random.Range(-12f, 12f);
                if (hammerPivot != null)
                {
                    hammerPivot.localRotation = Quaternion.Euler(0, 0, maxChargeAngle + shake);
                }
                yield return null;
            }

            // Hồi mượt về restAngle
            float returnTimer = 0f;
            Quaternion fromRot = hammerPivot != null ? hammerPivot.localRotation : Quaternion.identity;
            Quaternion toRot = Quaternion.Euler(0, 0, restAngle);
            while (returnTimer < 0.2f)
            {
                returnTimer += Time.deltaTime;
                if (hammerPivot != null)
                {
                    hammerPivot.localRotation = Quaternion.Lerp(fromRot, toRot, returnTimer / 0.2f);
                }
                yield return null;
            }
        }

        /// <summary>
        /// Người chơi nhả phím (Release).
        /// </summary>
        public void OnHoldRelease()
        {
            if (!isCharging || hasOvercharged) return;

            isCharging = false;
            if (sparkParticles != null) sparkParticles.Stop();
            if (RhythmSoundManager.Instance != null) RhythmSoundManager.Instance.StopChargeSound();

            RhythmItem targetRock = RhythmConveyor.Instance != null ? RhythmConveyor.Instance.ActiveRock : null;

            if (targetRock == null)
            {
                // Đập hụt vào không khí
                TriggerSmashAnimation(null, false);
                if (RhythmChargeBarUI.Instance != null) RhythmChargeBarUI.Instance.ResetFill();
                return;
            }

            float t1 = targetRock.T1_Seconds;

            // =========================================================================
            // Hành vi 2: Thả sớm (Undercharge - Thiếu lực)
            // Trigger: Nhả phím khi currentHoldDuration < T1 - 0.1s
            // Action: Búa kích hoạt và đập xuống ngay tại thời điểm nhả phím.
            // Result: smashKind = 'weak'. Khối đá chỉ bị nứt, trôi tiếp. Đứt Combo,
            //         hiện 'KHÔNG ĐỦ LỰC', KHÔNG bị trừ tim.
            // =========================================================================
            if (currentHoldDuration < (t1 - 0.1f))
            {
                TriggerSmashAnimation(targetRock, false);
                targetRock.SetCracked();

                if (RhythmChargeBarUI.Instance != null) RhythmChargeBarUI.Instance.ResetFill();
                if (RhythmGameManager.Instance != null) RhythmGameManager.Instance.RegisterWeakSmash();
            }
            // =========================================================================
            // Đạt chuẩn Perfect Hold: T1 - 0.1s <= currentHoldDuration <= T1 + 0.1s
            // =========================================================================
            else if (Mathf.Abs(currentHoldDuration - t1) <= 0.1f)
            {
                // Kiểm tra xem đá đã tới gần búa chưa (|elapsedBeats - 3.0| <= 0.45)
                if (Mathf.Abs(targetRock.elapsedBeats - targetRock.T0_Beats) <= 0.45f)
                {
                    // Cú đập PERFECT! Đá vỡ nát!
                    TriggerSmashAnimation(targetRock, true);

                    if (smashDebrisPrefab != null)
                    {
                        ParticleSystem ps = Instantiate(smashDebrisPrefab, targetRock.transform.position, Quaternion.identity);
                        ps.Play();
                        Destroy(ps.gameObject, 2f);
                    }

                    if (RhythmGameManager.Instance != null)
                    {
                        RhythmGameManager.Instance.RegisterPerfect(targetRock.baseScore);
                    }

                    if (RhythmConveyor.Instance != null)
                    {
                        RhythmConveyor.Instance.RemoveRock(targetRock);
                    }
                    targetRock.ShatterAndDestroy();
                }
                else
                {
                    // Người chơi giữ đúng T1 nhưng bắt đầu quá sớm (Early Hold)
                    // Đá chưa chạy tới búa -> Búa đập xuống đe trống, đá ở xa vẫn trôi tiếp!
                    TriggerSmashAnimation(null, false);
                }

                if (RhythmChargeBarUI.Instance != null) RhythmChargeBarUI.Instance.ResetFill();
            }
            else
            {
                // Vượt qua T1 + 0.1s (thường đã được bắt bởi trigger Overcharge trong UpdateCharging)
                TriggerOvercharge(targetRock);
            }
        }

        private void TriggerSmashAnimation(RhythmItem targetRock, bool isPerfect)
        {
            if (smashAnimationCoroutine != null) StopCoroutine(smashAnimationCoroutine);
            smashAnimationCoroutine = StartCoroutine(AnimateSmash());
        }

        private IEnumerator AnimateSmash()
        {
            isSmashing = true;

            // Giáng mạnh búa xuống smashAngle (-20 độ) trong 0.08s
            float strikeTimer = 0f;
            float strikeDuration = 0.08f;
            Quaternion currentRot = hammerPivot != null ? hammerPivot.localRotation : Quaternion.identity;
            Quaternion strikeRot = Quaternion.Euler(0, 0, smashAngle);

            while (strikeTimer < strikeDuration)
            {
                strikeTimer += Time.deltaTime;
                if (hammerPivot != null)
                {
                    hammerPivot.localRotation = Quaternion.Lerp(currentRot, strikeRot, strikeTimer / strikeDuration);
                }
                yield return null;
            }

            // Hồi búa về góc nghỉ restAngle (30 độ)
            float returnTimer = 0f;
            float returnDuration = 0.14f;
            Quaternion restRot = Quaternion.Euler(0, 0, restAngle);

            while (returnTimer < returnDuration)
            {
                returnTimer += Time.deltaTime;
                if (hammerPivot != null)
                {
                    hammerPivot.localRotation = Quaternion.Lerp(strikeRot, restRot, returnTimer / returnDuration);
                }
                yield return null;
            }

            if (hammerPivot != null)
            {
                hammerPivot.localRotation = restRot;
            }

            isSmashing = false;
        }

        /// <summary>
        /// Hành vi 4: Bỏ lỡ (Miss / Ignore)
        /// Trigger: Khối đá trôi qua khỏi vị trí búa đập (vượt qua thời điểm T0) mà không được đập/giữ.
        /// </summary>
        private void CheckMissedRocks()
        {
            if (RhythmConveyor.Instance == null) return;

            RhythmItem target = RhythmConveyor.Instance.ActiveRock;
            if (target != null && !target.isResolved)
            {
                // Đá đã trôi qua điểm búa (vượt quá T0 + dung sai 0.35 beat)
                if (target.elapsedBeats >= target.T0_Beats + 0.35f)
                {
                    target.SetMissed();
                    if (RhythmGameManager.Instance != null)
                    {
                        RhythmGameManager.Instance.RegisterMiss();
                    }
                }
            }
        }
    }
}
