using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AutoQA.Maze2D
{
    public sealed class AutoQAPlayerSmoke : MonoBehaviour
    {
        public QAScenario scenario;

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            var scenarioId = Argument(args, "--autoqa-scenario");
            if (scenarioId == null)
            {
                SceneManager.LoadScene(scenario.config.initialScene);
                return;
            }

            var bootstrap = Maze2DQABootstrap.Ensure();
            bootstrap.Runner.RunCompleted += status =>
            {
                Debug.Log("AutoQA Player: " + JsonUtility.ToJson(status));
                Application.Quit(status.state == "Passed" ? 0 : 1);
            };
            try
            {
                bootstrap.StartRun(scenarioId, new QARunOverrides { goal = Argument(args, "--autoqa-goal") });
            }
            catch (Exception ex)
            {
                Debug.LogError(ex.Message);
                Application.Quit(1);
            }
        }

        static string Argument(string[] args, string name)
        {
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
