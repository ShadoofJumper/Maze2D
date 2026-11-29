using System;
using NUnit.Framework;
using UnityEngine;
namespace AutoQA.Tests
{
    public class JevPolicyTests
    {
        [Test] public void RequestEscapesIdsAndIncludesGoalDataAndDescription()
        {
            var o = new Observation(); o.availableActions.Add(new ActionCandidate { actionId = "id\"quoted", description = "Set width", semanticKey = "width" });
            var json = JevPolicy.BuildRequest("jev-latest", new DecisionRequest { goal = "Start gameplay", testData = "{\"width\":9}", gameDescription = "Rules", observation = o });
            StringAssert.Contains("\"questions\":{\"action\":{\"type\":\"choice\"", json);
            StringAssert.Contains("id\\\"quoted", json);
            StringAssert.Contains("Start gameplay", json); StringAssert.Contains("Rules", json);
            StringAssert.Contains("width\\\":9", json);
        }
        [Test] public void ResponseMustSelectOfferedAction()
        {
            var o = new Observation(); o.availableActions.Add(new ActionCandidate { actionId = "valid" });
            var response = "{\"answers\":{\"action\":{\"type\":\"choice\",\"choice\":\"valid\",\"confidence\":0.7}}}";
            var parsed = JevPolicy.ParseResponse(response, o, "jev-latest");
            Assert.AreEqual("valid", parsed.actionId); Assert.AreEqual("jev-latest", parsed.model); Assert.AreEqual(0.7f, parsed.confidence);
            Assert.AreEqual("invalidJevChoice", JevPolicy.ParseResponse(response.Replace("valid", "invented"), o, "jev-latest").error);
            Assert.AreEqual("modelNoDecision", JevPolicy.ParseResponse(response.Replace("valid", "__no_action__"), o, "jev-latest").error);
            Assert.IsNotNull(JevPolicy.ParseResponse("not json", o, "jev-latest").error);
        }
        [Test] public void ScenarioHasNoAuthoredSteps()
        {
            Assert.IsNull(typeof(QAScenario).GetField("steps"));
            var s = ScriptableObject.CreateInstance<QAScenario>(); var c = ScriptableObject.CreateInstance<QARunConfig>();
            try { s.id = "goal-only"; s.goal = "Start game"; s.config = c; s.Validate(); }
            finally { UnityEngine.Object.DestroyImmediate(s); UnityEngine.Object.DestroyImmediate(c); }
        }
    }
}

