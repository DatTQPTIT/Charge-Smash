using System;
using System.Collections.Generic;
using System.Globalization;
using TrackingLogSDK;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  Gắn log cho chế độ ARCADE theo form "Log_Arcade" (Log_Bai1_Dien_theo_mau.xlsx)
    //  bằng Tracking Log SDK (com.trackinglog.sdk).
    //
    //  * Metadata chung, session_track (start/end), level_track in_progress mỗi 5s và
    //    quit_app khi tắt game do SDK tự lo.
    //  * Lớp này gửi: level_track start/retry/end, charge_track, smash_track,
    //    object_pass_track, fever_track, freeze_track và các events[] trong level.
    //  * Cấu hình (game_id, build_id, collection, endpoint...) nằm ở
    //    Assets/Resources/TrackingLogConfig.asset.
    // ======================================================================================
    public static class ArcadeTracking
    {
        public const string LevelId = "Arcade_120s";
        public const string LevelType = "arcade";
        public const string LevelVersion = "4.0.0";
        private const string HighScoreKey = "ChargeSmash_Arcade_HighScore";

        // Ngưỡng |lệch beat| để coi cú đập là "perfect" (còn lại early / late).
        public const double PerfectTimingBeats = 0.15;

        private static bool levelStartedThisRun;
        private static bool levelActive;
        private static int chargeCounter, smashCounter;
        private static string currentChargeId;
        private static int camSmashed, ongBoSmashed, gachSmashed, nonHazardSpawned, feverScore;

        // ------------------------------------------------------------------ init
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            levelStartedThisRun = levelActive = false;
            chargeCounter = smashCounter = 0;
            currentChargeId = null;
            ResetRunCounters();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnsureInitialized()
        {
            if (TrackingLog.IsInitialized) return;
            // Tự đọc Resources/TrackingLogConfig.asset và gửi session_track "start".
            TrackingLog.Initialize();
        }

        private static void ResetRunCounters()
        {
            camSmashed = ongBoSmashed = gachSmashed = nonHazardSpawned = feverScore = 0;
        }

        // ------------------------------------------------------------------ level_track
        /// <summary>Gọi khi ván 120s thực sự bắt đầu chạy (start lần đầu, retry các lần sau).</summary>
        public static void BeginRun(ArcadeGame game)
        {
            EnsureInitialized();
            TrackingLog.SetCustomMetadata("level_version", LevelVersion);
            TrackingLog.SetCustomMetadata("is_use_booster", 0);

            if (levelStartedThisRun) TrackingLog.RetryLevel(LevelId, LevelType);
            else TrackingLog.StartLevel(LevelId, LevelType);

            levelStartedThisRun = true;
            levelActive = true;
            chargeCounter = smashCounter = 0;
            currentChargeId = null;
            ResetRunCounters();

            // Snapshot "result" cho level_track in_progress (SDK gửi định kỳ).
            TrackingLog.SetLevelResultProvider(() => SnapshotResult(game));
        }

        /// <summary>actionType: complete (hết 120s), quit_level, quit_app.</summary>
        public static void EndRun(ArcadeGame game, string actionType)
        {
            if (!levelActive || game == null) return;
            levelActive = false;

            ArcadeGame.ArcadeStats s = game.Stats;
            int previousHigh = PlayerPrefs.GetInt(HighScoreKey, 0);
            bool isNewHigh = actionType == "complete" && !game.InLevel && game.Score > previousHigh; // a level never overwrites the Arcade record
            if (isNewHigh)
            {
                PlayerPrefs.SetInt(HighScoreKey, game.Score);
                PlayerPrefs.Save();
            }

            int regularSmashed = camSmashed + ongBoSmashed + gachSmashed;
            var result = new Dictionary<string, object>
            {
                { "final_score", game.Score },
                { "previous_high_score", previousHigh },
                { "is_new_high_score", isNewHigh },
                { "max_combo", s.maxCombo },
                { "final_multiplier", Round(game.Multiplier) },
                { "match_duration", Round(game.SessionElapsed) },
                { "total_smashed", regularSmashed },
                { "cam_smashed", camSmashed },
                { "ong_bo_smashed", ongBoSmashed },
                { "gach_smashed", gachSmashed },
                { "frenzy_hits", s.feverHits },
                { "freeze_triggered", s.freezes },
                { "tactical_skips", s.strategicSkips },
                { "hazards_dodged", s.dodges },
                { "hazards_hit", s.hazardHits },
                { "total_overload", s.overheats + s.hazardHits },
                { "underkill_count", s.weakHits },
                { "smash_efficiency", nonHazardSpawned > 0 ? Round(regularSmashed * 100.0 / nonHazardSpawned) : 0.0 }
            };

            // Bỏ provider để result cuối không lẫn các trường current_* của in_progress.
            TrackingLog.SetLevelResultProvider(null);
            TrackingLog.EndLevel(actionType, null, result);
            TrackingLog.RemoveCustomMetadata("level_version");
            TrackingLog.RemoveCustomMetadata("is_use_booster");
        }

        private static IDictionary<string, object> SnapshotResult(ArcadeGame game)
        {
            if (game == null) return null;
            ArcadeGame.ArcadeStats s = game.Stats;
            return new Dictionary<string, object>
            {
                { "current_score", game.Score },
                { "current_combo", game.Combo },
                { "current_multiplier", Round(game.Multiplier) },
                { "total_smashed", camSmashed + ongBoSmashed + gachSmashed },
                { "frenzy_hits", s.feverHits },
                { "tactical_skips", s.strategicSkips },
                { "hazards_dodged", s.dodges },
                { "total_overload", s.overheats + s.hazardHits }
            };
        }

        public static void OnSpawn(ArcadeScheduled sched, ArcadeObjectSpec spec)
        {
            if (!levelActive || sched == null || spec == null) return;
            if (!sched.isFrenzyBonus && !spec.isHazard) nonHazardSpawned++;
        }

        public static void ComboLost(int previousCombo)
        {
            if (!levelActive || previousCombo <= 0) return;
            TrackingLog.TrackLevelEvent("combo_lost", previousCombo.ToString(CultureInfo.InvariantCulture));
        }

        // ------------------------------------------------------------------ charge_track
        public static void ChargeStart()
        {
            if (!levelActive) return;
            chargeCounter++;
            currentChargeId = "C" + chargeCounter.ToString("000", CultureInfo.InvariantCulture);
            SendCharge("charge_start", 0f, 0f, false, 0f);
        }

        public static void ChargeRelease(float heldSeconds, float energy)
        {
            if (!levelActive || currentChargeId == null) return;
            SendCharge("charge_release", heldSeconds, energy, false, 0f);
            // Chạm F quá ngắn (<3%) thì không có điện chuyển sang búa.
            if (energy < .03f) currentChargeId = null;
        }

        public static void ChargeOverload(float heldSeconds, float penaltySeconds, float thermalSeconds)
        {
            if (!levelActive || currentChargeId == null) return;
            SendCharge("charge_overload", heldSeconds, 1f, true, penaltySeconds);
            TrackingLog.TrackLevelEvent("overload_event",
                "overcharge_" + thermalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + "s");
            currentChargeId = null;
        }

        private static void SendCharge(string actionName, float heldSeconds, float energy, bool overload, float penalty)
        {
            float pct = Percent(energy);
            TrackingLog.TrackCustomEvent("charge_track", new Dictionary<string, object>
            {
                { "charge_id", currentChargeId },
                { "action_name", actionName },
                { "charge_duration", Round(heldSeconds) },
                { "charged_percent", Round(pct) },
                { "power_tier", overload ? "overload" : PowerTier(pct) },
                { "is_overload", overload ? 1 : 0 },
                { "penalty_duration", Round(penalty) }
            });
        }

        // ------------------------------------------------------------------ smash_track
        /// <param name="target">null nếu đập vào khoảng trống.</param>
        /// <param name="beatOffset">hitBeat - songBeat lúc bấm J (dương = sớm, âm = muộn). NaN nếu không có vật.</param>
        public static void Smash(ArcadeScheduled target, ArcadeObjectSpec spec, float actualEnergy, string hitResult,
                                 double beatOffset, int comboAtHit, int scoreGained, bool inFever)
        {
            if (!levelActive) return;
            smashCounter++;
            string smashId = "S" + smashCounter.ToString("000", CultureInfo.InvariantCulture);
            string objectType = TypeName(target);
            float actualPct = Percent(actualEnergy);

            TrackingLog.TrackCustomEvent("smash_track", new Dictionary<string, object>
            {
                { "smash_id", smashId },
                { "charge_id", inFever ? "fever" : currentChargeId },
                { "target_object_id", target != null ? target.id.ToString(CultureInfo.InvariantCulture) : null },
                { "target_object_type", objectType },
                { "required_power", spec != null ? Round(spec.powerReq * 100f) : 0.0 },
                { "actual_power", Round(actualPct) },
                { "hit_result", hitResult },
                { "timing_accuracy", TimingAccuracy(beatOffset) },
                { "pattern_name", target != null ? target.pattern : null },
                { "combo_at_hit", comboAtHit },
                { "score_gained", scoreGained }
            });

            TrackingLog.TrackLevelEvent("smash_hit", hitResult);

            bool broke = hitResult == "perfect_smash" || hitResult == "overkill";
            if (broke && target != null && !target.isFrenzyBonus)
            {
                if (target.type == ArcadeObjectType.Soft) camSmashed++;
                else if (target.type == ArcadeObjectType.Medium) ongBoSmashed++;
                else if (target.type == ArcadeObjectType.Hard) gachSmashed++;
            }
            if (inFever) feverScore += scoreGained;

            // Mỗi lần sạc chỉ cấp điện cho 1 cú đập.
            if (!inFever) currentChargeId = null;
        }

        /// <summary>perfect_smash nếu lực thực tế cùng bậc với lực yêu cầu, overkill nếu dư bậc.</summary>
        public static string SuccessResult(float actualEnergy, float powerReq)
        {
            return TierIndex(Percent(actualEnergy)) > TierIndex(powerReq * 100f) ? "overkill" : "perfect_smash";
        }

        // ------------------------------------------------------------------ object_pass_track
        /// <param name="classification">tactical_skip, hazard_dodged, player_ignored, under_penalty.</param>
        public static void ObjectPassed(ArcadeScheduled sched, ArcadeObjectSpec spec, string classification,
                                        double intensity, int scoreGained)
        {
            if (!levelActive || sched == null || spec == null) return;
            TrackingLog.TrackCustomEvent("object_pass_track", new Dictionary<string, object>
            {
                { "object_id", sched.id.ToString(CultureInfo.InvariantCulture) },
                { "object_type", TypeName(sched) },
                { "required_power", Round(spec.powerReq * 100f) },
                { "skip_classification", classification },
                { "pattern_name", sched.pattern },
                { "intensity_level", Round(intensity) },
                { "score_gained", scoreGained }
            });
            TrackingLog.TrackLevelEvent("object_skipped", classification);
        }

        // ------------------------------------------------------------------ fever_track / freeze_track
        public static void FeverStart(float seconds)
        {
            if (!levelActive) return;
            feverScore = 0;
            SendFever("fever_start", seconds, 0, 0);
            TrackingLog.TrackLevelEvent("fever_mode", "fever_start");
        }

        public static void FeverEnd(float seconds, int smashCount)
        {
            if (!levelActive) return;
            SendFever("fever_end", seconds, smashCount, feverScore);
        }

        private static void SendFever(string actionName, float seconds, int smashCount, int scoreGained)
        {
            TrackingLog.TrackCustomEvent("fever_track", new Dictionary<string, object>
            {
                { "action_name", actionName },
                { "fever_type", "frenzied_hammer" },
                { "duration", Round(seconds) },
                { "fever_smash_count", smashCount },
                { "fever_score_gained", scoreGained }
            });
        }

        public static void FreezeStart(float seconds)
        {
            if (!levelActive) return;
            SendFreeze("freeze_start", seconds);
            TrackingLog.TrackLevelEvent("freeze_mode", "freeze_start");
        }

        public static void FreezeEnd(float seconds)
        {
            if (!levelActive) return;
            SendFreeze("freeze_end", seconds);
        }

        private static void SendFreeze(string actionName, float seconds)
        {
            TrackingLog.TrackCustomEvent("freeze_track", new Dictionary<string, object>
            {
                { "action_name", actionName },
                { "freeze_type", "conveyor_slow_50" },
                { "duration", Round(seconds) }
            });
        }

        // ------------------------------------------------------------------ helpers
        public static string TypeName(ArcadeScheduled s)
        {
            if (s == null) return "none";
            if (s.isFrenzyBonus) return "frenzy_fruit";
            switch (s.type)
            {
                case ArcadeObjectType.Soft: return "cam";
                case ArcadeObjectType.Medium: return "ong_bo";
                case ArcadeObjectType.Hard: return "gach";
                case ArcadeObjectType.Frenzy: return "pin_vang";
                case ArcadeObjectType.Freeze: return "tu_bang";
                case ArcadeObjectType.Hazard: return "pin_no";
                default: return "none";
            }
        }

        private static string TimingAccuracy(double beatOffset)
        {
            if (double.IsNaN(beatOffset)) return null;
            if (Math.Abs(beatOffset) <= PerfectTimingBeats) return "perfect";
            return beatOffset > 0 ? "early" : "late";
        }

        private static float Percent(float energy) => Mathf.Clamp(energy * 100f, 0f, 100f);

        private static int TierIndex(float pct)
        {
            if (pct < 30f) return 0;
            if (pct < 50f) return 1;
            if (pct < 70f) return 2;
            return 3;
        }

        private static string PowerTier(float pct) => "tier_" + TierIndex(pct).ToString(CultureInfo.InvariantCulture);

        private static double Round(double value) => Math.Round(value, 2);
    }
}
