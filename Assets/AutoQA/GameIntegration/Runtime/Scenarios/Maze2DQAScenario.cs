using System;
using System.Collections;
using UnityEngine;
namespace AutoQA.Maze2D
{
    public static class Maze2DQAScenario
    {
        public static IEnumerator Run(Action<bool, string> completed)
        {
            var bootstrap = Maze2DQABootstrap.Instance;
            if (!bootstrap) bootstrap = new GameObject("AutoQA Test Session").AddComponent<Maze2DQABootstrap>();
            var id = bootstrap.Runner.StartRun(bootstrap.Catalog.Find("maze2d.start-game"));
            QARunStatus status;
            do { yield return null; status = bootstrap.Runner.GetRunStatus(id); } while (!status.IsTerminal);
            completed(status.state == "Completed" || status.state == "Stopped", status.code + ": " + status.description);
        }
    }
}
