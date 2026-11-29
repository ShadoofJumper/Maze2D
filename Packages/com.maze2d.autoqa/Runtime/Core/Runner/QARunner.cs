using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AutoQA
{
    /// <summary>Main-thread runtime test controller. Tick performs at most one waiting capture per second.</summary>
    public sealed class QARunner : MonoBehaviour
    {
        RuntimeFacade runtime;
        readonly Dictionary<string, QARunStatus> runs = new Dictionary<string, QARunStatus>();
        QARunStatus current;
        QAScenario scenario;
        QARunConfig config;
        IDecisionPolicy policy;
        CancellationTokenSource cancellation;
        Task<DecisionResult> decision;
        AsyncOperation loading;
        StreamWriter trace;
        readonly List<ActionResult> history = new List<ActionResult>();
        readonly List<string> recentActions = new List<string>();
        double started, waitStarted, nextCapture, lastAction, decisionStarted;
        bool ownsSession, previousRunInBackground;
        double pausedAt;
        public string ActiveRunId => current?.runId;
        public void RequestPause(string id)
        {
            RequireActive(id);
            if (current.state == "Paused") return;
            current.pauseRequested = true; Notify();
        }
        public void ResumeRun(string id, bool singleStep = false)
        {
            RequireActive(id);
            current.pauseRequested = singleStep;
            if (current.state == "Paused") { started += Now - pausedAt; BeginWait(); }
            else Notify();
        }
        void RequireActive(string id)
        {
            if (current == null || current.runId != id || current.IsTerminal) throw new InvalidOperationException("No active run");
        }
        public event Action<QARunStatus> StatusChanged, RunCompleted;
        static double Now => Time.realtimeSinceStartupAsDouble;
        public void Initialize(RuntimeFacade value) { if (current != null && !current.IsTerminal) throw new InvalidOperationException("Run active"); runtime = value; }
        Func<bool> successCheck;
        public string StartRun(QAScenario source, QARunOverrides overrides = null, IDecisionPolicy decisionPolicy = null, string requestedRunId = null, Func<bool> verifySuccess = null)
        {
            if (current != null && !current.IsTerminal) throw new InvalidOperationException("runAlreadyActive");
            if (runtime == null || !source) throw new ArgumentException("Missing runtime or scenario");
            source.Validate();
            var copy = Instantiate(source.config);
            if (overrides?.actionDelaySeconds != null) copy.delayBetweenActionsSeconds = overrides.actionDelaySeconds.Value;
            if (overrides?.totalTimeoutSeconds != null) copy.totalTimeoutSeconds = overrides.totalTimeoutSeconds.Value;
            try { copy.Validate(); } catch { Destroy(copy); throw; }
            var id = requestedRunId ?? Guid.NewGuid().ToString("N");
            if (!Guid.TryParseExact(id, "N", out _) || runs.ContainsKey(id)) { Destroy(copy); throw new ArgumentException("Invalid or duplicate runId"); }
            config = copy;
            scenario = Instantiate(source);
            policy = decisionPolicy ?? new JevPolicy();
            successCheck = verifySuccess;
            if (!string.IsNullOrWhiteSpace(overrides?.goal)) scenario.goal = overrides.goal;
            cancellation = new CancellationTokenSource(); history.Clear(); recentActions.Clear(); decision = null; ownsSession = false;
            current = new QARunStatus { runId = id, scenarioId = source.id, state = "Starting", actionDelaySeconds = config.delayBetweenActionsSeconds,
                artifactPath = Path.Combine(Application.persistentDataPath, "AutoQA", "Runs", id) };
            previousRunInBackground = Application.runInBackground; Application.runInBackground = true;
            runs.Add(id, current); started = Now; lastAction = double.NegativeInfinity;
            try
            {
                Directory.CreateDirectory(current.artifactPath);
                trace = new StreamWriter(Path.Combine(current.artifactPath, "trace.jsonl"), false) { AutoFlush = true };
                Record("config", JsonUtility.ToJson(config)); Record("scenario", JsonUtility.ToJson(scenario));
                Record("goal", scenario.goal);
                Record("testData", scenario.testData ? scenario.testData.text : "");
                Record("gameDescription", scenario.gameDescription ? scenario.gameDescription.text : "");
                runtime.EndSession(); runtime.ConfigureScenario(scenario); loading = SceneManager.LoadSceneAsync(config.initialScene);
                if (loading == null) throw new InvalidOperationException("Scene load not started");
                Notify();
            }
            catch (Exception ex) { Finish("Error", "startupError", ex.ToString()); }
            return id;
        }
        public QARunStatus GetRunStatus(string id) => runs.TryGetValue(id, out var s) ? JsonUtility.FromJson<QARunStatus>(JsonUtility.ToJson(s)) : null;
        public void CancelRun(string id) { if (current?.runId == id && !current.IsTerminal) Finish("Cancelled", "cancelled", "Cancelled by caller"); }
        public void SetActionDelay(string id, float seconds)
        {
            if (!QARunConfig.Valid(seconds)) throw new ArgumentException("Invalid action delay");
            if (current?.runId != id || current.IsTerminal) throw new InvalidOperationException("No active run");
            try { current.actionDelaySeconds = seconds; Record("actionDelay", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)); Notify(); }
            catch (Exception ex) { Finish("Error", "traceError", ex.ToString()); }
        }
        void Update()
        {
            if (current == null || current.IsTerminal) return;
            try { Tick(); } catch (Exception ex) { Finish("Error", "runnerException", ex.ToString()); }
        }
        void Tick()
        {
            if (current.state == "Paused") return;
            if (Now - started >= config.totalTimeoutSeconds) { Finish("TimedOut", "totalTimeout", "Run time budget exceeded"); return; }
            if (current.state == "Starting")
            {
                if (!loading.isDone) return;
                runtime.BeginSession(); ownsSession = true; BeginWait();
            }
            if (!runtime.Sessions.IsActive) { Finish("Error", "sessionLost", "QA session ended"); return; }
            if (decision != null)
            {
                if (!decision.IsCompleted && Now - decisionStarted >= config.decisionTimeoutSeconds) { Finish("TimedOut", "decisionTimeout", "Policy deadline exceeded"); return; }
                if (!decision.IsCompleted || Now < lastAction + current.actionDelaySeconds) return;
                var result = decision.GetAwaiter().GetResult(); decision = null;
                Record("decision", JsonUtility.ToJson(result));
                Debug.Log($"[AutoQA {current.runId}] AI decision: {JsonUtility.ToJson(result)}");
                if (result?.error == "modelNoDecision" || result?.error == "noAvailableActions") { Finish(successCheck == null ? "Stopped" : "Failed", result.error, "No next action; assess the game visually"); return; }
                if (result == null || result.error != null) { Finish("Error", result?.error ?? "invalidDecision", "Policy failed"); return; }
                if (result.sequenceComplete) { Finish(successCheck == null ? "Completed" : "Failed", "policyCompleted", "Policy finished; assess the game visually"); return; }
                var o = selectedObservation;
                if (!o.availableActions.Any(a => a.actionId == result.actionId)) { Finish("Error", "invalidActionId", "Policy selected an unavailable candidate"); return; }
                var chosen = o.availableActions.First(a => a.actionId == result.actionId);
                Debug.Log($"[AutoQA {current.runId}] Selected action: {chosen.actionId}, {chosen.semanticKey}, {chosen.kind}: {chosen.description}");
                var command = new ActionCommand { commandId = Guid.NewGuid().ToString("N"), sessionId = o.sessionId, observationId = o.observationId,
                    revision = o.revision, actionId = result.actionId, timeoutSeconds = config.commandTimeoutSeconds };
                Record("command", JsonUtility.ToJson(command));
                var executed = runtime.Execute(command); history.Add(executed); Record("result", JsonUtility.ToJson(executed));
                Debug.Log($"[AutoQA {current.runId}] Action result: {JsonUtility.ToJson(executed)}");
                if (executed.code == "staleObservation") { BeginWait(); return; }
                if (executed.status != "completed") { Finish(executed.status == "timedOut" ? "TimedOut" : "Error", executed.code, executed.description); return; }
                recentActions.Add(o.availableActions.First(a => a.actionId == result.actionId).description?.Trim() ?? result.actionId);
                current.steps++; (policy as FixedSequencePolicy)?.AcceptCompletedStep(); lastAction = Now;
                if (current.pauseRequested)
                {
                    current.pauseRequested = false; current.state = "Paused"; pausedAt = Now;
                    Record("paused", JsonUtility.ToJson(current)); Notify();
                }
                else BeginWait();
                return;
            }

            // A paced ready state does not consume the readiness deadline.
            if (current.state == "Pacing")
            {
                if (Now < lastAction + current.actionDelaySeconds) return;
                BeginWait();
            }
            if (Now - waitStarted >= config.readinessTimeoutSeconds) { Finish("TimedOut", "readinessTimeout", "Readiness deadline exceeded"); return; }
            if (Now < nextCapture) return;
            var observation = runtime.CaptureObservation(); nextCapture = Now + 1;
            Record("observation", JsonUtility.ToJson(observation));
            if (observation.readiness.status == "unavailable") { Finish("Error", "unavailable", observation.readiness.reason); return; }
            if (observation.readiness.status != "ready") return;
            if (successCheck?.Invoke() == true) { Finish("Passed", "goalVerified", "Purchase verified"); return; }
            if (observation.availableActions.Count == 0) { Finish(successCheck == null ? "Stopped" : "Failed", "noAvailableActions", "No available actions; assess the game visually"); return; }
            if (Now < lastAction + current.actionDelaySeconds) { current.state = "Pacing"; Notify(); return; }
            if (current.steps >= config.maxSteps) { Finish("TimedOut", "stepLimit", "Step budget exceeded"); return; }
            selectedObservation = observation; current.state = "Deciding"; decisionStarted = Now;
            decision = policy.DecideAsync(new DecisionRequest { goal = scenario.goal, testData = scenario.testData ? scenario.testData.text : "", gameDescription = scenario.gameDescription ? scenario.gameDescription.text : "", observation = observation, history = history.ToArray(), recentActions = recentActions.ToArray() }, cancellation.Token);
            if (decision == null) throw new InvalidOperationException("Policy returned null task");
            Notify();
        }
        Observation selectedObservation;
        void BeginWait() { current.state = "Waiting"; waitStarted = Now; nextCapture = Now; Notify(); }
        [Serializable] sealed class TraceEntry { public string type, json; public double elapsedSeconds; }
        void Record(string type, string json) => trace.WriteLine(JsonUtility.ToJson(new TraceEntry { type = type, json = json, elapsedSeconds = Now - started }));
        void Notify()
        {
            var handlers = StatusChanged;
            if (handlers == null) return;
            foreach (Action<QARunStatus> h in handlers.GetInvocationList()) try { h(GetRunStatus(current.runId)); } catch (Exception ex) { Debug.LogException(ex); }
        }
        void Finish(string state, string code, string description)
        {
            if (current == null || current.IsTerminal) return;
            current.state = state; current.code = code; current.description = description;
            try
            {
                Exception cleanupError = null;
                try { cancellation?.Cancel(); } catch (Exception ex) { cleanupError = ex; }
                try { policy?.Dispose(); } catch (Exception ex) { cleanupError = ex; }
                try { if (ownsSession) runtime.EndSession(); } catch (Exception ex) { cleanupError = ex; }
                if (decision != null)
                {
                    // A timed-out asynchronous provider may finish later: observe its exception.
                    decision.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    decision = null;
                }
                if (cleanupError != null) { current.state = "Error"; current.code = "cleanupError"; current.description = cleanupError.ToString(); }
                Record("finished", JsonUtility.ToJson(current));
                File.WriteAllText(Path.Combine(current.artifactPath, "summary.json"), JsonUtility.ToJson(current, true));
            }
            catch (Exception ex) { current.state = "Error"; current.code = "cleanupOrTraceError"; current.description = ex.ToString(); Debug.LogException(ex); }
            finally
            {
                try { trace?.Dispose(); } catch (Exception ex) { current.state = "Error"; current.code = "traceError"; current.description = ex.ToString(); }
                Application.runInBackground = previousRunInBackground;
                successCheck = null;
                trace = null; cancellation?.Dispose(); cancellation = null; policy = null;
                if (config) Destroy(config); if (scenario) Destroy(scenario);
                Notify();
                var handlers = RunCompleted;
                if (handlers != null) foreach (Action<QARunStatus> h in handlers.GetInvocationList()) try { h(GetRunStatus(current.runId)); } catch (Exception ex) { Debug.LogException(ex); }
            }
        }
        public void Shutdown() { if (current != null && !current.IsTerminal) Finish("Cancelled", "ownerDestroyed", "Runner destroyed"); }
        void OnDestroy() => Shutdown();
    }
}
