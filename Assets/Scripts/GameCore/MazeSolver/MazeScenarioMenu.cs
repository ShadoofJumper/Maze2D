#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace GameCore.MazeSolver
{
    public sealed class MazeScenarioMenu : MonoBehaviour
    {
        private bool expanded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var host = new GameObject("Arena QA");
            DontDestroyOnLoad(host);
            host.AddComponent<MazeScenarioMenu>();
        }

        private void OnGUI()
        {
            var previous = GUI.matrix;
            float scale = Mathf.Max(1, Screen.width / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            GUILayout.BeginArea(new Rect(12, 12, Mathf.Min(380, Screen.width / scale - 24), Screen.height / scale - 24));
            if (GUILayout.Button(expanded ? "Hide Arena QA" : "Arena QA")) expanded = !expanded;
            if (expanded)
                GUILayout.Label(JevMazeClient.IsConfigured ? "JEV_API_KEY is set" : "JEV_API_KEY is missing");
            GUILayout.EndArea();
            GUI.matrix = previous;
        }
    }
}
#endif
