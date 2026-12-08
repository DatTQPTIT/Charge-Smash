using System.Collections.Generic;
using System.Reflection;
using ChargeAndSmash.ThreeD.Arcade;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChargeAndSmash.ThreeD.ArcadeEditor
{
    // Menu: ChargeSmash > Arcade
    //   Build Arcade Mode Scene   - copies the playable 3D scene and swaps the level logic for ArcadeGame
    //   Run Director Simulation   - plays 5 headless sessions and prints the density telemetry (doc 5.2)
    //   Validate Patterns         - checks every pattern against the golden invariant (doc 2.2 pillar A)
    public static class ArcadeSceneBuilder
    {
        public const string SourceScene = "Assets/ChargeSmash3D/ChargeSmash3D_Playable.unity";
        public const string ArcadeScene = "Assets/ChargeSmash3D/ChargeSmash3D_Arcade.unity";

        // fields that exist on ChargeSmash3DGame and ArcadeGame with the same name and type
        private static readonly string[] CopiedFields =
        {
            "hammerPivot", "motorWheel", "capacitorLamp", "capacitorLeds", "chargeElectricity", "beltSlats",
            "itemPrefabs", "fragmentPrefab", "overchargeEffectPrefab", "spawnedItemsRoot", "editPreview",
            "scoreText", "comboText", "feedbackText", "gameOverPanel", "finalScoreText",
            "strikeHalfWidth", "hammerRestAngle", "hammerMaxRaiseAngle", "hammerDropSeconds", "shakeStrength", "feedbackSounds", "showEnergyTags"
        };

        [MenuItem("ChargeSmash/Arcade/Build Arcade Mode Scene")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string path = Build();
            if (path != null) Debug.Log("[Arcade] Scene ready: " + path);
        }

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourceScene) == null)
            {
                Debug.LogError("[Arcade] Source scene not found: " + SourceScene);
                return null;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ArcadeScene) != null) AssetDatabase.DeleteAsset(ArcadeScene);
            if (!AssetDatabase.CopyAsset(SourceScene, ArcadeScene))
            {
                Debug.LogError("[Arcade] Could not copy the source scene.");
                return null;
            }
            AssetDatabase.Refresh();

            Scene scene = EditorSceneManager.OpenScene(ArcadeScene, OpenSceneMode.Single);
            ChargeSmash3DGame level = Object.FindFirstObjectByType<ChargeSmash3DGame>();
            if (level == null)
            {
                Debug.LogError("[Arcade] The source scene has no ChargeSmash3DGame component.");
                return null;
            }

            GameObject host = level.gameObject;
            ArcadeGame arcade = host.GetComponent<ArcadeGame>();
            if (arcade == null) arcade = host.AddComponent<ArcadeGame>();
            CopyFields(level, arcade);
            Object.DestroyImmediate(level);
            host.name = "Charge & Smash - Arcade Mode";

            EditorUtility.SetDirty(arcade);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddToBuildSettings(ArcadeScene);
            return ArcadeScene;
        }

        private static void CopyFields(ChargeSmash3DGame from, ArcadeGame to)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            foreach (string name in CopiedFields)
            {
                FieldInfo source = typeof(ChargeSmash3DGame).GetField(name, flags);
                FieldInfo target = typeof(ArcadeGame).GetField(name, flags);
                if (source == null || target == null || source.FieldType != target.FieldType)
                {
                    Debug.LogWarning("[Arcade] Skipped field '" + name + "' (not found on both components).");
                    continue;
                }
                target.SetValue(to, source.GetValue(from));
            }
        }

        private static void AddToBuildSettings(string path)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene s in scenes)
            {
                if (s.path != path) continue;
                s.enabled = true;
                EditorBuildSettings.scenes = scenes.ToArray();
                return;
            }
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        [MenuItem("ChargeSmash/Arcade/Run Director Simulation")]
        public static void RunSimulation()
        {
            Debug.Log(SimulationReport());
        }

        public static string SimulationReport()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder("[Arcade] Director simulation, 120 s, no fever (doc 5.2: ~115 objects, min 1 / max 3 / avg 2.2)\n");
            double totalSum = 0, avgSum = 0;
            int runs = 5;
            for (int seed = 1; seed <= runs; seed++)
            {
                ArcadeDirector.SimulationResult r = ArcadeDirector.Simulate(seed);
                totalSum += r.totalObjects;
                avgSum += r.avgVisible;
                sb.AppendLine($"  seed {seed}: {r.totalObjects} objects, visible min {r.minVisible} / max {r.maxVisible} / avg {r.avgVisible:0.00}  " +
                              $"(cam {r.perType[0]}, bơ {r.perType[1]}, gạch {r.perType[2]}, pin vàng {r.perType[3]}, tụ băng {r.perType[4]}, pin nổ {r.perType[5]})");
            }
            sb.AppendLine($"  mean: {totalSum / runs:0.0} objects, avg visible {avgSum / runs:0.00}");
            return sb.ToString();
        }

        [MenuItem("ChargeSmash/Arcade/Validate Patterns")]
        public static void ValidatePatterns()
        {
            Debug.Log(ValidationReport());
        }

        public static string ValidationReport()
        {
            ArcadeDirector director = new ArcadeDirector();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine($"[Arcade] {director.patterns.Count} patterns. Minimum safe gaps (beats): " +
                          $"cam {ArcadeInvariant.MinSafeGapBeats(ArcadeObjectType.Soft, .9f, 120f):0.00}, " +
                          $"bơ {ArcadeInvariant.MinSafeGapBeats(ArcadeObjectType.Medium, .9f, 120f):0.00}, " +
                          $"gạch {ArcadeInvariant.MinSafeGapBeats(ArcadeObjectType.Hard, .9f, 120f):0.00}");
            List<ArcadeDirector.ValidationLine> lines = director.ValidateInvariant();
            int violations = 0;
            foreach (ArcadeDirector.ValidationLine line in lines)
            {
                sb.AppendLine("  " + line);
                if (!line.allowed) violations++;
            }
            sb.AppendLine(violations == 0 ? "  OK: every step respects the golden invariant, except the intentional trade-offs." : $"  {violations} unintended violation(s)!");
            return sb.ToString();
        }
    }
}
