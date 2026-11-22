#if UNITY_EDITOR
using System;
using AutoQA.Maze2D;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace AutoQA.Maze2D.Editor
{
    [InitializeOnLoad]
    public static class AutoQACommands
    {
        const string Pending = "AutoQA.Pending", StatusKey = "AutoQA.Status";
        [Serializable] sealed class PendingRun { public string scenarioId, runId; public float delay, timeout; }
        static AutoQACommands() { EditorApplication.playModeStateChanged += OnPlayMode; }
        static QAScenarioCatalog Catalog => Resources.Load<QAScenarioCatalog>("AutoQA/Maze2DCatalog");
        [CliGroupCommand("autoqa", "Start an in-process QA scenario", MainThreadRequired = true, Effect = CommandEffect.Idempotent)]
        public static ExitCode Run(CommandContext cmd,
            [CliArg("scenario-id", "Scenario catalog ID")] string scenarioId,
            [CliArg("delay", "Action delay override in seconds; -1 uses config")] float delay = -1,
            [CliArg("timeout", "Total timeout override; -1 uses config")] float timeout = -1)
        {
            try
            {
                var scenario = Catalog.Find(scenarioId); scenario.Validate();
                if ((delay != -1 && (!QARunConfigValue(delay))) || (timeout != -1 && (!QARunConfigValue(timeout) || timeout == 0))) throw new ArgumentException("Invalid override");
                var previous = JsonUtility.FromJson<QARunStatus>(SessionState.GetString(StatusKey, "{}"));
                if (previous != null && !string.IsNullOrEmpty(previous.runId) && !previous.IsTerminal) throw new InvalidOperationException("runAlreadyActive");
                var pending = new PendingRun { scenarioId = scenarioId, runId = Guid.NewGuid().ToString("N"), delay = delay, timeout = timeout };
                SessionState.SetString(Pending, JsonUtility.ToJson(pending));
                SessionState.SetString(StatusKey, JsonUtility.ToJson(new QARunStatus { runId = pending.runId, scenarioId = scenarioId, state = "Starting" }));
                if (EditorApplication.isPlaying) StartPending(); else EditorApplication.isPlaying = true;
                cmd.Result.Write(new { runId = pending.runId }); return ExitCode.Success;
            }
            catch (Exception ex) { cmd.Log.Error(ex.Message); return ExitCode.Failed; }
        }
        static bool QARunConfigValue(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0;
        [CliGroupCommand("autoqa", "Read QA run status", MainThreadRequired = true, Effect = CommandEffect.ReadOnly)]
        public static ExitCode Status(CommandContext cmd, [CliArg("run-id", "Run ID")] string runId)
        {
            var status = Maze2DQABootstrap.Instance ? Maze2DQABootstrap.Instance.Runner.GetRunStatus(runId) : null;
            if (status == null) { var saved = JsonUtility.FromJson<QARunStatus>(SessionState.GetString(StatusKey, "{}")); if (saved?.runId == runId) status = saved; }
            if (status == null) { cmd.Log.Error("unknownRun"); return ExitCode.Failed; }
            cmd.Result.Write(status); return ExitCode.Success;
        }
        [CliGroupCommand("autoqa", "Cancel a QA run", MainThreadRequired = true, Effect = CommandEffect.Idempotent)]
        public static ExitCode Cancel(CommandContext cmd, [CliArg("run-id", "Run ID")] string runId)
        {
            if (Maze2DQABootstrap.Instance) Maze2DQABootstrap.Instance.Runner.CancelRun(runId);
            var saved = JsonUtility.FromJson<QARunStatus>(SessionState.GetString(StatusKey, "{}"));
            if (saved?.runId == runId && !saved.IsTerminal) { saved.state = "Cancelled"; saved.code = "cancelled"; SessionState.SetString(StatusKey, JsonUtility.ToJson(saved)); SessionState.EraseString(Pending); }
            return Status(cmd, runId);
        }
        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode) StartPending();
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                var saved = JsonUtility.FromJson<QARunStatus>(SessionState.GetString(StatusKey, "{}"));
                if (saved != null && !string.IsNullOrEmpty(saved.runId) && !saved.IsTerminal) { saved.state = "Error"; saved.code = "playModeLost"; SessionState.SetString(StatusKey, JsonUtility.ToJson(saved)); }
                SessionState.EraseString(Pending);
            }
        }
        static void StartPending()
        {
            var json = SessionState.GetString(Pending, ""); if (string.IsNullOrEmpty(json)) return;
            SessionState.EraseString(Pending); var p = JsonUtility.FromJson<PendingRun>(json);
            try
            {
                var bootstrap = Maze2DQABootstrap.Instance;
                if (!bootstrap) bootstrap = new GameObject("AutoQA Test Session").AddComponent<Maze2DQABootstrap>();
                bootstrap.Runner.StatusChanged -= SaveStatus; bootstrap.Runner.StatusChanged += SaveStatus;
                bootstrap.Runner.StartRun(bootstrap.Catalog.Find(p.scenarioId), new QARunOverrides { actionDelaySeconds = p.delay == -1 ? (float?)null : p.delay,
                    totalTimeoutSeconds = p.timeout == -1 ? (float?)null : p.timeout }, requestedRunId: p.runId);
            }
            catch (Exception ex) { SessionState.SetString(StatusKey, JsonUtility.ToJson(new QARunStatus { runId = p.runId, state = "Error", code = "startupError", description = ex.ToString() })); }
        }
        static void SaveStatus(QARunStatus status) => SessionState.SetString(StatusKey, JsonUtility.ToJson(status));
    }
}
#endif
