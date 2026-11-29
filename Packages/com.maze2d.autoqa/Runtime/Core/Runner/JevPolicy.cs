using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace AutoQA
{
    public sealed class JevPolicy : IDecisionPolicy
    {
        const string NoAction = "__no_action__";
        const string Endpoint = "https://api.typesafe.ai/v1/systemone";
        const string Model = "jev-latest";
        readonly string key = Environment.GetEnvironmentVariable("JEV_API_KEY")?.Trim();
        UnityWebRequest active;

        [Serializable] sealed class Quoted { public string value; }
        [Serializable] sealed class State
        {
            public string goal, testData, screen, gameDescription;
            public Fact[] fields, facts;
            public string[] recentActions;
        }
        [Serializable] sealed class Response { public Answers answers; }
        [Serializable] sealed class Answers { public Answer action; }
        [Serializable] sealed class Answer { public string type, choice; public float confidence; }

        static string Quote(string value)
        {
            var json = JsonUtility.ToJson(new Quoted { value = value ?? "" });
            return json.Substring(9, json.Length - 10);
        }

        public static string BuildRequest(string model, DecisionRequest request)
        {
            var observation = request.observation;
            var state = new State
            {
                goal = request.goal, testData = request.testData, screen = observation.screen,
                gameDescription = request.gameDescription, facts = observation.gameContext.ToArray(),
                fields = observation.elements.Where(e => e.kind == "inputField")
                    .Select(e => new Fact(e.semanticKey ?? e.name, e.value)).ToArray(),
                recentActions = request.recentActions == null ? Array.Empty<string>() :
                    request.recentActions.Skip(Math.Max(0, request.recentActions.Count - 3)).ToArray()
            };
            var choices = observation.availableActions.Select(action =>
                Quote(action.actionId) + ":" + Quote(action.description + " [" + action.semanticKey + "]"))
                .Concat(new[] { Quote(NoAction) + ":" + Quote("No action advances the goal, or the goal is already reached") });
            return "{\"model\":" + Quote(model) + ",\"state\":" + JsonUtility.ToJson(state) +
                ",\"questions\":{\"action\":{\"type\":\"choice\",\"instructions\":" +
                Quote("Which available action advances the goal from the current screen? Prefer satisfying required inputs before submitting.") +
                ",\"criteria\":{" + string.Join(",", choices) + "}}}}";
        }

        public static DecisionResult ParseResponse(string json, Observation observation, string model)
        {
            Response response;
            if (string.IsNullOrWhiteSpace(json)) return new DecisionResult { error = "invalidJevResponse" };
            try { response = JsonUtility.FromJson<Response>(json); }
            catch (ArgumentException) { return new DecisionResult { error = "invalidJevResponse" }; }

            if (response?.answers == null)
                return new DecisionResult { error = "invalidJevResponse" };
            var answer = response.answers.action;
            if (answer?.type != "choice")
                return new DecisionResult { error = "invalidJevChoice" };
            if (answer.choice == NoAction)
                return new DecisionResult { error = "modelNoDecision", model = model, confidence = answer.confidence };
            if (string.IsNullOrEmpty(answer.choice) || !observation.availableActions.Any(a => a.actionId == answer.choice))
                return new DecisionResult { error = "invalidJevChoice" };
            return new DecisionResult { actionId = answer.choice, model = model, confidence = answer.confidence };
        }

        public Task<DecisionResult> DecideAsync(DecisionRequest request, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(key))
                return Task.FromResult(new DecisionResult { error = "jevMissingApiKey" });
            var completion = new TaskCompletionSource<DecisionResult>();
            var web = new UnityWebRequest(Endpoint, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(BuildRequest(Model, request))),
                downloadHandler = new DownloadHandlerBuffer(),
                redirectLimit = 0
            };
            active = web;
            try
            {
                web.SetRequestHeader("Authorization", "Bearer " + key);
                web.SetRequestHeader("Content-Type", "application/json");
                web.SendWebRequest().completed += _ =>
                {
                    try
                    {
                        if (cancellation.IsCancellationRequested) completion.TrySetCanceled();
                        else if (web.result == UnityWebRequest.Result.Success)
                            completion.TrySetResult(ParseResponse(web.downloadHandler.text, request.observation, Model));
                        else completion.TrySetResult(new DecisionResult
                        {
                            error = web.responseCode == 401 ? "jevUnauthorized" :
                                web.responseCode == 402 ? "jevCreditsRequired" :
                                web.responseCode == 429 ? "jevRateLimited" : "jevUnavailable",
                            model = Model
                        });
                    }
                    finally { active = null; web.Dispose(); }
                };
            }
            catch
            {
                active = null;
                web.Dispose();
                return Task.FromResult(new DecisionResult { error = "jevRequestFailed" });
            }
            return completion.Task;
        }

        public void Dispose() => active?.Abort();
    }

}
