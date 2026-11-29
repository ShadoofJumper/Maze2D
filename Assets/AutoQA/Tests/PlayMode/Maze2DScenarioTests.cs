using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;

namespace AutoQA.Maze2D.Tests
{
    public class Maze2DScenarioTests
    {
        [UnityTest] public IEnumerator DifferentTestDataDrivesFixtures()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("AutoQA.Maze2D.Maze2DQABootstrap")).First(t => t != null);
            var bootstrap = (Component)type.GetProperty("Instance").GetValue(null);
            if (!bootstrap) bootstrap = new GameObject("Data integration test").AddComponent(type);
            var runner = bootstrap.GetComponent<QARunner>();
            var source = Resources.Load<QAScenarioCatalog>("AutoQA/Maze2DCatalog").Find("maze2d.start-game");
            var scenario = UnityEngine.Object.Instantiate(source);
            var data = new TextAsset("{\"width\":9,\"height\":6,\"seed\":3}");
            scenario.testData = data;
            try
            {
                // Explicit test double isolates game-data plumbing from model quality.
                var steps = new[] { new QAStep { semanticKey = "menu.play" }, new QAStep { semanticKey = "lobby.width", kind = "setValue", expectedValue = "9" },
                    new QAStep { semanticKey = "lobby.height", kind = "setValue", expectedValue = "6" }, new QAStep { semanticKey = "lobby.seed", kind = "setValue", expectedValue = "3" }, new QAStep { semanticKey = "lobby.play" } };
                var id = runner.StartRun(scenario, new QARunOverrides { actionDelaySeconds = 0 }, new FixedSequencePolicy(steps));
                while (!runner.GetRunStatus(id).IsTerminal) yield return null;
                var result = runner.GetRunStatus(id);
                Assert.AreEqual("Completed", result.state, result.description);
            }
            finally { UnityEngine.Object.DestroyImmediate(scenario); UnityEngine.Object.DestroyImmediate(data); }
        }
        [UnityTest] public IEnumerator ShopCancelThenPurchasePasses()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("AutoQA.Maze2D.Maze2DQABootstrap")).First(t => t != null);
            var bootstrap = (Component)type.GetMethod("Ensure").Invoke(null, null);
            var runner = bootstrap.GetComponent<QARunner>();
            var steps = new[]
            {
                new QAStep { semanticKey = "menu.shop" },
                new QAStep { semanticKey = "shop.buy.1" },
                new QAStep { semanticKey = "shop.cancel" },
                new QAStep { semanticKey = "shop.buy.1" },
                new QAStep { semanticKey = "shop.yes" }
            };
            var id = (string)type.GetMethod("StartRun").Invoke(bootstrap,
                new object[] { "maze2d.shop-buy", new QARunOverrides { actionDelaySeconds = 0 }, new FixedSequencePolicy(steps), null });
            while (!runner.GetRunStatus(id).IsTerminal) yield return null;
            var result = runner.GetRunStatus(id);
            Assert.AreEqual("Passed", result.state, result.description);
            Assert.AreEqual(5, result.steps);
        }

        [UnityTest, Category("JevIntegration")] public IEnumerator RunsModelPolicyWithoutAutomaticSuccessJudgement()
        {
            // The game is in Assembly-CSharp; test assemblies cannot reference it directly.
            var scenario = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("AutoQA.Maze2D.Maze2DQAScenario")).FirstOrDefault(t => t != null);
            Assert.IsNotNull(scenario, "Maze2D runtime integration not loaded");
            bool? passed = null; string message = null;
            Action<bool, string> callback = (ok, text) => { passed = ok; message = text; };
            var routine = (IEnumerator)scenario.GetMethod("Run").Invoke(null, new object[] { callback });
            yield return routine;
            Assert.AreEqual(true, passed, message);
        }
    }
}
