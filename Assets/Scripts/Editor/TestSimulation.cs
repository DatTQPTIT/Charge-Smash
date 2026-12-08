using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace ChargeAndSmash.Editor
{
    public class TestSimulation
    {
        [MenuItem("Charge & Smash/Test Play Prototype")]
        public static void TestPlay()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/ChargeAndSmashPrototype.unity");
            EditorApplication.isPlaying = true;
            Debug.Log("Entered Play Mode successfully for Charge & Smash Prototype!");
        }
    }
}
