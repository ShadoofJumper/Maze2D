using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AutoQA
{
    [Serializable] public sealed class QAStep { public string semanticKey, kind = "click", expectedValue; }
    public sealed class QARunOverrides { public float? actionDelaySeconds, totalTimeoutSeconds; public string goal; }
    [Serializable] public sealed class QARunStatus
    {
        public string runId, scenarioId, state, code, description, artifactPath;
        public int steps;
        public bool pauseRequested;
        public float actionDelaySeconds;
        public bool IsTerminal => state == "Completed" || state == "Stopped" || state == "Passed" || state == "Failed" || state == "TimedOut" || state == "Cancelled" || state == "Error";
    }
    public sealed class DecisionRequest
    {
        public string goal, testData, gameDescription;
        public Observation observation;
        public IReadOnlyList<ActionResult> history;
        public IReadOnlyList<string> recentActions;
    }
    public sealed class DecisionResult { public string actionId, error, model, rawResponse; public float confidence; public bool sequenceComplete; }
    public interface IDecisionPolicy : IDisposable
    {
        Task<DecisionResult> DecideAsync(DecisionRequest request, CancellationToken cancellation);
    }
    public sealed class FixedSequencePolicy : IDecisionPolicy
    {
        readonly List<QAStep> steps; int index;
        public FixedSequencePolicy(IEnumerable<QAStep> source) { steps = new List<QAStep>(); foreach (var s in source) steps.Add(new QAStep { semanticKey = s.semanticKey, kind = s.kind, expectedValue = s.expectedValue }); }
        public Task<DecisionResult> DecideAsync(DecisionRequest request, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (index == steps.Count) return Task.FromResult(new DecisionResult { sequenceComplete = true });
            var step = steps[index]; ActionCandidate match = null;
            foreach (var a in request.observation.availableActions)
                if (a.semanticKey == step.semanticKey && a.kind == step.kind && (step.expectedValue == null || step.expectedValue == "" || a.value == step.expectedValue))
                { if (match != null) return Task.FromResult(new DecisionResult { error = "ambiguousCandidate" }); match = a; }
            return Task.FromResult(match == null ? new DecisionResult { error = "missingCandidate" } : new DecisionResult { actionId = match.actionId });
        }
        public void AcceptCompletedStep() => index++;
        public void Dispose() { }
    }
}

