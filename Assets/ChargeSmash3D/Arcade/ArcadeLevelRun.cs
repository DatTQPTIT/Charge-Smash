using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ArcadeGame - LEVEL MODE (partial class)
    //  StartLevel(n) runs one level of ArcadeLevels on the normal Arcade machine:
    //    tutorial (ArcadeTutorial) -> practice -> objective reveal -> play (score goal, or countdown in the harder levels) -> result.
    //  The hooks at the bottom (Tut*) let the tutorial drive the machine: freeze the belt, lock the input,
    //  place objects under the hammer, charge by itself, hold the hammer up, zoom the camera, slow time down.
    // ======================================================================================
    public sealed partial class ArcadeGame
    {
        public enum LevelStage { None, Tutorial, Practice, Play, Won, Lost }

        private bool levelMode;
        private ArcadeLevelDef levelDef;
        private LevelStage levelStage = LevelStage.None;
        private bool beltFrozen, levelInputLocked, levelChargeFrozen, levelHoldHammer;
        private ArcadeLevelHud levelHud;
        private ArcadeTutorial tutorial;
        private ArcadeLevelResult levelResult;
        private int[] objectiveCounts = new int[0];
        private float levelPlaySeconds;
        private float arcadeSessionSeconds = -1f;
        private int levelMaxCombo;
        private int levelSmashCount;
        private float levelGoalTimer = -1f; // goal levels: a short moment between reaching the score and the result

        // camera focus (tutorial zoom)
        private Vector3 camFocusWorld;
        private float camFocusTarget, camFocusK, camFocusZoom = .45f;

        /// <summary>Fired after every hammer landing in a level: "smash", "weak", "whiff" or "overload".</summary>
        public event System.Action<string, ArcadeObjectType> LevelImpactEvent;

        public bool InLevel => levelMode;
        public ArcadeLevelDef CurrentLevel => levelDef;
        public LevelStage Stage => levelStage;
        public bool LevelScoring => levelStage == LevelStage.Play || levelStage == LevelStage.Won;
        public float LevelPlaySeconds => levelPlaySeconds;
        public int LevelSmashCount => levelSmashCount;
        /// <summary>Misses, weak hits, overloads and Pin No hits of the current run (they decide the stars of a level without a clock).</summary>
        public int LevelMistakes => stats.whiffs + stats.weakHits + stats.overheats + stats.hazardHits;
        /// <summary>Seconds left on the countdown (0 when the level has no time limit).</summary>
        public float LevelTimeLeft => levelDef != null && levelDef.timeLimitSeconds > 0f ? Mathf.Max(0f, levelDef.timeLimitSeconds - levelPlaySeconds) : 0f;
        public ArcadeLevelHud LevelHud => levelHud;
        public int ObjectiveCount(int i)
        {
            if (levelDef == null || i < 0 || i >= objectiveCounts.Length) return 0;
            return levelDef.objectives[i].kind == ArcadeObjectiveKind.Combo ? Mathf.Max(levelMaxCombo, combo) : objectiveCounts[i];
        }
        /// <summary>Levels: the capacitor blows the moment it reaches 100 % (the endless Arcade keeps the 5.5 s grace time).</summary>
        private bool LevelInstantOverload => true; // touching 100 % blows the capacitor at once, in every mode

        private float LevelPace(double sec)
        {
            if (levelDef == null) return ArcadeTiming.Pace(sec);
            return ArcadeLevelTable.Pace(levelDef, sec);
        }

        private int LevelForcedVariant(ArcadeObjectType type)
        {
            if (!levelMode || levelDef == null) return -1;
            return type == ArcadeObjectType.Soft ? levelDef.forcedFruitVariant : -1;
        }

        // ================================================================ start / stop
        public void StartLevel(int number)
        {
            if (arcadeSessionSeconds < 0f) arcadeSessionSeconds = sessionSeconds;
            if (tutorial != null) tutorial.Stop();
            ArcadeSpaceKeyHud.ForceHidden = false;
            ArcadeSpaceKeyHud.HintPulse = false;
            ArcadeSpaceKeyHud.Emphasis = 0f;

            levelDef = ArcadeLevels.Get(number);
            levelMode = true;
            levelStage = LevelStage.Tutorial;
            holdForMenu = false;
            practiceMode = false;
            forcePercent = false;
            SetShowcase(false);
            if (levelHud == null) levelHud = ArcadeLevelHud.Create(this);
            if (levelResult == null) levelResult = ArcadeLevelResult.Create(this);
            levelResult.Hide();
            if (menu != null) menu.Hide();

            sessionSeconds = 1e7f; // no countdown: the round never ends by time
            RestartRound();
            SetHudMode(HudMode.Game);
            levelHud.SetLevel(levelDef);
            levelHud.SetVisible(true);
            levelHud.HideBanner();
            SetCapacitorMarks(levelDef.marks[0], levelDef.marks[1], levelDef.marks[2]);

            objectiveCounts = new int[levelDef.objectives.Count];
            levelPlaySeconds = 0f;
            levelMaxCombo = 0;
            levelSmashCount = 0;
            levelGoalTimer = -1f;
            songBeat = 0;
            startAt = Now; // no 3-2-1: the tutorial (or the level banner) opens the level
            beltFrozen = true;
            levelInputLocked = true;
            levelChargeFrozen = levelHoldHammer = false;
            camFocusTarget = 0f;
            director = MakeLevelDirector(true, 0f);

            if (tutorial == null) tutorial = gameObject.AddComponent<ArcadeTutorial>();
            tutorial.Run(this, levelDef);
        }

        private ArcadeDirector MakeLevelDirector(bool manual, float fixedGap)
        {
            ArcadeDirectorSettings s = new ArcadeDirectorSettings
            {
                bpm = bpm,
                travelBeats = travelBeats,
                tau = tau,
                feverSeconds = feverSeconds,
                overheatPushBackBeats = overheatPushBackBeats,
                seed = directorSeed,
                allowedTypes = levelDef != null ? levelDef.allowedTypes : null,
                manualSpawn = manual,
                fixedGapSeconds = fixedGap,
                paceFn = LevelPaceForDirector
            };
            if (levelDef != null && !manual && fixedGap <= 0f) ArcadeLevelTable.Configure(s, levelDef);
            ArcadeDirector d = new ArcadeDirector(s);
            d.RestartScheduleAt(songBeat);
            return d;
        }

        private float LevelPaceForDirector(double sec) => LevelPace(sec);

        /// <summary>Back to the endless Arcade rules (menu, endless run).</summary>
        private void ExitLevelMode()
        {
            if (tutorial != null) tutorial.Stop();
            if (levelHud != null) levelHud.SetVisible(false);
            if (levelResult != null) levelResult.Hide();
            ArcadeSpaceKeyHud.ForceHidden = false;
            ArcadeSpaceKeyHud.HintPulse = false;
            ArcadeSpaceKeyHud.Emphasis = 0f;
            if (!levelMode) return;
            levelMode = false;
            levelDef = null;
            levelStage = LevelStage.None;
            beltFrozen = levelInputLocked = levelChargeFrozen = levelHoldHammer = false;
            debugChargeHeld = false;
            camFocusTarget = 0f;
            Time.timeScale = 1f;
            if (arcadeSessionSeconds > 0f) sessionSeconds = arcadeSessionSeconds;
            SetCapacitorMarks(true, true, true);
        }

        // ================================================================ per frame (from Update, while a level runs)
        private void LevelTick(double now, float dt)
        {
            if (levelStage == LevelStage.Play)
            {
                levelPlaySeconds += Time.unscaledDeltaTime * (Time.timeScale > 0f ? 1f : 0f);
                if (combo > levelMaxCombo) levelMaxCombo = combo;
                // the level lasts its whole time limit; when it runs out the stars are counted (no star = Lose)
                if (levelDef != null && levelDef.timeLimitSeconds > 0f && levelPlaySeconds >= levelDef.timeLimitSeconds) { LevelFinish(StarsNow() > 0); return; }
                // a level without a clock cannot be lost: it ends as soon as the score goal is reached
                if (levelDef != null && levelDef.GoalLevel)
                {
                    if (levelGoalTimer < 0f && score >= levelDef.ScoreGoal) { levelGoalTimer = .8f; levelInputLocked = true; }
                    else if (levelGoalTimer >= 0f)
                    {
                        levelGoalTimer -= Time.unscaledDeltaTime;
                        if (levelGoalTimer < 0f) { LevelFinish(true); return; }
                    }
                }
            }
        }

        private void LevelImpact(string kind, ArcadeObjectType type, int earned, float stored)
        {
            if (!levelMode) return;
            if (levelStage == LevelStage.Play && levelDef != null)
            {
                if (kind == "smash") levelSmashCount++;
                for (int i = 0; i < levelDef.objectives.Count; i++)
                {
                    ArcadeObjective o = levelDef.objectives[i];
                    bool counts = o.kind == ArcadeObjectiveKind.Smash ? kind == "smash" && o.type == type : o.kind == ArcadeObjectiveKind.Dodge && kind == "dodge";
                    if (!counts) continue;
                    objectiveCounts[i]++;
                    if (levelHud != null) levelHud.PulseObjective(i);
                }
            }
            LevelImpactEvent?.Invoke(kind, type);
        }

        public int StarsNow()
        {
            if (levelDef == null) return 0;
            if (levelDef.alwaysThreeStars) return 3;
            int stars = levelDef.GoalLevel ? (score >= levelDef.ScoreGoal ? levelDef.StarsForMistakes(LevelMistakes) : 0) : levelDef.StarsForScore(score);
            if (stars == 3 && !ObjectivesDone()) stars = 2; // the objectives are needed for the 3rd star only
            return stars;
        }

        public bool ObjectivesDone()
        {
            if (levelDef == null) return false;
            for (int i = 0; i < levelDef.objectives.Count; i++) if (ObjectiveCount(i) < levelDef.objectives[i].count) return false;
            return true;
        }

        private void LevelFinish(bool won)
        {
            double now = Now;
            levelStage = won ? LevelStage.Won : LevelStage.Lost;
            gameOver = true;
            gameOverAt = now;
            Time.timeScale = 1f;
            PlaySfx(ArcadeAudio.Id.GameOver);
            phase = Phase.Idle;
            ClearBuffs();
            foreach (MovingItem item in items) DestroyItem(item);
            items.Clear();
            if (chargeElectricity != null) chargeElectricity.Stop();
            if (chargeHum != null) chargeHum.Stop();
            if (levelHud != null) levelHud.HideBanner();
            if (combo > levelMaxCombo) levelMaxCombo = combo;
            int stars = won ? StarsNow() : 0; // (won = at least one star)
            int prevStars = ArcadeLevels.Stars(levelDef.number);
            ArcadeLevels.Save(levelDef.number, stars, levelPlaySeconds, score);
            ArcadeTracking.EndRun(this, won ? "complete" : "fail");
            int[] counts = new int[levelDef.objectives.Count];
            for (int i = 0; i < counts.Length; i++) counts[i] = ObjectiveCount(i);
            if (levelResult != null) levelResult.Show(levelDef, won, stars, prevStars, score, levelPlaySeconds, levelMaxCombo, levelSmashCount, counts, LevelMistakes);
            Debug.Log($"[Level] {levelDef.number} {(won ? "won" : "lost")}: score {score}, stars {stars}, time {levelPlaySeconds:0.0}s, smashed {levelSmashCount}");
        }

        /// <summary>Ends a running fever / slow-mo at once (end of a level, end of a tutorial).</summary>
        private void ClearBuffs()
        {
            if (director != null) director.feverTimer = director.freezeTimer = 0f;
            wasFever = wasFreeze = false;
            hammerEnergy = 0f;
            if (feverText != null) feverText.transform.parent.gameObject.SetActive(false);
            if (feverTint != null) feverTint.color = new Color(1f, .45f, .1f, 0f);
            if (freezeTint != null) freezeTint.color = new Color(.3f, .8f, 1f, 0f);
            if (freezeText != null) freezeText.text = "";
        }

        public bool TutBuffActive => FeverActive || FreezeActive;
        public void TutClearBuffs() { ClearBuffs(); }

        public void LevelRestart() { if (levelDef != null) StartLevel(levelDef.number); }

        public void LevelNext()
        {
            if (levelDef == null) return;
            if (levelDef.number < ArcadeLevels.Count) StartLevel(levelDef.number + 1);
            else ReturnToMenu();
        }

        // ================================================================ camera focus
        private Vector3 CameraFocusOffset()
        {
            float dt = Time.unscaledDeltaTime;
            camFocusK = Mathf.MoveTowards(camFocusK, camFocusTarget, dt * 1.8f);
            if (cam == null || camFocusK <= .0001f) return Vector3.zero;
            float k = camFocusK * camFocusK * (3f - 2f * camFocusK);
            Vector3 b = cameraBasePosition;
            Vector3 f = cam.transform.forward;
            float d = Vector3.Dot(camFocusWorld - b, f);
            Vector3 look = b + f * d;
            Vector3 lateral = camFocusWorld - look;
            // keep the target in the left part of the screen: the tutorial caption sits on the right
            float tanH = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad) * cam.aspect;
            Vector3 screenShift = cam.transform.right * (d * (1f - camFocusZoom) * tanH * .38f);
            Vector3 offset = lateral + f * d * camFocusZoom + screenShift;
            // the workshop set ends at the left edge of the normal view: never pan further left than the zoom frees up
            float offX = Vector3.Dot(offset, cam.transform.right);
            float minX = -d * camFocusZoom * tanH * .4f;
            if (offX < minX) offset += cam.transform.right * (minX - offX);
            return offset * k;
        }

        // ================================================================ tutorial hooks
        public Camera GameCamera => cam;
        public Vector3 HammerWorld => new Vector3(HammerX, ObjectY + .4f, 0f);
        public Vector3 HammerHeadWorld => hammerPivot != null ? hammerPivot.position + Vector3.up * .3f : new Vector3(HammerX, 1.2f, 0f);
        public Vector3 BeltWorld(float x) => new Vector3(x, ObjectY + .3f, 0f);
        public float BeltUnitsPerBeat => UnitsPerBeat;

        public Vector3 BatteryWorld
        {
            get
            {
                GameObject g = GameObject.Find("Battery (beside capacitor)");
                return g != null ? g.transform.position + Vector3.up * .6f : new Vector3(-8.55f, -.3f, -.3f);
            }
        }

        public void TutFreezeBelt(bool on)
        {
            beltFrozen = on;
            if (!on && director != null) director.RestartScheduleAt(songBeat);
        }

        public void TutLockInput(bool on) { levelInputLocked = on; }
        public void TutFreezeCharge(bool on) { levelChargeFrozen = on; }
        public void TutHoldHammer(bool on) { levelHoldHammer = on; }
        public void TutDemoHold(bool on) { debugChargeHeld = on; }
        public void TutFocus(Vector3 world, float zoom = .45f) { camFocusWorld = world; camFocusZoom = zoom; camFocusTarget = 1f; }
        public void TutUnfocus() { camFocusTarget = 0f; }
        public bool TutCameraSettled => Mathf.Abs(camFocusK - camFocusTarget) < .01f;
        public void TutPercent(bool on) { forcePercent = on; }

        /// <summary>Puts an object on the belt, offsetBeats in front of the hammer (0 = right under it).</summary>
        public void TutSpawn(ArcadeObjectType type, float offsetBeats = 0f)
        {
            if (director == null) return;
            director.AddManual(type, songBeat + offsetBeats);
            SpawnDueItems();
        }

        public void TutClearItems()
        {
            if (director != null) director.ClearPending();
            DrainDirectorRemovals();
            foreach (MovingItem item in items) DestroyItem(item);
            items.Clear();
        }

        public int TutItemsOnBelt
        {
            get
            {
                int n = 0;
                foreach (MovingItem item in items) if (!item.resolved && item.visual != null) n++;
                return n;
            }
        }

        public void TutResetMachine()
        {
            phase = Phase.Idle;
            energy = hammerEnergy = heldSeconds = fullTimer = 0f;
            debugChargeHeld = false;
            levelChargeFrozen = levelHoldHammer = false;
            if (chargeElectricity != null) chargeElectricity.Stop();
            UpdateHammerPose(Now);
        }

        /// <summary>Free play with one object every gapSeconds (scores do not count yet).</summary>
        public void TutBeginPractice(float gapSeconds)
        {
            levelStage = LevelStage.Practice;
            score = 0;
            combo = 0;
            shownScore = 0f;
            if (levelHud != null) { levelHud.SetScoreLabel("LUYỆN TẬP"); levelHud.ResetScore(); }
            director = MakeLevelDirector(false, gapSeconds);
            beltFrozen = false;
            levelInputLocked = false;
        }

        /// <summary>The level proper: score and objectives start at 0, the director picks the patterns.</summary>
        public void TutBeginPlay()
        {
            ClearBuffs();
            TutClearItems();
            TutResetMachine();
            ResetStats(); // mistakes made while practising do not count
            levelGoalTimer = -1f;
            score = 0;
            combo = 0;
            shownScore = 0f;
            for (int i = 0; i < objectiveCounts.Length; i++) objectiveCounts[i] = 0;
            levelPlaySeconds = 0f;
            levelMaxCombo = 0;
            levelSmashCount = 0;
            sessionElapsed = 0;
            levelStage = LevelStage.Play;
            if (levelHud != null) { levelHud.SetScoreLabel("SCORE"); levelHud.ResetScore(); }
            director = MakeLevelDirector(false, 0f);
            beltFrozen = false;
            levelInputLocked = false;
            forcePercent = false;
            UpdateHud();
        }
    }
}
