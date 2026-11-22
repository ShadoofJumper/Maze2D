using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
namespace AutoQA
{
    /// <summary>Installed Ollaya /v1/systemone choice protocol. No text generation or scripted navigation.</summary>
    public sealed class OllayaPolicy : IDecisionPolicy
    {
        readonly string endpoint, model;
        readonly int historyLimit;
        UnityWebRequest active;
        bool disposed;
        public OllayaPolicy(OllayaSettings settings)
        { settings.Validate(); endpoint = settings.endpoint; model = settings.model; historyLimit = settings.historyLimit; }
        [Serializable] sealed class Quote { public string value; }
        static string JsonString(string value)
        { var json = JsonUtility.ToJson(new Quote { value = value ?? "" }); return json.Substring(9, json.Length - 10); }
        [Serializable] sealed class State
        {
            public string goal, gameDescription, testData, screen;
            public Fact[] fields;
            public string[] recentActions;
        }
        [Serializable] sealed class Answer { public string type, choice; public float confidence; }
        [Serializable] sealed class Answers { public Answer action; }
        [Serializable] sealed class Response { public string model; public Answers answers; }
        public static string BuildRequest(string model, DecisionRequest request, int historyLimit)
        {
            var state = new State { goal = request.goal, gameDescription = request.gameDescription, testData = request.testData,
                screen = request.observation.screen, fields = request.observation.elements.Where(e => e.kind == "inputField").Select(e => new Fact(string.IsNullOrEmpty(e.semanticKey) ? e.name : e.semanticKey, e.value)).ToArray(),
                recentActions = request.recentActions?.Skip(Math.Max(0, request.recentActions.Count - historyLimit)).ToArray() ?? Array.Empty<string>() };
            var options = request.observation.availableActions.Select(a => JsonString(a.actionId) + ":" + JsonString((a.description ?? a.kind ?? a.actionId).Trim() + " [" + a.semanticKey + "]"));
            return "{\"model\":" + JsonString(model) + ",\"state\":" + JsonUtility.ToJson(state) +
                ",\"questions\":{\"action\":{\"type\":\"choice\",\"instructions\":\"Which action corrects a field that differs from testData? If fields already match or are absent, choose an action advancing goal.\",\"criteria\":{" + string.Join(",", options) + ",\"__no_action__\":\"No available action can advance the goal\"}}}}";
        }
        public static DecisionResult ParseResponse(string json, Observation observation)
        {
            Response response;
            try { response = JsonUtility.FromJson<Response>(json); } catch { return new DecisionResult { error = "invalidModelResponse" }; }
            var answer = response?.answers?.action;
            if (answer?.choice == "__no_action__") return new DecisionResult { error = "modelNoDecision", model = response.model, confidence = answer.confidence, rawResponse = json };
            if (answer == null || answer.type != "choice" || string.IsNullOrEmpty(answer.choice) || !observation.availableActions.Any(a => a.actionId == answer.choice))
                return new DecisionResult { error = "invalidModelChoice" };
            return new DecisionResult { actionId = answer.choice, model = response.model, confidence = answer.confidence, rawResponse = json };
        }
        public Task<DecisionResult> DecideAsync(DecisionRequest request, CancellationToken cancellation)
        {
            if (disposed) throw new ObjectDisposedException(nameof(OllayaPolicy));
            cancellation.ThrowIfCancellationRequested();
            if (request.observation.availableActions.Count == 0) return Task.FromResult(new DecisionResult { error = "noAvailableActions" });
            var completion = new TaskCompletionSource<DecisionResult>();
            var requestJson = BuildRequest(model, request, historyLimit);
            Debug.Log("[AutoQA] Ollaya POST " + endpoint + "\n" + requestJson);
            active = new UnityWebRequest(endpoint, "POST") { uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(requestJson)), downloadHandler = new DownloadHandlerBuffer() };
            active.SetRequestHeader("Content-Type", "application/json");
            var web = active;
            // Cancellation is checked on the Unity thread by Runner; Dispose aborts the request.
            web.SendWebRequest().completed += _ =>
            {
                if (cancellation.IsCancellationRequested || disposed) completion.TrySetCanceled();
                else if (web.result != UnityWebRequest.Result.Success) completion.TrySetResult(new DecisionResult { error = "ollayaUnavailable", rawResponse = web.error + " " + web.downloadHandler?.text });
                else completion.TrySetResult(ParseResponse(web.downloadHandler.text, request.observation));
                if (active == web) active = null;
                web.Dispose();
            };
            return completion.Task;
        }
        public void Dispose() { disposed = true; if (active != null) active.Abort(); }
    }
}
