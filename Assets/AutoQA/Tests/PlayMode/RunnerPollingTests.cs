using System.Collections;
using System.Collections.Generic;
using System.IO;
using AutoQA;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AutoQA.Maze2D.Tests
{
    public class RunnerPollingTests
    {
        sealed class Busy : IReadinessProvider
        {
            public readonly List<double> captures = new List<double>();
            public Readiness GetReadiness() { captures.Add(Time.realtimeSinceStartupAsDouble); return new Readiness { status = "busy" }; }
        }
        sealed class Actions : IInteractionProvider, IReadinessProvider, IActionHandler
        {
            public GameObject target;
            public readonly List<double> times = new List<double>();
            public Readiness GetReadiness() => new Readiness { status = "ready" };
            public void Collect(CaptureContext c)
            {
                var a = new ActionCandidate { actionId = "next", targetId = c.Targets.Register(target), semanticKey = "next", kind = "click" };
                c.Actions.Add(a, this); c.Observation.availableActions.Add(a);
            }
            public bool CanExecute(out string reason) { reason = null; return true; }
            public void Execute() => times.Add(Time.realtimeSinceStartupAsDouble);
        }
        [UnityTest] public IEnumerator ActionPacingUsesRealTimeAndCanChangeDuringRun()
        {
            var host = new GameObject("Pacing runner"); Object.DontDestroyOnLoad(host);
            var fixture = new Actions { target = host };
            var runtime = new RuntimeFacade(fixture, readiness: fixture);
            var runner = host.AddComponent<QARunner>(); runner.Initialize(runtime);
            var scenario = ScriptableObject.CreateInstance<QAScenario>(); var config = ScriptableObject.CreateInstance<QARunConfig>();
            scenario.goal = "Complete two actions"; scenario.id = "pacing"; scenario.config = config;

            config.delayBetweenActionsSeconds = 30;
            var scale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                var id = runner.StartRun(scenario, decisionPolicy: new FixedSequencePolicy(new[] { new QAStep { semanticKey = "next" }, new QAStep { semanticKey = "next" } }));
                var deadline = Time.realtimeSinceStartupAsDouble + 15;
                while (fixture.times.Count == 0 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.AreEqual(1, fixture.times.Count);
                yield return new WaitForSecondsRealtime(0.3f);
                Assert.AreEqual(1, fixture.times.Count);
                runner.SetActionDelay(id, 0.6f);
                while (!runner.GetRunStatus(id).IsTerminal && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.AreEqual("Completed", runner.GetRunStatus(id).state, runner.GetRunStatus(id).description);
                Assert.GreaterOrEqual(fixture.times[1] - fixture.times[0], 0.59);
                Assert.Less(fixture.times[1] - fixture.times[0], 5);
            }
            finally { Time.timeScale = scale; Object.DestroyImmediate(host); runtime.Dispose(); Object.DestroyImmediate(scenario); Object.DestroyImmediate(config); }
        }
        [UnityTest] public IEnumerator SingleStepPausesAndCanBeCancelled()
        {
            var host = new GameObject("Step runner"); Object.DontDestroyOnLoad(host);
            var fixture = new Actions { target = host };
            var runtime = new RuntimeFacade(fixture, readiness: fixture);
            var runner = host.AddComponent<QARunner>(); runner.Initialize(runtime);
            var scenario = ScriptableObject.CreateInstance<QAScenario>();
            var config = ScriptableObject.CreateInstance<QARunConfig>();
            scenario.goal = "Step"; scenario.id = "step"; scenario.config = config;
            config.delayBetweenActionsSeconds = 0;
            try
            {
                var id = runner.StartRun(scenario, decisionPolicy: new FixedSequencePolicy(new[] {
                    new QAStep { semanticKey = "next" }, new QAStep { semanticKey = "next" } }));
                runner.ResumeRun(id, true);
                var deadline = Time.realtimeSinceStartupAsDouble + 15;
                while (runner.GetRunStatus(id).state != "Paused" && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.AreEqual("Paused", runner.GetRunStatus(id).state);
                Assert.AreEqual(1, fixture.times.Count);
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.AreEqual(1, fixture.times.Count);
                runner.ResumeRun(id, true);
                while (runner.GetRunStatus(id).state != "Paused" && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.AreEqual(2, fixture.times.Count);
                runner.CancelRun(id);
                Assert.AreEqual("Cancelled", runner.GetRunStatus(id).state);
                Assert.IsFalse(runtime.Sessions.IsActive);
            }
            finally { Object.DestroyImmediate(host); runtime.Dispose(); Object.DestroyImmediate(scenario); Object.DestroyImmediate(config); }
        }
        [UnityTest] public IEnumerator BusyPollingUsesRealSecondsAndCancellationEndsSession()
        {
            var host = new GameObject("Polling runner"); Object.DontDestroyOnLoad(host);
            var busy = new Busy(); var runtime = new RuntimeFacade(null, readiness: busy);
            var runner = host.AddComponent<QARunner>(); runner.Initialize(runtime);
            var scenario = ScriptableObject.CreateInstance<QAScenario>(); var config = ScriptableObject.CreateInstance<QARunConfig>();
            scenario.goal = "Wait for readiness"; scenario.id = "polling"; scenario.config = config;
            var oldScale = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                var id = runner.StartRun(scenario, decisionPolicy: new FixedSequencePolicy(System.Array.Empty<QAStep>()));
                Assert.Throws<System.InvalidOperationException>(() => runner.StartRun(scenario));
                var deadline = Time.realtimeSinceStartupAsDouble + 15;
                while (busy.captures.Count < 3 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.GreaterOrEqual(busy.captures.Count, 3);
                for (var i = 1; i < busy.captures.Count; i++) Assert.GreaterOrEqual(busy.captures[i] - busy.captures[i - 1], 0.99);
                runner.SetActionDelay(id, 2);
                Assert.AreEqual(2, runner.GetRunStatus(id).actionDelaySeconds);
                runner.CancelRun(id);
                Assert.AreEqual("Cancelled", runner.GetRunStatus(id).state);
                Assert.IsFalse(runtime.Sessions.IsActive);
                Assert.IsTrue(File.Exists(Path.Combine(runner.GetRunStatus(id).artifactPath, "summary.json")));
            }
            finally
            {
                Time.timeScale = oldScale;
                Object.DestroyImmediate(host); runtime.Dispose(); Object.DestroyImmediate(scenario); Object.DestroyImmediate(config);
            }
        }
    }
}

