using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameCore.Services.GameMechanicsService;
using GameCore.Services.MazeControllerService;
using UnityEngine;
using UnityEngine.Networking;

namespace GameCore.MazeSolver
{
    [Serializable] public sealed class MazeSolverSettings
    {
        public string endpoint = "http://127.0.0.1:11435/v1/systemone", model = "laya";
        public float requestSeconds = 30, totalSeconds = 300, moveSeconds = 5;
        public int maxMoves;
    }
    [Serializable] public sealed class KnownCell { public int x, y, visits; public string kind; }
    [Serializable] public sealed class MoveOption { public string id; public int x, y, visits, traversals; public bool isExit, backtrack; }
    [Serializable] public sealed class SolverState
    {
        public string goal = "Reach an exit", rules = "Choose one legal orthogonal move. Explore unknown paths; use visits and history to avoid loops. North increases y; East increases x.";
        public int x, y;
        public KnownCell[] explored;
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
    public sealed class OllayaMazeClient : IMazeDecisionModel
    {
        [Serializable] sealed class Text { public string value; }
        [Serializable] sealed class Answer { public string type, choice; }
        [Serializable] sealed class Answers { public Answer action; }
        [Serializable] sealed class Response { public Answers answers; }
        static string Quote(string value) => JsonUtility.ToJson(new Text { value = value }).Substring(9).TrimEnd('}');
        public static string BuildRequest(SolverState state, string model)
        {
            string question;
            Func<MoveOption, string> describe;
            if (state.moves.Any(move => move.isExit))
            {
                question = "Which move leads directly to the exit?";
                describe = move => move.isExit ? "Destination: exit." : "Destination: passage.";
            }
            else if (state.moves.Any(move => move.visits == 0))
            {
                question = "Which move leads to a cell the player has never visited?";
                describe = move => move.visits == 0 ? "Destination: unvisited cell." : "Destination: visited cell.";
            }
            else
            {
                question = "Which move uses a least-used connection?";
                var minimum = state.moves.Min(move => move.traversals);
                describe = move => move.traversals == minimum
                    ? "Connection usage: lowest among these moves."
                    : "Connection usage: above the lowest.";
            }

            var criteria = string.Join(",", state.moves.Select(move =>
                Quote(move.id) + ":" + Quote(describe(move))));
            return "{\"model\":" + Quote(model) + ",\"state\":\"The player is exploring a maze.\"," +
                "\"questions\":{\"action\":{\"type\":\"choice\",\"instructions\":" + Quote(question) +
                ",\"criteria\":{" + criteria + "}}}}";
        }

        public static string ParseResponse(string json, SolverState state)
        {
            var answer = JsonUtility.FromJson<Response>(json)?.answers?.action;
            if (answer == null || answer.type != "choice" || !state.moves.Any(m => m.id == answer.choice)) throw new InvalidOperationException("invalidModelChoice");
            return answer.choice;
        }
        public async Task<string> DecideAsync(SolverState state, MazeSolverSettings settings, CancellationToken token)
        {
            using (var web = new UnityWebRequest(settings.endpoint, "POST"))
            {
                var requestJson = BuildRequest(state, settings.model);
                web.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(requestJson));
                web.downloadHandler = new DownloadHandlerBuffer();
                web.SetRequestHeader("Content-Type", "application/json");
                web.timeout = Mathf.CeilToInt(settings.requestSeconds);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.Log("[MazeSolver] Ollaya request JSON:\n" + requestJson);
#endif
                var operation = web.SendWebRequest();
                try
                {
                    while (!operation.isDone) { token.ThrowIfCancellationRequested(); await Task.Yield(); }
                    token.ThrowIfCancellationRequested();
                    if (web.result != UnityWebRequest.Result.Success) throw new InvalidOperationException("ollayaUnavailable: " + web.error + " " + web.downloadHandler.text);
                    return web.downloadHandler.text;
                }
                finally { if (!operation.isDone) web.Abort(); }
            }
        }
    }
    public sealed class MazeSolver : IMazeSolver, IDisposable
    {
        readonly GameMechanicsService game;
        readonly MazeControllerService maze;
        CancellationTokenSource lifetime = new CancellationTokenSource();
        bool running;
        public IMazeDecisionModel Model { get; set; } = new OllayaMazeClient();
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
            var known = new Dictionary<Vector2Int, KnownCell>();
            var history = new List<string>();
            var traversals = new Dictionary<(Vector2Int, Vector2Int), int>();
            Vector2Int? previousCell = null;
            using (var cancel = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
            {
                cancel.CancelAfter(TimeSpan.FromSeconds(settings.totalSeconds));
                try
                {
                    player.ManualInputEnabled = false;
                    var budget = settings.maxMoves > 0 ? settings.maxMoves : 8 * maze.Width * maze.Height;
                    while (!game.IsComplete)
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        if (result.moves >= budget) throw new InvalidOperationException("moveBudgetExceeded");
                        var pos = player.Cell;
                        foreach (var cell in Directions.Select(d => pos + d).Concat(new[] { pos }))
                            if (!known.ContainsKey(cell)) known[cell] = new KnownCell { x = cell.x, y = cell.y, kind = maze.IsCellIsExit(cell) ? "Exit" : maze.IsCellFree(cell) ? "Floor" : "Wall" };
                        known[pos].visits++;
                        var state = new SolverState { x = pos.x, y = pos.y, explored = known.Values.ToArray(), recentActions = history.Skip(Math.Max(0, history.Count - 20)).ToArray(), moves = Directions.Select((d, i) => { traversals.TryGetValue(Connection(pos, pos + d), out var uses); return new MoveOption { traversals = uses, id = Names[i], x = pos.x + d.x, y = pos.y + d.y, visits = known[pos + d].visits, isExit = known[pos + d].kind == "Exit", backtrack = previousCell == pos + d }; }).Where(m => maze.IsCellFree(new Vector2(m.x, m.y))).ToArray() };
                        var options = string.Join(", ", state.moves.Select(move =>
                            $"{move.id} -> ({move.x}, {move.y}): visits={move.visits}, traversals={move.traversals}, backtrack={move.backtrack}, exit={move.isExit}"));
                        TraceStep(result, $"Step {result.moves + 1} at {pos}, previous={previousCell?.ToString() ?? "none"}; options: {options}");
                        if (state.moves.Length == 0) throw new InvalidOperationException("noAvailableMoves");
                        string choice;
                        if (state.moves.Length == 1)
                        {
                            choice = state.moves[0].id;
                            result.journal.Add("Forced move: " + choice);
                        }
                        else
                        {
                            result.journal.Add(OllayaMazeClient.BuildRequest(state, settings.model));
                            string response;
                            using (var request = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token))
                            {
                                request.CancelAfter(TimeSpan.FromSeconds(settings.requestSeconds));
                                response = await model.DecideAsync(state, settings, request.Token);
                            }
                            result.journal.Add(response);
                            choice = OllayaMazeClient.ParseResponse(response, state);
                            TraceStep(result, $"Step {result.moves + 1} at {pos}: Laya chose {choice}");
                        }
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
                        history.Add(pos + " -> " + choice + " -> " + target);
                        TraceStep(result, $"Step {result.moves + 1} arrived: {history[history.Count - 1]}");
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
