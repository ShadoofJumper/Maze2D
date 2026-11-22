using System;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace AutoQA.Tests
{
    public class RunnerTests
    {
        [Test] public void PolicyReevaluatesSameStepUntilAcceptedAndRejectsAmbiguity()
        {
            var policy = new FixedSequencePolicy(new[] { new QAStep { semanticKey = "width", kind = "setValue", expectedValue = "8" } });
            var o = new Observation();
            var request = new DecisionRequest { observation = o };
            Assert.AreEqual("missingCandidate", policy.DecideAsync(request, CancellationToken.None).Result.error);
            o.availableActions.Add(new ActionCandidate { actionId = "a", semanticKey = "width", kind = "setValue", value = "8" });
            Assert.AreEqual("a", policy.DecideAsync(request, CancellationToken.None).Result.actionId);
            Assert.AreEqual("a", policy.DecideAsync(request, CancellationToken.None).Result.actionId);
            o.availableActions.Add(new ActionCandidate { actionId = "b", semanticKey = "width", kind = "setValue", value = "8" });
            Assert.AreEqual("ambiguousCandidate", policy.DecideAsync(request, CancellationToken.None).Result.error);
            policy.AcceptCompletedStep();
            Assert.IsTrue(policy.DecideAsync(request, CancellationToken.None).Result.sequenceComplete);
        }
        [Test] public void ConfigRejectsNonfiniteNegativeAndZeroTimeouts()
        {
            var config = ScriptableObject.CreateInstance<QARunConfig>();
            try
            {
                config.Validate();
                foreach (var v in new[] { -1f, float.NaN, float.PositiveInfinity })
                { config.delayBetweenActionsSeconds = v; Assert.Throws<ArgumentException>(() => config.Validate()); }
                config.delayBetweenActionsSeconds = 0; config.readinessTimeoutSeconds = 0;
                Assert.Throws<ArgumentException>(() => config.Validate());
            }
            finally { UnityEngine.Object.DestroyImmediate(config); }
        }
        [Test] public void CatalogRejectsDuplicateIds()
        {
            var catalog = ScriptableObject.CreateInstance<QAScenarioCatalog>();
            var a = ScriptableObject.CreateInstance<QAScenario>(); var b = ScriptableObject.CreateInstance<QAScenario>();
            try { a.id = b.id = "same"; catalog.scenarios.Add(a); catalog.scenarios.Add(b); Assert.Throws<ArgumentException>(() => catalog.Find("same")); }
            finally { UnityEngine.Object.DestroyImmediate(catalog); UnityEngine.Object.DestroyImmediate(a); UnityEngine.Object.DestroyImmediate(b); }
        }
    }
}
