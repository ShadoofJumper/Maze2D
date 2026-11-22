using UnityEngine;
namespace AutoQA.Maze2D
{
    /// <summary>Explicitly attach to a test-only entry scene to verify Runner in a Player.</summary>
    public sealed class AutoQAPlayerSmoke : MonoBehaviour
    {
        public QAScenario scenario;
        void Start()
        {
            Application.runInBackground = true;
            var bootstrap = Maze2DQABootstrap.Instance;
            if (!bootstrap) bootstrap = new GameObject("AutoQA Player Test").AddComponent<Maze2DQABootstrap>();
            bootstrap.Runner.RunCompleted += status => { Debug.Log("AutoQA Player: " + JsonUtility.ToJson(status)); Application.Quit(status.state == "Completed" || status.state == "Stopped" ? 0 : 1); };
            bootstrap.Runner.StartRun(scenario);
        }
    }
}
