using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameCore.Controllers.MazeBuilder;
using GameCore.Services.GameMechanicsService;
using GameCore.Services.MazeControllerService;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace GameCore.MazeSolver
{
    [Serializable] public sealed class MazeSolverSettings
    {
        public string model = "jev-latest";
        public float requestSeconds = 30, totalSeconds = 300, moveSeconds = 5;
        public int maxMoves;
    }
    [Serializable] public sealed class MoveOption
    {
        public string id;
        public int x, y, visits, traversals;
        public MazeCellType cellType;
        public bool backtrack;
        public bool IsWalkable => cellType == MazeCellType.Floor || cellType == MazeCellType.Exit;
    }
    [Serializable] public sealed class SolverState
    {
        public int x, y, step;
        public MoveOption[] moves;
        public string[] recentActions;
    }
    public sealed class MazeSolverResult
    {
        public string status, reason;
        public int moves;
        public float seconds;
        public readonly List<string> journal = new List<string>();
        public bool Succeeded => status == "Completed";
    }
    public interface IMazeDecisionModel
    {
        Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token);
    }
    public interface IMazeSolver
    {
        Task<MazeSolverResult> RunAsync(MazeSolverSettings settings, CancellationToken token);
    }
    public sealed class JevMazeClient : IMazeDecisionModel
    {
        const string ApiKeyVariable = "JEV_API_KEY";
        const string Endpoint = "https://api.typesafe.ai/v1/systemone";
        public static bool IsConfigured => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ApiKeyVariable));

        public static string BuildRequest(SolverState state, string model)
        {
            var criteria = new JObject();
            foreach (var move in state.moves.Where(move => move.IsWalkable))
                criteria.Add(move.id, "Move " + move.id);

            return JsonConvert.SerializeObject(new
            {
                model,
                state = new
                {
                    position = new { state.x, state.y },
                    moves = state.moves.Select(move => new
                    {
                        move.id, move.x, move.y, cellType = move.cellType.ToString(),
                        move.visits, move.traversals, move.backtrack
                    }),
                    recentActions = state.recentActions ?? Array.Empty<string>()
                },
                questions = new
                {
                    action = new
                    {
                        type = "choice",
                        instructions = "Your goal is to reach an exit. Choose one direction from criteria using the adjacent cell types in state.moves. Choose an Exit whenever one is adjacent. Otherwise choose a Floor, preferring unvisited cells and then the least-traversed connection. Use recent actions to avoid short cycles, and backtrack when needed. Walls are impassable.",
                        criteria
                    }
                }
            }, Formatting.None);
        }

        public static string ParseResponse(string json)
        {
            try
            {
                var response = JObject.Parse(json);
                var answer = response.SelectToken("answers.action") as JObject;
                var type = answer?["type"];
                var choice = answer?["choice"];
                if (type?.Type != JTokenType.String || (string)type != "choice" ||
                    choice?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)choice))
                    throw new InvalidOperationException("invalidModelChoice");

                return (string)choice;
            }
            catch (JsonException)
            {
                throw new InvalidOperationException("invalidJevResponse");
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public async Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var key = Environment.GetEnvironmentVariable(ApiKeyVariable);
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException("jevMissingApiKey: set JEV_API_KEY and restart Unity");

            using (var web = new UnityWebRequest(Endpoint, "POST"))
            {
                var requestJson = BuildRequest(state, settings.model);
                web.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(requestJson));
                web.downloadHandler = new DownloadHandlerBuffer();
                web.SetRequestHeader("Content-Type", "application/json");
                web.SetRequestHeader("Authorization", "Bearer " + key);
                web.redirectLimit = 0;
                Debug.Log($"[MazeSolver] Step {state.step} JEV request JSON:\n{requestJson.Replace(key, "[REDACTED]")}");

                var operation = web.SendWebRequest();
                try
                {
                    while (!operation.isDone)
                    {
                        token.ThrowIfCancellationRequested();
                        await Task.Yield();
                    }

                    var body = web.downloadHandler.text ?? string.Empty;
                    var status = web.responseCode;
                    if (status > 0)
                        Debug.Log($"[MazeSolver] Step {state.step} JEV response (HTTP {status}):\n{body.Replace(key, "[REDACTED]")}");
                    else
                        Debug.Log($"[MazeSolver] Step {state.step} JEV request ended without an HTTP response");

                    token.ThrowIfCancellationRequested();
                    if (web.result != UnityWebRequest.Result.Success)
                        throw new InvalidOperationException(HttpFailure(status));

                    return ParseResponse(body);
                }
                finally
                {
                    if (!operation.isDone)
                    {
                        web.Abort();
                        Debug.Log($"[MazeSolver] Step {state.step} JEV request stopped before receiving a response");
                    }
                }
            }
        }

        static string HttpFailure(long status)
        {
            switch (status)
            {
                case 0: return "jevConnectionFailed";
                case 401: return "jevUnauthorized: check the TypeSafe Console key in JEV_API_KEY";
                case 402: return "jevInsufficientCredits: check the TypeSafe account balance";
                case 429: return "jevRateLimited";
                default: return $"jevHttpError: HTTP {status}";
            }
        }
