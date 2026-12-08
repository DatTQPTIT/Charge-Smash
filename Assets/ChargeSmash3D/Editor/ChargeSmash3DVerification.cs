using System;
using System.Collections;
using System.IO;
using System.Reflection;
using ChargeAndSmash.ThreeD;
using UnityEditor;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Editor
{
    [InitializeOnLoad]
    internal static class ChargeSmash3DVerification
    {
        private const string PendingKey = "ChargeSmash3D.ValidationPending";
        private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static bool waitingForCapture;
        private static double validationAt;
        private static double stagingAt;
        private static ChargeSmash3DGame captureGame;
        private static double captureAt;
        private static string screenshotPath;

        static ChargeSmash3DVerification()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
        }

        [MenuItem("Charge & Smash/Verify 3D Gameplay and Capture")]
        private static void StartVerification()
        {
            SessionState.SetBool(PendingKey, true);
            if (EditorApplication.isPlaying) Run();
            else EditorApplication.EnterPlaymode();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingKey, false))
                validationAt = EditorApplication.timeSinceStartup + .5;
        }

        private static void Tick()
        {
            if (validationAt > 0 && EditorApplication.isPlaying && EditorApplication.timeSinceStartup >= validationAt)
            {
                validationAt = 0;
                Run();
            }
            if (stagingAt > 0 && EditorApplication.isPlaying && EditorApplication.timeSinceStartup >= stagingAt)
            {
                stagingAt = 0;
                StageCapture();
            }
            if (!waitingForCapture || !EditorApplication.isPlaying || EditorApplication.timeSinceStartup < captureAt) return;
            waitingForCapture = false;
            Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath));
            ScreenCapture.CaptureScreenshot(screenshotPath);
            Debug.Log("ChargeSmash3D Play Mode screenshot requested: " + screenshotPath);
        }

        private static void Run()
        {
            if (!SessionState.GetBool(PendingKey, false)) return;
            SessionState.SetBool(PendingKey, false);
            ChargeSmash3DGame game = UnityEngine.Object.FindFirstObjectByType<ChargeSmash3DGame>();
            if (game == null)
            {
                Debug.LogError("ChargeSmash3D verification: gameplay component not found.");
                return;
            }
            try
            {
                string[] expectedResults = { "MISS", "WEAK", "HIT", "PERFECT", "OVERCHARGE" };
                if (game.resultLabels == null || game.resultLabels.Length != expectedResults.Length)
                    throw new Exception("Result scale is missing one or more categories.");
                for (int i = 0; i < expectedResults.Length; i++)
                    if (game.resultLabels[i] == null || game.resultLabels[i].text != expectedResults[i])
                        throw new Exception("Result scale is not ordered Miss, Weak, Hit, Perfect, Overcharge.");
                double beat = 60.0 / game.bpm;
                double now = AudioSettings.dspTime;

                Prepare(game, now, beat, 0);
                Release(game, now, .8 * beat);
                Check(game, "PERFECT", 100, 1, 3);
                CheckResult(game, "Perfect");
                Set(game, "startDsp", now - 7.0 * beat);
                Set(game, "nextSpawnIndex", 2);
                Call(game, "Spawn", 1);
                Set(game, "holding", true);
                Set(game, "holdDsp", now - 1.4 * beat);
                Set(game, "assignedIndex", 1);
                Call(game, "Release", now);
                Check(game, "PERFECT liên tiếp nhân điểm", 210, 2, 3);

                Prepare(game, now, beat, 0);
                Release(game, now, .35);
                Check(game, "HIT", 60, 0, 3);
                CheckResult(game, "Hit");

                Prepare(game, now, beat, 0);
                Release(game, now, .2);
                Check(game, "WEAK", 0, 0, 3);
                CheckResult(game, "Weak");
                Transform itemRoot = game.spawnedItemsRoot;
                bool cracked = false;
                foreach (Transform item in itemRoot)
                {
                    Transform lines = item.Find("Crack Lines");
                    if (lines != null && lines.gameObject.activeSelf) cracked = true;
                }
                if (!cracked) throw new Exception("Weak result did not show crack lines.");

                Prepare(game, now, beat, 0);
                Set(game, "holding", true);
                Set(game, "holdDsp", now - (.8 * beat + .36));
                Set(game, "assignedIndex", 0);
                Call(game, "UpdateInput", now);
                Check(game, "OVERCHARGE", 0, 0, 2);
                CheckResult(game, "Overcharge");
                if (!(bool)Get(game, "requireFreshPress")) throw new Exception("Overcharge did not require a fresh press.");

                Prepare(game, now, beat, 0);
                Set(game, "startDsp", now - 4.0 * beat);
                IList items = (IList)Get(game, "items");
                object item0 = items[0];
                item0.GetType().GetField("spawnDsp").SetValue(item0, now - 4.0 * beat);
                Call(game, "UpdateItems", now);
                Check(game, "MISS (bỏ qua)", 0, 0, 2);
                CheckResult(game, "Miss");

                game.RestartRound();
                Set(game, "holding", true);
                Set(game, "holdDsp", now - .3);
                Set(game, "assignedIndex", 0);
                Call(game, "Release", now);
                Check(game, "MISS (thả sai vị trí)", 0, 0, 2);
                CheckResult(game, "Miss");

                game.RestartRound();
                for (int i = 0; i < 3; i++)
                {
                    Set(game, "holding", true);
                    Set(game, "holdDsp", now - .3);
                    Set(game, "assignedIndex", i);
                    Call(game, "Release", now);
                }
                if (!(bool)Get(game, "gameOver") || !game.gameOverPanel.activeSelf)
                    throw new Exception("Three misses did not open Game Over.");
                game.RestartRound();
                Check(game, "CHƠI LẠI", 0, 0, 3);
                if ((bool)Get(game, "gameOver")) throw new Exception("Restart left Game Over active.");

                captureGame = game;
                stagingAt = EditorApplication.timeSinceStartup + 1.05;
                screenshotPath = Path.Combine(Application.dataPath, "Screenshots/ChargeSmash3D_PlayMode_20261016.png");
                Debug.Log("ChargeSmash3D gameplay verification passed: Perfect and consecutive multiplier (100 + 110), normal hit, Weak with crack, Overcharge with lock and heart loss, two Miss paths, Game Over, restart.");
            }
            catch (Exception exception)
            {
                Debug.LogError("ChargeSmash3D gameplay verification failed: " + exception);
            }
        }

        private static void StageCapture()
        {
            if (captureGame == null) return;
            captureGame.RestartRound();
            captureGame.feedbackText.text = "";
            double now = AudioSettings.dspTime;
            double beat = 60.0 / captureGame.bpm;
            Set(captureGame, "startDsp", now - 1.0 * beat);
            Set(captureGame, "nextSpawnIndex", 1);
            Call(captureGame, "Spawn", 0);
            Set(captureGame, "holding", true);
            Set(captureGame, "holdDsp", now - .26);
            Set(captureGame, "assignedIndex", 0);
            captureAt = EditorApplication.timeSinceStartup + .15;
            waitingForCapture = true;
        }

        private static void Prepare(ChargeSmash3DGame game, double now, double beat, int kind)
        {
            game.RestartRound();
            Set(game, "startDsp", now - (kind * 4.0 + 3.0) * beat);
            Set(game, "nextSpawnIndex", kind + 1);
            Call(game, "Spawn", kind);
        }

        private static void Release(ChargeSmash3DGame game, double now, double held)
        {
            Set(game, "holding", true);
            Set(game, "holdDsp", now - held);
            Set(game, "assignedIndex", 0);
            Call(game, "Release", now);
        }

        private static void Check(ChargeSmash3DGame game, string label, int score, int combo, int hearts)
        {
            if ((int)Get(game, "score") != score || (int)Get(game, "combo") != combo || (int)Get(game, "heartsRemaining") != hearts)
                throw new Exception(label + " produced score/combo/hearts " + Get(game, "score") + "/" + Get(game, "combo") + "/" + Get(game, "heartsRemaining") + ", expected " + score + "/" + combo + "/" + hearts);
        }

        private static void CheckResult(ChargeSmash3DGame game, string expected)
        {
            if (Get(game, "activeResult").ToString() != expected)
                throw new Exception("Result scale selected " + Get(game, "activeResult") + ", expected " + expected);
        }

        private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Call(object target, string name, params object[] args)
            => target.GetType().GetMethod(name, Private).Invoke(target, args);
    }
}