#else
        public Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token) =>
            Task.FromException<string>(new InvalidOperationException("jevRequiresDevelopmentBuild"));
#endif
    }

    public sealed class MazeSolver : IMazeSolver, IDisposable
    {
        readonly GameMechanicsService game;
        readonly MazeControllerService maze;
        CancellationTokenSource lifetime = new CancellationTokenSource();
        bool running;
        public IMazeDecisionModel Model { get; set; } = new JevMazeClient();
        static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        static readonly string[] Names = { "North", "East", "South", "West" };
        public MazeSolver(GameMechanicsService game, MazeControllerService maze) { this.game = game; this.maze = maze; }
        public async Task<MazeSolverResult> RunAsync(MazeSolverSettings settings, CancellationToken token)
        {
            if (running) throw new InvalidOperationException("Solver already running");
            if (settings == null || settings.totalSeconds <= 0 || settings.requestSeconds <= 0 || settings.moveSeconds <= 0) throw new ArgumentException("Invalid solver limits");
            var model = Model;
            running = true;
            var start = Time.realtimeSinceStartup;
            var result = new MazeSolverResult();
            var player = game.Player;
            var previousInput = player.ManualInputEnabled;
            var visits = new Dictionary<Vector2Int, int>();
            var recentActions = new Queue<string>(4);
            var traversals = new Dictionary<(Vector2Int, Vector2Int), int>();
            Vector2Int? previousCell = null;
            using (var cancel = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
            {
                cancel.CancelAfter(TimeSpan.FromSeconds(settings.totalSeconds));
                try
                {
                    cancel.Token.ThrowIfCancellationRequested();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (model is JevMazeClient && !JevMazeClient.IsConfigured)
                        throw new InvalidOperationException("jevMissingApiKey: set JEV_API_KEY and restart Unity");
#else
                    if (model is JevMazeClient)
                        throw new InvalidOperationException("jevRequiresDevelopmentBuild");
#endif
                    player.ManualInputEnabled = false;
                    var budget = settings.maxMoves > 0 ? settings.maxMoves : 8 * maze.Width * maze.Height;
                    while (!game.IsComplete)
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        if (result.moves >= budget) throw new InvalidOperationException("moveBudgetExceeded");
                        var pos = player.Cell;
                        visits.TryGetValue(pos, out var currentVisits);
                        visits[pos] = currentVisits + 1;
                        var moves = Directions
                            .Select((direction, index) => (target: pos + direction, id: Names[index]))
                            .Select(move =>
                            {
                                visits.TryGetValue(move.target, out var destinationVisits);
                                traversals.TryGetValue(Connection(pos, move.target), out var uses);
                                return new MoveOption
                                {
                                    id = move.id,
                                    x = move.target.x,
                                    y = move.target.y,
                                    visits = destinationVisits,
                                    traversals = uses,
                                    cellType = maze.GetCellType(move.target),
                                    backtrack = previousCell == move.target
                                };
                            })
                            .ToArray();
                        var options = string.Join(", ", moves.Select(move =>
                            $"{move.id} -> ({move.x}, {move.y}): type={move.cellType}, visits={move.visits}, traversals={move.traversals}, backtrack={move.backtrack}"));
                        TraceStep(result, $"Step {result.moves + 1} at {pos}, previous={previousCell?.ToString() ?? "none"}; options: {options}");
                        if (!moves.Any(move => move.IsWalkable)) throw new InvalidOperationException("noAvailableMoves");

                        string choice;
                        var state = new SolverState
                        {
                            x = pos.x,
                            y = pos.y,
                            step = result.moves + 1,
                            moves = moves,
                            recentActions = recentActions.ToArray()
                        };
                        using (var request = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token))
                        {
                            request.CancelAfter(TimeSpan.FromSeconds(settings.requestSeconds));
                            try
                            {
                                choice = await model.DecideAsync(state, settings, request.Token);
                                request.Token.ThrowIfCancellationRequested();
                            }
                            catch (OperationCanceledException) when (!cancel.IsCancellationRequested && request.IsCancellationRequested)
                            {
                                TraceStep(result, $"Step {state.step}: decision request timed out");
                                throw new InvalidOperationException("requestTimeout");
                            }
                            catch (OperationCanceledException)
                            {
                                var reason = token.IsCancellationRequested || lifetime.IsCancellationRequested
                                    ? "cancelled" : "deadlineExceeded";
                                TraceStep(result, $"Step {state.step}: decision request ended ({reason})");
                                throw;
                            }
                        }

                        if (!moves.Any(move => move.IsWalkable && move.id == choice))
                            throw new InvalidOperationException("invalidModelChoice");
                        TraceStep(result, $"Step {state.step} at {pos}: {model.GetType().Name} chose {choice}");
                        cancel.Token.ThrowIfCancellationRequested();
                        var index = Array.IndexOf(Names, choice);
                        var target = pos + Directions[index];
                        if (!player.TryMove(Directions[index])) throw new InvalidOperationException("moveRejected");
                        var moveStart = Time.realtimeSinceStartup;
                        while (player.IsMoving)
                        {
                            cancel.Token.ThrowIfCancellationRequested();
                            if (Time.realtimeSinceStartup - moveStart > settings.moveSeconds) throw new InvalidOperationException("moveTimeout");
                            await Task.Yield();
                        }
                        if (player.Cell != target) throw new InvalidOperationException("unexpectedPosition");
                        var connection = Connection(pos, target);
                        traversals.TryGetValue(connection, out var count);
                        traversals[connection] = count + 1;
                        previousCell = pos;
                        if (recentActions.Count == 4) recentActions.Dequeue();
                        recentActions.Enqueue(choice);
                        TraceStep(result, $"Step {result.moves + 1} arrived: {pos} -> {choice} -> {target}");
                        result.moves++;
                    }
                    result.status = "Completed";
                }
                catch (OperationCanceledException) { result.status = "Failed"; result.reason = token.IsCancellationRequested || lifetime.IsCancellationRequested ? "cancelled" : "deadlineExceeded"; }
                catch (Exception e) { result.status = "Failed"; result.reason = e.Message; }
                finally { player.ManualInputEnabled = previousInput; running = false; result.seconds = Time.realtimeSinceStartup - start; }
            }
            return result;
        }
        static (Vector2Int, Vector2Int) Connection(Vector2Int from, Vector2Int to)
        {
            return from.x < to.x || (from.x == to.x && from.y < to.y) ? (from, to) : (to, from);
        }

        static void TraceStep(MazeSolverResult result, string message)
        {
            result.journal.Add(message);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.Log("[MazeSolver] " + message);
#endif
        }

        public void Dispose() { lifetime.Cancel(); }
    }
}
